-- Only for isolated tests of the WARATAH statement engine.
IF ISNULL(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0) <> 1 OR DB_NAME() IN ('master','msdb','model','tempdb','CPlatform')
    THROW 51000, 'Requires a disposable local database', 1;
CREATE TABLE dbo.tblNORM_CashAdoption (
    AdoptionId int IDENTITY PRIMARY KEY, ConfigurationReleaseId int NOT NULL, ReferenceId int NOT NULL,
    SourceLocation nvarchar(500) NOT NULL, Actor nvarchar(256) NOT NULL, RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME()
);
CREATE TABLE dbo.tblNORM_DraftCash (
    JournalId int IDENTITY PRIMARY KEY, ConfigurationReleaseId int NOT NULL, FinancialYear int NOT NULL,
    Description nvarchar(500) NOT NULL, NonCash bit NOT NULL, Entries nvarchar(max) NOT NULL,
    Actor nvarchar(256) NOT NULL, RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(), Active bit NOT NULL DEFAULT 1
);
