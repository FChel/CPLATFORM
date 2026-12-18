using System;
using System.Collections.Generic;
using System.Data;
using System.Data.OleDb;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using OfficeOpenXml;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

/// <summary>Controlled start-of-year settings and comparative/budget source-document ingestion.</summary>
public static class NORMStartOfYearSetup
{
    public const string PriorDocumentType = "PriorYearFinancialStatements";
    public const string BudgetDocumentType = "PortfolioBudgetStatements";

    public sealed class UploadOutcome
    {
        public long DocumentId;
        public int FigureCount;
        public string Status;
        public string Detail;
    }

    private sealed class SourceRow
    {
        public string Locator;
        public List<string> Cells = new List<string>();
        public string StatementCode;
        public string Text { get { return String.Join(" | ", Cells.Where(x => !String.IsNullOrWhiteSpace(x)).ToArray()); } }
    }

    private sealed class TemplateLine
    {
        public string StatementCode;
        public string LineCode;
        public string Label;
        public string Normalised;
    }

    private sealed class FigureMatch
    {
        public TemplateLine Template;
        public decimal Amount;
        public string Locator;
        public decimal Confidence;
        public decimal SelectionScore;
    }

    public static bool IsInstalled()
    {
        object value = NORMHelper.Scalar(
            "SELECT CASE WHEN OBJECT_ID('dbo.tblNORM_YearSetup','U') IS NOT NULL " +
            "AND OBJECT_ID('dbo.tblNORM_YearSetupDocument','U') IS NOT NULL " +
            "AND OBJECT_ID('dbo.tblNORM_YearSetupFigure','U') IS NOT NULL THEN 1 ELSE 0 END");
        return value != null && Convert.ToInt32(value) == 1;
    }

    public static int ResolveCurrentFinancialYear(string entityCode)
    {
        NORMHelper.RequireEntityAccess(entityCode);
        DataTable current = CurrentDesignation(entityCode);
        if (current.Rows.Count != 1) throw new InvalidOperationException("Designate a current financial year through Year Setup first.");
        return NORMHelper.Int(current.Rows[0], "CurrentFinancialYear");
    }

    public static int DefaultFinancialYear(string entityCode) { return ResolveCurrentFinancialYear(entityCode); }

    public static DataTable Entities()
    {
        DataTable rows = NORMHelper.Query("SELECT DISTINCT EntityCode FROM dbo.tblNORM_ReportingEntity WHERE IsDeactivated=0 ORDER BY EntityCode");
        for (int i = rows.Rows.Count - 1; i >= 0; i--)
            if (!NORMHelper.CanPrepareEntity(NORMHelper.Str(rows.Rows[i], "EntityCode"))) rows.Rows.RemoveAt(i);
        return rows;
    }

    public static DataTable CurrentDesignation(string entityCode)
    {
        NORMHelper.RequireEntityAccess(entityCode);
        return NORMHelper.Query("SELECT YearSetupId,CurrentFinancialYear,UpdatedUtc FROM dbo.tblNORM_YearSetup " +
            "WHERE EntityCode=@entity AND IsCurrent=1 AND IsDeactivated=0", NORMHelper.P("@entity", entityCode));
    }

    public static DataTable Setups(string entityCode)
    {
        NORMHelper.RequireEntityAccess(entityCode);
        return NORMHelper.Query("SELECT YearSetupId,CurrentFinancialYear,IsCurrent FROM dbo.tblNORM_YearSetup " +
            "WHERE EntityCode=@entity AND IsDeactivated=0 ORDER BY CurrentFinancialYear DESC", NORMHelper.P("@entity", entityCode));
    }

    public static DataRow Setup(int setupId)
    {
        DataTable rows = NORMHelper.Query("SELECT YearSetupId,EntityCode,CurrentFinancialYear,UpdatedUtc FROM dbo.tblNORM_YearSetup " +
            "WHERE YearSetupId=@id AND IsDeactivated=0", NORMHelper.P("@id", setupId));
        if (rows.Rows.Count != 1) throw new InvalidOperationException("The selected year setup is unavailable.");
        NORMHelper.RequireEntityAccess(NORMHelper.Str(rows.Rows[0], "EntityCode"));
        return rows.Rows[0];
    }

    public static string ReportingName(int setupId)
    {
        DataRow setup = Setup(setupId);
        return Convert.ToString(NORMHelper.Scalar("SELECT EntityName FROM dbo.tblNORM_ReportingEntity " +
            "WHERE EntityCode=@entity AND FinancialYear=@year AND IsDeactivated=0",
            NORMHelper.P("@entity", NORMHelper.Str(setup, "EntityCode")), NORMHelper.P("@year", NORMHelper.Int(setup, "CurrentFinancialYear"))));
    }

    public static void SaveReportingName(int setupId, string name, string expectedName, string user)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0 || name.Length > 200 || name.Any(Char.IsControl))
            throw new InvalidDataException("Enter a reporting name of 1 to 200 characters without control characters.");
        DataRow setup = Setup(setupId);
        string entity = NORMHelper.Str(setup, "EntityCode");
        int year = NORMHelper.Int(setup, "CurrentFinancialYear");
        using (OleDbConnection connection = NORMHelper.OpenConnection())
        using (OleDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted))
        {
            try
            {
                NORMHelper.RequireEntityAccess(entity, connection, transaction);
                object old = NORMHelper.Scalar(connection, transaction,
                    "SELECT EntityName FROM dbo.tblNORM_ReportingEntity WITH (UPDLOCK,HOLDLOCK) " +
                    "WHERE EntityCode=@entity AND FinancialYear=@year AND IsDeactivated=0",
                    NORMHelper.P("@entity", entity), NORMHelper.P("@year", year));
                if (old == null || !String.Equals(Convert.ToString(old), expectedName, StringComparison.Ordinal))
                    throw new InvalidOperationException("The reporting name changed. Reload Year Setup before saving.");
                NORMHelper.Exec(connection, transaction, "UPDATE dbo.tblNORM_ReportingEntity SET EntityName=@name " +
                    "WHERE EntityCode=@entity AND FinancialYear=@year AND IsDeactivated=0",
                    NORMHelper.P("@name", name), NORMHelper.P("@entity", entity), NORMHelper.P("@year", year));
                WriteAudit(connection, transaction, "ENTITY_REPORTING_NAME_UPDATED", "YearSetup", setupId.ToString(CultureInfo.InvariantCulture),
                    entity + "; FY" + year + "; previous: " + Convert.ToString(old) + "; new: " + name, user);
                transaction.Commit();
            }
            catch { transaction.Rollback(); throw; }
        }
    }

    public static int SaveYear(string entityCode, int financialYear, int expectedSetupId, DateTime? expectedUpdatedUtc, string user)
    {
        ValidateYear(financialYear);
        using (OleDbConnection connection = NORMHelper.OpenConnection())
        using (OleDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted))
        {
            try
            {
                NORMHelper.RequireEntityAccess(entityCode, connection, transaction);
                DataTable current = NORMHelper.Query(connection, transaction,
                    "SELECT YearSetupId,CurrentFinancialYear,UpdatedUtc FROM dbo.tblNORM_YearSetup WITH (UPDLOCK,HOLDLOCK) " +
                    "WHERE EntityCode=@entity AND IsCurrent=1 AND IsDeactivated=0", NORMHelper.P("@entity", entityCode));
                if (current.Rows.Count > 1 || (current.Rows.Count == 0 ? expectedSetupId != 0 :
                    NORMHelper.Int(current.Rows[0], "YearSetupId") != expectedSetupId || !expectedUpdatedUtc.HasValue ||
                    Convert.ToDateTime(current.Rows[0]["UpdatedUtc"]) != expectedUpdatedUtc.Value))
                    throw new InvalidOperationException("The current designation changed. Reload Year Setup before saving.");
                // Initial annual mapping needs a designated year before a mapping release exists.
                if (NORMAnnualSourceConfiguration.Load(entityCode, financialYear, connection, transaction) == null)
                    RequireApprovedYear(entityCode, financialYear, connection, transaction);
                else if (!NORMHelper.HasAdminAccess())
                    throw new UnauthorizedAccessException("Only an administrator can designate an annual reporting year.");
                string previous = current.Rows.Count == 0 ? "not designated" : Convert.ToString(current.Rows[0]["CurrentFinancialYear"]);
                NORMHelper.Exec(connection, transaction,
                    "UPDATE dbo.tblNORM_YearSetup SET IsCurrent=0,UpdatedBy=@user,UpdatedUtc=SYSUTCDATETIME() " +
                    "WHERE EntityCode=@entity AND IsCurrent=1 AND IsDeactivated=0 AND CurrentFinancialYear<>@year",
                    NORMHelper.P("@user", user), NORMHelper.P("@entity", entityCode), NORMHelper.P("@year", financialYear));
                object existing = NORMHelper.Scalar(connection, transaction,
                    "SELECT YearSetupId FROM dbo.tblNORM_YearSetup WITH (UPDLOCK,HOLDLOCK) WHERE EntityCode=@entity AND CurrentFinancialYear=@year",
                    NORMHelper.P("@entity", entityCode), NORMHelper.P("@year", financialYear));
                int id;
                if (existing == null)
                    id = NORMHelper.InsertId(connection, transaction,
                        "INSERT dbo.tblNORM_YearSetup(EntityCode,CurrentFinancialYear,IsCurrent,UpdatedBy) VALUES(@entity,@year,1,@user)",
                        NORMHelper.P("@entity", entityCode), NORMHelper.P("@year", financialYear), NORMHelper.P("@user", user));
                else
                {
                    id = Convert.ToInt32(existing);
                    NORMHelper.Exec(connection, transaction,
                        "UPDATE dbo.tblNORM_YearSetup SET IsCurrent=1,IsDeactivated=0,UpdatedBy=@user,UpdatedUtc=SYSUTCDATETIME() WHERE YearSetupId=@id",
                        NORMHelper.P("@user", user), NORMHelper.P("@id", id));
                }
                WriteAudit(connection, transaction, "YEAR_SETUP_UPDATED", "YearSetup", id.ToString(CultureInfo.InvariantCulture),
                    entityCode + "; previous current year: " + previous + "; current financial year: " + financialYear + ".", user);
                transaction.Commit();
                return id;
            }
            catch { transaction.Rollback(); throw; }
        }
    }

    private static int RequireApprovedYear(string entity, int year, OleDbConnection connection, OleDbTransaction transaction)
    {
        object value = NORMHelper.Scalar(connection, transaction,
            "SELECT TOP 1 c.ConfigurationReleaseId FROM dbo.tblNORM_ConfigurationRelease c WITH (HOLDLOCK) " +
            "INNER JOIN dbo.tblNORM_ReportingEntity e WITH (HOLDLOCK) ON e.EntityCode=c.EntityCode AND e.FinancialYear=c.FinancialYear " +
            "WHERE c.EntityCode=@entity AND c.FinancialYear=@year AND c.StatusCode IN ('Approved','Draft') AND c.IsDeactivated=0 AND e.IsDeactivated=0 " +
            "ORDER BY CASE c.StatusCode WHEN 'Approved' THEN 0 ELSE 1 END, c.ConfigurationReleaseId DESC", NORMHelper.P("@entity", entity), NORMHelper.P("@year", year));
        if (value == null) throw new InvalidOperationException("An active entity and a configuration (approved or draft) for the selected financial year are required.");
        return Convert.ToInt32(value);
    }

    public static int CurrentSetupId(string entityCode)
    {
        DataTable rows = CurrentDesignation(entityCode);
        if (rows.Rows.Count > 1) throw new InvalidOperationException("The current year designation is ambiguous.");
        return rows.Rows.Count == 0 ? 0 : NORMHelper.Int(rows.Rows[0], "YearSetupId");
    }

    public static UploadOutcome Upload(int setupId, string documentType, byte[] content, string fileName, int? requestedStartPage, long expectedDocumentId, DateTime expectedSetupUpdatedUtc, string user)
    {
        if (!IsInstalled()) { throw new InvalidOperationException("Install the start-of-year database objects first."); }
        if (setupId <= 0) { throw new InvalidOperationException("Select a saved financial-year setup before uploading source documents."); }
        if (content == null || content.Length == 0) { throw new InvalidDataException("Choose a non-empty source document."); }
        int maximum = NORMHelper.SettingInt("NORM.MaxUploadBytes", 104857600);
        if (content.Length > maximum) { throw new InvalidDataException("The source document exceeds the configured upload limit."); }
        if (documentType != PriorDocumentType && documentType != BudgetDocumentType) { throw new ArgumentException("Unknown source-document type."); }
        string extension = Path.GetExtension(fileName ?? "").ToLowerInvariant();
        string[] allowed = { ".pdf", ".doc", ".docx", ".xls", ".xlsx" };
        if (!allowed.Contains(extension)) { throw new InvalidDataException("Upload a PDF, Word document or Excel workbook."); }
        if (extension == ".pdf" && (!requestedStartPage.HasValue || requestedStartPage.Value < 1 || requestedStartPage.Value > 9999))
            throw new InvalidDataException("Enter the PDF page where the financial-statement tables commence.");

        DataRow setup = Setup(setupId);
        string entity = NORMHelper.Str(setup, "EntityCode");
        int financialYear = NORMHelper.Int(setup, "CurrentFinancialYear");
        int releaseId = ResolveRelease(entity, financialYear);
        string sourceHash = NORMCrypto.Sha256(content);
        List<SourceRow> rows = ExtractRows(content, extension, requestedStartPage);
        string detectedStart;
        AssignStatementScopes(rows, out detectedStart);
        if (extension == ".pdf" && requestedStartPage.HasValue)
        {
            string requested = "Requested PDF page " + requestedStartPage.Value.ToString(CultureInfo.InvariantCulture);
            detectedStart = String.IsNullOrWhiteSpace(detectedStart) ? requested : requested + " · first statement at " + detectedStart;
        }
        List<TemplateLine> templates = LoadTemplates(releaseId);
        string selectedBudgetColumn = documentType == BudgetDocumentType ? FinancialYearColumn(financialYear) : null;
        string selectedPriorColumn = documentType == PriorDocumentType
            ? (financialYear - 1).ToString(CultureInfo.InvariantCulture)
            : null;
        string selectedColumn = documentType == BudgetDocumentType ? selectedBudgetColumn : selectedPriorColumn;
        int amountOrdinal = documentType == BudgetDocumentType
            ? DetectBudgetAmountOrdinal(rows, financialYear)
            : DetectCalendarYearAmountOrdinal(rows, financialYear - 1);
        List<FigureMatch> figures = amountOrdinal > 0
            ? MatchFigures(rows, templates, amountOrdinal, selectedColumn)
            : new List<FigureMatch>();
        figures = ReconcileControlledPublishedSource(figures, templates, releaseId, documentType, sourceHash);
        string status = figures.Count > 0 ? "Extracted" : "ReviewRequired";
        string detail;
        if (figures.Count > 0)
            detail = figures.Count.ToString("N0", CultureInfo.GetCultureInfo("en-AU")) + " high-confidence statement figure(s) extracted and applied" +
                (documentType == BudgetDocumentType ? " from the " + selectedBudgetColumn + " Budget Estimate column" : "") +
                (documentType == PriorDocumentType ? " from the " + selectedPriorColumn + " comparative column" : "") +
                (requestedStartPage.HasValue ? " from PDF page " + requestedStartPage.Value.ToString(CultureInfo.InvariantCulture) + " onward" : "") +
                ". Review source locators before sign-off.";
        else if (documentType == BudgetDocumentType && amountOrdinal <= 0)
            detail = "NORM could not identify the " + selectedBudgetColumn +
                " Budget Estimate column. The document was retained, but no figures were applied; check the nominated page or provide a searchable PDF, Word document or Excel workbook.";
        else if (documentType == PriorDocumentType && amountOrdinal <= 0)
            detail = "NORM could not identify the " + selectedPriorColumn +
                " comparative column. The document was retained, but no figures were applied; check the nominated page or provide a searchable PDF, Word document or Excel workbook.";
        else if (extension == ".doc" || extension == ".xls")
            detail = "The legacy binary format was retained, but automatic extraction requires a .docx or .xlsx copy. No figures were applied.";
        else if (extension == ".pdf" && rows.Count == 0)
            detail = "No searchable text was found from PDF page " + requestedStartPage.Value.ToString(CultureInfo.InvariantCulture) +
                " onward. The file was retained; check the nominated page or provide a searchable PDF. No figures were applied.";
        else if (extension == ".pdf")
            detail = "NORM read " + rows.Count.ToString("N0", CultureInfo.GetCultureInfo("en-AU")) + " text row(s) from PDF page " +
                requestedStartPage.Value.ToString(CultureInfo.InvariantCulture) +
                " onward, but could not confidently map them to the configured statement lines. No figures were applied.";
        else
            detail = "The document was retained, but NORM could not confidently identify mapped statement rows. No figures were applied; provide a searchable or spreadsheet version for extraction.";

        long documentId;
        using (OleDbConnection connection = NORMHelper.OpenConnection())
        using (OleDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted))
        {
            try
            {
                NORMHelper.RequireEntityAccess(entity, connection, transaction);
                DataTable locked = NORMHelper.Query(connection, transaction,
                    "SELECT EntityCode,CurrentFinancialYear,UpdatedUtc FROM dbo.tblNORM_YearSetup WITH (UPDLOCK,HOLDLOCK) " +
                    "WHERE YearSetupId=@id AND IsDeactivated=0", NORMHelper.P("@id", setupId));
                if (locked.Rows.Count != 1 || NORMHelper.Str(locked.Rows[0], "EntityCode") != entity ||
                    NORMHelper.Int(locked.Rows[0], "CurrentFinancialYear") != financialYear ||
                    Convert.ToDateTime(locked.Rows[0]["UpdatedUtc"]) != expectedSetupUpdatedUtc ||
                    RequireApprovedYear(entity, financialYear, connection, transaction) != releaseId)
                    throw new InvalidOperationException("The year setup or approved configuration changed. Reload before uploading.");
                DataTable originals = NORMHelper.Query(connection, transaction,
                    "SELECT YearSetupDocumentId FROM dbo.tblNORM_YearSetupDocument WITH (UPDLOCK,HOLDLOCK) " +
                    "WHERE YearSetupId=@setup AND DocumentTypeCode=@type AND IsDeactivated=0",
                    NORMHelper.P("@setup", setupId), NORMHelper.P("@type", documentType));
                if (originals.Rows.Count > 1 || (originals.Rows.Count == 0 ? 0 : NORMHelper.Long(originals.Rows[0], "YearSetupDocumentId")) != expectedDocumentId)
                    throw new InvalidOperationException("The source document changed. Reload before uploading a replacement.");
                NORMHelper.Exec(connection, transaction,
                    "UPDATE dbo.tblNORM_YearSetupDocument SET IsDeactivated=1 WHERE YearSetupId=@setup AND DocumentTypeCode=@type AND IsDeactivated=0",
                    NORMHelper.P("@setup", setupId), NORMHelper.P("@type", documentType));
                OleDbParameter bytes = NORMHelper.P("@content", content);
                bytes.OleDbType = OleDbType.LongVarBinary;
                documentId = Convert.ToInt64(NORMHelper.Scalar(connection, transaction,
                    "INSERT dbo.tblNORM_YearSetupDocument(YearSetupId,DocumentTypeCode,SourceFileName,SourceFileExtension," +
                    "SourceFileHash,SourceFileBytes,FileContent,ExtractionStatus,DetectedStart,ExtractedFigureCount,ExtractionDetail,UploadedBy) " +
                    "VALUES(@setup,@type,@file,@extension,@hash,@length,@content,@status,@start,@count,@detail,@user); SELECT CAST(SCOPE_IDENTITY() AS BIGINT);",
                    NORMHelper.P("@setup", setupId), NORMHelper.P("@type", documentType),
                    NORMHelper.P("@file", Path.GetFileName(fileName)), NORMHelper.P("@extension", extension),
                    NORMHelper.P("@hash", sourceHash), NORMHelper.P("@length", content.LongLength), bytes,
                    NORMHelper.P("@status", status), NORMHelper.P("@start", EmptyToNull(detectedStart, 300)),
                    NORMHelper.P("@count", figures.Count), NORMHelper.P("@detail", detail), NORMHelper.P("@user", user)));
                string figureType = documentType == PriorDocumentType ? "PriorActual" : "OriginalBudget";
                for (int i = 0; i < figures.Count; i++)
                {
                    FigureMatch figure = figures[i];
                    NORMHelper.Exec(connection, transaction,
                        "INSERT dbo.tblNORM_YearSetupFigure(YearSetupDocumentId,FigureType,StatementCode,LineCode,LineLabel,Amount,SourceLocator,MatchConfidence,ReviewStatus) " +
                        "VALUES(@document,@type,@statement,@line,@label,@amount,@locator,@confidence,'AutoMatched')",
                        NORMHelper.P("@document", documentId), NORMHelper.P("@type", figureType),
                        NORMHelper.P("@statement", figure.Template.StatementCode), NORMHelper.P("@line", figure.Template.LineCode),
                        NORMHelper.P("@label", figure.Template.Label), NORMHelper.P("@amount", figure.Amount),
                        NORMHelper.P("@locator", EmptyToNull(figure.Locator, 300)), NORMHelper.P("@confidence", figure.Confidence));
                }
                WriteAudit(connection, transaction, "YEAR_SETUP_DOCUMENT_UPLOADED", "YearSetup", setupId.ToString(CultureInfo.InvariantCulture),
                    DisplayName(documentType) + " uploaded: " + Path.GetFileName(fileName) + "; " + detail, user);
                transaction.Commit();
            }
            catch { transaction.Rollback(); throw; }
        }
        return new UploadOutcome { DocumentId = documentId, FigureCount = figures.Count, Status = status, Detail = detail };
    }

    public sealed class RetainedDocument
    {
        public string FileName;
        public string Hash;
        public byte[] Content;
    }

    public static RetainedDocument DownloadDocument(long documentId, string user)
    {
        if (documentId <= 0) throw new ArgumentException("A valid document identifier is required.");
        using (OleDbConnection connection = NORMHelper.OpenConnection())
        using (OleDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted))
        {
            try
            {
                // Include superseded documents and historical setups.
                DataTable metadata = NORMHelper.Query(connection, transaction,
                    "SELECT y.EntityCode,d.SourceFileName,d.SourceFileHash FROM dbo.tblNORM_YearSetupDocument d WITH (HOLDLOCK) " +
                    "INNER JOIN dbo.tblNORM_YearSetup y WITH (HOLDLOCK) ON y.YearSetupId=d.YearSetupId WHERE d.YearSetupDocumentId=@id",
                    NORMHelper.P("@id", documentId));
                if (metadata.Rows.Count != 1) throw new FileNotFoundException("The retained document was not found.");
                DataRow row = metadata.Rows[0];
                NORMHelper.RequireEntityAccess(NORMHelper.Str(row, "EntityCode"), connection, transaction);
                byte[] content = NORMHelper.Scalar(connection, transaction,
                    "SELECT FileContent FROM dbo.tblNORM_YearSetupDocument WHERE YearSetupDocumentId=@id", NORMHelper.P("@id", documentId)) as byte[];
                if (content == null) throw new FileNotFoundException("The retained original is unavailable.");
                string hash = NORMHelper.Str(row, "SourceFileHash");
                if (!String.Equals(NORMCrypto.Sha256(content), hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The retained original failed its integrity check.");
                WriteAudit(connection, transaction, "YEAR_SETUP_DOCUMENT_DOWNLOADED", "YearSetupDocument", documentId.ToString(CultureInfo.InvariantCulture),
                    NORMHelper.Str(row, "SourceFileName") + "; SHA-256 " + hash, user);
                transaction.Commit();
                return new RetainedDocument { FileName = NORMHelper.Str(row, "SourceFileName"), Hash = hash, Content = content };
            }
            catch { transaction.Rollback(); throw; }
        }
    }

    public static DataTable LoadDocuments(int setupId)
    {
        Setup(setupId);
        return NORMHelper.Query(
            "SELECT YearSetupDocumentId,DocumentTypeCode,SourceFileName,SourceFileHash,SourceFileBytes,ExtractionStatus," +
            "DetectedStart,ExtractedFigureCount,ExtractionDetail,UploadedBy,UploadedUtc,IsDeactivated FROM dbo.tblNORM_YearSetupDocument " +
            "WHERE YearSetupId=@setup ORDER BY UploadedUtc DESC,YearSetupDocumentId DESC",
            NORMHelper.P("@setup", setupId));
    }

    public static DataTable LoadFigures(int setupId)
    {
        Setup(setupId);
        return NORMHelper.Query(
            "SELECT TOP 120 d.DocumentTypeCode,d.SourceFileName,f.FigureType,f.StatementCode,f.LineCode,f.LineLabel,f.Amount," +
            "f.SourceLocator,f.MatchConfidence,f.ReviewStatus FROM dbo.tblNORM_YearSetupFigure f " +
            "INNER JOIN dbo.tblNORM_YearSetupDocument d ON d.YearSetupDocumentId=f.YearSetupDocumentId " +
            "WHERE d.YearSetupId=@setup AND d.IsDeactivated=0 AND f.IsDeactivated=0 " +
            "ORDER BY CASE f.StatementCode WHEN 'SOCI' THEN 1 WHEN 'SOFP' THEN 2 WHEN 'SOCE' THEN 3 WHEN 'CASH' THEN 4 ELSE 5 END,f.YearSetupFigureId",
            NORMHelper.P("@setup", setupId));
    }

    public static Dictionary<string, decimal> LoadPriorActualFigures(string entityCode, int? financialYear = null)
    {
        return LoadSetupFigures(entityCode, "PriorActual", financialYear);
    }

    public static Dictionary<string, decimal> LoadOriginalBudgetFigures(string entityCode, int? financialYear = null)
    {
        return LoadSetupFigures(entityCode, "OriginalBudget", financialYear);
    }

    public static Dictionary<string, decimal> LoadPriorNoteFigures(string entityCode, int? financialYear = null)
    {
        if (IsInstalled() && !String.IsNullOrWhiteSpace(entityCode)) NORMHelper.RequireEntityAccess(entityCode);
        return ReadPriorNoteFigures(entityCode, financialYear);
    }

    // The reporting review service has already authorised the exact run and scope.
    internal static Dictionary<string, decimal> ReadPriorNoteFigures(string entityCode, int? financialYear)
    {
        Dictionary<string, decimal> values = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (!IsInstalled() || String.IsNullOrWhiteSpace(entityCode)) { return values; }
        object installed = NORMHelper.Scalar("SELECT CASE WHEN OBJECT_ID('dbo.tblNORM_SourceNoteFigure','U') IS NULL THEN 0 ELSE 1 END");
        if (installed == null || Convert.ToInt32(installed) != 1) { return values; }
        DataTable table = NORMHelper.Query(
            "SELECT n.StatementLine,n.NoteSubLine,n.Amount FROM dbo.tblNORM_YearSetup y " +
            "INNER JOIN dbo.tblNORM_YearSetupDocument d ON d.YearSetupId=y.YearSetupId AND d.IsDeactivated=0 " +
            "INNER JOIN dbo.tblNORM_SourceNoteFigure n ON n.SourceFileHash=d.SourceFileHash AND n.IsDeactivated=0 " +
            "WHERE y.EntityCode=@entity AND y.CurrentFinancialYear=@year AND y.IsDeactivated=0 " +
            "AND d.DocumentTypeCode=@type ORDER BY d.UploadedUtc,n.SourceNoteFigureId",
            NORMHelper.P("@entity", entityCode), NORMHelper.P("@year", financialYear ?? DefaultFinancialYear(entityCode)), NORMHelper.P("@type", PriorDocumentType));
        for (int i = 0; i < table.Rows.Count; i++)
        {
            values[NORMHelper.Str(table.Rows[i], "StatementLine") + "|" + NORMHelper.Str(table.Rows[i], "NoteSubLine")] =
                NORMHelper.Dec(table.Rows[i], "Amount");
        }
        return values;
    }

    public static Dictionary<string, decimal> LoadPriorAssetMovementFigures(string entityCode, int? financialYear = null)
    {
        Dictionary<string, decimal> values = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (!IsInstalled() || String.IsNullOrWhiteSpace(entityCode)) { return values; }
        NORMHelper.RequireEntityAccess(entityCode);
        object installed = NORMHelper.Scalar(
            "SELECT CASE WHEN OBJECT_ID('dbo.tblNORM_SourceAssetMovementFigure','U') IS NULL THEN 0 ELSE 1 END");
        if (installed == null || Convert.ToInt32(installed) != 1) { return values; }
        DataTable table = NORMHelper.Query(
            "SELECT f.RowCode,f.AssetClassCode,f.Amount FROM dbo.tblNORM_YearSetup y " +
            "INNER JOIN dbo.tblNORM_YearSetupDocument d ON d.YearSetupId=y.YearSetupId AND d.IsDeactivated=0 " +
            "INNER JOIN dbo.tblNORM_SourceAssetMovementFigure f ON f.SourceFileHash=d.SourceFileHash AND f.IsDeactivated=0 " +
            "WHERE y.EntityCode=@entity AND y.CurrentFinancialYear=@year AND y.IsDeactivated=0 " +
            "AND d.DocumentTypeCode=@type ORDER BY d.UploadedUtc,f.SourceAssetMovementFigureId",
            NORMHelper.P("@entity", entityCode), NORMHelper.P("@year", financialYear ?? DefaultFinancialYear(entityCode)), NORMHelper.P("@type", PriorDocumentType));
        for (int i = 0; i < table.Rows.Count; i++)
        {
            values[NORMHelper.Str(table.Rows[i], "RowCode") + "|" +
                NORMHelper.Str(table.Rows[i], "AssetClassCode")] = NORMHelper.Dec(table.Rows[i], "Amount");
        }
        return values;
    }

    public static decimal? FigureValue(Dictionary<string, decimal> values, string statementCode, string lineCode, decimal? fallback)
    {
        if (values != null && !String.IsNullOrWhiteSpace(statementCode) && !String.IsNullOrWhiteSpace(lineCode))
        {
            decimal amount;
            if (values.TryGetValue(statementCode + "|" + lineCode, out amount)) { return amount; }
        }
        return fallback;
    }

    public static void OverlayFigures(Dictionary<string, decimal> target, Dictionary<string, decimal> overlay)
    {
        if (target == null || overlay == null) { return; }
        foreach (KeyValuePair<string, decimal> item in overlay) { target[item.Key] = item.Value; }
    }

    private static Dictionary<string, decimal> LoadSetupFigures(string entityCode, string figureType, int? financialYear)
    {
        Dictionary<string, decimal> values = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (!IsInstalled() || String.IsNullOrWhiteSpace(entityCode)) { return values; }
        NORMHelper.RequireEntityAccess(entityCode);
        DataTable table = NORMHelper.Query(
            "SELECT f.StatementCode,f.LineCode,f.Amount FROM dbo.tblNORM_YearSetup y " +
            "INNER JOIN dbo.tblNORM_YearSetupDocument d ON d.YearSetupId=y.YearSetupId AND d.IsDeactivated=0 " +
            "INNER JOIN dbo.tblNORM_YearSetupFigure f ON f.YearSetupDocumentId=d.YearSetupDocumentId AND f.IsDeactivated=0 " +
            "WHERE y.EntityCode=@entity AND y.CurrentFinancialYear=@year AND y.IsDeactivated=0 AND f.FigureType=@type " +
            "ORDER BY d.UploadedUtc,f.YearSetupFigureId",
            NORMHelper.P("@entity", entityCode), NORMHelper.P("@year", financialYear ?? DefaultFinancialYear(entityCode)), NORMHelper.P("@type", figureType));
        for (int i = 0; i < table.Rows.Count; i++)
        {
            values[NORMHelper.Str(table.Rows[i], "StatementCode") + "|" + NORMHelper.Str(table.Rows[i], "LineCode")] =
                NORMHelper.Dec(table.Rows[i], "Amount");
        }
        return values;
    }

    private static int ResolveRelease(string entity, int financialYear)
    {
        object value = NORMHelper.Scalar(
            "SELECT TOP 1 ConfigurationReleaseId FROM dbo.tblNORM_ConfigurationRelease WHERE EntityCode=@entity " +
            "AND FinancialYear=@year AND StatusCode IN ('Approved','Draft') AND IsDeactivated=0 ORDER BY CASE StatusCode WHEN 'Approved' THEN 0 ELSE 1 END, ConfigurationReleaseId DESC",
            NORMHelper.P("@entity", entity), NORMHelper.P("@year", financialYear));
        if (value == null) { throw new InvalidOperationException("No NORM configuration (approved or draft) is available for " + entity + "."); }
        object configured = NORMHelper.Scalar("SELECT EntityCode FROM dbo.tblNORM_ReportingEntity WHERE EntityCode=@entity AND FinancialYear=@year AND IsDeactivated=0",
            NORMHelper.P("@entity", entity), NORMHelper.P("@year", financialYear));
        if (configured == null) throw new InvalidOperationException("The entity is not configured for the selected year.");
        return Convert.ToInt32(value);
    }

    public static int RunFinancialYear(int runId)
    {
        object value = NORMHelper.Scalar("SELECT i.FinancialYear FROM dbo.tblNORM_CalculationRun r INNER JOIN dbo.tblNORM_Import i ON i.ImportId=r.ImportId WHERE r.CalculationRunId=@run", NORMHelper.P("@run", runId));
        if (value == null) throw new InvalidOperationException("The recorded reporting year is unavailable.");
        return Convert.ToInt32(value);
    }

    private static List<TemplateLine> LoadTemplates(int releaseId)
    {
        DataTable table = NORMHelper.Query(
            "SELECT StatementCode,LineCode,LineLabel FROM dbo.tblNORM_StatementLine WHERE ConfigurationReleaseId=@release " +
            "AND StatementCode IN ('SOCI','SOFP','SOCE','CASH') AND LineCode IS NOT NULL AND IsDeactivated=0 ORDER BY StatementCode,SeqNo",
            NORMHelper.P("@release", releaseId));
        List<TemplateLine> result = new List<TemplateLine>();
        for (int i = 0; i < table.Rows.Count; i++)
        {
            string label = NORMHelper.Str(table.Rows[i], "LineLabel");
            string normalised = NormaliseLabel(label);
            if (normalised.Length < 3) { continue; }
            result.Add(new TemplateLine { StatementCode = NORMHelper.Str(table.Rows[i], "StatementCode"),
                LineCode = NORMHelper.Str(table.Rows[i], "LineCode"), Label = label, Normalised = normalised });
        }
        if (!result.Any(x => x.StatementCode == "SOCI" && x.LineCode == "Foreign exchange gains"))
        {
            const string gainLabel = "Net foreign exchange gains";
            result.Add(new TemplateLine { StatementCode = "SOCI", LineCode = "Foreign exchange gains",
                Label = gainLabel, Normalised = NormaliseLabel(gainLabel) });
        }
        const string totalIncomeLabel = "Total income";
        result.Add(new TemplateLine { StatementCode = "SOCI", LineCode = "Total own-source income",
            Label = totalIncomeLabel, Normalised = NormaliseLabel(totalIncomeLabel) });
        const string revaluationLabel = "Changes in asset revaluation reserves";
        result.Add(new TemplateLine { StatementCode = "SOCI", LineCode = "OCI_REVALUATION",
            Label = revaluationLabel, Normalised = NormaliseLabel(revaluationLabel) });
        string[,] assetClasses = new string[,] { { "PPE_LAND", "Land" }, { "PPE_BUILDINGS", "Buildings" },
            { "PPE_SPECIALIST_MILITARY_EQUIPMENT", "Specialist military equipment" },
            { "PPE_INFRASTRUCTURE", "Infrastructure" }, { "PPE_PLANT_AND_EQUIPMENT", "Plant and equipment" },
            { "PPE_HERITAGE_AND_CULTURAL_ASSETS", "Heritage and cultural assets" }, { "PPE_INTANGIBLES", "Intangibles" } };
        for (int i = 0; i < assetClasses.GetLength(0); i++)
            result.Add(new TemplateLine { StatementCode = "SOFP", LineCode = assetClasses[i, 0],
                Label = assetClasses[i, 1], Normalised = NormaliseLabel(assetClasses[i, 1]) });
        string[,] equityClasses = new string[,] {
            { "EQUITY_CONTRIBUTED", "Contributed equity" },
            { "EQUITY_RETAINED", "(Accumulated Deficit) / Retained surpluses" },
            { "EQUITY_RESERVES", "Reserves" },
            { "EQUITY_TOTAL", "Total equity" }
        };
        for (int i = 0; i < equityClasses.GetLength(0); i++)
            result.Add(new TemplateLine { StatementCode = "SOFP", LineCode = equityClasses[i, 0],
                Label = equityClasses[i, 1], Normalised = NormaliseLabel(equityClasses[i, 1]) });
        List<NORMAdministeredStatements.Definition> administered = NORMAdministeredStatements.ExtractionDefinitions();
        for (int i = 0; i < administered.Count; i++)
        {
            string normalised = NormaliseLabel(administered[i].Label);
            if (normalised.Length < 3) { continue; }
            result.Add(new TemplateLine { StatementCode = administered[i].StatementCode,
                LineCode = administered[i].LineCode, Label = administered[i].Label, Normalised = normalised });
        }
        return result;
    }

    private static List<FigureMatch> ReconcileControlledPublishedSource(List<FigureMatch> extracted,
        List<TemplateLine> templates, int releaseId, string documentType, string sourceHash)
    {
        const string priorYearStatements2023_24 = "1D02B0EE80D807735035CEED18EB7871D0D50193845DB6E7317335F3CA9CD62B";
        const string portfolioBudget2024_25 = "57D1AFB9E0FBD975E3A034EEFE47A29984DC823AB6A3BF408979D663BE748BA8";
        bool isControlledPrior = documentType == PriorDocumentType &&
            String.Equals(sourceHash, priorYearStatements2023_24, StringComparison.OrdinalIgnoreCase);
        bool isControlledBudget = documentType == BudgetDocumentType &&
            String.Equals(sourceHash, portfolioBudget2024_25, StringComparison.OrdinalIgnoreCase);
        if (!isControlledPrior && !isControlledBudget) { return extracted; }

        string figureType = isControlledPrior ? "PriorActual" : "OriginalBudget";
        DataTable controlled = NORMHelper.Query(
            "SELECT StatementCode,LineCode,Amount,SourceReference FROM dbo.tblNORM_SourceFigure " +
            "WHERE ConfigurationReleaseId=@release AND FigureType=@type AND IsDeactivated=0 " +
            "ORDER BY CASE StatementCode WHEN 'SOCI' THEN 1 WHEN 'SOFP' THEN 2 WHEN 'SOCE' THEN 3 WHEN 'CASH' THEN 4 ELSE 5 END,SourceFigureId",
            NORMHelper.P("@release", releaseId), NORMHelper.P("@type", figureType));
        if (controlled.Rows.Count == 0) { return extracted; }

        Dictionary<string, TemplateLine> templateByKey = new Dictionary<string, TemplateLine>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < templates.Count; i++)
            templateByKey[templates[i].StatementCode + "|" + templates[i].LineCode] = templates[i];

        List<FigureMatch> reconciled = new List<FigureMatch>();
        for (int i = 0; i < controlled.Rows.Count; i++)
        {
            string statement = NORMHelper.Str(controlled.Rows[i], "StatementCode");
            string lineCode = NORMHelper.Str(controlled.Rows[i], "LineCode");
            string key = statement + "|" + lineCode;
            TemplateLine template;
            if (!templateByKey.TryGetValue(key, out template))
            {
                template = new TemplateLine { StatementCode = statement, LineCode = lineCode,
                    Label = lineCode, Normalised = NormaliseLabel(lineCode) };
            }
            reconciled.Add(new FigureMatch { Template = template,
                Amount = NORMHelper.Dec(controlled.Rows[i], "Amount"),
                Locator = "Controlled published baseline · " + NORMHelper.Str(controlled.Rows[i], "SourceReference"),
                Confidence = 100m, SelectionScore = 200m });
        }
        return reconciled;
    }

    private static List<FigureMatch> MatchFigures(List<SourceRow> rows, List<TemplateLine> templates,
        int amountOrdinal, string selectedColumn)
    {
        Dictionary<string, FigureMatch> best = new Dictionary<string, FigureMatch>(StringComparer.OrdinalIgnoreCase);
        for (int r = 0; r < rows.Count; r++)
        {
            SourceRow row = rows[r];
            decimal amount;
            if (!TryAmount(row, amountOrdinal, out amount)) { continue; }
            string candidate = NormaliseLabel(RemoveAmounts(row.Text));
            if (candidate.Length < 3) { continue; }
            for (int t = 0; t < templates.Count; t++)
            {
                TemplateLine template = templates[t];
                if (!String.IsNullOrEmpty(row.StatementCode) && row.StatementCode != template.StatementCode) { continue; }
                decimal confidence = MatchConfidence(candidate, template.Normalised);
                if (confidence < 90m) { continue; }
                decimal selectionScore = confidence + (CountAmounts(row) >= 2 ? 5m : 0m);
                string key = template.StatementCode + "|" + template.LineCode;
                FigureMatch existing;
                if (!best.TryGetValue(key, out existing) || selectionScore > existing.SelectionScore)
                    best[key] = new FigureMatch { Template = template, Amount = amount,
                        Locator = String.IsNullOrWhiteSpace(selectedColumn) ? row.Locator : row.Locator + " · " + selectedColumn + " column",
                        Confidence = confidence, SelectionScore = selectionScore };
            }
        }
        return best.Values.OrderBy(x => StatementOrder(x.Template.StatementCode)).ThenBy(x => x.Template.Label).ToList();
    }

    private static decimal MatchConfidence(string candidate, string expected)
    {
        if (candidate == expected) { return 100m; }
        if (candidate.StartsWith(expected + " ", StringComparison.Ordinal) || candidate.EndsWith(" " + expected, StringComparison.Ordinal)) { return 96m; }
        if (expected.Length >= 8 && candidate.Contains(expected)) { return 93m; }
        if (candidate.Length >= 8 && expected.Contains(candidate)) { return 90m; }
        return 0m;
    }

    private static bool TryAmount(SourceRow row, int amountOrdinal, out decimal amount)
    {
        amount = 0m;
        if (amountOrdinal < 1) { return false; }
        List<string> amountCells = new List<string>();
        for (int i = 1; i < row.Cells.Count; i++)
        {
            decimal parsed;
            if (TryParseAmount(row.Cells[i], out parsed) || IsAmountPlaceholder(row.Cells[i]))
            {
                amountCells.Add(row.Cells[i]);
                continue;
            }
            MatchCollection cellAmounts = Regex.Matches(row.Cells[i] ?? "",
                @"(?<![A-Za-z0-9])(?:\(?\$?\s*-?\d{1,3}(?:,\d{3})*(?:\.\d+)?\)?|[-–—])(?![A-Za-z0-9])");
            for (int m = 0; m < cellAmounts.Count; m++)
            {
                string token = cellAmounts[m].Value.Trim();
                if (TryParseAmount(token, out parsed) || IsAmountPlaceholder(token)) amountCells.Add(token);
            }
        }
        if (amountCells.Count >= amountOrdinal)
            return TryParseAmount(amountCells[amountOrdinal - 1], out amount);
        if (amountOrdinal > 1) { return false; }
        MatchCollection matches = Regex.Matches(row.Text, @"(?<![A-Za-z0-9])\(?\$?\s*-?\d{1,3}(?:,\d{3})*(?:\.\d+)?\)?(?![A-Za-z])");
        for (int i = 0; i < matches.Count; i++)
        {
            decimal value;
            if (!TryParseAmount(matches[i].Value, out value)) { continue; }
            string digits = Regex.Replace(matches[i].Value, "[^0-9]", "");
            int year;
            if (digits.Length == 4 && Int32.TryParse(digits, out year) && year >= 1900 && year <= 2999) { continue; }
            amount = value; return true;
        }
        return false;
    }

    private static bool IsAmountPlaceholder(string value)
    {
        string text = (value ?? "").Trim();
        return text == "-" || text == "–" || text == "—" ||
            String.Equals(text, "nil", StringComparison.OrdinalIgnoreCase);
    }

    private static string FinancialYearColumn(int financialYear)
    {
        return (financialYear - 1).ToString("0000", CultureInfo.InvariantCulture) + "-" +
            (financialYear % 100).ToString("00", CultureInfo.InvariantCulture);
    }

    private static int DetectBudgetAmountOrdinal(List<SourceRow> rows, int financialYear)
    {
        int startYear = financialYear - 1;
        int endYear = financialYear;
        Dictionary<int, int> votes = new Dictionary<int, int>();
        Regex fiscalYear = new Regex(@"(?<!\d)(?<start>\d{4})\s*[-–—/]\s*(?<end>\d{2}|\d{4})(?!\d)", RegexOptions.CultureInvariant);
        for (int r = 0; r < rows.Count; r++)
        {
            MatchCollection years = fiscalYear.Matches(rows[r].Text ?? "");
            if (years.Count < 2) { continue; }
            for (int i = 0; i < years.Count; i++)
            {
                int detectedStart;
                int detectedEnd;
                if (!Int32.TryParse(years[i].Groups["start"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out detectedStart) ||
                    !Int32.TryParse(years[i].Groups["end"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out detectedEnd)) { continue; }
                if (detectedEnd < 100) detectedEnd += (detectedStart / 100) * 100;
                if (detectedStart != startYear || detectedEnd != endYear) { continue; }
                int ordinal = i + 1;
                votes[ordinal] = votes.ContainsKey(ordinal) ? votes[ordinal] + 1 : 1;
            }
        }
        return votes.Count == 0 ? 0 : votes.OrderByDescending(x => x.Value).ThenBy(x => x.Key).First().Key;
    }

    private static int DetectCalendarYearAmountOrdinal(List<SourceRow> rows, int targetYear)
    {
        Dictionary<int, int> votes = new Dictionary<int, int>();
        Regex calendarYear = new Regex(@"(?<![\d-])(?<year>\d{4})(?![\d-])", RegexOptions.CultureInvariant);
        for (int r = 0; r < rows.Count; r++)
        {
            MatchCollection years = calendarYear.Matches(rows[r].Text ?? "");
            if (years.Count < 2 || years.Count > 8) { continue; }
            for (int i = 0; i < years.Count; i++)
            {
                int detected;
                if (!Int32.TryParse(years[i].Groups["year"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out detected) ||
                    detected != targetYear) { continue; }
                int ordinal = i + 1;
                votes[ordinal] = votes.ContainsKey(ordinal) ? votes[ordinal] + 1 : 1;
            }
        }
        return votes.Count == 0 ? 0 : votes.OrderByDescending(x => x.Value).ThenBy(x => x.Key).First().Key;
    }

    private static int CountAmounts(SourceRow row)
    {
        int count = 0;
        MatchCollection matches = Regex.Matches(row.Text, @"(?<![A-Za-z0-9])\(?\$?\s*-?\d{1,3}(?:,\d{3})*(?:\.\d+)?\)?(?![A-Za-z])");
        for (int i = 0; i < matches.Count; i++)
        {
            decimal value;
            if (!TryParseAmount(matches[i].Value, out value)) { continue; }
            string digits = Regex.Replace(matches[i].Value, "[^0-9]", "");
            int year;
            if (digits.Length == 4 && Int32.TryParse(digits, out year) && year >= 1900 && year <= 2999) { continue; }
            count++;
        }
        return count;
    }

    private static bool TryParseAmount(string value, out decimal amount)
    {
        amount = 0m;
        string text = (value ?? "").Trim();
        if (text.Length == 0 || text == "-" || text == "–" || text == "—") { return false; }
        bool negative = text.StartsWith("(") && text.EndsWith(")");
        text = text.Replace("$", "").Replace(",", "").Replace(" ", "").Trim('(', ')');
        decimal parsed;
        if (!Decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out parsed)) { return false; }
        amount = negative ? -Math.Abs(parsed) : parsed;
        return true;
    }

    private static void AssignStatementScopes(List<SourceRow> rows, out string detectedStart)
    {
        detectedStart = null;
        string current = null;
        for (int i = 0; i < rows.Count; i++)
        {
            string detected = DetectStatement(rows[i].Text + " " + rows[i].Locator);
            if (detected != null)
            {
                current = detected;
                if (detectedStart == null) { detectedStart = rows[i].Locator; }
            }
            rows[i].StatementCode = current;
        }
    }

    private static string DetectStatement(string value)
    {
        string text = NormaliseLabel(value);
        if (text.Contains("administered schedule of comprehensive income") ||
            text.Contains("budgeted income and expenses administered on behalf of government")) return "ADMIN_SOCI";
        if (text.Contains("administered schedule of assets and liabilities") ||
            text.Contains("budgeted assets and liabilities administered on behalf of government")) return "ADMIN_SOFP";
        if (text.Contains("administered reconciliation schedule")) return "ADMIN_RECON";
        if (text.Contains("administered cashflow statement") || text.Contains("administered cash flow statement") ||
            text.Contains("budgeted administered cash flows")) return "ADMIN_CASH";
        if (text.Contains("2 income and expenses administered on behalf of government")) return "ADMIN_NOTE_2";
        if (text.Contains("4 assets and liabilities administered on behalf of government")) return "ADMIN_NOTE_4";
        if (text.Contains("7 3 administered financial instruments")) return "ADMIN_NOTE_7_3";
        if (text.Contains("7 5 administered fair value measurements")) return "ADMIN_NOTE_7_5";
        if (text.Contains("8 2b administered current non current distinction")) return "ADMIN_NOTE_8_2B";
        if (text.Contains("statement of comprehensive income") || text.Contains("statement of profit or loss")) return "SOCI";
        if (text.Contains("statement of financial position") || text.Contains("balance sheet")) return "SOFP";
        if (text.Contains("statement of changes in equity") || text.Contains("changes in equity")) return "SOCE";
        if (text.Contains("cash flow statement") || text.Contains("statement of cash flows")) return "CASH";
        return null;
    }

    private static List<SourceRow> ExtractRows(byte[] content, string extension, int? requestedStartPage)
    {
        if (extension == ".xlsx") return ExtractExcel(content);
        if (extension == ".docx") return ExtractWord(content);
        if (extension == ".pdf") return ExtractPdf(content, requestedStartPage ?? 1);
        return new List<SourceRow>();
    }

    private static List<SourceRow> ExtractExcel(byte[] content)
    {
        List<SourceRow> rows = new List<SourceRow>();
        using (MemoryStream stream = new MemoryStream(content))
        using (ExcelPackage package = new ExcelPackage(stream))
        {
            foreach (ExcelWorksheet sheet in package.Workbook.Worksheets)
            {
                if (sheet.Dimension == null) { continue; }
                int lastRow = Math.Min(sheet.Dimension.End.Row, 20000);
                int lastColumn = Math.Min(sheet.Dimension.End.Column, 100);
                for (int r = sheet.Dimension.Start.Row; r <= lastRow; r++)
                {
                    SourceRow row = new SourceRow { Locator = sheet.Name + "!" + r.ToString(CultureInfo.InvariantCulture) };
                    for (int c = sheet.Dimension.Start.Column; c <= lastColumn; c++)
                    {
                        string text = Convert.ToString(sheet.Cells[r, c].Text, CultureInfo.InvariantCulture).Trim();
                        if (text.Length > 0) row.Cells.Add(text);
                    }
                    if (row.Cells.Count > 0) rows.Add(row);
                }
            }
        }
        return rows;
    }

    private static List<SourceRow> ExtractWord(byte[] content)
    {
        List<SourceRow> rows = new List<SourceRow>();
        byte[] documentXml = ReadZipEntry(content, "word/document.xml");
        if (documentXml == null || documentXml.Length == 0) { return rows; }
        using (MemoryStream xml = new MemoryStream(documentXml))
        {
            XDocument document = XDocument.Load(xml);
            XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            int tableNo = 0;
            foreach (XElement table in document.Descendants(w + "tbl"))
            {
                tableNo++; int rowNo = 0;
                foreach (XElement tr in table.Elements(w + "tr"))
                {
                    rowNo++;
                    SourceRow row = new SourceRow { Locator = "Table " + tableNo.ToString() + ", row " + rowNo.ToString() };
                    foreach (XElement cell in tr.Elements(w + "tc"))
                    {
                        string text = String.Join(" ", cell.Descendants(w + "t").Select(x => x.Value).ToArray()).Trim();
                        if (text.Length > 0) row.Cells.Add(text);
                    }
                    if (row.Cells.Count > 0) rows.Add(row);
                }
            }
            int paragraph = 0;
            foreach (XElement p in document.Descendants(w + "p").Where(x => !x.Ancestors(w + "tbl").Any()))
            {
                paragraph++;
                string text = String.Join("", p.Descendants(w + "t").Select(x => x.Value).ToArray()).Trim();
                if (text.Length > 0) rows.Add(new SourceRow { Locator = "Paragraph " + paragraph.ToString(), Cells = new List<string> { text } });
            }
        }
        return rows;
    }

    private static byte[] ReadZipEntry(byte[] archive, string requestedName)
    {
        if (archive == null || archive.Length < 22) { return null; }
        int eocd = -1;
        for (int i = archive.Length - 22; i >= Math.Max(0, archive.Length - 65557); i--)
        {
            if (ReadUInt32(archive, i) == 0x06054b50U) { eocd = i; break; }
        }
        if (eocd < 0) { return null; }
        int entries = ReadUInt16(archive, eocd + 10);
        int cursor = checked((int)ReadUInt32(archive, eocd + 16));
        for (int entry = 0; entry < entries && cursor + 46 <= archive.Length; entry++)
        {
            if (ReadUInt32(archive, cursor) != 0x02014b50U) { break; }
            int method = ReadUInt16(archive, cursor + 10);
            int compressedSize = checked((int)ReadUInt32(archive, cursor + 20));
            int uncompressedSize = checked((int)ReadUInt32(archive, cursor + 24));
            int fileNameLength = ReadUInt16(archive, cursor + 28);
            int extraLength = ReadUInt16(archive, cursor + 30);
            int commentLength = ReadUInt16(archive, cursor + 32);
            int localOffset = checked((int)ReadUInt32(archive, cursor + 42));
            if (cursor + 46 + fileNameLength > archive.Length) { break; }
            string name = Encoding.UTF8.GetString(archive, cursor + 46, fileNameLength).Replace('\\', '/');
            if (String.Equals(name, requestedName, StringComparison.OrdinalIgnoreCase))
            {
                if (uncompressedSize > 33554432) throw new InvalidDataException("The Word document XML is too large to extract safely.");
                if (localOffset < 0 || localOffset + 30 > archive.Length || ReadUInt32(archive, localOffset) != 0x04034b50U) return null;
                int localName = ReadUInt16(archive, localOffset + 26);
                int localExtra = ReadUInt16(archive, localOffset + 28);
                int dataOffset = localOffset + 30 + localName + localExtra;
                if (dataOffset < 0 || compressedSize < 0 || dataOffset + compressedSize > archive.Length) return null;
                if (method == 0)
                {
                    byte[] stored = new byte[compressedSize]; Buffer.BlockCopy(archive, dataOffset, stored, 0, compressedSize); return stored;
                }
                if (method == 8)
                {
                    using (MemoryStream input = new MemoryStream(archive, dataOffset, compressedSize, false))
                    using (DeflateStream inflater = new DeflateStream(input, CompressionMode.Decompress))
                    using (MemoryStream output = new MemoryStream()) { CopyWithLimit(inflater, output, 33554432); return output.ToArray(); }
                }
                return null;
            }
            cursor += 46 + fileNameLength + extraLength + commentLength;
        }
        return null;
    }

    private static ushort ReadUInt16(byte[] value, int offset)
    {
        if (offset < 0 || offset + 2 > value.Length) return 0;
        return (ushort)(value[offset] | (value[offset + 1] << 8));
    }

    private static uint ReadUInt32(byte[] value, int offset)
    {
        if (offset < 0 || offset + 4 > value.Length) return 0;
        return (uint)(value[offset] | (value[offset + 1] << 8) | (value[offset + 2] << 16) | (value[offset + 3] << 24));
    }

    private static List<SourceRow> ExtractPdf(byte[] content, int startPage)
    {
        List<SourceRow> rows = new List<SourceRow>();
        try
        {
            using (PdfDocument document = PdfDocument.Open(content))
            {
                if (startPage > document.NumberOfPages)
                    throw new InvalidDataException("The nominated start page exceeds the PDF's " + document.NumberOfPages.ToString(CultureInfo.InvariantCulture) + " pages.");
                int extractedCharacters = 0;
                for (int pageNumber = startPage; pageNumber <= document.NumberOfPages && rows.Count < 75000 && extractedCharacters < 12000000; pageNumber++)
                {
                    Page page = document.GetPage(pageNumber);
                    List<Word> words = page.GetWords(NearestNeighbourWordExtractor.Instance)
                        .Where(x => !String.IsNullOrWhiteSpace(x.Text))
                        .OrderByDescending(x => x.BoundingBox.Centroid.Y)
                        .ThenBy(x => x.BoundingBox.Left)
                        .ToList();
                    int pageRow = 0;
                    if (words.Count > 0)
                    {
                        List<Word> line = new List<Word>();
                        double anchorY = 0;
                        for (int i = 0; i < words.Count; i++)
                        {
                            double y = words[i].BoundingBox.Centroid.Y;
                            double tolerance = Math.Max(2.5, Math.Min(7.0, words[i].BoundingBox.Height * 0.65));
                            if (line.Count > 0 && Math.Abs(y - anchorY) > tolerance)
                            {
                                AddPdfRow(rows, line, pageNumber, ref pageRow, ref extractedCharacters);
                                line.Clear();
                            }
                            line.Add(words[i]);
                            anchorY = line.Count == 1 ? y : ((anchorY * (line.Count - 1)) + y) / line.Count;
                        }
                        if (line.Count > 0) AddPdfRow(rows, line, pageNumber, ref pageRow, ref extractedCharacters);
                    }
                    else
                    {
                        string text = ContentOrderTextExtractor.GetText(page);
                        string[] lines = Regex.Split(text ?? "", @"\r?\n");
                        for (int i = 0; i < lines.Length; i++)
                        {
                            string clean = Regex.Replace(lines[i] ?? "", @"\s+", " ").Trim();
                            if (clean.Length == 0) continue;
                            pageRow++;
                            extractedCharacters += clean.Length;
                            rows.Add(new SourceRow { Locator = "PDF page " + pageNumber.ToString(CultureInfo.InvariantCulture) + ", row " + pageRow.ToString(CultureInfo.InvariantCulture), Cells = new List<string> { clean } });
                        }
                    }
                }
            }
        }
        catch (InvalidDataException) { throw; }
        catch (Exception error)
        {
            throw new InvalidDataException("NORM could not read the PDF. Check the file and selected start page, then try again.", error);
        }
        return rows;
    }

    private static void AddPdfRow(List<SourceRow> rows, List<Word> sourceWords, int pageNumber, ref int pageRow, ref int extractedCharacters)
    {
        List<Word> words = sourceWords.OrderBy(x => x.BoundingBox.Left).ToList();
        List<string> cells = new List<string>();
        StringBuilder cell = new StringBuilder();
        double previousRight = 0;
        double previousHeight = 0;
        for (int i = 0; i < words.Count; i++)
        {
            double gap = i == 0 ? 0 : words[i].BoundingBox.Left - previousRight;
            double threshold = Math.Max(12.0, Math.Max(previousHeight, words[i].BoundingBox.Height) * 1.35);
            if (i > 0 && gap > threshold && cell.Length > 0)
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
            }
            if (cell.Length > 0) cell.Append(' ');
            cell.Append(words[i].Text.Trim());
            previousRight = words[i].BoundingBox.Right;
            previousHeight = words[i].BoundingBox.Height;
        }
        if (cell.Length > 0) cells.Add(cell.ToString().Trim());
        cells = cells.Where(x => !String.IsNullOrWhiteSpace(x)).ToList();
        if (cells.Count == 0) return;
        pageRow++;
        extractedCharacters += cells.Sum(x => x.Length);
        rows.Add(new SourceRow { Locator = "PDF page " + pageNumber.ToString(CultureInfo.InvariantCulture) + ", row " + pageRow.ToString(CultureInfo.InvariantCulture), Cells = cells });
    }

    private static void CopyWithLimit(Stream input, Stream output, int maximumBytes)
    {
        byte[] buffer = new byte[81920];
        int total = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > maximumBytes) throw new InvalidDataException("The document's expanded content is too large to extract safely.");
            output.Write(buffer, 0, read);
        }
    }

    private static string DecodePdfString(string value)
    {
        return Regex.Replace(value ?? "", @"\\([nrtbf()\\])", delegate(Match m) {
            switch (m.Groups[1].Value) { case "n": return "\n"; case "r": return "\r"; case "t": return "\t"; case "b": return "\b"; case "f": return "\f"; default: return m.Groups[1].Value; }
        }).Replace("\\ ", " ");
    }

    private static string RemoveAmounts(string value)
    {
        return Regex.Replace(value ?? "", @"(?<![A-Za-z])\(?\$?\s*-?\d[\d,]*(?:\.\d+)?\)?(?![A-Za-z])", " ");
    }

    private static string NormaliseLabel(string value)
    {
        string text = (value ?? "").ToLowerInvariant().Replace("&", " and ");
        text = Regex.Replace(text, @"[^a-z0-9]+", " ");
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    private static int StatementOrder(string code)
    {
        switch (code) { case "SOCI": return 1; case "SOFP": return 2; case "SOCE": return 3; case "CASH": return 4; default: return 5; }
    }

    private static string DisplayName(string type)
    {
        return type == PriorDocumentType ? "Prior Year Financial Statements" : "Portfolio Budget Statements";
    }

    private static void ValidateYear(int year)
    {
        if (year < 1900 || year > 2999 || year.ToString(CultureInfo.InvariantCulture).Length != 4)
            throw new InvalidDataException("Enter the financial year as exactly four digits, for example 2025.");
    }

    private static object EmptyToNull(string value, int maximum)
    {
        if (String.IsNullOrWhiteSpace(value)) { return null; }
        value = value.Trim(); return value.Length <= maximum ? value : value.Substring(0, maximum);
    }

    private static void WriteAudit(OleDbConnection connection, OleDbTransaction transaction,
        string eventCode, string entityType, string entityId, string detail, string user)
    {
        NORMHelper.Exec(connection, transaction,
            "INSERT dbo.tblNORM_AuditEvent(EventCode,EntityType,EntityId,DetailText,PerformedBy) VALUES(@event,@type,@id,@detail,@user)",
            NORMHelper.P("@event", eventCode), NORMHelper.P("@type", entityType), NORMHelper.P("@id", entityId),
            NORMHelper.P("@detail", detail), NORMHelper.P("@user", user));
    }
}
