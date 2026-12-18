using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Web;

/// <summary>
/// "What changed since the previous import" cards: accounts changed, net P&amp;L movement,
/// balance-sheet movement and notes affected. Read-only; compares trial balance rows of the
/// same source population (company, ledger and stream) between two imports.
/// </summary>
public static class NORMImportChanges
{
    private const string SamePopulation = " AND EXISTS (SELECT 1 FROM dbo.tblNORM_TrialBalanceRow tb WHERE tb.ImportId=i.ImportId " +
        "AND tb.SourceCompanyCode=@c AND ISNULL(tb.SourceLedger,'')=@l AND tb.ReportingStream=@s)";

    public static string Cards(int importId, int releaseId)
    {
        try
        {
            if (importId <= 0) return "";
            DataTable current = NORMHelper.Query("SELECT EntityCode,FinancialYear FROM dbo.tblNORM_Import WHERE ImportId=@i", NORMHelper.P("@i", importId));
            if (current.Rows.Count == 0) return "";
            string entity = NORMHelper.Str(current.Rows[0], "EntityCode");
            int year = NORMHelper.Int(current.Rows[0], "FinancialYear");

            DataTable pop = NORMHelper.Query("SELECT TOP 1 SourceCompanyCode,ISNULL(SourceLedger,'') SourceLedger,ReportingStream FROM dbo.tblNORM_TrialBalanceRow " +
                "WHERE ImportId=@i AND IsDeactivated=0 GROUP BY SourceCompanyCode,ISNULL(SourceLedger,''),ReportingStream ORDER BY COUNT(*) DESC",
                NORMHelper.P("@i", importId));
            if (pop.Rows.Count == 0) return "";
            string company = NORMHelper.Str(pop.Rows[0], "SourceCompanyCode");
            string ledger = NORMHelper.Str(pop.Rows[0], "SourceLedger");
            string stream = NORMHelper.Str(pop.Rows[0], "ReportingStream");

            string basis = "previous load of FY" + year.ToString(CultureInfo.InvariantCulture);
            object priorValue = NORMHelper.Scalar(
                "SELECT TOP 1 i.ImportId FROM dbo.tblNORM_Import i WHERE i.EntityCode=@e AND i.FinancialYear=@y AND i.ImportId<@i " +
                "AND i.IsTestBreak=0 AND i.ParentImportId IS NULL" + SamePopulation + " ORDER BY i.ImportId DESC",
                NORMHelper.P("@e", entity), NORMHelper.P("@y", year), NORMHelper.P("@i", importId),
                NORMHelper.P("@c", company), NORMHelper.P("@l", ledger), NORMHelper.P("@s", stream));
            if (priorValue == null || priorValue == DBNull.Value)
            {
                basis = "FY" + (year - 1).ToString(CultureInfo.InvariantCulture) + " trial balance";
                priorValue = NORMHelper.Scalar(
                    "SELECT TOP 1 i.ImportId FROM dbo.tblNORM_Import i WHERE i.EntityCode=@e AND i.FinancialYear=@y " +
                    "AND i.IsTestBreak=0 AND i.ParentImportId IS NULL AND i.IsDeactivated=0 AND i.StatusCode IN ('Imported','Calculated')" + SamePopulation +
                    " ORDER BY i.ImportId DESC",
                    NORMHelper.P("@e", entity), NORMHelper.P("@y", year - 1),
                    NORMHelper.P("@c", company), NORMHelper.P("@l", ledger), NORMHelper.P("@s", stream));
            }
            if (priorValue == null || priorValue == DBNull.Value)
                return "<div class=\"norm-import-change-empty\"><strong>First trial balance for this source</strong>" +
                    "<span>The next load will show changed accounts, P&amp;L movement, balance-sheet movement and affected notes here.</span></div>";
            int priorImportId = Convert.ToInt32(priorValue, CultureInfo.InvariantCulture);

            Dictionary<string, decimal> now = Balances(importId, company, ledger, stream);
            Dictionary<string, decimal> before = Balances(priorImportId, company, ledger, stream);
            var mapping = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            if (releaseId > 0)
            {
                DataTable maps = NORMHelper.Query("SELECT GlCode,AccountType,NoteSubLine FROM dbo.tblNORM_AccountMap WHERE ConfigurationReleaseId=@r AND IsDeactivated=0",
                    NORMHelper.P("@r", releaseId));
                foreach (DataRow m in maps.Rows)
                    mapping[NORMHelper.Str(m, "GlCode")] = new[] { NORMHelper.Str(m, "AccountType"), NORMHelper.Str(m, "NoteSubLine") };
            }
            var accounts = new HashSet<string>(now.Keys, StringComparer.OrdinalIgnoreCase);
            accounts.UnionWith(before.Keys);
            var notes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int changed = 0, added = 0;
            decimal profitLoss = 0m, balanceSheet = 0m;
            foreach (string gl in accounts)
            {
                decimal a = now.ContainsKey(gl) ? now[gl] : 0m;
                decimal b = before.ContainsKey(gl) ? before[gl] : 0m;
                if (!before.ContainsKey(gl)) added++;
                decimal movement = a - b;
                if (Math.Abs(movement) < 0.01m) continue;
                changed++;
                string[] map;
                if (!mapping.TryGetValue(gl, out map)) continue;
                if (map[0] == "Income" || map[0] == "Expense") profitLoss += movement;
                else balanceSheet += Math.Abs(movement);
                if (!String.IsNullOrWhiteSpace(map[1])) notes.Add(map[1]);
            }
            return "<div class=\"norm-import-change-grid\">" +
                Card(changed.ToString("N0", CultureInfo.InvariantCulture), "accounts changed", "Compared with the " + basis +
                    (added > 0 ? "; " + added.ToString("N0", CultureInfo.InvariantCulture) + " new" : "")) +
                Card(Money(profitLoss), "net P&L movement", "Mapped income and expense accounts") +
                Card(Money(balanceSheet), "balance-sheet movement", "Absolute mapped movement") +
                Card(notes.Count.ToString("N0", CultureInfo.InvariantCulture), "notes affected", "Mapped note lines that moved") + "</div>";
        }
        catch (Exception) { return ""; }
    }

    private static Dictionary<string, decimal> Balances(int importId, string company, string ledger, string stream)
    {
        DataTable table = NORMHelper.Query("SELECT GlAccount,SUM(AccumBalance) Balance FROM dbo.tblNORM_TrialBalanceRow WHERE ImportId=@i AND IsDeactivated=0 " +
            "AND SourceCompanyCode=@c AND ISNULL(SourceLedger,'')=@l AND ReportingStream=@s GROUP BY GlAccount",
            NORMHelper.P("@i", importId), NORMHelper.P("@c", company), NORMHelper.P("@l", ledger), NORMHelper.P("@s", stream));
        var values = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (DataRow row in table.Rows) values[NORMHelper.Str(row, "GlAccount")] = NORMHelper.Dec(row, "Balance");
        return values;
    }

    private static string Card(string value, string label, string detail)
    {
        return "<article><strong>" + HttpUtility.HtmlEncode(value) + "</strong><span>" + HttpUtility.HtmlEncode(label) + "</span><small>" +
            HttpUtility.HtmlEncode(detail) + "</small></article>";
    }

    // Trial balance amounts are whole dollars; show them in $'000 like the statements.
    private static string Money(decimal value)
    {
        decimal k = Math.Round(value / 1000m, 0);
        return (k < 0m ? "(" : "") + "$" + Math.Abs(k).ToString("N0", CultureInfo.InvariantCulture) + "k" + (k < 0m ? ")" : "");
    }
}
