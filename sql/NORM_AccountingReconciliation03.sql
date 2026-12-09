-- Review candidate. Run with a separately confirmed database only.
SET XACT_ABORT ON;
DECLARE @ConfirmedDatabase sysname = NULL;
IF @ConfirmedDatabase IS NULL OR DB_NAME() <> @ConfirmedDatabase
    THROW 51000, 'Confirm the target database before applying this migration.', 1;
BEGIN TRANSACTION;

IF COL_LENGTH('dbo.tblNORM_LineResult','ManualPresentationAdjustment') IS NULL
    ALTER TABLE dbo.tblNORM_LineResult ADD ManualPresentationAdjustment decimal(19,0) NULL;

IF OBJECT_ID('dbo.tblNORM_PresentationAdjustment','U') IS NULL
    CREATE TABLE dbo.tblNORM_PresentationAdjustment (
        ConfigurationReleaseId int NOT NULL REFERENCES dbo.tblNORM_ConfigurationRelease(ConfigurationReleaseId),
        FinancialYear int NOT NULL,
        StatementLineId int NOT NULL REFERENCES dbo.tblNORM_StatementLine(StatementLineId),
        AmountThousands int NOT NULL CHECK (AmountThousands <> 0),
        UpdatedBy nvarchar(160) NOT NULL,
        UpdatedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
        PRIMARY KEY (ConfigurationReleaseId, FinancialYear, StatementLineId)
    );

IF OBJECT_ID('dbo.tblNORM_AccountingJournal','U') IS NULL
    CREATE TABLE dbo.tblNORM_AccountingJournal (
        JournalId int IDENTITY PRIMARY KEY,
        ConfigurationReleaseId int NOT NULL REFERENCES dbo.tblNORM_ConfigurationRelease(ConfigurationReleaseId),
        FinancialYear int NOT NULL,
        Description nvarchar(240) NOT NULL,
        UpdatedBy nvarchar(160) NOT NULL,
        UpdatedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
        IsDeactivated bit NOT NULL DEFAULT 0
    );

IF OBJECT_ID('dbo.tblNORM_AccountingJournalLine','U') IS NULL
    CREATE TABLE dbo.tblNORM_AccountingJournalLine (
        JournalId int NOT NULL REFERENCES dbo.tblNORM_AccountingJournal(JournalId),
        Sequence int NOT NULL,
        GlCode nvarchar(20) NOT NULL,
        SignedAud decimal(19,2) NOT NULL CHECK (SignedAud <> 0),
        PRIMARY KEY (JournalId, Sequence)
    );

IF OBJECT_ID('dbo.tblNORM_AccountingJournalResult','U') IS NULL
    CREATE TABLE dbo.tblNORM_AccountingJournalResult (
        JournalResultId bigint IDENTITY PRIMARY KEY,
        LineResultId bigint NOT NULL REFERENCES dbo.tblNORM_LineResult(LineResultId),
        JournalId int NOT NULL REFERENCES dbo.tblNORM_AccountingJournal(JournalId),
        Description nvarchar(240) NOT NULL,
        GlCode nvarchar(20) NOT NULL,
        GlDescription nvarchar(200) NULL,
        AccountMapId int NOT NULL,
        AccountType nvarchar(40) NOT NULL,
        StatementLine nvarchar(120) NOT NULL,
        CashFlowClass nvarchar(120) NULL,
        SignedAud decimal(19,2) NOT NULL,
        ContributionThousands decimal(22,5) NOT NULL
    );

COMMIT TRANSACTION;
