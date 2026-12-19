using System;
using System.Data;
using System.Globalization;
using System.Text;
using System.Web;

/// <summary>
/// Shared seven-step preparation path shown at the top of every NORM page.
/// Navigation only: it reads status, never changes data, and never blocks a page.
/// </summary>
public static class NORMWorkflow
{
    public const int Setup = 1, Import = 2, Mapping = 3, Calculate = 4, Notes = 5, Review = 6, Statements = 7;

    private static readonly string[] Titles = { "", "Set up year", "Import trial balance", "Map and fix", "Calculate draft", "Notes and inputs", "Review and approve", "Publish and export" };
    private static readonly string[] Hints = { "", "Budget and prior-year figures", "Load and check the year's TB", "Every account on a statement line", "Produce the draft statements", "Wording, budget and manual entries", "Check and sign off", "Print, Word and Excel" };

    private sealed class Context
    {
        public int ReleaseId, RunId, Year, Drafts, Imports, BudgetDocs, PriorDocs;
        public string Entity, EntityName, ReleaseStatus;
    }

    /// <summary>Step bar for a page that knows a release and/or a run.</summary>
    public static string StepBar(int active, int releaseId, int runId)
    {
        try { return Render(active, Resolve(releaseId, runId, null, 0)); }
        catch (Exception) { return ""; }
    }

    /// <summary>Step bar for a page that knows only an entity and year (Annual setup).</summary>
    public static string StepBarForEntity(int active, string entityCode, int financialYear)
    {
        try { return Render(active, Resolve(0, 0, entityCode, financialYear)); }
        catch (Exception) { return ""; }
    }

    /// <summary>Step bar for a page whose run or release is in the query string.</summary>
    public static string StepBarFromRequest(int active)
    {
        int run, release;
        HttpRequest request = HttpContext.Current == null ? null : HttpContext.Current.Request;
        Int32.TryParse(request == null ? null : request.QueryString["run"], out run);
        Int32.TryParse(request == null ? null : request.QueryString["release"], out release);
        return StepBar(active, release, run);
    }

    private static Context Resolve(int releaseId, int runId, string entity, int year)
    {
        var c = new Context();
        if (releaseId <= 0 && runId > 0)
            releaseId = IntScalar("SELECT ConfigurationReleaseId FROM dbo.tblNORM_CalculationRun WHERE CalculationRunId=@run AND IsDeactivated=0", "@run", runId);
        if (releaseId <= 0 && !String.IsNullOrEmpty(entity) && year > 0)
            releaseId = IntScalar("SELECT TOP 1 ConfigurationReleaseId FROM dbo.tblNORM_ConfigurationRelease WHERE EntityCode=@e AND FinancialYear=" +
                year.ToString(CultureInfo.InvariantCulture) + " AND IsDeactivated=0 ORDER BY CASE StatusCode WHEN 'Draft' THEN 0 ELSE 1 END, ConfigurationReleaseId DESC", "@e", entity);
        if (releaseId <= 0 && String.IsNullOrEmpty(entity)) releaseId = LatestDraftRelease();
        c.ReleaseId = releaseId;
        if (releaseId > 0)
        {
            DataTable r = NORMHelper.Query("SELECT c.EntityCode,c.FinancialYear,c.StatusCode,e.EntityName FROM dbo.tblNORM_ConfigurationRelease c " +
                "LEFT JOIN dbo.tblNORM_ReportingEntity e ON e.EntityCode=c.EntityCode AND e.FinancialYear=c.FinancialYear AND e.IsDeactivated=0 " +
                "WHERE c.ConfigurationReleaseId=@r", NORMHelper.P("@r", releaseId));
            if (r.Rows.Count > 0)
            {
                entity = NORMHelper.Str(r.Rows[0], "EntityCode");
                year = NORMHelper.Int(r.Rows[0], "FinancialYear");
                c.ReleaseStatus = NORMHelper.Str(r.Rows[0], "StatusCode");
                c.EntityName = NORMHelper.Str(r.Rows[0], "EntityName");
            }
            if (runId <= 0) runId = LatestRun(releaseId);
            c.Drafts = DraftBlocks(releaseId);
        }
        c.RunId = runId; c.Entity = entity; c.Year = year;
        if (!String.IsNullOrEmpty(entity) && year > 0)
        {
            c.Imports = IntScalar("SELECT COUNT(*) FROM dbo.tblNORM_Import i WHERE i.EntityCode=@e AND i.FinancialYear=" + year.ToString(CultureInfo.InvariantCulture) +
                " AND i.IsDeactivated=0 AND i.IsTestBreak=0 AND i.ParentImportId IS NULL AND i.StatusCode IN ('Imported','Calculated')", "@e", entity);
            if (NORMStartOfYearSetup.IsInstalled())
            {
                DataTable docs = NORMHelper.Query("SELECT d.DocumentTypeCode, COUNT(*) N FROM dbo.tblNORM_YearSetup y " +
                    "JOIN dbo.tblNORM_YearSetupDocument d ON d.YearSetupId=y.YearSetupId AND d.IsDeactivated=0 AND d.ExtractedFigureCount>0 " +
                    "WHERE y.EntityCode=@e AND y.CurrentFinancialYear=@y AND y.IsDeactivated=0 GROUP BY d.DocumentTypeCode",
                    NORMHelper.P("@e", entity), NORMHelper.P("@y", year));
                foreach (DataRow d in docs.Rows)
                {
                    if (NORMHelper.Str(d, "DocumentTypeCode") == NORMStartOfYearSetup.BudgetDocumentType) c.BudgetDocs = NORMHelper.Int(d, "N");
                    if (NORMHelper.Str(d, "DocumentTypeCode") == NORMStartOfYearSetup.PriorDocumentType) c.PriorDocs = NORMHelper.Int(d, "N");
                }
            }
        }
        return c;
    }

    private static void Plan(Context c, out string[] urls, out bool[] done, out string[] badges)
    {
        string release = c.ReleaseId.ToString(CultureInfo.InvariantCulture);
        string run = c.RunId.ToString(CultureInfo.InvariantCulture);
        urls = new string[8];
        urls[Setup] = String.IsNullOrEmpty(c.Entity) ? "NORM_YearSetup.aspx" : "NORM_YearSetup.aspx?entity=" + HttpUtility.UrlEncode(c.Entity);
        urls[Import] = "NORM_Import.aspx";
        urls[Mapping] = c.ReleaseId > 0 ? "NORM_Mapping.aspx?release=" + release + (c.RunId > 0 ? "&run=" + run : "") : "NORM_Mapping.aspx";
        urls[Calculate] = urls[Mapping] + "#norm-calculate";
        urls[Notes] = c.RunId > 0 ? "NORM_Reporting.aspx?narratives=1&run=" + run : c.ReleaseId > 0 ? "NORM_Reporting.aspx?narratives=1&release=" + release : null;
        urls[Review] = c.RunId > 0 ? "NORM_ReportingReview.aspx?run=" + run : null;
        urls[Statements] = c.RunId > 0 ? "NORM_Statements.aspx?run=" + run : "NORM_Statements.aspx";

        done = new bool[8];
        badges = new string[8];
        done[Setup] = c.BudgetDocs > 0;
        if (!done[Setup] && !String.IsNullOrEmpty(c.Entity)) badges[Setup] = "Budget missing";
        done[Import] = c.Imports > 0;
        done[Mapping] = c.RunId > 0;
        done[Calculate] = c.RunId > 0;
        done[Notes] = c.RunId > 0 && c.Drafts == 0;
        if (c.Drafts > 0) badges[Notes] = c.Drafts.ToString(CultureInfo.InvariantCulture) + " to review";
        done[Review] = c.ReleaseStatus == "Approved";

    }

    private static string Render(int active, Context c)
    {
        string[] urls; bool[] done; string[] badges;
        Plan(c, out urls, out done, out badges);
        var html = new StringBuilder("<nav class=\"norm-flow\" aria-label=\"Preparation steps\">");
        if (!String.IsNullOrEmpty(c.Entity))
            html.Append("<div class=\"norm-flow-context\"><strong>").Append(Enc(String.IsNullOrEmpty(c.EntityName) ? c.Entity : c.EntityName))
                .Append("</strong><span>FY").Append(c.Year.ToString(CultureInfo.InvariantCulture)).Append("</span>")
                .Append(c.ReleaseStatus == "Approved" ? "<span class=\"norm-flow-approved\">Mapping approved</span>" : c.ReleaseStatus == "Draft" ? "<span>Mapping in draft</span>" : "")
                .Append(PassportSpan(c.Entity, c.EntityName)).Append("<a href=\"NORM_Workspace.aspx\">Change entity</a></div>");
        html.Append("<ol>");
        for (int i = 1; i <= 7; i++) Step(html, active, i, urls[i], done[i], badges[i]);
        html.Append("</ol>");

        int next = 0;
        if (active >= 1 && active < 7) next = active + 1;
        else if (active == 0) { for (int i = 1; i <= 7 && next == 0; i++) if (!done[i]) next = i; }
        if (next > 0 && urls[next] != null)
            html.Append("<a class=\"norm-flow-go\" href=\"").Append(HttpUtility.HtmlAttributeEncode(urls[next])).Append("\">Next: ")
                .Append(Enc(Titles[next])).Append(" <span aria-hidden=\"true\">&rarr;</span></a>");
        return html.Append("</nav>").ToString();
    }

    /// <summary>Home-page checklist: one card per step with its status and the action to take.</summary>
    public static string HomeChecklist(int releaseId, int runId)
    {
        try
        {
            Context c = Resolve(releaseId, runId, null, 0);
            string[] urls; bool[] done; string[] badges;
            Plan(c, out urls, out done, out badges);
            string[] status = new string[8];
            string[] action = new string[8];
            status[Setup] = c.BudgetDocs > 0 ? "Budget loaded" + (c.PriorDocs > 0 ? " and prior-year statements loaded" : "; prior-year statements optional")
                : "Load the Portfolio Budget Statements so the Budget column is complete";
            action[Setup] = c.BudgetDocs > 0 ? "Review set-up" : "Load budget";
            status[Import] = c.Imports > 0 ? c.Imports.ToString(CultureInfo.InvariantCulture) + " trial balance file(s) accepted for FY" + c.Year.ToString(CultureInfo.InvariantCulture)
                : "No trial balance accepted for this year yet";
            action[Import] = c.Imports > 0 ? "Load a corrected file" : "Import trial balance";
            status[Mapping] = c.ReleaseStatus == "Approved" ? "Mapping approved" : c.ReleaseId > 0 ? "Mapping in draft: fix unmapped or wrongly mapped accounts" : "No mapping set up for this entity";
            action[Mapping] = "Open mapping";
            status[Calculate] = c.RunId > 0 ? "Draft statements calculated" : "Not calculated yet";
            action[Calculate] = c.RunId > 0 ? "Recalculate" : "Calculate draft";
            status[Notes] = c.Drafts > 0 ? c.Drafts.ToString(CultureInfo.InvariantCulture) + " wording block(s) still marked draft" : c.RunId > 0 ? "All wording reviewed" : "Available once a draft is calculated";
            action[Notes] = "Open notes and inputs";
            status[Review] = c.ReleaseStatus == "Approved" ? "Approved" : "Not yet approved";
            action[Review] = "Open review";
            status[Statements] = c.RunId > 0 ? "Draft statements ready to view and print" : "Available once a draft is calculated";
            action[Statements] = "Open statements";

            int next = 0;
            for (int i = 1; i <= 7 && next == 0; i++) if (!done[i]) next = i;
            var html = new StringBuilder("<section class=\"norm-home-steps\"><header><div><span class=\"norm-kicker\">Your progress</span><h2>")
                .Append(Enc(String.IsNullOrEmpty(c.EntityName) ? (c.Entity ?? "Choose an entity") : c.EntityName))
                .Append(c.Year > 0 ? " \u00b7 FY" + c.Year.ToString(CultureInfo.InvariantCulture) : "").Append("</h2></div>")
                .Append("<p>Work through the steps in order. Each card shows where you are and what to do next.</p></header><ol>");
            for (int i = 1; i <= 7; i++)
            {
                string state = done[i] ? "done" : i == next ? "current" : "next";
                html.Append("<li class=\"norm-home-step norm-home-").Append(state).Append("\"><b>")
                    .Append(done[i] ? "&#10003;" : i.ToString(CultureInfo.InvariantCulture)).Append("</b><div><strong>").Append(Enc(Titles[i]))
                    .Append("</strong><span>").Append(Enc(status[i])).Append("</span></div>");
                if (urls[i] != null)
                    html.Append("<a class=\"norm-button").Append(i == next ? " norm-button-dark" : "").Append("\" href=\"")
                        .Append(HttpUtility.HtmlAttributeEncode(urls[i])).Append("\">").Append(Enc(action[i])).Append("</a>");
                html.Append("</li>");
            }
            return html.Append("</ol></section>").ToString();
        }
        catch (Exception) { return ""; }
    }

    private static string PassportSpan(string entity, string name)
    {
        try
        {
            NORMEntityProfile.Profile p = NORMEntityProfile.Load(entity, name);
            string passport = NORMEntityProfile.Passport(p);
            if (passport.Length == 0) return "<span class=\"norm-flow-passport norm-flow-passport-todo\">Reporting profile not set</span>";
            return "<span class=\"norm-flow-passport" + (p.Saved ? "" : " norm-flow-passport-todo") + "\" title=\"" + (p.Saved ? "Confirmed reporting profile" : "Proposed reporting profile, not yet confirmed") + "\">" + Enc(passport) + "</span>";
        }
        catch (Exception) { return ""; }
    }

    private static void Step(StringBuilder html, int active, int number, string url, bool done, string badge)
    {
        string state = number == active ? "current" : done ? "done" : "next";
        html.Append("<li class=\"norm-flow-").Append(state).Append("\">");
        string inner = "<b>" + (done && number != active ? "&#10003;" : number.ToString(CultureInfo.InvariantCulture)) + "</b><span><strong>" + Enc(Titles[number]) +
            "</strong><small>" + Enc(Hints[number]) + "</small></span>" + (badge == null ? "" : "<em>" + Enc(badge) + "</em>");
        if (url == null || number == active)
            html.Append("<span class=\"norm-flow-step\"").Append(number == active ? " aria-current=\"step\"" : "").Append(">").Append(inner).Append("</span>");
        else
            html.Append("<a class=\"norm-flow-step\" href=\"").Append(HttpUtility.HtmlAttributeEncode(url)).Append("\">").Append(inner).Append("</a>");
        html.Append("</li>");
    }

    private static string Enc(string value) { return HttpUtility.HtmlEncode(value ?? ""); }

    private static int IntScalar(string sql, string name, object value)
    {
        object result = NORMHelper.Scalar(sql, NORMHelper.P(name, value));
        return result == null || result == DBNull.Value ? 0 : Convert.ToInt32(result, CultureInfo.InvariantCulture);
    }

    /// <summary>Entity of the most recent draft the user can prepare, used to preselect pickers.</summary>
    public static string CurrentEntity()
    {
        try
        {
            int release = LatestDraftRelease();
            if (release <= 0) return null;
            object value = NORMHelper.Scalar("SELECT EntityCode FROM dbo.tblNORM_ConfigurationRelease WHERE ConfigurationReleaseId=@r", NORMHelper.P("@r", release));
            return value == null || value == DBNull.Value ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
        }
        catch (Exception) { return null; }
    }

    private static int LatestDraftRelease()
    {
        DataTable rows = NORMHelper.Query("SELECT ConfigurationReleaseId,EntityCode FROM dbo.tblNORM_ConfigurationRelease " +
            "WHERE IsDeactivated=0 AND StatusCode='Draft' ORDER BY FinancialYear DESC,ConfigurationReleaseId DESC");
        foreach (DataRow row in rows.Rows)
            if (NORMHelper.CanPrepareEntity(NORMHelper.Str(row, "EntityCode"))) return NORMHelper.Int(row, "ConfigurationReleaseId");
        return 0;
    }

    private static int LatestRun(int releaseId)
    {
        object value = NORMHelper.Scalar("SELECT MAX(r.CalculationRunId) FROM dbo.tblNORM_CalculationRun r " +
            "JOIN dbo.tblNORM_ConfigurationRelease c ON c.ConfigurationReleaseId=r.ConfigurationReleaseId " +
            "WHERE r.ConfigurationReleaseId=@release AND r.StatusCode='Complete' AND r.IsDeactivated=0 AND " + NORMHelper.AccessibleStatementRunPredicate,
            NORMHelper.P("@release", releaseId));
        return value == null || value == DBNull.Value ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private static int DraftBlocks(int releaseId)
    {
        if (!NORMNarrativeBlocks.Installed()) return 0;
        return IntScalar("SELECT COUNT(*) FROM dbo.tblNORM_NarrativeBlock WHERE ConfigurationReleaseId=@release AND StatusCode='Draft'", "@release", releaseId);
    }
}
