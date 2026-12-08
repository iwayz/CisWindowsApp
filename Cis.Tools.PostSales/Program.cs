using Cis.Business;
using Cis.Data;
using Cis.Model;
using System;
using System.Globalization;
using System.Linq;

namespace Cis.Tools.PostSales
{
    /// <summary>
    /// One-off go-live tool: posts every Sales Order dated within a range
    /// (Draft -> Invoice -> Posted) in date order, so stock movements are recorded.
    ///
    /// Usage:
    ///   Cis.Tools.PostSales.exe --from 2026-01-01 [--to 2026-11-30] [--user SYSTEM] [--commit]
    ///
    /// Without --commit it is a DRY RUN: everything is executed inside a transaction
    /// that is rolled back at the end, so you see exactly what would happen.
    /// With --commit it is all-or-nothing: the first failure rolls everything back.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            DateTime? from = null, to = null;
            string userId = "SYSTEM";
            bool commit = false;

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--from": from = ParseDate(args, ref i); break;
                    case "--to": to = ParseDate(args, ref i); break;
                    case "--user": userId = args[++i]; break;
                    case "--commit": commit = true; break;
                    default: Console.WriteLine("Unknown argument: " + args[i]); return Usage();
                }
            }
            if (from == null) return Usage();

            var fromDate = from.Value.Date;
            var toExclusive = (to ?? new DateTime(9000, 1, 1)).Date.AddDays(1);
            Console.WriteLine($"Mode      : {(commit ? "COMMIT (changes will be saved)" : "DRY RUN (rolled back at the end)")}");
            Console.WriteLine($"Range     : {fromDate:yyyy-MM-dd} .. {(to.HasValue ? to.Value.ToString("yyyy-MM-dd") : "(no end)")}");
            Console.WriteLine($"User id   : {userId}");
            Console.WriteLine();

            using (var db = new CisDbContext())
            {
                db.Database.CommandTimeout = 600;
                db.Database.Connection.Open();
                using (var tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        var service = new StockService(db);

                        var orders = db.SalesOrders
                            .Where(s => s.SalesDate >= fromDate && s.SalesDate < toExclusive
                                     && (s.PostingStatus == SalesOrderStatus.Draft || s.PostingStatus == SalesOrderStatus.Invoice))
                            .OrderBy(s => s.SalesDate).ThenBy(s => s.SalesNo)
                            .Select(s => new { s.Id, s.SalesNo, s.SalesDate, s.PostingStatus })
                            .ToList();

                        var skippedPosted = db.SalesOrders.Count(s => s.SalesDate >= fromDate && s.SalesDate < toExclusive
                                                                      && s.PostingStatus == SalesOrderStatus.Posted);
                        var skippedCancelled = db.SalesOrders.Count(s => s.SalesDate >= fromDate && s.SalesDate < toExclusive
                                                                         && s.PostingStatus == SalesOrderStatus.Cancelled);

                        Console.WriteLine($"To post   : {orders.Count} order(s)  (already Posted: {skippedPosted}, Cancelled: {skippedCancelled} - skipped)");
                        Console.WriteLine();

                        int n = 0;
                        foreach (var o in orders)
                        {
                            n++;
                            // Draft needs two steps (reserve, then deduct); Invoice needs one.
                            var steps = o.PostingStatus == SalesOrderStatus.Draft ? 2 : 1;
                            for (int step = 0; step < steps; step++)
                            {
                                var result = service.PostSalesOrder(o.Id, userId);
                                if (!result.ok)
                                {
                                    Console.WriteLine($"FAILED at {o.SalesNo} ({o.SalesDate:yyyy-MM-dd}): {result.message}");
                                    Console.WriteLine("Rolling back everything. Fix the data (usually missing opening / incoming stock) and run again.");
                                    tx.Rollback();
                                    return 2;
                                }
                            }
                            if (n % 50 == 0) Console.WriteLine($"  ...{n}/{orders.Count}");
                        }

                        // ---- Verification ----
                        var ids = orders.Select(o => o.Id).ToList();
                        var postedNow = db.SalesOrders.Count(s => ids.Contains(s.Id) && s.PostingStatus == SalesOrderStatus.Posted);
                        var movements = db.StockMovements.Count(m => m.MovementType == StockMovementType.SalesOut
                                                                     && m.ReferenceType == "SalesOrder" && ids.Contains(m.ReferenceId));
                        var expectedLines = db.SalesOrderItems.Count(i => ids.Contains(i.SalesOrderId));
                        var stuckReserved = db.StockCards.Count(c => c.QtyReserved != 0);
                        var negative = db.StockCards.Count(c => c.QtyOnHand < 0);

                        Console.WriteLine();
                        Console.WriteLine("Verification");
                        Console.WriteLine($"  Orders now Posted        : {postedNow} / {orders.Count}");
                        Console.WriteLine($"  SalesOut movements       : {movements} (expected {expectedLines} item lines)");
                        Console.WriteLine($"  Stock cards reserved <> 0: {stuckReserved} (should be 0 if there are no other open invoices)");
                        Console.WriteLine($"  Stock cards on-hand < 0  : {negative} (should be 0)");

                        if (postedNow != orders.Count || movements != expectedLines || negative != 0)
                        {
                            Console.WriteLine("Verification FAILED - rolling back.");
                            tx.Rollback();
                            return 3;
                        }

                        if (commit)
                        {
                            tx.Commit();
                            Console.WriteLine("\nCOMMITTED.");
                        }
                        else
                        {
                            tx.Rollback();
                            Console.WriteLine("\nDry run OK - nothing was saved. Re-run with --commit to apply.");
                        }
                        return 0;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("ERROR: " + ex);
                        try { tx.Rollback(); } catch { }
                        return 1;
                    }
                }
            }
        }

        private static DateTime ParseDate(string[] args, ref int i)
        {
            return DateTime.ParseExact(args[++i], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private static int Usage()
        {
            Console.WriteLine("Usage: Cis.Tools.PostSales.exe --from yyyy-MM-dd [--to yyyy-MM-dd] [--user <userId>] [--commit]");
            return 64;
        }
    }
}
