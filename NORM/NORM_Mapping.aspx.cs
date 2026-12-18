using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Web;
using System.Web.UI.WebControls;

namespace CPlatform.NORM
{
    public partial class NORM_Mapping : NORMBasePage
    {
        protected string ReleaseSummaryHtml = "";
        protected string ValidationHtml = "";
        protected string ValidationStatus = "Not run";
        protected string ImpactHtml = "";
        protected string AuditHtml = "";
        protected string EmployeeCategoriesHtml = "";
        protected string CategoryHeading = "Employee benefits categories";
        protected string UnmappedAccountCount = "—";
        protected string UnmappedAccountLabel = "unmapped accounts";
        protected string NarrativeEditorUrl = "";
        protected string EditorHtml = "";
        protected string EditorUnmappedLabel = "";
        private bool keepEditorInput;

        protected string ReturnQuery
        {
            get
            {
                int run;
                if (!Int32.TryParse(Request.QueryString["run"], out run) || run <= 0 || !NORMHelper.CanAccessStatementRun(run)) return "";
                if (Convert.ToInt32(NORMHelper.Scalar("SELECT ConfigurationReleaseId FROM dbo.tblNORM_CalculationRun WHERE CalculationRunId=@run",
                    NORMHelper.P("@run", run))) != CurrentReleaseId) return "";
                return "?run=" + run + (Request.QueryString["reconcile"] == "soci" ? "&amp;reconcile=soci" : "");
            }
        }

        protected int CurrentReleaseId
        {
            get { return ViewState["MappingReleaseId"] == null ? 0 : Convert.ToInt32(ViewState["MappingReleaseId"]); }
            set { ViewState["MappingReleaseId"] = value; }
        }

        protected override void OnInit(EventArgs e)
        {
            base.OnInit(e);
            // Persist the session before signing ViewState for the first postback.
            Session["NORM.Mapping.ViewStateInitialized"] = true;
            ViewStateUserKey = Session.SessionID + "|" + NORMHelper.CurrentUserId();
        }

        protected void Page_Load(object sender, EventArgs e)
        {
            if (!IsPostBack)
            {
                try
                {
                    BindMappingContexts();
                    int requestedRelease;
                    if (Int32.TryParse(Request.QueryString["release"], out requestedRelease) && requestedRelease > 0)
                        CurrentReleaseId = requestedRelease;
                    else if (MappingContextList.Items.Count == 2)
                    {
                        MappingContextList.SelectedIndex = 1;
                        SelectMappingContext();
                    }
                }
                catch (Exception error) { Show("Mapping workbook is not available", NORMErrorHandling.UserMessage(error, System.Web.HttpContext.Current, "Mapping"), false); }
            }
            BindSelectedRelease();
        }

        private void BindMappingContexts()
        {
            DataTable contexts = NORMHelper.Query(
                "SELECT EntityCode,FinancialYear FROM dbo.tblNORM_ReportingEntity WHERE IsDeactivated=0 " +
                "UNION SELECT EntityCode,FinancialYear FROM dbo.tblNORM_ConfigurationRelease " +
                "WHERE IsDeactivated=0 AND StatusCode IN ('Draft','Approved') AND EntityCode IN (SELECT EntityCode FROM dbo.tblNORM_ReportingEntity WHERE IsDeactivated=0) ORDER BY FinancialYear DESC,EntityCode");
            MappingContextList.Items.Add(new ListItem("Choose entity and financial year", ""));
            foreach (DataRow context in contexts.Rows)
            {
                string entity = NORMHelper.Str(context, "EntityCode");
                if (!NORMHelper.CanPrepareEntity(entity)) continue;
                int year = NORMHelper.Int(context, "FinancialYear");
                MappingContextList.Items.Add(new ListItem(entity + " FY" + year.ToString(CultureInfo.InvariantCulture), ContextValue(entity, year)));
            }
        }

        protected void MappingContextList_Changed(object sender, EventArgs e)
        {
            MessagePanel.Visible = false;
            try { SelectMappingContext(); BindSelectedRelease(); }
            catch (Exception error)
            {
                WorkflowPanel.Visible = false;
                BlankWorkbookPanel.Visible = true;
                Show("Mapping workbook is not available", NORMErrorHandling.UserMessage(error, HttpContext.Current, "Mapping"), false);
            }
        }

        private void SelectMappingContext()
        {
            CurrentReleaseId = 0;
            string[] scope = MappingContextList.SelectedValue.Split('|');
            if (scope.Length != 2) return;
            CurrentReleaseId = NORMMappingManagement.GetOrCreateWorkingDraft(scope[0],
                Int32.Parse(scope[1], CultureInfo.InvariantCulture), NORMHelper.CurrentUserId());
        }

        protected void CreateInitialDraftButton_Click(object sender, EventArgs e)
        {
            RunAction(delegate {
                string[] scope = MappingContextList.SelectedValue.Split('|');
                if (scope.Length != 2) return;
                CurrentReleaseId = NORMMappingManagement.CreateInitialDraft(scope[0],
                    Int32.Parse(scope[1], CultureInfo.InvariantCulture), NORMHelper.CurrentUserId());
                Show("Mapping draft ready", "Download the editable workbook for this draft.", true);
                BindSelectedRelease();
            }, "Mapping draft ready", "Download the editable workbook for this draft.");
        }

        private static string ContextValue(string entity, int year)
        { return entity + "|" + year.ToString(CultureInfo.InvariantCulture); }

        protected void ApplyWorkbookButton_Click(object sender, EventArgs e)
        {
            RunAction(delegate {
                if (!MappingFile.HasFile) throw new InvalidOperationException("Choose the completed mapping workbook.");
                int releaseId = RequireReleaseId("The mapping workbook is not ready. Return to the Control Centre and select Import mapping.");
                NORMMappingUploadOutcome result = NORMMappingManagement.ApplyWorkbook(releaseId, MappingFile.FileBytes, MappingFile.FileName, NORMHelper.CurrentUserId());
                WarningsAcknowledged.Checked = false;
                Show("Workbook applied", result.ChangedCount.ToString("N0") + " account mapping(s) were changed. The draft has been revalidated.", true);
                BindSelectedRelease();
            }, "Workbook applied", "The mapping changes and their audit evidence have been saved to the draft.");
        }

        protected void SaveEditorButton_Click(object sender, EventArgs e)
        {
            try
            {
                int releaseId = RequireReleaseId("Select the mapping draft first.");
                var edits = new System.Collections.Generic.List<NORMMappingEditorEdit>();
                int count;
                Int32.TryParse(Request.Form["me_count"], out count);
                for (int i = 0; i < count && i < 5000; i++)
                {
                    string gl = (Request.Form["me_g_" + i] ?? "").Trim();
                    if (gl.Length == 0) continue;
                    string cls = (Request.Form["me_c_" + i] ?? "").Trim(), cash = (Request.Form["me_f_" + i] ?? "").Trim();
                    string original = Request.Form["me_o_" + i] ?? "";
                    if (original == cls + "|" + cash) continue;
                    edits.Add(new NORMMappingEditorEdit { GlCode = gl, Classification = cls, CashFlow = cash, Reason = Request.Form["me_r_" + i] ?? "" });
                }
                NORMMappingUploadOutcome result = NORMMappingEditor.Apply(releaseId, edits, NORMHelper.CurrentUserId());
                WarningsAcknowledged.Checked = false;
                Show("Mapping changes saved", result.ChangedCount.ToString("N0") + " account mapping(s) were changed. The draft has been revalidated. Calculate the draft to see the effect on the statements.", true);
            }
            catch (System.Threading.ThreadAbortException) { throw; }
            catch (NORMMappingEditorException error) { keepEditorInput = true; Show("Mapping changes were not saved", error.Message, false); }
            catch (Exception error) { keepEditorInput = true; Show("Mapping changes were not saved", NORMErrorHandling.UserMessage(error, System.Web.HttpContext.Current, "Mapping"), false); }
            BindSelectedRelease();
        }

        private string RenderEditor(NORMMappingEditorModel model)
        {
            var html = new StringBuilder("<input type=\"hidden\" name=\"me_count\" value=\"" + model.Rows.Count.ToString(CultureInfo.InvariantCulture) + "\" />");
            html.Append("<table><thead><tr><th>G/L account</th><th>Description</th><th class=\"amount\">Balance ($)</th><th>Reporting classification</th><th>Cash-flow classification</th><th>Change reason</th></tr></thead><tbody>");
            for (int i = 0; i < model.Rows.Count; i++)
            {
                NORMMappingEditorRow row = model.Rows[i];
                string index = i.ToString(CultureInfo.InvariantCulture);
                bool posted = keepEditorInput && Request.Form["me_g_" + index] == row.GlCode;
                string cls = posted ? Request.Form["me_c_" + index] ?? "" : row.Classification;
                string cash = posted ? Request.Form["me_f_" + index] ?? "" : row.CashFlow;
                string reason = posted ? Request.Form["me_r_" + index] ?? "" : "";
                html.Append("<tr data-editor-row=\"1\"" + (row.Unmapped ? " class=\"norm-editor-unmapped\" data-unmapped=\"1\"" : "") + ">");
                html.Append("<td><strong>" + Enc(row.GlCode) + "</strong>" + (row.Unmapped ? "<br /><span class=\"norm-editor-flag\">Unmapped</span>" : "") +
                    "<input type=\"hidden\" name=\"me_g_" + index + "\" value=\"" + Enc(row.GlCode) + "\" />" +
                    "<input type=\"hidden\" name=\"me_o_" + index + "\" value=\"" + Enc(row.Classification + "|" + row.CashFlow) + "\" /></td>");
                html.Append("<td>" + Enc(row.Description) + "</td>");
                html.Append("<td class=\"amount\">" + (row.Balance.HasValue ? row.Balance.Value.ToString("N2", CultureInfo.GetCultureInfo("en-AU")) : "") + "</td>");
                html.Append("<td>" + Select("me_c_" + index, model.Classifications, cls, "Reporting classification for G/L " + row.GlCode) + "</td>");
                html.Append("<td>" + Select("me_f_" + index, model.CashFlows, cash, "Cash-flow classification for G/L " + row.GlCode) + "</td>");
                html.Append("<td><input type=\"text\" class=\"norm-input\" name=\"me_r_" + index + "\" maxlength=\"500\" value=\"" + Enc(reason) + "\" aria-label=\"Change reason for G/L " + Enc(row.GlCode) + "\" placeholder=\"Needed if changed\" /></td></tr>");
            }
            return html.Append("</tbody></table>").ToString();
        }

        private static string Select(string name, System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>> options, string selected, string label)
        {
            var html = new StringBuilder("<select class=\"norm-input\" name=\"" + name + "\" aria-label=\"" + Enc(label) + "\"><option value=\"\">Select&hellip;</option>");
            bool found = selected.Length == 0;
            foreach (var option in options)
            {
                bool match = String.Equals(option.Key, selected, StringComparison.OrdinalIgnoreCase);
                found |= match;
                html.Append("<option value=\"" + Enc(option.Key) + "\"" + (match ? " selected=\"selected\"" : "") + ">" + Enc(option.Value) + "</option>");
            }
            if (!found) html.Append("<option value=\"" + Enc(selected) + "\" selected=\"selected\">" + Enc(selected) + "</option>");
            return html.Append("</select>").ToString();
        }

        protected void ApproveButton_Click(object sender, EventArgs e)
        {
            RunAction(delegate {
                int releaseId = RequireReleaseId("The mapping workbook is not ready.");
                NORMMappingManagement.Approve(releaseId, WarningsAcknowledged.Checked, NORMHelper.CurrentUserId());
                Show("Release approved", "The mapping release is now immutable and ready for recalculation.", true);
                BindSelectedRelease();
            }, "Release approved", "The mapping release is immutable and ready for recalculation.");
        }

        protected void EmployeeCategoryButton_Click(object sender, EventArgs e)
        {
            RunAction(delegate {
                int releaseId = RequireReleaseId("Select the mapping draft first.");
                NORMMappingManagement.SaveEmployeeCategory(releaseId, EmployeeParent.SelectedValue,
                    EmployeeCategoryKey.Text, EmployeeCategoryLabel.Text, sender == DeactivateEmployeeCategoryButton,
                    NORMHelper.CurrentUserId());
                EmployeeCategoryKey.Text = "";
                EmployeeCategoryLabel.Text = "";
                WarningsAcknowledged.Checked = false;
                Show("Category saved", "The reporting categories and draft validation have been refreshed.", true);
                BindSelectedRelease();
            }, "Category saved", "The category change is recorded in the mapping draft.");
        }

        protected void ClassificationTextButton_Click(object sender, EventArgs e)
        {
            RunAction(delegate {
                bool mappingDescription = sender == SaveMappingDescriptionButton;
                NORMMappingManagement.SaveClassificationText(RequireReleaseId("Select the mapping draft first."),
                    EmployeeCategoryKey.Text, mappingDescription ? EmployeeMappingDescription.Text : EmployeeCategoryLabel.Text,
                    mappingDescription, NORMHelper.CurrentUserId());
                WarningsAcknowledged.Checked = false;
                Show("Classification wording saved", "The change is recorded in the draft for review.", true);
                BindSelectedRelease();
            }, "Classification wording saved", "The change is recorded in the draft for review.");
        }

        protected void RecalculateButton_Click(object sender, EventArgs e)
        {
            try
            {
                int releaseId = RequireReleaseId("The approved mapping is not available.");
                NORMImportOutcome outcome = NORMMappingManagement.RecalculateLatest(releaseId, NORMHelper.CurrentUserId());
                Response.Redirect("NORM_Statements.aspx?run=" + outcome.CalculationRunId.ToString(CultureInfo.InvariantCulture), true);
            }
            catch (System.Threading.ThreadAbortException) { throw; }
            catch (Exception error) { Show("Recalculation could not be completed", NORMErrorHandling.UserMessage(error, System.Web.HttpContext.Current, "Mapping"), false); BindSelectedRelease(); }
        }

        protected void DraftReviewButton_Click(object sender, EventArgs e)
        {
            RunAction(delegate {
                int releaseId = RequireReleaseId("Select the mapping draft first.");
                int runId = NORMMappingManagement.CalculateDraftReview(releaseId, NORMHelper.CurrentUserId());
                string reconciliation = Request.QueryString["reconcile"] == "soci" ? "&reconcile=soci" : "";
                Response.Redirect("NORM_Statements.aspx?run=" + runId.ToString(CultureInfo.InvariantCulture) + reconciliation, true);
            }, "Draft review calculated", "Open the draft statements and review the assurance checks.");
        }

        private void BindSelectedRelease()
        {
            int releaseId = CurrentReleaseId;
            BlankWorkbookPanel.Visible = releaseId == 0;
            CreateInitialDraftButton.Visible = releaseId == 0 && MappingContextList.SelectedIndex > 0 && IsAdministrator;
            if (releaseId <= 0) { WorkflowPanel.Visible = false; return; }
            DataTable releases = NORMHelper.Query("SELECT c.*,p.VersionCode ParentVersion FROM dbo.tblNORM_ConfigurationRelease c LEFT JOIN dbo.tblNORM_ConfigurationRelease p ON p.ConfigurationReleaseId=c.ParentConfigurationReleaseId WHERE c.ConfigurationReleaseId=@release", NORMHelper.P("@release", releaseId));
            if (releases.Rows.Count == 0) { WorkflowPanel.Visible = false; return; }
            DataRow release = releases.Rows[0];
            if (!NORMHelper.CanPrepareEntity(NORMHelper.Str(release, "EntityCode"))) { WorkflowPanel.Visible = false; return; }
            ListItem scope = MappingContextList.Items.FindByValue(ContextValue(NORMHelper.Str(release, "EntityCode"), NORMHelper.Int(release, "FinancialYear")));
            if (!IsPostBack && scope != null) MappingContextList.SelectedValue = scope.Value;
            bool draft = String.Equals(NORMHelper.Str(release, "StatusCode"), "Draft", StringComparison.OrdinalIgnoreCase); bool approved = String.Equals(NORMHelper.Str(release, "StatusCode"), "Approved", StringComparison.OrdinalIgnoreCase);
            bool annual=Convert.ToInt32(NORMHelper.Scalar("SELECT COUNT(*) FROM dbo.tblNORM_AnnualSet WHERE ConfigurationReleaseId=@id",NORMHelper.P("@id",releaseId)))>0;
            WorkflowPanel.Visible = true; UploadPanel.Visible = draft; ApprovalPanel.Visible = draft && IsAdministrator && !annual; RecalculatePanel.Visible = approved;
            if ((draft || approved) && NORMNarrativeBlocks.Installed())
                NarrativeEditorUrl = "NORM_Reporting.aspx?narratives=1&release=" + releaseId.ToString(CultureInfo.InvariantCulture);
            DataTable categories = draft ? NORMMappingManagement.EmployeeCategories(releaseId) : null;
            DataTable parents = categories == null ? null : NORMMappingManagement.NihracsCategoryParents(releaseId);
            DraftReviewPanel.Visible = draft && parents != null && parents.Rows.Count > 0;
            EmployeeCategoriesPanel.Visible = categories != null && (parents == null || parents.Rows.Count > 0);
            CategoryStructurePanel.Visible = EmployeeCategoriesPanel.Visible && IsAdministrator;
            CategoryHeading = parents == null ? "Employee benefits categories" : "Reporting and cash-flow classifications";
            string selectedParent = EmployeeParent.SelectedValue;
            EmployeeParent.Items.Clear();
            if (parents == null) EmployeeParent.Items.Add(new ListItem("Employee benefits", NORMStatementEngine.EmployeeBenefitsCode));
            else foreach (DataRow parent in parents.Rows)
            {
                string code = NORMHelper.Str(parent, "LineCode");
                string label = NORMHelper.Str(parent, "LineLabel");
                EmployeeParent.Items.Add(new ListItem(label == code ? label : label + " (" + code + ")", code));
            }
            if (EmployeeParent.Items.FindByValue(selectedParent) != null) EmployeeParent.SelectedValue = selectedParent;
            if (categories != null) EmployeeCategoriesHtml = RenderEmployeeCategories(categories);
            EditorPanel.Visible = false;
            if (draft)
            {
                try
                {
                    NORMMappingEditorModel editor = NORMMappingEditor.Load(releaseId);
                    if (editor.Supported)
                    {
                        EditorPanel.Visible = true;
                        EditorHtml = RenderEditor(editor);
                        int unmapped = editor.Rows.Count(row => row.Unmapped);
                        EditorUnmappedLabel = unmapped == 0 ? "All trial balance accounts listed" : unmapped.ToString("N0") + (unmapped == 1 ? " account to map" : " accounts to map");
                    }
                }
                catch (Exception) { EditorPanel.Visible = false; }
            }
            DownloadWorkbookLink.Visible = draft;DownloadWorkbookLink.NavigateUrl = "NORM_MappingWorkbook.ashx?release=" + releaseId.ToString(CultureInfo.InvariantCulture);
            ApprovalNote.Text = annual ? "Use Submit and review on the statements to approve this reporting set." : draft ? (IsAdministrator ? "" : "<p class=\"norm-muted\">An active NORM administrator must approve this release.</p>") : "<p class=\"norm-success-copy\">Approved by " + Enc(NORMHelper.Str(release, "ApprovedBy")) + " on " + Enc(Convert.ToString(release["ApprovedUtc"])) + ". This version is locked.</p>";
            RecalculateNote.Text = approved || DraftReviewPanel.Visible ? "" : "<p class=\"norm-muted\">Approval is required before recalculation.</p>";
            ReleaseSummaryHtml = "<strong>" + Enc(NORMHelper.Str(release, "StatusCode")) + " " + Enc(NORMHelper.VersionLabel(NORMHelper.Str(release, "VersionCode"))) + "</strong><span>Based on " + Enc(NORMHelper.Str(release, "ParentVersion")) + "</span><small>" + Enc(NORMHelper.Str(release, "ChangeReason")) + "</small>";

            NORMMappingValidation validation = NORMMappingManagement.Validate(releaseId); ValidationStatus = validation.CanApprove ? (validation.Warnings.Count == 0 ? "Ready" : "Ready with warnings") : "Action required"; ValidationHtml = RenderValidation(validation);
            UnmappedAccountCount = validation.UnmappedCount.ToString("N0"); UnmappedAccountLabel = validation.UnmappedCount == 1 ? "unmapped account" : "unmapped accounts";
            ImpactHtml = RenderImpact(NORMMappingManagement.Impact(releaseId)); AuditHtml = RenderAudit(releaseId);
            if (draft && validation.Warnings.Count == 0) WarningsAcknowledged.Checked = true;
        }

        private static string RenderEmployeeCategories(DataTable categories)
        {
            if (categories.Rows.Count == 0) return "";
            StringBuilder html = new StringBuilder("<table><thead><tr><th>Classification</th><th>Stable key</th><th>Mapping Description</th><th>Statement Label</th><th>Status</th></tr></thead><tbody>");
            foreach (DataRow row in categories.Rows)
                html.Append("<tr><td>").Append(NORMHelper.Str(row, "StatementCode") == "SCFREF" ? "Cash flow" : "Reporting").Append("</td><td>")
                    .Append(Enc(NORMHelper.Str(row, "LineCode"))).Append("</td><td>")
                    .Append(Enc(NORMHelper.Str(row, "MappingDescription") ?? NORMHelper.Str(row, "LineLabel"))).Append("</td><td>")
                    .Append(Enc(NORMHelper.Str(row, "LineLabel"))).Append("</td><td>")
                    .Append(Convert.ToBoolean(row["IsDeactivated"]) ? "Inactive" : "Active").Append("</td></tr>");
            return html.Append("</tbody></table>").ToString();
        }

        private string RenderValidation(NORMMappingValidation value)
        {
            StringBuilder html = new StringBuilder("<div class=\"norm-validation-summary\"><article><strong>" + value.MappingCount.ToString("N0") + "</strong><span>active mappings</span></article><article><strong>" + value.ChangedCount.ToString("N0") + "</strong><span>accounts changed</span></article><article><strong>" + value.UnmappedCount.ToString("N0") + "</strong><span>distinct unmapped G/L accounts</span>");
            if (value.UnmappedCountsByYear.Count > 1)
                html.Append("<small>").Append(Enc(String.Join(" · ", value.UnmappedCountsByYear.OrderByDescending(period => period.Key)
                    .Select(period => "FY" + period.Key + " (" + period.Value.ToString("N0") + ")")))).Append("</small>");
            html.Append("</article><article><strong>").Append(value.ErrorCount.ToString("N0"))
                .Append("</strong><span>failed approval checks</span></article></div>");
            if (value.Errors.Count > 0) { html.Append("<div class=\"norm-validation-list error\"><strong>Resolve before approval</strong><p>Each message below counts as one failed approval check and may list multiple accounts.</p><ul>"); foreach (string item in value.Errors) html.Append("<li>").Append(Enc(item)).Append("</li>"); html.Append("</ul></div>"); }
            if (value.Warnings.Count > 0) { html.Append("<div class=\"norm-validation-list warning\"><strong>Review warnings</strong><ul>"); foreach (string item in value.Warnings) html.Append("<li>").Append(Enc(item)).Append("</li>"); html.Append("</ul></div>"); }
            return html.ToString();
        }

        private string RenderImpact(DataTable table)
        {
            if (table.Rows.Count == 0) return "<div class=\"norm-empty\">No mapping differences from the approved parent release.</div>";
            StringBuilder html = new StringBuilder("<table><thead><tr><th>G/L account</th><th class=\"amount\">TB balance</th><th>Previous face line</th><th>Draft face line</th><th>Note change</th><th>Reason</th></tr></thead><tbody>");
            foreach (DataRow row in table.Rows) html.Append("<tr><td><strong>").Append(Enc(NORMHelper.Str(row, "GlCode"))).Append("</strong></td><td class=\"amount\">").Append(NORMHelper.Dec(row, "Balance").ToString("N2")).Append("</td><td>").Append(Enc(NORMHelper.Str(row, "PreviousLine"))).Append("</td><td><strong>").Append(Enc(NORMHelper.Str(row, "DraftLine"))).Append("</strong></td><td>").Append(Enc(NORMHelper.Str(row, "PreviousNote"))).Append(" &rarr; ").Append(Enc(NORMHelper.Str(row, "DraftNote"))).Append("</td><td>").Append(Enc(NORMHelper.Str(row, "ChangeReason"))).Append("</td></tr>");
            html.Append("</tbody></table>"); return html.ToString();
        }

        private string RenderAudit(int releaseId)
        {
            // Only real changes: skip entries where nothing moved, and fold the first set-up load into one line.
            const string realChange = "(ISNULL(m.BeforeStatementLine,'')<>ISNULL(m.AfterStatementLine,'') OR ISNULL(m.BeforeNoteSubLine,'')<>ISNULL(m.AfterNoteSubLine,''))";
            const string initialLoad = "(ISNULL(m.BeforeStatementLine,'')='' AND ISNULL(m.BeforeNoteSubLine,'')='' AND m.ChangeReason=(SELECT TOP 1 f.ChangeReason FROM dbo.tblNORM_MappingChange f WHERE f.ConfigurationReleaseId=m.ConfigurationReleaseId ORDER BY f.MappingChangeId))";
            DataTable table = NORMHelper.Query("SELECT TOP 100 m.GlCode,m.BeforeStatementLine,m.AfterStatementLine,m.BeforeNoteSubLine,m.AfterNoteSubLine,m.ChangeReason,m.WorkbookHash,m.ChangedBy,m.ChangedUtc FROM dbo.tblNORM_MappingChange m WHERE m.ConfigurationReleaseId=@release AND " + realChange + " AND NOT " + initialLoad + " ORDER BY m.MappingChangeId DESC", NORMHelper.P("@release", releaseId));
            DataTable initial = NORMHelper.Query("SELECT COUNT(DISTINCT m.GlCode) Accounts,MIN(m.ChangeReason) Reason,MIN(m.ChangedBy) ChangedBy,MIN(m.ChangedUtc) ChangedUtc FROM dbo.tblNORM_MappingChange m WHERE m.ConfigurationReleaseId=@release AND " + initialLoad, NORMHelper.P("@release", releaseId));
            int initialAccounts = initial.Rows.Count == 1 ? NORMHelper.Int(initial.Rows[0], "Accounts") : 0;
            DataTable categories = NORMMappingManagement.ClassificationAudit(releaseId);
            if (table.Rows.Count == 0 && categories.Rows.Count == 0 && initialAccounts == 0) return "<div class=\"norm-empty\">No account has changed since the mapping was set up.</div>";
            StringBuilder html = new StringBuilder("<div class=\"norm-mapping-audit\">");
            if (initialAccounts > 0)
                html.Append("<article><strong>Initial mapping</strong><p>").Append(initialAccounts.ToString(CultureInfo.InvariantCulture)).Append(" accounts mapped when the mapping was first set up (").Append(Enc(NORMHelper.Str(initial.Rows[0], "Reason"))).Append("). Only later changes are listed.</p><small>")
                    .Append(Enc(NORMHelper.Str(initial.Rows[0], "ChangedBy"))).Append(" · ").Append(Enc(Convert.ToString(initial.Rows[0]["ChangedUtc"]))).Append("</small></article>");
            foreach (DataRow row in categories.Rows)
                html.Append("<article><strong>Category change</strong><p>").Append(Enc(NORMHelper.Str(row, "DetailText")))
                    .Append("</p><small>").Append(Enc(NORMHelper.Str(row, "PerformedBy"))).Append(" · ")
                    .Append(Enc(Convert.ToString(row["PerformedUtc"]))).Append("</small></article>");
            foreach (DataRow row in table.Rows) html.Append("<article><strong>").Append(Enc(NORMHelper.Str(row, "GlCode"))).Append("</strong><span>").Append(Enc(NORMHelper.Str(row, "BeforeStatementLine"))).Append(" &rarr; ").Append(Enc(NORMHelper.Str(row, "AfterStatementLine"))).Append("</span><p>").Append(Enc(NORMHelper.Str(row, "ChangeReason"))).Append("</p><small>").Append(Enc(NORMHelper.Str(row, "ChangedBy"))).Append(" · ").Append(Enc(Convert.ToString(row["ChangedUtc"]))).Append(" · SHA-256 ").Append(Enc(NORMHelper.Str(row, "WorkbookHash").Substring(0, 12))).Append("…</small></article>");
            return html.Append("</div>").ToString();
        }

        private void RunAction(Action action, string title, string success)
        {
            try { action(); if (!MessagePanel.Visible) Show(title, success, true); }
            catch (System.Threading.ThreadAbortException) { throw; }
            catch (Exception error) { Show("Action could not be completed", NORMErrorHandling.UserMessage(error, System.Web.HttpContext.Current, "Mapping"), false); BindSelectedRelease(); }
        }
        private void Show(string title, string text, bool success) { MessagePanel.Visible = true; MessagePanel.CssClass = "norm-alert " + (success ? "norm-alert-success" : "norm-alert-error"); MessageTitle.Text = Enc(title); MessageText.Text = "<span>" + Enc(text) + "</span>"; }
        private int RequireReleaseId(string message) { if (CurrentReleaseId <= 0) throw new InvalidOperationException(message); return CurrentReleaseId; }
        private static string Enc(string value) { return HttpUtility.HtmlEncode(value ?? ""); }
    }
}
