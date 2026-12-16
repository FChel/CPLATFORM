-- One separately authorised new annual population. Do not replace an existing approval.
DECLARE @ConfirmedDatabase sysname = NULL;
DECLARE @Entity varchar(20)=NULL,@Name nvarchar(150)=NULL,@Year int=NULL;
DECLARE @Company varchar(20)=NULL,@Ledger varchar(20)=NULL,@Stream varchar(20)=NULL;
IF @@TRANCOUNT<>0 OR @ConfirmedDatabase IS NULL OR DB_NAME()<>@ConfirmedDatabase OR DB_ID()<=4
 OR NULLIF(@Entity,'') IS NULL OR NULLIF(@Name,'') IS NULL OR NULLIF(@Company,'') IS NULL
 OR @Year IS NULL OR @Year NOT BETWEEN 1901 AND 2999 OR @Stream IS NULL OR @Stream NOT IN ('Administered','Departmental')
 OR @Ledger='' THROW 51000,'Confirm authorised organisation, year and source coverage.',1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF EXISTS(SELECT 1 FROM dbo.tblNORM_ReportingEntity WITH(UPDLOCK,HOLDLOCK) WHERE EntityCode=@Entity AND FinancialYear=@Year)
 THROW 51001,'Existing reporting entity. Verify its coverage separately.',1;
DECLARE @xml nvarchar(max)=CONVERT(nvarchar(max),(SELECT @Entity AS [@agency],@Year AS [@year],1 AS [@prior],
 (SELECT @Company AS [@company],@Ledger AS [@ledger],@Stream AS [@stream],1 AS [@required] FOR XML PATH('population'),TYPE)
 FOR XML PATH('annual'),TYPE));
INSERT dbo.tblNORM_ReportingEntity(FinancialYear,EntityCode,EntityName,PriorYearsRequired,SourceApprovalSnapshot,SourceApprovalHash)
VALUES(@Year,@Entity,@Name,1,@xml,LOWER(CONVERT(varchar(64),HASHBYTES('SHA2_256',CONVERT(varbinary(max),@xml)),2)));
COMMIT TRANSACTION;
