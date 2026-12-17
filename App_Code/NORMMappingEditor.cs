using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OfficeOpenXml;

namespace CPlatform.NORM
{
    public sealed class NORMMappingEditorRow
    {
        public string GlCode = "";
        public string Description = "";
        public string Classification = "";
        public string CashFlow = "";
        public decimal? Balance;
        public bool Unmapped;
    }

    public sealed class NORMMappingEditorModel
    {
        public bool Supported;
        public List<NORMMappingEditorRow> Rows = new List<NORMMappingEditorRow>();
        public List<KeyValuePair<string, string>> Classifications = new List<KeyValuePair<string, string>>();
        public List<KeyValuePair<string, string>> CashFlows = new List<KeyValuePair<string, string>>();
    }

    public sealed class NORMMappingEditorEdit
    {
        public string GlCode = "";
        public string Classification = "";
        public string CashFlow = "";
        public string Reason = "";
    }

    /// <summary>
    /// On-screen mapping editor. It reads and writes through the controlled mapping workbook,
    /// so the same validation, financial impact and audit evidence apply as for an Excel upload.
    /// </summary>
    public static class NORMMappingEditor
    {
        private const string Separator = " | ";
        private const int HeaderRow = 4;
        private const string HierarchyFormat = "5";
        private const string ApplyPrefix = "The mapping workbook was not applied: ";

        public static NORMMappingEditorModel Load(int releaseId)
        {
            var model = new NORMMappingEditorModel();
            byte[] content = NORMMappingManagement.BuildEditableWorkbook(releaseId);
            using (ExcelPackage package = new ExcelPackage(new MemoryStream(content)))
            {
                ExcelWorksheet sheet = package.Workbook.Worksheets["Mappings"];
                ExcelWorksheet metadata = package.Workbook.Worksheets["_NORM"];
                ExcelWorksheet lists = package.Workbook.Worksheets["Reference lists"];
                if (sheet == null || metadata == null || lists == null || Cell(metadata, 1, 2) != HierarchyFormat) return model;
                model.Supported = true;
                model.Classifications = Options(lists, 1);
                model.CashFlows = Options(lists, 3);
                int last = sheet.Dimension == null ? HeaderRow : sheet.Dimension.End.Row;
                for (int row = HeaderRow + 1; row <= last; row++)
                {
                    string gl = Cell(sheet, row, 1); if (gl.Length == 0) continue;
                    model.Rows.Add(new NORMMappingEditorRow {
                        GlCode = gl, Description = Cell(sheet, row, 2),
                        Classification = Key(Cell(sheet, row, 3)), CashFlow = Key(Cell(sheet, row, 4)) });
                }
            }
            Dictionary<string, decimal> balances = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int importId = CurrentImportId(releaseId);
            if (importId > 0)
            {
                foreach (DataRow tb in NORMHelper.Query(
                    "SELECT GlAccount,MAX(GlText) GlText,SUM(AccumBalance) Balance FROM dbo.tblNORM_TrialBalanceRow WHERE ImportId=@import AND IsDeactivated=0 GROUP BY GlAccount",
                    NORMHelper.P("@import", importId)).Rows)
                {
                    string gl = NORMHelper.Str(tb, "GlAccount") ?? "";
                    balances[gl] = tb["Balance"] == DBNull.Value ? 0m : Convert.ToDecimal(tb["Balance"], CultureInfo.InvariantCulture);
                    descriptions[gl] = NORMHelper.Str(tb, "GlText") ?? "";
                }
            }
            HashSet<string> known = new HashSet<string>(model.Rows.Select(r => r.GlCode), StringComparer.OrdinalIgnoreCase);
            known.UnionWith(NORMHelper.Query("SELECT GlCode FROM dbo.tblNORM_EquityAccount WHERE ConfigurationReleaseId=@r",
                NORMHelper.P("@r", releaseId)).AsEnumerable().Select(r => NORMHelper.Str(r, "GlCode") ?? ""));
            foreach (NORMMappingEditorRow row in model.Rows)
            {
                decimal balance;
                if (balances.TryGetValue(row.GlCode, out balance)) row.Balance = balance;
            }
            List<NORMMappingEditorRow> unmapped = balances.Keys.Where(gl => gl.Length > 0 && !known.Contains(gl)).OrderBy(gl => gl, StringComparer.OrdinalIgnoreCase)
                .Select(gl => new NORMMappingEditorRow { GlCode = gl, Description = descriptions[gl], Balance = balances[gl], Unmapped = true }).ToList();
            model.Rows.InsertRange(0, unmapped);
            return model;
        }

        public static NORMMappingUploadOutcome Apply(int releaseId, IList<NORMMappingEditorEdit> edits, string user)
        {
            if (edits == null || edits.Count == 0) throw new InvalidOperationException("No mapping rows were changed. Select a classification or cash-flow classification to change, then save.");
            byte[] content = NORMMappingManagement.BuildEditableWorkbook(releaseId);
            NORMMappingEditorModel model = Load(releaseId);
            if (!model.Supported) throw new InvalidOperationException("The on-screen editor is not available for this mapping layout. Use the Excel workbook.");
            Dictionary<string, string> classes = model.Classifications.ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> cash = model.CashFlows.ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
            var rowGl = new Dictionary<int, string>();
            byte[] updated;
            using (ExcelPackage package = new ExcelPackage(new MemoryStream(content)))
            {
                ExcelWorksheet sheet = package.Workbook.Worksheets["Mappings"];
                int last = sheet.Dimension == null ? HeaderRow : sheet.Dimension.End.Row;
                var rows = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int row = HeaderRow + 1; row <= last; row++)
                {
                    string gl = Cell(sheet, row, 1);
                    if (gl.Length > 0) { rows[gl] = row; rowGl[row] = gl; }
                }
                int next = last + 1;
                foreach (NORMMappingEditorEdit edit in edits)
                {
                    string gl = (edit.GlCode ?? "").Trim();
                    if (gl.Length == 0) continue;
                    int row;
                    if (!rows.TryGetValue(gl, out row))
                    {
                        NORMMappingEditorRow source = model.Rows.FirstOrDefault(r => r.Unmapped && String.Equals(r.GlCode, gl, StringComparison.OrdinalIgnoreCase));
                        if (source == null) throw new InvalidOperationException("G/L " + gl + " is not in the uploaded trial balance.");
                        row = next++;
                        rows[gl] = row; rowGl[row] = gl;
                        sheet.Cells[row, 1].Value = gl;
                        sheet.Cells[row, 2].Value = source.Description;
                    }
                    sheet.Cells[row, 3].Value = Display(edit.Classification, classes);
                    sheet.Cells[row, 4].Value = Display(edit.CashFlow, cash);
                    sheet.Cells[row, 5].Value = (edit.Reason ?? "").Trim();
                }
                updated = package.GetAsByteArray();
            }
            try
            {
                return NORMMappingManagement.ApplyWorkbook(releaseId, updated, "On-screen mapping editor.xlsx", user);
            }
            catch (InvalidOperationException error)
            {
                if (!error.Message.StartsWith(ApplyPrefix, StringComparison.Ordinal)) throw;
                // Name the account instead of a workbook row the user never saw.
                string detail = Regex.Replace(error.Message.Substring(ApplyPrefix.Length), @"Row (\d+):", m =>
                {
                    string gl; return rowGl.TryGetValue(Int32.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), out gl) ? "G/L " + gl + ":" : m.Value;
                });
                throw new NORMMappingEditorException("The mapping changes were not saved. " + detail);
            }
        }

        private static int CurrentImportId(int releaseId)
        {
            DataTable release = NORMHelper.Query("SELECT EntityCode,FinancialYear FROM dbo.tblNORM_ConfigurationRelease WHERE ConfigurationReleaseId=@r", NORMHelper.P("@r", releaseId));
            if (release.Rows.Count == 0) return 0;
            string entity = NORMHelper.Str(release.Rows[0], "EntityCode");
            int year = NORMHelper.Int(release.Rows[0], "FinancialYear");
            try { return NORMImportService.FindCurrentAnnualDepartmentalImport(entity, year); }
            catch (InvalidOperationException)
            {
                object id = NORMHelper.Scalar("SELECT TOP 1 ImportId FROM dbo.tblNORM_Import WHERE EntityCode=@e AND FinancialYear=@y AND IsDeactivated=0 AND ParentImportId IS NULL ORDER BY ImportId DESC",
                    NORMHelper.P("@e", entity), NORMHelper.P("@y", year));
                return id == null || id == DBNull.Value ? 0 : Convert.ToInt32(id, CultureInfo.InvariantCulture);
            }
        }

        private static List<KeyValuePair<string, string>> Options(ExcelWorksheet lists, int column)
        {
            var result = new List<KeyValuePair<string, string>>();
            int last = lists.Dimension == null ? 1 : lists.Dimension.End.Row;
            for (int row = 2; row <= last; row++)
            {
                string text = Cell(lists, row, column); if (text.Length == 0) continue;
                result.Add(new KeyValuePair<string, string>(Key(text), text));
            }
            return result;
        }

        private static string Display(string key, Dictionary<string, string> options)
        {
            key = (key ?? "").Trim(); string text;
            return key.Length == 0 ? "" : options.TryGetValue(key, out text) ? text : key;
        }

        private static string Key(string value)
        {
            int separator = value.IndexOf(Separator, StringComparison.Ordinal);
            return separator < 0 ? value.Trim() : value.Substring(0, separator).Trim();
        }

        private static string Cell(ExcelWorksheet sheet, int row, int column)
        {
            object value = sheet.Cells[row, column].Value;
            return value == null ? "" : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
        }
    }

    /// <summary>Validation message from the on-screen editor; safe to show because it names only G/L codes and rule text.</summary>
    public sealed class NORMMappingEditorException : InvalidOperationException
    {
        public NORMMappingEditorException(string message) : base(message) { }
    }
}
