-- Private DEV only. No changes to existing business rows.
SET XACT_ABORT ON;
IF DB_NAME() <> 'NORM_DEV_STEVE' OR @@TRANCOUNT <> 0 THROW 51000,'Check private target.',1;
BEGIN TRANSACTION;
DECLARE @constraint sysname;
SELECT @constraint=name FROM sys.check_constraints
WHERE parent_object_id=OBJECT_ID('dbo.tblNORM_EquityAccount') AND definition LIKE '%EQU_CON_AOB_OPB%';
IF @constraint IS NULL THROW 51000,'Expected the AR04 component check.',1;
DECLARE @ddl nvarchar(512)=N'ALTER TABLE dbo.tblNORM_EquityAccount DROP CONSTRAINT '+QUOTENAME(@constraint);
EXEC sys.sp_executesql @ddl;
ALTER TABLE dbo.tblNORM_EquityAccount WITH CHECK ADD CONSTRAINT CK_NORM_EquityComponent CHECK(Component IN
 ('EQU_CON_AOB_OPB','EQU_RET_AOB_OPB','EQU_RES_AOB_OPB','EQU_RES','EQU_RES_OCI',
 'EQU_CON_TWO_CAP','EQU_CON_DIST','EQU_CON_RESTRUCT','EQU_CON_OTHER','EQU_RET_OTHER','EQU_RES_OTHER',
 'EQU_CON_TRANSFER','EQU_RET_TRANSFER','EQU_RES_TRANSFER','EQU_RET_OCI'));
IF COL_LENGTH('dbo.tblNORM_AccountingJournalLine','EquityMovement') IS NULL
 ALTER TABLE dbo.tblNORM_AccountingJournalLine ADD EquityMovement varchar(32) NULL;
COMMIT;
SELECT COL_LENGTH('dbo.tblNORM_AccountingJournalLine','EquityMovement') JournalColumnBytes;