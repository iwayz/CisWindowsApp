using Cis.Data;
using Cis.Model;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace CisWindowsFormsApp
{
    // Kartu Stok: per-product ledger for a calendar year with a running balance.
    public partial class FrmStockLedger : Form
    {
        CisDbContext dbContext;
        Product currentProduct;
        string currentUom = string.Empty;

        public FrmStockLedger()
        {
            InitializeComponent();
            dbContext = new CisDbContext();
            BuildColumns();
        }

        private void BuildColumns()
        {
            AddColumn("colDate", "Tanggal", 80, false);
            AddColumn("colDocNo", "No. Faktur", 150, false);
            AddColumn("colPartyCode", "Kode Pel/Supp", 90, false);
            AddColumn("colPartyName", "Nama Pelanggan / Supplier", 240, false);
            AddColumn("colExpiry", "Kadaluwarsa", 90, false);
            AddColumn("colBatch", "Nomer Batch", 90, false);
            AddColumn("colRep", "Perwakilan", 90, false);
            AddColumn("colOpening", "Saldo Awal", 85, true);
            AddColumn("colPlus", "+ Qty", 85, true);
            AddColumn("colMinus", "- Qty", 85, true);
            AddColumn("colBalance", "Saldo Akhir", 95, true);
        }

        private void AddColumn(string name, string header, int width, bool numeric)
        {
            var col = new DataGridViewTextBoxColumn { Name = name, HeaderText = header, Width = width, ReadOnly = true };
            if (numeric) col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            col.HeaderCell.Style.Alignment = numeric ? DataGridViewContentAlignment.MiddleRight : DataGridViewContentAlignment.MiddleLeft;
            dgvLedger.Columns.Add(col);
        }

        private void FrmStockLedger_Load(object sender, EventArgs e)
        {
            nudYear.Value = DateTime.Today.Year;

            var ds = new Dictionary<string, string> { { "0", "--Pilih Barang--" } };
            foreach (var p in new UnitOfWork<Product>(dbContext).Repository.GetAll().OrderBy(p => p.ProductCode)
                         .Select(p => new { p.Id, p.ProductCode, p.ProductName }).ToList())
                ds[p.Id] = p.ProductCode + " - " + p.ProductName;
            cbProduct.DataSource = new BindingSource(ds, null);
            cbProduct.DisplayMember = "Value";
            cbProduct.ValueMember = "Key";
            cbProduct.SelectedValue = "0";
        }

        private static string FmtQty(int v) => v < 0 ? $"({-v:n0})" : (v == 0 ? string.Empty : $"{v:n0}");
        private static string FmtBal(int v) => v < 0 ? $"-{-v:n0}" : $"{v:n0}";

        private static bool IsIncomingSide(StockMovementType t)
            => t == StockMovementType.PurchaseReceipt || t == StockMovementType.AdjustmentIn
            || t == StockMovementType.OpeningStock || t == StockMovementType.PurchaseReturn
            || t == StockMovementType.TransferIn;

        private List<StockLedgerReportRow> GetData(string productId)
        {
            currentProduct = new UnitOfWork<Product>(dbContext).Repository.GetById(productId);
            currentUom = new UnitOfWork<UnitOfMeasurement>(dbContext).Repository.GetById(currentProduct.UnitId)?.UomCode ?? string.Empty;

            var year = (int)nudYear.Value;
            var from = new DateTime(year, 1, 1);
            var to = new DateTime(year, 12, 31, 23, 59, 59);

            var moves = new UnitOfWork<StockMovement>(dbContext).Repository.GetAll()
                .Where(m => m.ProductId == productId && m.MovementDate <= to)
                .OrderBy(m => m.MovementDate).ThenBy(m => m.CreatedAt)
                .ToList();

            Func<StockMovement, int> signed = m => m.Direction == MovementDirection.In ? m.Qty : -m.Qty;
            int opening = moves.Where(m => m.MovementDate < from).Sum(signed);
            var period = moves.Where(m => m.MovementDate >= from).ToList();

            // ── reference lookups (documents, parties, perwakilan, batch expiry) ──
            Func<string, List<string>> idsOf = type => period.Where(m => m.ReferenceType == type && m.ReferenceId != null)
                                                              .Select(m => m.ReferenceId).Distinct().ToList();
            var prIds = idsOf("PurchaseReturn");
            var srIds = idsOf("SalesReturn");
            var prs = new UnitOfWork<PurchaseReturn>(dbContext).Repository.GetAll().Where(x => prIds.Contains(x.Id)).ToList();
            var srs = new UnitOfWork<SalesReturn>(dbContext).Repository.GetAll().Where(x => srIds.Contains(x.Id)).ToList();
            var poIds = idsOf("PurchaseOrder").Union(prs.Select(x => x.PurchaseOrderId)).Distinct().ToList();
            var soIds = idsOf("SalesOrder").Union(srs.Select(x => x.SalesOrderId)).Distinct().ToList();
            var pos = new UnitOfWork<PurchaseOrder>(dbContext).Repository.GetAll().Where(x => poIds.Contains(x.Id)).ToDictionary(x => x.Id);
            var sos = new UnitOfWork<SalesOrder>(dbContext).Repository.GetAll().Where(x => soIds.Contains(x.Id)).ToDictionary(x => x.Id);
            var prById = prs.ToDictionary(x => x.Id);
            var srById = srs.ToDictionary(x => x.Id);

            var principals = new UnitOfWork<Principal>(dbContext).Repository.GetAll()
                .Select(p => new { p.Id, p.PrincipalCode, p.PrincipalName }).ToDictionary(p => p.Id);
            var customers = new UnitOfWork<Customer>(dbContext).Repository.GetAll()
                .Select(c => new { c.Id, c.CustomerCode }).ToDictionary(c => c.Id, c => c.CustomerCode);
            var areaRep = new UnitOfWork<SalesArea>(dbContext).Repository.GetAll()
                .Select(a => new { a.Id, a.RepresentativeId }).ToDictionary(a => a.Id, a => a.RepresentativeId);
            var repName = new UnitOfWork<Representative>(dbContext).Repository.GetAll()
                .Select(r => new { r.Id, r.Description }).ToDictionary(r => r.Id, r => r.Description);

            var batchIds = period.Where(m => !string.IsNullOrEmpty(m.BatchId)).Select(m => m.BatchId).Distinct().ToList();
            var expiry = new UnitOfWork<Batch>(dbContext).Repository.GetAll().Where(b => batchIds.Contains(b.Id))
                .Select(b => new { b.Id, b.ExpiredDate }).ToDictionary(b => b.Id, b => b.ExpiredDate);

            Func<string, string> repOf = id => !string.IsNullOrEmpty(id) && repName.TryGetValue(id, out var n) ? n : string.Empty;
            Func<string, string> repOfSo = soId => soId != null && sos.TryGetValue(soId, out var so)
                && !string.IsNullOrEmpty(so.SalesAreaId) && areaRep.TryGetValue(so.SalesAreaId, out var rid) ? repOf(rid) : string.Empty;
            Func<string, string> custCode = id => id != null && customers.TryGetValue(id, out var c) ? c : string.Empty;
            Func<string, string> salesNo = s => string.IsNullOrEmpty(s) ? string.Empty : (s.Length > 2 ? s.Substring(2) : s);

            // ── build rows ──
            var rows = new List<StockLedgerReportRow>
            {
                new StockLedgerReportRow
                {
                    DateStr = from.ToString("dd.MM.yyyy"), DocNo = "SALDO AWAL",
                    OpeningStr = FmtBal(opening), BalanceStr = FmtBal(opening)
                }
            };

            int balance = opening;
            string lastDate = from.ToString("dd.MM.yyyy");
            foreach (var m in period)
            {
                string docNo = m.Remarks ?? string.Empty, partyCode = string.Empty, partyName = string.Empty, perwakilan = string.Empty;

                switch (m.ReferenceType)
                {
                    case "PurchaseOrder":
                        if (pos.TryGetValue(m.ReferenceId, out var po))
                        {
                            docNo = string.IsNullOrWhiteSpace(po.SupplierInvoiceNumber) ? po.PONumber : po.SupplierInvoiceNumber;
                            partyCode = principals.TryGetValue(po.SupplierId, out var p1) ? p1.PrincipalCode : string.Empty;
                            partyName = po.SupplierName;
                            perwakilan = repOf(po.RepresentativeId);
                        }
                        break;
                    case "PurchaseReturn":
                        if (prById.TryGetValue(m.ReferenceId, out var pr))
                        {
                            docNo = pr.ReturnNumber;
                            if (principals.TryGetValue(pr.SupplierId, out var p2)) { partyCode = p2.PrincipalCode; partyName = p2.PrincipalName; }
                            if (pr.PurchaseOrderId != null && pos.TryGetValue(pr.PurchaseOrderId, out var prPo)) perwakilan = repOf(prPo.RepresentativeId);
                        }
                        break;
                    case "SalesOrder":
                        if (sos.TryGetValue(m.ReferenceId, out var so))
                        {
                            docNo = salesNo(so.SalesNo);
                            partyCode = custCode(so.CustomerId);
                            partyName = so.CustomerName;
                            perwakilan = repOfSo(so.Id);
                        }
                        break;
                    case "SalesReturn":
                        if (srById.TryGetValue(m.ReferenceId, out var sr))
                        {
                            docNo = sr.ReturnNumber;
                            partyCode = custCode(sr.CustomerId);
                            partyName = sr.CustomerName;
                            perwakilan = repOfSo(sr.SalesOrderId);
                        }
                        break;
                }

                int s = signed(m);
                balance += s;
                bool incoming = IsIncomingSide(m.MovementType);
                var dateStr = m.MovementDate.ToString("dd.MM.yyyy");

                rows.Add(new StockLedgerReportRow
                {
                    DateStr = dateStr == lastDate && rows.Count > 1 ? string.Empty : dateStr,
                    DocNo = docNo,
                    PartyCode = partyCode,
                    PartyName = partyName,
                    ExpiryStr = !string.IsNullOrEmpty(m.BatchId) && expiry.TryGetValue(m.BatchId, out var exp) ? exp.ToString("dd.MM.yyyy") : string.Empty,
                    BatchCode = m.BatchCode ?? string.Empty,
                    Perwakilan = perwakilan,
                    PlusStr = incoming ? FmtQty(s) : string.Empty,
                    MinusStr = incoming ? string.Empty : FmtQty(-s),
                    BalanceStr = FmtBal(balance)
                });
                lastDate = dateStr;
            }
            return rows;
        }

        private bool TryGetProductId(out string productId)
        {
            productId = cbProduct.SelectedValue?.ToString();
            if (string.IsNullOrEmpty(productId) || productId == "0")
            {
                MessageBox.Show("Pilih 1 barang terlebih dahulu.", "Info", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            return true;
        }

        private void LoadData()
        {
            if (!TryGetProductId(out var productId)) return;
            var data = GetData(productId);

            dgvLedger.Rows.Clear();
            foreach (var r in data)
            {
                int i = dgvLedger.Rows.Add(r.DateStr, r.DocNo, r.PartyCode, r.PartyName, r.ExpiryStr, r.BatchCode,
                    r.Perwakilan, r.OpeningStr, r.PlusStr, r.MinusStr, r.BalanceStr);
                if (r.PlusStr.StartsWith("(")) dgvLedger.Rows[i].Cells["colPlus"].Style.ForeColor = Color.Red;
                if (r.MinusStr.StartsWith("(")) dgvLedger.Rows[i].Cells["colMinus"].Style.ForeColor = Color.Red;
            }
            lblInfo.Text = $"{currentProduct.ProductCode} - {currentProduct.ProductName}  |  SAT: {currentUom}  |  {data.Count - 1} mutasi";
        }

        private void btnRefresh_Click(object sender, EventArgs e) => LoadData();

        private void btnPrint_Click(object sender, EventArgs e)
        {
            if (!TryGetProductId(out var productId)) return;
            var data = GetData(productId);

            var viewer = new FrmRptStockLedgerViewer
            {
                ReportData = data,
                PrintDate = DateTime.Now,
                Year = (int)nudYear.Value,
                ProductInfo = $"Kode Barang: {currentProduct.ProductCode}   |   Nama Barang: {currentProduct.ProductName}   |   SAT: {currentUom}"
            };
            viewer.Show();
        }
    }

    public class StockLedgerReportRow
    {
        public string DateStr { get; set; } = string.Empty;
        public string DocNo { get; set; } = string.Empty;
        public string PartyCode { get; set; } = string.Empty;
        public string PartyName { get; set; } = string.Empty;
        public string ExpiryStr { get; set; } = string.Empty;
        public string BatchCode { get; set; } = string.Empty;
        public string Perwakilan { get; set; } = string.Empty;
        public string OpeningStr { get; set; } = string.Empty;
        public string PlusStr { get; set; } = string.Empty;
        public string MinusStr { get; set; } = string.Empty;
        public string BalanceStr { get; set; } = string.Empty;
    }
}
