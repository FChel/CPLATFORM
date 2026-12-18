using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Text;
using System.Web;

namespace CPlatform.NORM
{
    public partial class NORM_Workspace : NORMBasePage
    {
        protected string SummaryHtml = "";
        protected string RunsHtml = "";
        protected string ReleasesHtml = "";
        protected string ControlStatusHtml = "";
        protected string NextStepsHtml = "";
        protected string LatestStatementsUrl = "";
        protected string LatestMappingUrl = "";
        protected string LatestActivityHtml = "";
        protected string AuditTrailHtml = "";

        protected int ActiveRun, ActiveRelease;
        protected bool Draft;
        protected string Options = "";
        protected string RunQuery { get { return ActiveRun > 0 ? "?run=" + ActiveRun : ""; } }
        protected string MappingUrl { get { return "NORM_Mapping.aspx?release=" + ActiveRelease + "&amp;run=" + ActiveRun + (Draft ? "&amp;reconcile=soci" : ""); } }
        protected string ReportingUrl { get { return Draft ? "NORM_Reporting.aspx" + RunQuery + "&amp;evidence=1" : "NORM_Reporting.aspx" + RunQuery; } }

        private void SelectRun()
        {
            string requested = Request.QueryString["run"];
            // Explicit run links win, including links opened in another tab.
            string key = "NORM.ActiveRun." + NORMHelper.CurrentUserId();
            int id = requested == null && Session[key] is int ? (int)Session[key] : 0;
            if (requested != null && (!Int32.TryParse(requested, out id) || id <= 0))
                throw new HttpException(403, "Select a current reporting configuration.");
            var runs = NORMHelper.Query(
                "SELECT r.CalculationRunId,c.ConfigurationReleaseId,c.VersionCode,c.StatusCode,i.EntityCode,i.FinancialYear," +
                "(SELECT CASE WHEN COUNT(DISTINCT t.ReportingStream)=1 THEN MAX(t.ReportingStream) ELSE 'Combined' END " +
                "FROM dbo.tblNORM_TrialBalanceRow t WHERE t.ImportId=i.ImportId AND t.IsDeactivated=0) AS StreamName " +
                "FROM dbo.tblNORM_CalculationRun r JOIN dbo.tblNORM_Import i ON i.ImportId=r.ImportId " +
                "JOIN dbo.tblNORM_ConfigurationRelease c ON c.ConfigurationReleaseId=r.ConfigurationReleaseId " +
                "WHERE r.StatusCode='Complete' AND r.IsDeactivated=0 AND i.IsDeactivated=0 AND c.IsDeactivated=0 AND i.IsTestBreak=0 AND " +
                NORMHelper.AccessibleStatementRunPredicate + " ORDER BY r.CalculationRunId DESC");
            var options = new StringBuilder();
            foreach (DataRow row in runs.Rows)
            {
                string entity = NORMHelper.Str(row, "EntityCode");
                if (!NORMHelper.CanPrepareEntity(entity)) continue;
                int run = NORMHelper.Int(row, "CalculationRunId");
                if (run == id)
                {
                    ActiveRun = run;
                    ActiveRelease = NORMHelper.Int(row, "ConfigurationReleaseId");
                    Draft = NORMDisclosureEvidence.FindNihracsDraftStatementRun(run) == run;
                }
                options.Append("<option value='").Append(run).Append(run == id ? "' selected>" : "'>")
                    .Append(Enc(entity + " FY" + row["FinancialYear"] + " \u00B7 " + row["StreamName"] + " \u00B7 " +
                        row["VersionCode"] + " " + row["StatusCode"] + " \u00B7 Run " + run)).Append("</option>");
            }
            Options = options.ToString();
            if (ActiveRun > 0) Session[key] = ActiveRun;
            else Session.Remove(key);
            if (requested != null && ActiveRun == 0) throw new HttpException(403, "This run is unavailable. Select a current reporting configuration.");
        }

        protected void Page_Load(object sender, EventArgs e)
        {
            SelectRun();
            if (ActiveRun > 0)
            {
                string url = "NORM_Statements.aspx?run=" + ActiveRun.ToString(CultureInfo.InvariantCulture) + (Draft ? "&reconcile=soci" : "");
                if (Request.QueryString["open"] == "statements" && Request.QueryString["run"] != null)
                {
                    Response.Redirect(url, false);
                    Context.ApplicationInstance.CompleteRequest();
                    return;
                }
                LatestStatementsUrl = Enc(url);
                BuildSummary();
            }
            BuildRuns();
            BuildReleases();
        }

        private void BuildSummary()
        {
            DataTable table = NORMHelper.Query(
                "SELECT TOP 1 r.CalculationRunId,i.ImportId,i.[RowCount] AS [RowCount],i.NetBalance,i.IsTestBreak,c.VersionCode," +
                "r.CompletedUtc," +
                "SUM(CASE WHEN v.ResultCode = 'Pass' THEN 1 ELSE 0 END) AS Passed," +
                "SUM(CASE WHEN v.ResultCode = 'Fail' THEN 1 ELSE 0 END) AS Failed,COUNT(v.ValidationResultId) AS Checks " +
                "FROM dbo.tblNORM_CalculationRun r INNER JOIN dbo.tblNORM_Import i ON i.ImportId = r.ImportId " +
                "INNER JOIN dbo.tblNORM_ConfigurationRelease c ON c.ConfigurationReleaseId = r.ConfigurationReleaseId " +
                "LEFT JOIN dbo.tblNORM_ValidationResult v ON v.CalculationRunId = r.CalculationRunId " +
                "WHERE r.StatusCode = 'Complete' AND r.IsDeactivated = 0 AND i.IsDeactivated = 0 AND i.IsTestBreak = 0 AND " +
                NORMHelper.AccessibleStatementRunPredicate + " AND r.CalculationRunId=@active " +
                "GROUP BY r.CalculationRunId,i.ImportId,i.[RowCount],i.NetBalance,i.IsTestBreak,c.VersionCode,r.CompletedUtc " +
                "ORDER BY r.CalculationRunId DESC", NORMHelper.P("@active", ActiveRun));
            StringBuilder html = new StringBuilder();
            if (table.Rows.Count == 0)
            {
                throw new HttpException(403, "The run changed. Select a current reporting configuration.");
            }
            else
            {
                DataRow row = table.Rows[0];
                int runId = NORMHelper.Int(row, "CalculationRunId");
                int failed = NORMHelper.Int(row, "Failed");
                int warnings = NORMHelper.Int(row, "Checks") - NORMHelper.Int(row, "Passed") - failed;
                LatestMappingUrl = "NORM_MappingExport.ashx?run=" + runId.ToString(CultureInfo.InvariantCulture);
                string state = failed > 0 ? "fail" : (warnings > 0 ? "warn" : "pass");
                string heading = failed > 0 ? "Selected run needs attention" : "Selected run is ready for review";
                string detail = failed > 0
                    ? failed.ToString(CultureInfo.InvariantCulture) + " blocking check" + (failed == 1 ? " requires" : "s require") + " attention before accounting sign-off."
                    : (warnings > 0 ? warnings.ToString(CultureInfo.InvariantCulture) + " warning" + (warnings == 1 ? " is" : "s are") + " recorded; no blocking failures." : "All assurance checks passed; open the statements for review.");
                if(Draft)
                {
                    state="warn";
                    heading="Draft financial statements";
                    detail="Open Assurance for outstanding actions, judgements and approval evidence.";
                }
                ControlStatusHtml = "<div class=\"norm-control-status norm-control-status-" + state + "\"><span class=\"norm-status " + state + "\"></span><div><span class=\"norm-kicker\">Selected run \u00B7 " + Enc(NORMHelper.Canberra(row["CompletedUtc"])) + "</span><h2>" + heading + "</h2><p>Run " + runId.ToString(CultureInfo.InvariantCulture) + " \u00B7 " + detail + "</p></div><a class=\"norm-button norm-button-small\" href=\"" + LatestStatementsUrl + "\">Review run</a></div>";
                NextStepsHtml = Draft ? "<a class=\"norm-button\" href=\""+LatestStatementsUrl+"&amp;assurance=1\">Check draft assurance</a>" : BuildNextSteps(runId, failed, warnings);
                html.Append(Card("Selected run", "Run " + NORMHelper.Int(row, "CalculationRunId").ToString(),
                    "Import " + NORMHelper.Int(row, "ImportId").ToString() + " completed " + Enc(NORMHelper.Canberra(row["CompletedUtc"]))));
                html.Append(Card("Source rows", NORMHelper.Int(row, "RowCount").ToString("N0"),
                    "Net balance $" + NORMHelper.Dec(row, "NetBalance").ToString("N2")));
                html.Append(Card(Draft?"Raw calculation checks":"Assurance", NORMHelper.Int(row, "Passed").ToString() + " of " + NORMHelper.Int(row, "Checks").ToString() + " pass",
                    Draft ? "See statement assurance for the current assessment." : NORMHelper.Int(row, "Failed") == 0 ? "No blocking failures recorded." : NORMHelper.Int(row, "Failed").ToString() + " checks require attention."));
                html.Append(Card("Configuration", Enc(NORMHelper.Str(row, "VersionCode")), "Selected reporting configuration."));
                BuildLatestActivity(runId, NORMHelper.Int(row, "ImportId"));
                BuildAuditTrail(runId);
            }
            SummaryHtml = html.ToString();
        }

        private void BuildLatestActivity(int runId, int importId)
        {
            LatestActivityHtml = "<p>Review each accepted population's source versions, structural changes and signed balance movements.</p>" +
                "<a class=\"norm-button\" href=\"NORM_SourceHistory.aspx?import=" + importId.ToString(CultureInfo.InvariantCulture) +
                "\">Review this import's source history</a> <a href=\"NORM_SourceHistory.aspx\">Select another population, including sources without a calculation</a>";
        }
        private void BuildAuditTrail(int runId)
        {
            DataTable table = NORMHelper.Query("SELECT TOP 8 EventCode,DetailText,PerformedBy,PerformedUtc FROM dbo.tblNORM_AuditEvent " +
                "WHERE (EntityType='CalculationRun' AND EntityId=@run) ORDER BY AuditEventId DESC", NORMHelper.P("@run", runId.ToString(CultureInfo.InvariantCulture)));
            StringBuilder html = new StringBuilder("<div class=\"norm-audit-list\">");
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow row = table.Rows[i];
                string detail=NORMHelper.Str(row,"DetailText");
                if(NORMHelper.Str(row,"EventCode")=="IMMATERIAL_DIFFERENCE" && detail.IndexOf(' ')>0)
                    detail=detail.Substring(detail.IndexOf(' ')+1);
                html.Append("<article><i></i><div><strong>").Append(Enc(NORMHelper.Str(row, "EventCode").Replace("_", " "))).Append("</strong><span>")
                    .Append(Enc(detail)).Append("</span><small>").Append(Enc(NORMHelper.Str(row, "PerformedBy"))).Append(" \u00B7 ")
                    .Append(Enc(NORMHelper.Canberra(row["PerformedUtc"]))).Append("</small></div></article>");
            }
            html.Append("</div>");
            AuditTrailHtml = html.ToString();
        }


        private string BuildNextSteps(int runId, int failed, int warnings)
        {
            StringBuilder html = new StringBuilder();
            html.Append("<div class=\"norm-panel-head\"><div><span class=\"norm-kicker\">What to do next</span><h2>Recommended actions</h2></div></div><div class=\"norm-next-list\">");
            if (failed > 0)
            {
                html.Append("<a class=\"norm-next-step norm-next-step-priority\" href=\"NORM_Statements.aspx?run=").Append(runId).Append("\"><b>1</b><span><strong>Resolve blocking checks</strong><small>").Append(failed).Append(" blocking item").Append(failed == 1 ? " needs" : "s need").Append(" accounting review.</small></span><em>Open &rarr;</em></a>");
            }
            else
            {
                html.Append("<a class=\"norm-next-step\" href=\"NORM_Statements.aspx?run=").Append(runId).Append("\"><b>1</b><span><strong>Review the statements</strong><small>").Append(warnings > 0 ? "Review the warnings alongside the financial statements." : "Open the controlled statement output and review the figures.").Append("</small></span><em>Open &rarr;</em></a>");
            }
            html.Append("<a class=\"norm-next-step\" href=\"NORM_Statements.aspx?run=").Append(runId).Append("\"><b>2</b><span><strong>Trace a figure to source</strong><small>Select any statement amount to see its mapped accounts and retained source rows.</small></span><em>Trace &rarr;</em></a>");
            html.Append("<a class=\"norm-next-step\" href=\"NORM_Import.aspx\"><b>3</b><span><strong>Load the next trial balance</strong><small>Start a new controlled run when the next source file is ready.</small></span><em>Load &rarr;</em></a>");
            html.Append("</div>");
            return html.ToString();
        }

        private void BuildRuns()
        {
            DataTable table = NORMHelper.Query(
                "SELECT TOP 30 i.EntityCode,r.CalculationRunId,r.StatusCode,r.CompletedUtc,r.StartedBy,r.FailureDetail,i.ImportId,i.SourceFileName," +
                "i.SourceType,i.[RowCount] AS [RowCount],i.NetBalance,i.IsTestBreak,c.VersionCode," +
                "SUM(CASE WHEN v.ResultCode = 'Fail' THEN 1 ELSE 0 END) AS Failed," +
                "SUM(CASE WHEN v.ResultCode = 'Warning' THEN 1 ELSE 0 END) AS Warnings " +
                "FROM dbo.tblNORM_CalculationRun r INNER JOIN dbo.tblNORM_Import i ON i.ImportId = r.ImportId " +
                "INNER JOIN dbo.tblNORM_ConfigurationRelease c ON c.ConfigurationReleaseId = r.ConfigurationReleaseId " +
                "LEFT JOIN dbo.tblNORM_ValidationResult v ON v.CalculationRunId = r.CalculationRunId " +
                "WHERE r.IsDeactivated = 0 AND i.IsDeactivated = 0 AND " + NORMHelper.StandardRunPredicate + " " +
                "GROUP BY i.EntityCode,r.CalculationRunId,r.StatusCode,r.CompletedUtc,r.StartedBy,r.FailureDetail,i.ImportId,i.SourceFileName,i.SourceType," +
                "i.[RowCount],i.NetBalance,i.IsTestBreak,c.VersionCode ORDER BY r.CalculationRunId DESC");
            if (table.Rows.Count == 0) { RunsHtml = "<div class=\"norm-empty\">No calculation runs yet.</div>"; return; }
            StringBuilder html = new StringBuilder("<div class=\"norm-run-list\">");
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow row = table.Rows[i];
                if(!NORMHelper.CanPrepareEntity(NORMHelper.Str(row,"EntityCode"))) continue;
                bool test = Convert.ToBoolean(row["IsTestBreak"]);
                string runStatus = NORMHelper.Str(row, "StatusCode");
                bool complete = String.Equals(runStatus, "Complete", StringComparison.OrdinalIgnoreCase);
                int failed = NORMHelper.Int(row, "Failed");
                int warnings = NORMHelper.Int(row, "Warnings");
                string state = !complete || failed > 0 ? "fail" : (warnings > 0 ? "warn" : "pass");
                if (complete)
                {
                    html.Append("<a class=\"norm-run-row\" href=\"NORM_Statements.aspx?run=")
                        .Append(NORMHelper.Int(row, "CalculationRunId")).Append("\">");
                }
                else { html.Append("<div class=\"norm-run-row norm-run-row-static\">"); }
                html.Append("<span class=\"norm-status ").Append(state).Append("\"></span><span><strong>")
                    .Append(test ? "Test break" : Enc(NORMHelper.Str(row, "SourceFileName"))).Append("</strong><small>Import ")
                    .Append(NORMHelper.Int(row, "ImportId")).Append(" \u00B7 ").Append(NORMHelper.Int(row, "RowCount").ToString("N0"))
                    .Append(" rows \u00B7 ").Append(Enc(NORMHelper.Str(row, "VersionCode"))).Append("</small>");
                if (!complete && !String.IsNullOrWhiteSpace(NORMHelper.Str(row, "FailureDetail")))
                {
                    html.Append("<small class=\"norm-run-error\">").Append(Enc(NORMErrorHandling.StoredCalculationFailure(NORMHelper.Str(row, "FailureDetail")))).Append("</small>");
                }
                html.Append("</span><span class=\"norm-run-result\">")
                    .Append(!complete ? Enc(runStatus) : (failed > 0 ? failed.ToString() + " raw failures" : (warnings > 0 ? warnings.ToString() + " warnings" : "All pass")))
                    .Append("<small>Run ").Append(NORMHelper.Int(row, "CalculationRunId")).Append("</small></span>")
                    .Append(complete ? "</a>" : "</div>");
            }
            html.Append("</div>");
            RunsHtml = html.ToString();
        }

        private void BuildReleases()
        {
            DataTable table = NORMHelper.Query(
                "SELECT c.ConfigurationReleaseId,c.FinancialYear,c.EntityCode,c.VersionCode,c.ReleaseLabel,c.StatusCode,c.ApprovedBy,c.ApprovedUtc," +
                "(SELECT COUNT(*) FROM dbo.tblNORM_AccountMap m WHERE m.ConfigurationReleaseId = c.ConfigurationReleaseId AND m.IsDeactivated = 0) AS MappingCount," +
                "(SELECT COUNT(*) FROM dbo.tblNORM_StatementLine s WHERE s.ConfigurationReleaseId = c.ConfigurationReleaseId AND s.IsDeactivated = 0) AS LineCount " +
                "FROM dbo.tblNORM_ConfigurationRelease c WHERE c.IsDeactivated = 0 ORDER BY c.FinancialYear DESC,c.EntityCode,c.VersionCode DESC");
            if (table.Rows.Count == 0) { ReleasesHtml = "<div class=\"norm-empty\">No configuration releases installed.</div>"; return; }
            StringBuilder html = new StringBuilder("<div class=\"norm-release-list\">");
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow row = table.Rows[i];
                if(!NORMHelper.CanPrepareEntity(NORMHelper.Str(row,"EntityCode"))) continue;
                html.Append("<article><div><span class=\"norm-chip\">").Append(Enc(NORMHelper.Str(row, "StatusCode"))).Append("</span><strong>FY")
                    .Append(NORMHelper.Int(row, "FinancialYear")).Append(" ").Append(Enc(NORMHelper.Str(row, "EntityCode"))).Append(" ")
                    .Append(Enc(NORMHelper.Str(row, "VersionCode"))).Append("</strong></div><p>").Append(Enc(NORMHelper.Str(row,"EntityCode")+" annual reporting FY"+row["FinancialYear"]))
                    .Append("</p><small>").Append(NORMHelper.Int(row, "MappingCount").ToString("N0")).Append(" account mappings \u00B7 ")
                    .Append(NORMHelper.Int(row, "LineCount").ToString("N0")).Append(" statement template rows</small></article>");
            }
            html.Append("</div>");
            ReleasesHtml = html.ToString();
        }

        private string Card(string label, string value, string detail)
        {
            return "<article class=\"norm-summary-card\"><span>" + Enc(label) + "</span><strong>" + Enc(value) + "</strong><small>" + Enc(detail) + "</small></article>";
        }

        private string Enc(string value) { return HttpUtility.HtmlEncode(value ?? ""); }
    }
}
