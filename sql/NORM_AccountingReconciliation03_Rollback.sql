-- Review candidate. This clean rollback is only for an unused installation.
SET XACT_ABORT ON;
DECLARE @ConfirmedDatabase sysname = NULL;
IF @ConfirmedDatabase IS NULL OR DB_NAME() <> @ConfirmedDatabase
    THROW 51000, 'Confirm the target database before applying rollback.', 1;
BEGIN TRANSACTION;
IF EXISTS (SELECT 1 FROM dbo.tblNORM_PresentationAdjustment) OR
   EXISTS (SELECT 1 FROM dbo.tblNORM_AccountingJournal) OR
   EXISTS (SELECT 1 FROM dbo.tblNORM_AccountingJournalResult) OR
   EXISTS (SELECT 1 FROM dbo.tblNORM_LineResult WHERE ManualPresentationAdjustment IS NOT NULL)
    THROW 51000, 'Accounting inputs or evidence exist. Retain the schema and use the reviewed application rollback.', 1;
DROP TABLE dbo.tblNORM_AccountingJournalResult;
DROP TABLE dbo.tblNORM_AccountingJournalLine;
DROP TABLE dbo.tblNORM_AccountingJournal;
DROP TABLE dbo.tblNORM_PresentationAdjustment;
ALTER TABLE dbo.tblNORM_LineResult DROP COLUMN ManualPresentationAdjustment;
COMMIT TRANSACTION;
