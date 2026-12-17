using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OfficeOpenXml;

/// <summary>Strict parser for the ERP trial-balance workbook used by DFG.</summary>
public static class ErpTrialBalanceImporter
{
    /// <summary>
    /// Content-detected parsing only. Defence rows retain actual company/ledger;
    /// legacy results preserve their historical SourceLedger contract. No persistence.
    /// </summary>
    public static NORMParsedImport ParseForInspection(byte[] content, IList<string> allowedCompanyCodes,
        int expectedFinancialYear)
    {
        return ParseForInspectionCore(content, allowedCompanyCodes, expectedFinancialYear);
    }

    // Preparation only: source facts are discovered before release binding. The
    // service must repeat normal, configuration-authorised inspection afterwards.
    public static NORMParsedImport DiscoverForInspection(byte[] content)
    {
        return ParseForInspectionCore(content, null, null);
    }

    private static NORMParsedImport ParseForInspectionCore(byte[] content, IList<string> allowedCompanyCodes,
        int? expectedFinancialYear)
    {
        if (content == null || content.Length == 0) { throw new InvalidDataException("Choose a non-empty trial balance workbook."); }
        if (content.Length < 4 || content[0] != 0x50 || content[1] != 0x4b || content[2] != 0x03 || content[3] != 0x04)
        { throw new InvalidDataException("Unsupported trial balance content: expected an XLSX workbook."); }
        string legacyStream;
        using (MemoryStream stream = new MemoryStream(content, false))
        using (ExcelPackage package = new ExcelPackage(stream))
        {
            ExcelWorksheet selected = null;
            int header = -1;
            bool defence = false;
            bool defenceMetadata = false;
            int matches = 0;
            foreach (ExcelWorksheet sheet in package.Workbook.Worksheets)
            {
                if (sheet.Dimension == null) { continue; }
                bool marked = HasDefenceMetadata(sheet);
                defenceMetadata |= marked;
                for (int row = 1; row <= sheet.Dimension.End.Row; row++)
                {
                    if (!IsHeader(sheet, row)) { continue; }
                    bool isDefence = marked && IsDefenceHeader(sheet, row) &&
                        Same(Text(FindMetadataValue(sheet, row, "Query Name")), "2CCFITRIALBALQ0001 / Trial Balance") &&
                        Same(Text(FindMetadataValue(sheet, row, "InfoProvider Name")), "2CIFIGLBALCUBE / G/L Account Balance - Cube") &&
                        FindMetadataValue(sheet, row, "Funds of Flow Ledger Fiscal Year") != null;
                    bool isLegacy = !marked && FindMetadataValue(sheet, row, "Fiscal Year") != null &&
                        FindMetadataValue(sheet, row, "Posting Date From") != null &&
                        FindMetadataValue(sheet, row, "Posting Date To") != null;
                    if (!isDefence && !isLegacy) { continue; }
                    selected = sheet; header = row; defence = isDefence; matches++;
                }
            }
            if (matches > 1) { throw new InvalidDataException("Ambiguous trial balance workbook: more than one supported layout or data header."); }
            if (matches == 0 || (defenceMetadata && !defence))
            {
                throw new InvalidDataException("Unsupported or malformed trial balance layout; no unambiguous supported report signature.");
            }
            if (defence) { return ParseDefence(selected, header, allowedCompanyCodes, expectedFinancialYear); }
            // The legacy parser reads worksheet one. Do not detect another sheet and
            // then accidentally parse a different population through that entry point.
            if (selected != package.Workbook.Worksheets[1])
            {
                throw new InvalidDataException("The single-company trial balance data must be on the first worksheet.");
            }
            legacyStream = ReadReportingStream(selected, header);
            if (!expectedFinancialYear.HasValue)
            { expectedFinancialYear = ValidateFinancialYear(selected, header, null); }
        }
        NORMParsedImport legacy = ParseLegacy(content, null, expectedFinancialYear.Value, true);
        foreach (NORMTrialBalanceRow row in legacy.Rows) { row.ReportingStream = legacyStream; }
        legacy.Warnings.Add("Single-company trial balance inspection preserves the historical company-in-SourceLedger contract; actual ledger identity is not established.");
        return legacy;
    }

    private static bool HasDefenceMetadata(ExcelWorksheet sheet)
    {
        if (sheet.Dimension == null) { return false; }
        for (int row = 1; row <= sheet.Dimension.End.Row; row++)
        {
            string label = Text(sheet.Cells[row, 1].Value);
            string value = Text(sheet.Cells[row, 2].Value) ?? "";
            if (Same(label, "Funds of Flow Ledger Fiscal Year") ||
                (Same(label, "Query Name") && value.StartsWith("2CCFITRIALBALQ0001", StringComparison.OrdinalIgnoreCase))) { return true; }
        }
        return false;
    }

    private static bool IsHeader(ExcelWorksheet sheet, int row)
    {
        return Same(Text(sheet.Cells[row, 1].Value), "Company Code") &&
            Same(Text(sheet.Cells[row, 3].Value), "G/L Account") &&
            Same(Text(sheet.Cells[row, 8].Value), "Ending Balance in Company Code Currency");
    }

    private static bool IsDefenceHeader(ExcelWorksheet sheet, int row)
    {
        return IsHeader(sheet, row) && Same(Text(sheet.Cells[row, 2].Value), "Company Code") &&
            Same(Text(sheet.Cells[row, 4].Value), "G/L Account") &&
            Same(Text(sheet.Cells[row, 5].Value), "Starting Balance in Company Code Crcy") &&
            Same(Text(sheet.Cells[row, 6].Value), "Debit Balance in Company Code Currency") &&
            Same(Text(sheet.Cells[row, 7].Value), "Credit Balance in Company Code Currency");
    }

    private static NORMParsedImport ParseDefence(ExcelWorksheet sheet, int header,
        IList<string> allowedCompanyCodes, int? expectedFinancialYear)
    {
        NORMParsedImport parsed = new NORMParsedImport();
        int year;
        if (!Int32.TryParse(Text(FindMetadataValue(sheet, header, "Funds of Flow Ledger Fiscal Year")), out year))
        { throw new InvalidDataException("The multi-company trial balance fiscal year is missing or invalid."); }
        object legacyYear = FindMetadataValue(sheet, header, "Fiscal Year");
        if (legacyYear != null && !Same(Text(legacyYear), year.ToString(CultureInfo.InvariantCulture)))
        { throw new InvalidDataException("The trial balance workbook contains conflicting fiscal-year labels."); }
        if (expectedFinancialYear.HasValue && year != expectedFinancialYear.Value)
        { throw new InvalidDataException("The multi-company trial balance financial year does not match the expected financial year."); }
        ReadPeriodRange(sheet, header, year, parsed);
        ValidateDefenceUnits(sheet, header);
        string company = Text(FindMetadataValue(sheet, header, "Company Code"));
        string ledger = Text(FindMetadataValue(sheet, header, "Ledger")) ?? "";
        string sourceLedger = Text(FindMetadataValue(sheet, header, "Source Ledger")) ?? "";
        if (!IsCompanyCode(company) || (ledger.Length != 0 && sourceLedger.Length != 0 && !Same(ledger, sourceLedger)))
        { throw new InvalidDataException("The multi-company trial balance company or consistent Ledger/Source Ledger identity is missing."); }
        ledger = ledger.Length != 0 ? ledger : sourceLedger.Length != 0 ? sourceLedger : null;
        string stream = ReadReportingStream(sheet, header);
        if (ledger != null && ledger.Length > 20)
        { throw new InvalidDataException("The source ledger exceeds the supported identity length."); }
        if (expectedFinancialYear.HasValue &&
            (allowedCompanyCodes == null || allowedCompanyCodes.Count == 0 || !Contains(allowedCompanyCodes, company)))
        { throw new InvalidDataException("The multi-company trial balance company is not authorised for inspection."); }

        decimal[] detail = new decimal[4];
        decimal[] subtotal = null;
        decimal[] grandTotal = null;
        HashSet<string> accounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int row = header + 1; row <= sheet.Dimension.End.Row; row++)
        {
            bool empty = true;
            for (int column = 1; column <= 8; column++)
            { if (!String.IsNullOrWhiteSpace(Text(sheet.Cells[row, column].Value))) { empty = false; break; } }
            if (empty) { continue; }
            string rowCompany = Text(sheet.Cells[row, 1].Value);
            string account = Text(sheet.Cells[row, 3].Value);
            string description = Convert.ToString(sheet.Cells[row, 4].Value, CultureInfo.InvariantCulture);
            bool companyTotal = Same(rowCompany, company) && Same(account, "Total") && Same(description, "Total");
            bool grand = Same(rowCompany, "Grand Total") && Same(Text(sheet.Cells[row, 2].Value), "Grand Total") &&
                Same(account, "Grand Total") && Same(description, "Grand Total");
            if (companyTotal || grand)
            {
                decimal[] control = ReadAmounts(sheet, row);
                if (companyTotal)
                {
                    if (subtotal != null || grandTotal != null) { throw new InvalidDataException("Duplicate or misplaced company subtotal."); }
                    subtotal = control;
                }
                else
                {
                    if (grandTotal != null || subtotal == null) { throw new InvalidDataException("Duplicate or misplaced grand total."); }
                    grandTotal = control;
                }
                continue;
            }
            if (subtotal != null || grandTotal != null || !Same(rowCompany, company) ||
                String.IsNullOrWhiteSpace(account) || !account.StartsWith("DCOA/", StringComparison.Ordinal) ||
                !IsDigits(account.Substring(5)) || String.IsNullOrWhiteSpace(description))
            { throw new InvalidDataException("Unrecognised or incomplete multi-company trial balance detail row " + row.ToString() + "."); }
            if (!accounts.Add(account)) { throw new InvalidDataException("Duplicate multi-company trial balance account " + account + "."); }
            decimal[] amounts = ReadAmounts(sheet, row);
            if (amounts[0] + amounts[1] + amounts[2] != amounts[3])
            { throw new InvalidDataException("Multi-company trial balance movements do not reconcile exactly at row " + row.ToString() + "."); }
            for (int index = 0; index < 4; index++) { detail[index] += amounts[index]; }
            NORMTrialBalanceRow item = new NORMTrialBalanceRow();
            item.SourceRowNo = row;
            item.SourceCompanyCode = company;
            item.ReportingStream = stream;
            item.SourceLedger = ledger;
            // Keep the complete source identifier; no mapping/persistence occurs here.
            item.GlAccount = account;
            item.GlText = description;
            item.OpeningBalance = amounts[0]; item.DebitMovement = amounts[1];
            item.CreditMovement = amounts[2]; item.AccumBalance = amounts[3];
            item.RowHash = NORMCrypto.Sha256(row.ToString(CultureInfo.InvariantCulture) + "|" + company + "|" + ledger + "|" +
                account + "|" + description + "|" + amounts[0].ToString("G29", CultureInfo.InvariantCulture) + "|" +
                amounts[1].ToString("G29", CultureInfo.InvariantCulture) + "|" + amounts[2].ToString("G29", CultureInfo.InvariantCulture) + "|" +
                amounts[3].ToString("G29", CultureInfo.InvariantCulture));
            parsed.Rows.Add(item);
        }
        if (parsed.Rows.Count == 0 || subtotal == null || grandTotal == null)
        { throw new InvalidDataException("Multi-company trial balance account detail, company subtotal and grand total are required."); }
        for (int index = 0; index < 4; index++)
        {
            if (detail[index] != subtotal[index] || detail[index] != grandTotal[index])
            { throw new InvalidDataException("Multi-company trial balance report controls disagree with extracted detail in column " + (index + 5).ToString() + "."); }
        }
        if (detail[3] != 0m) { throw new InvalidDataException("The multi-company trial balance must sum to exactly zero."); }
        CountReportRows(sheet, parsed, 2, header);
        return parsed;
    }

    private static decimal[] ReadAmounts(ExcelWorksheet sheet, int row)
    {
        decimal[] amounts = new decimal[4];
        for (int index = 0; index < 4; index++)
        {
            if (!TryDecimal(sheet.Cells[row, index + 5].Value, out amounts[index]))
            { throw new InvalidDataException("Missing or invalid multi-company trial balance amount at row " + row.ToString() + ", column " + (index + 5).ToString() + "."); }
        }
        return amounts;
    }

    private static void ValidateDefenceUnits(ExcelWorksheet sheet, int header)
    {
        // NORM's supported contract is unscaled Australian dollars. Missing
        // indicators do not introduce another currency; explicit conflicts fail.
        for (int row = 1; row < header; row++)
        {
            string label = Text(sheet.Cells[row, 1].Value);
            string value = Text(sheet.Cells[row, 2].Value);
            if (Same(label, "Currency") || Same(label, "Currency Code") || Same(label, "Company Code Currency") ||
                Same(label, "Display Currency"))
            {
                if (!Same(value, "AUD")) { throw new InvalidDataException("The multi-company trial balance import supports Australian dollars (AUD) only."); }
            }
            if (Same(label, "Units") || Same(label, "Unit") || Same(label, "Scale") || Same(label, "Scaling Factor"))
            {
                if (!Same(value, "AUD") && !Same(value, "Dollars") && !Same(value, "$") && !Same(value, "1"))
                { throw new InvalidDataException("The multi-company trial balance import requires unscaled dollar units; thousands or other scales are unsupported."); }
            }
        }
    }

    private static bool IsDigits(string value)
    {
        if (value.Length == 0) { return false; }
        for (int index = 0; index < value.Length; index++) { if (value[index] < '0' || value[index] > '9') { return false; } }
        return true;
    }

    public static NORMParsedImport Parse(byte[] content, IList<string> allowedLedgers, int expectedFinancialYear)
    {
        return ParseLegacy(content, allowedLedgers, expectedFinancialYear, false);
    }

    private static NORMParsedImport ParseLegacy(byte[] content, IList<string> allowedLedgers, int expectedFinancialYear, bool strictInspection)
    {
        NORMParsedImport parsed = new NORMParsedImport();
        using (MemoryStream stream = new MemoryStream(content, false))
        using (ExcelPackage package = new ExcelPackage(stream))
        {
            if (package.Workbook.Worksheets.Count == 0)
            {
                throw new InvalidDataException("The trial balance workbook does not contain a worksheet.");
            }
            ExcelWorksheet sheet = package.Workbook.Worksheets[1];
            if (sheet.Dimension == null) { throw new InvalidDataException("The trial balance worksheet is empty."); }

            // This legacy entry point feeds persistence, whose schema cannot retain
            // company and ledger independently. Inspection must not enable import.
            foreach (ExcelWorksheet candidate in package.Workbook.Worksheets)
            {
                if (HasDefenceMetadata(candidate))
                {
                    throw new InvalidDataException("The multi-company trial balance layout is available for parsing inspection only through this route. Inspect the file and explicitly confirm acceptance.");
                }
                if (strictInspection && candidate != sheet && candidate.Dimension != null)
                {
                    for (int row = 1; row <= candidate.Dimension.End.Row; row++)
                    {
                        if (IsCompanyCode(Text(candidate.Cells[row, 1].Value)))
                        { throw new InvalidDataException("Unrecognised financial detail on an additional legacy worksheet cannot be excluded from row reconciliation."); }
                    }
                }
            }

            int headerRow = FindHeaderRow(sheet);
            if (headerRow < 1)
            {
                throw new InvalidDataException("The workbook does not contain the expected trial-balance columns.");
            }
            ValidateFinancialYear(sheet, headerRow, expectedFinancialYear);
            ReadPeriodRange(sheet, headerRow, expectedFinancialYear, parsed);
            if (strictInspection)
            {
                for (int row = 1; row < headerRow; row++)
                {
                    bool financialDetail = IsCompanyCode(Text(sheet.Cells[row, 1].Value));
                    if (!String.IsNullOrWhiteSpace(Text(sheet.Cells[row, 3].Value)))
                    {
                        decimal amount;
                        for (int column = 5; column <= 8; column++)
                        { financialDetail |= TryDecimal(sheet.Cells[row, column].Value, out amount); }
                    }
                    if (financialDetail)
                    { throw new InvalidDataException("Financial detail before the single-company trial balance header at row " + row + " cannot be excluded as metadata."); }
                }
            }

            for (int rowNo = headerRow + 1; rowNo <= sheet.Dimension.End.Row; rowNo++)
            {
                string ledger = Text(sheet.Cells[rowNo, 1].Value);
                if (!IsCompanyCode(ledger))
                {
                    if (strictInspection && !BlankReportRow(sheet, rowNo))
                    { throw new InvalidDataException("Unsupported nonblank single-company trial balance record at row " + rowNo + ". No financial detail or undocumented subtotal/control may be skipped."); }
                    continue;
                }
                if (allowedLedgers != null && allowedLedgers.Count > 0 && !Contains(allowedLedgers, ledger)) { continue; }
                if (strictInspection)
                {
                    for (int column = 9; column <= sheet.Dimension.End.Column; column++)
                    {
                        if (!String.IsNullOrWhiteSpace(Text(sheet.Cells[rowNo, column].Value)))
                        { throw new InvalidDataException("Unsupported single-company trial balance detail field at row " + rowNo + ", column " + column + "."); }
                    }
                }

                string gl = ExtractGl(Text(sheet.Cells[rowNo, 3].Value));
                if (String.IsNullOrWhiteSpace(gl))
                {
                    throw new InvalidDataException("Row " + rowNo.ToString() + " has no G/L account.");
                }

                decimal ending;
                if (!TryDecimal(sheet.Cells[rowNo, 8].Value, out ending))
                {
                    throw new InvalidDataException("Row " + rowNo.ToString() + " has an invalid ending balance.");
                }

                decimal opening;
                decimal debitMovement;
                decimal creditMovement;
                if (!TryDecimal(sheet.Cells[rowNo, 5].Value, out opening) ||
                    !TryDecimal(sheet.Cells[rowNo, 6].Value, out debitMovement) ||
                    !TryDecimal(sheet.Cells[rowNo, 7].Value, out creditMovement))
                {
                    throw new InvalidDataException("Row " + rowNo.ToString() +
                        " does not contain valid opening, debit and credit movement amounts.");
                }
                decimal movementDifference = opening + debitMovement + creditMovement - ending;
                if (Math.Abs(movementDifference) > 0.01m)
                {
                    throw new InvalidDataException("Row " + rowNo.ToString() +
                        " does not reconcile: opening balance plus movements differs from ending balance by $" +
                        movementDifference.ToString("N2", CultureInfo.GetCultureInfo("en-AU")) + ".");
                }

                NORMTrialBalanceRow item = new NORMTrialBalanceRow();
                item.SourceRowNo = rowNo;
                item.SourceLedger = ledger;
                item.GlAccount = gl;
                item.GlText = Text(sheet.Cells[rowNo, 4].Value);
                item.OpeningBalance = opening;
                item.DebitMovement = debitMovement;
                item.CreditMovement = creditMovement;
                item.AccumBalance = ending;
                item.RowHash = NORMCrypto.Sha256(rowNo.ToString(CultureInfo.InvariantCulture) + "|" + ledger + "|" + gl + "|" +
                    (item.GlText ?? "") + "|" + opening.ToString("0.00", CultureInfo.InvariantCulture) + "|" +
                    debitMovement.ToString("0.00", CultureInfo.InvariantCulture) + "|" +
                    creditMovement.ToString("0.00", CultureInfo.InvariantCulture) + "|" +
                    ending.ToString("0.00", CultureInfo.InvariantCulture));
                parsed.Rows.Add(item);
            }
            CountReportRows(sheet, parsed, 0, headerRow);
        }

        if (parsed.Rows.Count == 0)
        {
            throw new InvalidDataException("No rows matched the configured source ledgers for this reporting entity.");
        }
        return parsed;
    }

    private static bool BlankReportRow(ExcelWorksheet sheet, int row)
    {
        for (int column = 1; column <= sheet.Dimension.End.Column; column++)
        { if (!String.IsNullOrWhiteSpace(Text(sheet.Cells[row, column].Value))) { return false; } }
        return true;
    }

    private static void CountReportRows(ExcelWorksheet sheet, NORMParsedImport parsed, int controlRows, int headerRow)
    {
        NORMImportFileContext counts = parsed.SourceFile;
        counts.RecordUnit = "selected report worksheet rows";
        counts.RecordCount = sheet.Dimension.End.Row;
        counts.DetailRowCount = parsed.Rows.Count;
        counts.ControlRowCount = controlRows;
        for (int row = 1; row <= sheet.Dimension.End.Row; row++)
        {
            if (controlRows > 0 && row < headerRow && IsCompanyCode(Text(sheet.Cells[row, 1].Value)) &&
                !String.IsNullOrWhiteSpace(Text(sheet.Cells[row, 3].Value)))
            { throw new InvalidDataException("Financial detail before the recognised trial balance report header cannot be excluded as metadata."); }
            if (BlankReportRow(sheet, row)) { counts.BlankRowCount++; }
            else if (row <= headerRow) { counts.MetadataRowCount++; }
        }
    }

    private static void ReadPeriodRange(ExcelWorksheet sheet, int headerRow, int financialYear,
        NORMParsedImport parsed)
    {
        object fromValue = FindMetadataValue(sheet, headerRow, "Posting Date From");
        object toValue = FindMetadataValue(sheet, headerRow, "Posting Date To");
        DateTime from;
        DateTime to;
        if (!TryDate(fromValue, out from) || !TryDate(toValue, out to))
        {
            throw new InvalidDataException("The trial balance does not contain valid posting-date boundaries.");
        }
        int periodStart = FiscalPeriod(from, financialYear);
        int periodEnd = FiscalPeriod(to, financialYear);
        if (periodStart == 0 || periodEnd == 0 || periodStart > periodEnd || from > to)
        {
            throw new InvalidDataException("The trial balance posting-date range does not fall within FY" +
                financialYear.ToString() + ".");
        }
        parsed.FinancialYear = financialYear;
        parsed.PeriodStart = periodStart;
        parsed.PeriodEnd = periodEnd;
        parsed.CoverageStart = from;
        parsed.CoverageEnd = to;
    }

    private static string ReadReportingStream(ExcelWorksheet sheet, int header)
    {
        string stream = Text(FindMetadataValue(sheet, header, "Reporting Stream"));
        if (!String.IsNullOrEmpty(stream) && !Same(stream, "Departmental") && !Same(stream, "Administered"))
        { throw new InvalidDataException("The source reporting stream is not recognised."); }
        return String.IsNullOrEmpty(stream) ? null : stream;
    }

    private static object FindMetadataValue(ExcelWorksheet sheet, int headerRow, string label)
    {
        object found = null;
        for (int row = 1; row < headerRow; row++)
        {
            if (!Same(Text(sheet.Cells[row, 1].Value), label)) { continue; }
            object value = sheet.Cells[row, 2].Value;
            if (found != null && !Same(Text(found), Text(value)))
            {
                throw new InvalidDataException("The trial balance contains conflicting " + label + " values.");
            }
            found = value;
        }
        return found;
    }

    private static bool TryDate(object value, out DateTime result)
    {
        result = DateTime.MinValue;
        if (value == null) { return false; }
        if (value is DateTime) { result = ((DateTime)value).Date; return true; }
        if (value is double)
        {
            try { result = DateTime.FromOADate((double)value).Date; return true; }
            catch (ArgumentException) { return false; }
        }
        string text = Convert.ToString(value).Trim();
        return DateTime.TryParseExact(text, new string[] { "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "d/M/yyyy" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out result);
    }

    private static int FiscalPeriod(DateTime date, int financialYear)
    {
        if (date.Year == financialYear - 1 && date.Month >= 7) { return date.Month - 6; }
        if (date.Year == financialYear && date.Month <= 6) { return date.Month + 6; }
        return 0;
    }

    public static string ExtractGl(string raw)
    {
        if (raw == null) { return null; }
        int slash = raw.LastIndexOf('/');
        return (slash >= 0 && slash < raw.Length - 1 ? raw.Substring(slash + 1) : raw).Trim();
    }

    private static int FindHeaderRow(ExcelWorksheet sheet)
    {
        for (int row = 1; row <= sheet.Dimension.End.Row; row++)
        {
            if (Same(Text(sheet.Cells[row, 1].Value), "Company Code") &&
                Same(Text(sheet.Cells[row, 3].Value), "G/L Account") &&
                Same(Text(sheet.Cells[row, 8].Value), "Ending Balance in Company Code Currency"))
            {
                return row;
            }
        }
        return -1;
    }

    private static int ValidateFinancialYear(ExcelWorksheet sheet, int headerRow, int? expectedFinancialYear)
    {
        bool found = false;
        int sourceYear = 0;
        for (int row = 1; row < headerRow; row++)
        {
            if (!Same(Text(sheet.Cells[row, 1].Value), "Fiscal Year")) { continue; }
            found = true;
            int detected;
            if (!Int32.TryParse(Text(sheet.Cells[row, 2].Value), out detected))
            {
                throw new InvalidDataException("The trial balance contains an invalid fiscal-year value.");
            }
            if (found && sourceYear != 0 && sourceYear != detected)
            { throw new InvalidDataException("The trial balance contains conflicting fiscal-year values."); }
            sourceYear = detected;
            if (expectedFinancialYear.HasValue && detected != expectedFinancialYear.Value)
            {
                throw new InvalidDataException("The trial balance is for FY" + detected.ToString() +
                    " but the selected configuration is FY" + expectedFinancialYear.ToString() + ".");
            }
        }
        if (!found)
        {
            throw new InvalidDataException("The trial balance does not identify its fiscal year.");
        }
        return sourceYear;
    }

    private static bool Same(string left, string right)
    {
        return String.Equals((left ?? "").Trim(), right, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Contains(IList<string> values, string value)
    {
        for (int i = 0; i < values.Count; i++)
        {
            if (String.Equals(values[i], value, StringComparison.OrdinalIgnoreCase)) { return true; }
        }
        return false;
    }

    private static bool IsCompanyCode(string value)
    {
        if (value == null || value.Length != 4) { return false; }
        for (int i = 0; i < value.Length; i++) { if (!Char.IsDigit(value[i])) { return false; } }
        return true;
    }

    private static string Text(object value)
    {
        return value == null ? null : Convert.ToString(value).Trim();
    }

    private static bool TryDecimal(object value, out decimal result)
    {
        result = 0m;
        if (value == null) { return false; }
        if (value is decimal) { result = (decimal)value; return true; }
        if (value is double || value is float || value is int || value is long)
        {
            result = Convert.ToDecimal(value); return true;
        }
        string text = Convert.ToString(value).Replace(",", "").Trim();
        return Decimal.TryParse(text, NumberStyles.Number | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out result);
    }
}
