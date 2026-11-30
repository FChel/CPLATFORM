/* Additive reporting review schema. Apply only through the explicit SQL baseline process. */
SET XACT_ABORT ON;
IF OBJECT_ID('dbo.CK_tblNORM_AdminUser_Role', 'C') IS NULL OR
   OBJECT_ID('dbo.tblNORM_ManualSchedule', 'U') IS NULL OR OBJECT_ID('dbo.tblNORM_NarrativeBlock', 'U') IS NULL
    THROW 51606, 'The existing NORM role, Manual Entry and narrative schemas are required.', 1;
BEGIN TRANSACTION;

-- A registration-only identity can hold reporting grants without being a preparer.
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
       WHERE object_id=OBJECT_ID('dbo.CK_tblNORM_AdminUser_Role') AND definition LIKE '%Reporting%')
BEGIN
    ALTER TABLE dbo.tblNORM_AdminUser DROP CONSTRAINT CK_tblNORM_AdminUser_Role;
    ALTER TABLE dbo.tblNORM_AdminUser ADD CONSTRAINT CK_tblNORM_AdminUser_Role
        CHECK (RoleCode IN ('Preparer','Administrator','Reporting'));
END;

IF OBJECT_ID('dbo.tblNORM_ReportingGrant', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.tblNORM_ReportingGrant (
        AdminUserId INT NOT NULL REFERENCES dbo.tblNORM_AdminUser(AdminUserId),
        EntityCode VARCHAR(20) NOT NULL,
        ReportingStream VARCHAR(20) NOT NULL CHECK (ReportingStream IN ('Departmental','Administered')),
        ActionCode VARCHAR(10) NOT NULL CHECK (ActionCode IN ('Review','Approve')),
        CONSTRAINT PK_tblNORM_ReportingGrant PRIMARY KEY (AdminUserId,EntityCode,ReportingStream,ActionCode)
    );
END;

IF OBJECT_ID('dbo.tblNORM_ReportingReviewEvent', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.tblNORM_ReportingReviewEvent (
        ReviewEventId BIGINT IDENTITY PRIMARY KEY,
        EntityCode VARCHAR(20) NOT NULL,
        FinancialYear INT NOT NULL,
        ReportingStream VARCHAR(20) NOT NULL CHECK (ReportingStream IN ('Departmental','Administered')),
        CalculationRunId INT NOT NULL REFERENCES dbo.tblNORM_CalculationRun(CalculationRunId),
        CheckCode VARCHAR(40) NOT NULL,
        FindingId BIGINT NULL REFERENCES dbo.tblNORM_ReportingReviewEvent(ReviewEventId),
        Decision VARCHAR(24) NOT NULL CHECK (Decision IN
            ('Submitted','Accepted','ReviewReturned','Raised','Responded','Closed','Returned','ApprovalRejected')),
        ContentHash CHAR(64) NOT NULL,
        Reason NVARCHAR(1000) NOT NULL,
        Payload NVARCHAR(MAX) NOT NULL CHECK (ISJSON(Payload)=1),
        Actor NVARCHAR(256) NOT NULL,
        DecisionUtc DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_tblNORM_ReportingReviewEvent_Scope ON dbo.tblNORM_ReportingReviewEvent
        (EntityCode,FinancialYear,ReportingStream,ReviewEventId);
END;
COMMIT;
