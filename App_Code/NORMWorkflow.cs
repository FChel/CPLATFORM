using System;
using System.Data;
using System.Globalization;
using System.Text;
using System.Web;

/// <summary>Shared preparation step bar: Import, Mapping, Notes and policies, Statements.</summary>
public static class NORMWorkflow
{
    public const int Import = 1, Mapping = 2, Notes = 3, Statements = 4;

    public static string StepBar(int active, int releaseId, int runId)
    {
        try
        {
            if (releaseId <= 0 && runId > 0)
            {
                object value = NORMHelper.Scalar("SELECT ConfigurationReleaseId FROM dbo.tblNORM_CalculationRun WHERE CalculationRunId=@run AND IsDeactivated=0",
                    NORMHelper.P("@run", runId));
                releaseId = value == null || value == DBNull.Value ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
            if (releaseId <= 0) releaseId = LatestDraftRelease();
            if (runId <= 0 && releaseId > 0) runId = LatestRun(releaseId);

            string release = releaseId.ToString(CultureInfo.InvariantCulture);
            string run = runId.ToString(CultureInfo.InvariantCulture);
            int drafts = releaseId > 0 ? DraftBlocks(releaseId) : 0;

            var html = new StringBuilder("<nav class=\"norm-flow\" aria-label=\"Preparation steps\"><ol>");
            Step(html, active, Import, "Import trial balance", "Load and check the year's TB", "NORM_Import.aspx", null);
            Step(html, active, Mapping, "Map and calculate", "Map accounts, then calculate",
                releaseId > 0 ? "NORM_Mapping.aspx?release=" + release + (runId > 0 ? "&run=" + run : "") : "NORM_Mapping.aspx", null);
            Step(html, active, Notes, "Notes and policies", "Disclosure and policy wording",
                runId > 0 ? "NORM_Reporting.aspx?narratives=1&run=" + run
                    : releaseId > 0 ? "NORM_Reporting.aspx?narratives=1&release=" + release : null,
                drafts > 0 ? drafts.ToString(CultureInfo.InvariantCulture) + " to review" : null);
            Step(html, active, Statements, "Statements and review", "Check, print and export",
                runId > 0 ? "NORM_Statements.aspx?run=" + run : "NORM_Statements.aspx", null);
            return html.Append("</ol></nav>").ToString();
        }
        catch (Exception)
        {
            return ""; // the step bar is navigation only; never block a page
        }
    }

    private static void Step(StringBuilder html, int active, int number, string title, string hint, string url, string badge)
    {
        string state = number == active ? "current" : number < active ? "done" : "next";
        html.Append("<li class=\"norm-flow-").Append(state).Append("\">");
        string inner = "<b>" + number.ToString(CultureInfo.InvariantCulture) + "</b><span><strong>" + HttpUtility.HtmlEncode(title) +
            "</strong><small>" + HttpUtility.HtmlEncode(hint) + "</small></span>" +
            (badge == null ? "" : "<em>" + HttpUtility.HtmlEncode(badge) + "</em>");
        if (url == null || number == active)
            html.Append("<span class=\"norm-flow-step\"").Append(number == active ? " aria-current=\"step\"" : "").Append(">").Append(inner).Append("</span>");
        else
            html.Append("<a class=\"norm-flow-step\" href=\"").Append(HttpUtility.HtmlAttributeEncode(url)).Append("\">").Append(inner).Append("</a>");
        html.Append("</li>");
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
        object value = NORMHelper.Scalar("SELECT COUNT(*) FROM dbo.tblNORM_NarrativeBlock WHERE ConfigurationReleaseId=@release AND StatusCode='Draft'",
            NORMHelper.P("@release", releaseId));
        return value == null || value == DBNull.Value ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }
}
