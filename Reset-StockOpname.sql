/* ============================================================================
   Reset a POSTED Stock Opname back to Draft (TEST DATABASES ONLY)
   ----------------------------------------------------------------------------
   Undoes StockService.PostStockOpname() so the opname can be edited and posted
   again with the corrected code (opname date used as movement date, OpeningStock
   movement type, opening counted from zero).

   What it does, in one transaction:
     1. Finds the StockAdjustment(s) generated from the opname.
     2. Deletes their StockMovement rows, StockAdjustmentItem rows and the
        StockAdjustment header(s).
     3. Sets the opname (and its items' computed columns) back to Draft.
     4. (@RecomputeCards = 1) Rebuilds StockCard.QtyOnHand from the remaining
        StockMovement rows, per product + batch, so cards agree with the ledger
        again. Cards with no movement become 0. QtyReserved is not touched.

   After running: open the opname in the app, check/enter quantities, Post.
   Sales posted in the meantime stay in place; the opening movement dated
   @OpnameDate brings the cards back to a positive balance.

   USAGE: set @OpnameNumber, run the batch, review the output, then run exactly
   one of the COMMIT / ROLLBACK lines at the very bottom.
   ============================================================================ */

SET XACT_ABORT ON;

DECLARE @OpnameNumber   NVARCHAR(50) = '26OPN-050001';
DECLARE @RecomputeCards BIT          = 1;

BEGIN TRAN;

DECLARE @OpnameId NVARCHAR(128), @Status INT;
SELECT @OpnameId = Id, @Status = PostingStatus FROM StockOpname WHERE OpnameNumber = @OpnameNumber;

IF @OpnameId IS NULL
BEGIN
    PRINT 'Opname ' + @OpnameNumber + ' not found - nothing done.';
    ROLLBACK TRAN;
    RETURN;
END

PRINT 'Opname ' + @OpnameNumber + ' found, PostingStatus = ' + CAST(@Status AS VARCHAR(5)) + ' (Draft=0, Posted=1).';

DECLARE @Adj TABLE (Id NVARCHAR(128) PRIMARY KEY);
INSERT INTO @Adj SELECT Id FROM StockAdjustment WHERE StockOpnameId = @OpnameId;
DECLARE @AdjCount INT = (SELECT COUNT(*) FROM @Adj);
PRINT 'Adjustments to remove: ' + CAST(@AdjCount AS VARCHAR(10));

DELETE FROM StockMovement
 WHERE ReferenceType = 'StockAdjustment' AND ReferenceId IN (SELECT Id FROM @Adj);
PRINT 'Movements deleted: ' + CAST(@@ROWCOUNT AS VARCHAR(10));

DELETE FROM StockAdjustmentItem WHERE StockAdjustmentId IN (SELECT Id FROM @Adj);
DELETE FROM StockAdjustment      WHERE Id IN (SELECT Id FROM @Adj);

UPDATE StockOpnameItem SET QtySystem = 0, Difference = QtyPhysical WHERE StockOpnameId = @OpnameId;
UPDATE StockOpname SET PostingStatus = 0, ModifiedAt = GETDATE() WHERE Id = @OpnameId;

IF @RecomputeCards = 1
BEGIN
    UPDATE c
       SET c.QtyOnHand = ISNULL((SELECT SUM(CASE WHEN m.Direction = 1 THEN m.Qty ELSE -m.Qty END)
                                   FROM StockMovement m
                                  WHERE m.ProductId = c.ProductId
                                    AND ISNULL(m.BatchId, '') = ISNULL(c.BatchId, '')), 0)
      FROM StockCard c;
    PRINT 'StockCard.QtyOnHand rebuilt from movements: ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' cards.';
END

-- Review
SELECT OpnameNumber, OpnameDate, OpnameType, PostingStatus FROM StockOpname WHERE Id = @OpnameId;
SELECT TOP 10 ProductCode, BatchCode, QtyOnHand, QtyReserved FROM StockCard WHERE QtyOnHand < 0 ORDER BY QtyOnHand;
SELECT COUNT(*) AS CardsNegativeUntilOpeningIsReposted FROM StockCard WHERE QtyOnHand < 0;

-- Run exactly ONE of these:
-- COMMIT TRAN;
ROLLBACK TRAN;
