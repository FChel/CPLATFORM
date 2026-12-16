-- Separate SQL authority. Run after AR03 and Increment 6. No accounting data is seeded.
DECLARE @ConfirmedDatabase sysname = NULL;
IF @ConfirmedDatabase IS NULL OR DB_NAME() <> @ConfirmedDatabase THROW 51000,'Confirm the authorised database.',1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID('dbo.tblNORM_ReportingReviewEvent','U') IS NULL OR OBJECT_ID('dbo.tblNORM_AccountingJournal','U') IS NULL
 THROW 51001,'Install the reporting review and accounting prerequisites.',1;
IF OBJECT_ID('dbo.tblNORM_AnnualSet','U') IS NULL
BEGIN
 CREATE TABLE dbo.tblNORM_AnnualApproval(
 ConfigurationReleaseId int PRIMARY KEY REFERENCES dbo.tblNORM_ConfigurationRelease,
 CalculationRunId int NOT NULL UNIQUE REFERENCES dbo.tblNORM_CalculationRun,
 PriorRunId int NOT NULL REFERENCES dbo.tblNORM_CalculationRun,
 Manifest nvarchar(max) NOT NULL, ContentHash char(64) NOT NULL, Actor nvarchar(256) NOT NULL,
 Reason nvarchar(1000) NOT NULL, ExceptionAuthority nvarchar(500), ApprovedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME());
 CREATE TABLE dbo.tblNORM_AnnualSet(
 ConfigurationReleaseId int PRIMARY KEY REFERENCES dbo.tblNORM_ConfigurationRelease,
 ReportingStream varchar(40) NOT NULL, PreviousReleaseId int REFERENCES dbo.tblNORM_AnnualApproval,
 InventoryAuthority nvarchar(500) NOT NULL CHECK(LEN(InventoryAuthority)>4),
 BaselineOwner nvarchar(256), ExceptionAuthority nvarchar(500),
 AllowExternal bit NOT NULL DEFAULT 0,
 CHECK((BaselineOwner IS NULL AND ExceptionAuthority IS NULL) OR
 (PreviousReleaseId IS NULL AND BaselineOwner IS NOT NULL AND LEN(BaselineOwner)>0 AND ExceptionAuthority IS NOT NULL AND LEN(ExceptionAuthority)>4)));
 CREATE TABLE dbo.tblNORM_EquityAccount(
 ConfigurationReleaseId int NOT NULL REFERENCES dbo.tblNORM_ConfigurationRelease,
 GlCode varchar(60) NOT NULL,Component varchar(32) NOT NULL CHECK(Component IN ('EQU_CON_AOB_OPB','EQU_CON_TWO_CAP','EQU_RET_AOB_OPB','EQU_RES')),
 Mandatory bit NOT NULL, PRIMARY KEY(ConfigurationReleaseId,GlCode));
 CREATE TABLE dbo.tblNORM_ReferenceVersion(
 ReferenceId int IDENTITY PRIMARY KEY, ConfigurationReleaseId int NOT NULL REFERENCES dbo.tblNORM_ConfigurationRelease,
 FinancialYear int NOT NULL, VersionLabel nvarchar(100) NOT NULL, SourceLocation nvarchar(500) NOT NULL,
 Actor nvarchar(256) NOT NULL, RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
 UNIQUE(ConfigurationReleaseId,FinancialYear,VersionLabel));
 CREATE TABLE dbo.tblNORM_ReferenceAmount(
 ReferenceId int NOT NULL REFERENCES dbo.tblNORM_ReferenceVersion, LineCode nvarchar(150) NOT NULL, Amount int NOT NULL,
 PRIMARY KEY(ReferenceId,LineCode));
END;
COMMIT;
