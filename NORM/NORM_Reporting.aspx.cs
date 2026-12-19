using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Web;
using System.Web.Script.Serialization;

namespace CPlatform.NORM
{
    public partial class NORM_Reporting : NORMBasePage
    {
        protected bool PlatformInstalled;
        protected int SelectedRunId;
        protected int SelectedReleaseId;
        protected string RunLabel = "No completed run";
        protected string EntityTypeOptions = "";
        protected string ReportingBasisOptions = "";
        protected string DisclosureTierOptions = "";
        protected string MaterialityBasis = "";
        protected string OverallMateriality = "";
        protected string PerformanceMateriality = "";
        protected string ClearlyTrivialThreshold = "";
        protected string BudgetVarianceThreshold = "";
        protected string QualitativeConsiderations = "";
        protected string CapabilityHtml = "";
        protected string DisclosureHtml = "";
        protected string DisclosureChecksHtml = "";
        protected string NarrativeHtml = "";
        protected string WorkflowHtml = "";
        protected string BudgetFigureHtml = "";
        protected string ManualInputHtml = "";
        protected string CashFlowJournalHtml = "";
        protected bool EnhancementsInstalled;
        protected int RequiredCount;
        protected int CompleteCount;
        protected int NeedsInputCount;
        protected int NotApplicableCount;
        protected string ReadinessLabel = "Select a completed calculation run";
        protected bool NarrativeMode { get { return Request.QueryString["narratives"] == "1"; } }
        protected bool NarrativeCanEdit;
        protected string NarrativeEditorData = "{}";
        protected string NarrativeNotice = "";
        protected string NarrativeToken = "";
        protected bool EvidenceMode { get { return !NarrativeMode && Request.QueryString["evidence"] == "1"; } }
        protected bool EvidenceCanRecord;
        protected string EvidenceHtml = "", EvidenceToken = "", EvidenceBinding = "", EvidenceNotice = "";
        private string evidenceCheck;
        private NORMNarrativeBlocks.Block postedNarrative;

        protected override void OnInit(EventArgs e)
        {
            base.OnInit(e);
            if (!NarrativeMode && !EvidenceMode) return;
            string key = NarrativeMode ? "NORM.NarrativeFormToken" : "NORM.DisclosureEvidenceFormToken";
            if (Session[key] == null) Session[key] = Guid.NewGuid().ToString("N");
            if (NarrativeMode) NarrativeToken = (string)Session[key];
            else EvidenceToken = (string)Session[key];
            ViewStateUserKey = Session.SessionID + "|" + NORMHelper.CurrentUserId();
        }

        protected void Page_Load(object sender, EventArgs e)
        {
            if (NarrativeMode) { LoadNarrativeContext(); BuildNarrativeEditor(); return; }
            SelectedRunId = ResolveRunId();
            PlatformInstalled = NORMReportingFramework.IsInstalled();
            if (SelectedRunId <= 0 || !PlatformInstalled) { return; }
            LoadContext();
            if (EvidenceMode) { BuildEvidencePage(); return; }
            EnhancementsInstalled = NORMStatementEnhancements.IsInstalled();
            NORMStatementEnhancements.EnsureRunTemplates(SelectedRunId, NORMHelper.CurrentUserId());
            NORMStatementEnhancements.EnsureBudgetTemplates(SelectedRunId, SelectedReleaseId, NORMHelper.CurrentUserId());
            NORMReportingFramework.EnsureWorkflow(SelectedRunId, NORMHelper.CurrentUserId());
            BuildPage();
        }

        protected void Save_Click(object sender, EventArgs e)
        {
            if (NarrativeMode || EvidenceMode) throw new HttpException(403, "Use the save action for the selected workspace.");
            SelectedRunId = ResolveRunId();
            if (SelectedRunId <= 0) { throw new InvalidOperationException("Choose a completed calculation run first."); }
            LoadContext();
            Dictionary<string, bool> requirements = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            List<NORMReportingFramework.CapabilityDefinition> capabilities = NORMReportingFramework.CapabilityDefinitions();
            for (int i = 0; i < capabilities.Count; i++)
            {
                string code = capabilities[i].Code;
                requirements[code] = String.Equals(Request.Form["cap_" + code], "1", StringComparison.Ordinal);
            }
            string user = NORMHelper.CurrentUserId();
            NORMReportingFramework.SaveProfile(SelectedReleaseId, Request.Form["entityType"], Request.Form["reportingBasis"],
                Request.Form["disclosureTier"], Request.Form["materialityBasis"],
                DecimalValue(Request.Form["overallMateriality"]), DecimalValue(Request.Form["performanceMateriality"]),
                DecimalValue(Request.Form["clearlyTrivialThreshold"]), DecimalValue(Request.Form["budgetVarianceThreshold"]),
                Request.Form["qualitativeConsiderations"], requirements, user);

            NORMReportingFramework.ReportingProfile profile = NORMReportingFramework.LoadProfile(SelectedReleaseId);
            List<NORMReportingFramework.Disclosure> disclosures =
                NORMReportingFramework.LoadDisclosures(SelectedRunId, SelectedReleaseId, profile);
            for (int i = 0; i < disclosures.Count; i++)
            {
                NORMReportingFramework.Disclosure item = disclosures[i];
                string textKey = "narrative_" + item.Code;
                if (Request.Form[textKey] == null) { continue; }
                string type = String.IsNullOrWhiteSpace(item.NarrativeType) ? "AccountingPolicy" : item.NarrativeType;
                NORMReportingFramework.SaveNarrative(SelectedRunId, item.Code, type, Request.Form[textKey],
                    Request.Form["narrativeStatus_" + item.Code], user);
            }

            DataTable workflow = NORMReportingFramework.LoadWorkflow(SelectedRunId);
            for (int i = 0; i < workflow.Rows.Count; i++)
            {
                long id = NORMHelper.Long(workflow.Rows[i], "WorkflowItemId");
                string key = id.ToString();
                NORMReportingFramework.SaveWorkflowItem(id, SelectedRunId, Request.Form["workflowOwner_" + key],
                    Request.Form["workflowReviewer_" + key], Request.Form["workflowStatus_" + key],
                    Request.Form["workflowComment_" + key], user);
            }

            if (NORMStatementEnhancements.IsInstalled())
            {
                DataTable budgetFigures = NORMStatementEnhancements.LoadBudgetRegister(SelectedRunId);
                for (int i = 0; i < budgetFigures.Rows.Count; i++)
                {
                    long id = NORMHelper.Long(budgetFigures.Rows[i], "BudgetFigureId");
                    string key = id.ToString(CultureInfo.InvariantCulture);
                    NORMStatementEnhancements.SaveBudgetFigure(id, SelectedRunId,
                        DecimalValue(Request.Form["budgetAmount_" + key]), Request.Form["budgetSystem_" + key],
                        Request.Form["budgetReference_" + key], Request.Form["budgetStatus_" + key], user);
                }
                DataTable manualInputs = NORMStatementEnhancements.LoadManualInputs(SelectedRunId);
                for (int i = 0; i < manualInputs.Rows.Count; i++)
                {
                    long id = NORMHelper.Long(manualInputs.Rows[i], "ManualInputId");
                    string key = id.ToString(CultureInfo.InvariantCulture);
                    NORMStatementEnhancements.SaveManualInput(id, SelectedRunId,
                        DecimalValue(Request.Form["manualCurrent_" + key]),
                        DecimalValue(Request.Form["manualPrior_" + key]),
                        Request.Form["manualEvidence_" + key], Request.Form["manualCommentary_" + key],
                        Request.Form["manualStatus_" + key], user);
                }

                DataTable journals = NORMStatementEnhancements.LoadCashFlowJournals(SelectedRunId);
                for (int i = 0; i < journals.Rows.Count; i++)
                {
                    long id = NORMHelper.Long(journals.Rows[i], "CashFlowJournalId");
                    string key = id.ToString(CultureInfo.InvariantCulture);
                    NORMStatementEnhancements.SaveCashFlowJournal(id, SelectedRunId,
                        Request.Form["cfReference_" + key], Request.Form["cfDescription_" + key],
                        Request.Form["cfClass_" + key], DecimalValue(Request.Form["cfAmount_" + key]) ?? 0m,
                        Request.Form["cfEvidence_" + key], Request.Form["cfStatus_" + key], user);
                }
                if (!String.IsNullOrWhiteSpace(Request.Form["cfReference_new"]))
                {
                    NORMStatementEnhancements.SaveCashFlowJournal(0, SelectedRunId,
                        Request.Form["cfReference_new"], Request.Form["cfDescription_new"],
                        Request.Form["cfClass_new"], DecimalValue(Request.Form["cfAmount_new"]) ?? 0m,
                        Request.Form["cfEvidence_new"], Request.Form["cfStatus_new"], user);
                }
            }
            NORMReportingFramework.AuditWorkspaceSave(SelectedRunId, Request.Form["changeReason"], user);
            Response.Redirect("NORM_Reporting.aspx?run=" + SelectedRunId.ToString() + "&saved=1", true);
        }

        protected void RecordEvidence_Click(object sender, EventArgs e)
        {
            if (!EvidenceMode || SelectedRunId <= 0 || evidenceCheck == null ||
                !String.Equals(EvidenceToken, Request.Form["evidenceToken"], StringComparison.Ordinal))
                throw new HttpException(403, "This disclosure evidence request is not authorised.");
            try
            {
                NORMDisclosureEvidence.RecordFinding(SelectedRunId, SelectedReleaseId, evidenceCheck,
                    Request.Form["evidenceBinding"], Request.Form["evidenceResult"], Request.Form["evidenceReference"], Request.Form["evidenceReason"]);
                Response.Redirect(EvidenceUrl(evidenceCheck) + "&recorded=1", false);
                Context.ApplicationInstance.CompleteRequest();
            }
            catch (NORMDisclosureEvidence.InputException error)
            {
                EvidenceNotice = "Not recorded. " + error.Message;
                BuildEvidencePage();
                EvidenceBinding = Request.Form["evidenceBinding"];
            }
        }

        private string EvidenceUrl(string check)
        {
            return "NORM_Reporting.aspx?run=" + SelectedRunId + "&evidence=1&check=" + HttpUtility.UrlEncode(check);
        }

        private void BuildEvidencePage()
        {
            List<NORMDisclosureCompleteness.Finding> findings;
            var profile = NORMReportingFramework.LoadProfile(SelectedReleaseId);
            NORMReportingFramework.LoadDisclosures(SelectedRunId, SelectedReleaseId, profile, out findings);
            var pilots = findings.Where(finding => finding.PilotEvidence != null).ToList();
            var selected = pilots.FirstOrDefault(finding => finding.Check.Id == Request.QueryString["check"]) ?? pilots.FirstOrDefault();
            if (selected == null)
            {
                EvidenceHtml = "<p>Choose a completed calculation with pilot disclosure checks.</p>";
                return;
            }
            evidenceCheck = selected.Check.Id;
            var evidence = selected.PilotEvidence;
            EvidenceCanRecord = evidence.CanRecord;
            EvidenceBinding = evidence.Binding;
            if (EvidenceNotice.Length == 0 && Request.HttpMethod == "GET" && Request.QueryString["recorded"] == "1")
                EvidenceNotice = selected.Passed?"Supporting evidence recorded. Open Submit and review and submit the current draft.":"Record saved. Complete the outstanding checks below before submitting.";
            var html = new StringBuilder("<ul>");
            foreach (var pilot in pilots)
                html.Append("<li><a href=\"").Append(Enc(EvidenceUrl(pilot.Check.Id))).Append("\">").Append(Enc(pilot.Check.Destination + " \u00b7 " + pilot.Check.Title))
                    .Append("</a></li>");
            html.Append("</ul><h2>").Append(Enc(selected.Check.Destination + " \u00b7 " + selected.Check.Title))
                .Append("</h2><p><a href='NORM_ReportingReview.aspx?run=").Append(SelectedRunId).Append("&amp;check=").Append(HttpUtility.UrlEncode(evidenceCheck)).Append("#disclosure'>Submit and review</a></p><p><strong>").Append(Enc(selected.Passed?"Verified · check review status":selected.Result=="Fail"?"Validation failed":evidence.History.Any(h=>h.Current)?"Preparation incomplete":"Supporting evidence outstanding")).Append(".</strong> ")
                .Append(Enc(selected.Detail)).Append("</p>");
            if (selected.Check.Id == "CASH-SUPPORT")
            {
                html.Append("<h3>Cash-flow reconciliation</h3><ul>");
                foreach (var cashFlow in findings.Where(value => value.Check.Id == "SCF26" || value.Check.Id == "SCF25"))
                    html.Append("<li>").Append(Enc(NORMDisclosureCompleteness.OutstandingDetail(cashFlow))).Append("</li>");
                html.Append("</ul>");
            }
            if (evidence.History.Count != 0)
            {
                html.Append("<details open><summary>Supporting evidence history</summary><ul>");
                for (int i = 0; i < evidence.History.Count; i++)
                {
                    var row = evidence.History[i];
                    var captured = row.Evidence;
                    string state = !row.Current ? "Superseded context" : i == 0 ? "Latest record for this context" : "Earlier record for this context";
                    html.Append("<li><strong>").Append(Enc("Evidence #" + row.Id + " \u00b7 " + state)).Append("</strong><p>")
                        .Append(Enc("Run #" + captured.Run + " / comparative #" + captured.ComparativeRun + " \u00b7 " + row.Author + " \u00b7 " + NORMHelper.Canberra(row.RecordedUtc)))
                        .Append("</p><p>").Append(Enc("Preparer result: " + captured.Result + ". " + captured.Reason))
                        .Append("</p><p>").Append(Enc("Evidence reference: " + captured.Reference))
                        .Append("</p><p>").Append(Enc(captured.Automated)).Append("</p></li>");
                }
                html.Append("</ul></details>");
            }
            EvidenceHtml = html.ToString();
        }

        private void LoadNarrativeContext()
        {
            string requested = Request.QueryString["run"];
            int value;
            if (requested != null)
            {
                if (!Int32.TryParse(requested, out value) || value <= 0 || !NORMHelper.CanAccessStatementRun(value))
                    throw new HttpException(403, "You do not have access to this calculation run.");
                SelectedRunId = value;
                SelectedReleaseId = Convert.ToInt32(NORMHelper.Scalar(
                    "SELECT ConfigurationReleaseId FROM dbo.tblNORM_CalculationRun WHERE CalculationRunId=@run AND IsDeactivated=0",
                    NORMHelper.P("@run", value)));
            }
            else if (Int32.TryParse(Request.QueryString["release"], out value) && value > 0)
                SelectedReleaseId = value;
            DataTable releases = NORMHelper.Query(
                "SELECT EntityCode,FinancialYear,VersionCode,StatusCode FROM dbo.tblNORM_ConfigurationRelease " +
                "WHERE ConfigurationReleaseId=@release AND IsDeactivated=0 AND StatusCode IN ('Draft','Approved')",
                NORMHelper.P("@release", SelectedReleaseId));
            if (releases.Rows.Count != 1 || !NORMHelper.CanPrepareEntity(NORMHelper.Str(releases.Rows[0], "EntityCode")))
                throw new HttpException(403, "You do not have access to an eligible narrative release.");
            DataRow release = releases.Rows[0];
            RunLabel = NORMHelper.Str(release, "EntityCode") + " · FY" + NORMHelper.Int(release, "FinancialYear") +
                " · " + NORMHelper.Str(release, "VersionCode");
            PlatformInstalled = NORMReportingFramework.IsInstalled() && NORMNarrativeBlocks.Installed();
            NarrativeCanEdit = PlatformInstalled && NORMHelper.Str(release, "StatusCode") == "Draft";
        }

        private void BuildNarrativeEditor()
        {
            if (!PlatformInstalled) return;
            DataTable prior = NarrativeCanEdit ? NORMNarrativeBlocks.PriorReleases(SelectedReleaseId) : new DataTable();
            var data = new {
                editable = NarrativeCanEdit,referenceRun=SelectedRunId,
                destinations = NORMNarrativeBlocks.Destinations(SelectedReleaseId).Select(item => new { value = item.Value, label = item.Label }),
                blocks = NORMNarrativeBlocks.Load(SelectedReleaseId),
                pending = postedNarrative,
                previous = prior.AsEnumerable().Select(row => new {
                    id = NORMHelper.Int(row, "ConfigurationReleaseId"),
                    label = "FY" + NORMHelper.Int(row, "FinancialYear") + " · " + NORMHelper.Str(row, "VersionCode")
                })
            };
            NarrativeEditorData = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 }.Serialize(data).Replace("<", "\\u003c");
        }

        private void RequireNarrativePostback()
        {
            if (!NarrativeMode || !NarrativeCanEdit ||
                !String.Equals(NarrativeToken, Request.Form["narrativeToken"], StringComparison.Ordinal))
                throw new HttpException(403, "You do not have access to change narrative content in this release.");
        }

        protected void SaveNarrativeBlock_Click(object sender, EventArgs e)
        {
            NORMErrorHandling.BeginNarrativeSave(Context, NarrativeCanEdit ? SelectedReleaseId : 0);
            RequireNarrativePostback();
            long id;
            int sequence;
            string target = Request.Form["blockDestination"] ?? "";
            string[] parts = target.Split(new[] { '|' }, 2);
            // Only the editor HTML bypasses request validation. Save applies the server-side allowlist.
            string html = Request.Unvalidated.Form["blockHtml"] ?? "";
            string encoded=Request.Form["blockUtf8"];
            try
            {
                if(!String.IsNullOrEmpty(encoded)){
                    try{html=new System.Text.UTF8Encoding(false,true).GetString(Convert.FromBase64String(encoded));}
                    catch(FormatException){throw new NORMNarrativeBlocks.InputException("The text was not received intact. Retry from the editor.");}
                    catch(System.Text.DecoderFallbackException){throw new NORMNarrativeBlocks.InputException("Check the pasted text encoding.");}
                }
                if (!Int64.TryParse(Request.Form["blockId"], out id) || id < 0 ||
                    !Int32.TryParse(Request.Form["blockSequence"], out sequence))
                    throw new NORMNarrativeBlocks.InputException("Choose a narrative block and enter a sequence from 1 to 999.");
                NORMNarrativeBlocks.Save(SelectedReleaseId, id, Request.Form["blockEditToken"], target,
                    Request.Form["blockType"], Request.Form["blockPlacement"], sequence, html, Request.Form["blockStatus"]);
                NarrativeNotice = "Narrative saved.";
            }
            catch (NORMNarrativeBlocks.InputException error)
            {
                NarrativeNotice = "Not saved. " + error.Message;
                string recoverable;
                try { recoverable = NORMNarrativeBlocks.Sanitize(html); }
                catch (InvalidOperationException) { recoverable = ""; }
                postedNarrative = new NORMNarrativeBlocks.Block {
                    Id = Request.Form["blockId"], EditToken = Request.Form["blockEditToken"],
                    Kind = parts[0], Key = parts.Length == 2 ? parts[1] : "", Type = Request.Form["blockType"],
                    Placement = Request.Form["blockPlacement"], Sequence = Int32.TryParse(Request.Form["blockSequence"], out sequence) ? sequence : 1,
                    Status = Request.Form["blockStatus"], Html = recoverable
                };
            }
            BuildNarrativeEditor();
        }

        protected void RollNarrativeBlocks_Click(object sender, EventArgs e)
        {
            RequireNarrativePostback();
            int source;
            try
            {
                if (!Int32.TryParse(Request.Form["narrativeSource"], out source) || source <= 0)
                    throw new InvalidOperationException("Select a prior-year configuration to carry forward.");
                NarrativeNotice = NORMNarrativeBlocks.RollForward(SelectedReleaseId, source);
            }
            catch (InvalidOperationException error) { NarrativeNotice = error.Message; }
            BuildNarrativeEditor();
        }

        private int ResolveRunId()
        {
            string value = Request.QueryString["run"];
            if (value == null) { return NORMHelper.LatestAccessibleCompletedRun(); }
            int requested;
            if (!Int32.TryParse(value, out requested) || requested <= 0 ||
                !(EvidenceMode ? NORMHelper.CanAccessStatementRun(requested) : NORMHelper.CanAccessCompletedRun(requested)))
            { throw new System.Web.HttpException(403, "You do not have access to this calculation run."); }
            return requested;
        }

        private void LoadContext()
        {
            DataTable context = NORMHelper.Query(
                "SELECT r.ConfigurationReleaseId,i.FinancialYear,i.EntityCode,COALESCE(r.ReportingEntityName,i.EntityCode) AS EntityName,c.VersionCode " +
                "FROM dbo.tblNORM_CalculationRun r INNER JOIN dbo.tblNORM_Import i ON i.ImportId=r.ImportId " +
                "INNER JOIN dbo.tblNORM_ConfigurationRelease c ON c.ConfigurationReleaseId=r.ConfigurationReleaseId " +
                "WHERE r.CalculationRunId=@run AND r.StatusCode='Complete' AND r.IsDeactivated=0",
                NORMHelper.P("@run", SelectedRunId));
            if (context.Rows.Count == 0) { throw new InvalidOperationException("The calculation run is not available."); }
            SelectedReleaseId = NORMHelper.Int(context.Rows[0], "ConfigurationReleaseId");
            string entity = NORMHelper.Str(context.Rows[0], "EntityName") ?? NORMHelper.Str(context.Rows[0], "EntityCode");
            RunLabel = entity + " · FY" + NORMHelper.Int(context.Rows[0], "FinancialYear").ToString() + " · Run #" + SelectedRunId.ToString();
        }

        private void BuildPage()
        {
            NORMReportingFramework.ReportingProfile profile = NORMReportingFramework.LoadProfile(SelectedReleaseId);
            MaterialityBasis = profile.MaterialityBasis;
            OverallMateriality = DecimalText(profile.OverallMateriality);
            PerformanceMateriality = DecimalText(profile.PerformanceMateriality);
            ClearlyTrivialThreshold = DecimalText(profile.ClearlyTrivialThreshold);
            BudgetVarianceThreshold = DecimalText(profile.BudgetVarianceThreshold);
            QualitativeConsiderations = profile.QualitativeConsiderations;
            EntityTypeOptions = Options(new string[,] { { "NCE", "Non-corporate Commonwealth entity" }, { "CCE", "Corporate Commonwealth entity" }, { "COMMONWEALTH_COMPANY", "Commonwealth company" } }, profile.EntityType);
            ReportingBasisOptions = Options(new string[,] { { "GPFS", "General purpose financial statements" }, { "SPFS", "Special purpose financial statements" } }, profile.ReportingBasis);
            DisclosureTierOptions = Options(new string[,] { { "FULL", "Full disclosures" }, { "REDUCED", "Reduced disclosures (where permitted)" } }, profile.DisclosureTier);
            CapabilityHtml = BuildCapabilities(profile);
            List<NORMDisclosureCompleteness.Finding> disclosureChecks;
            List<NORMReportingFramework.Disclosure> disclosures =
                NORMReportingFramework.LoadDisclosures(SelectedRunId, SelectedReleaseId, profile, out disclosureChecks);
            DisclosureHtml = BuildDisclosures(disclosures);
            DisclosureChecksHtml = BuildDisclosureChecks(disclosureChecks);
            NarrativeHtml = BuildNarratives(disclosures);
            BudgetFigureHtml = BuildBudgetFigures(NORMStatementEnhancements.LoadBudgetRegister(SelectedRunId));
            ManualInputHtml = BuildManualInputs(NORMStatementEnhancements.LoadManualInputs(SelectedRunId));
            CashFlowJournalHtml = BuildCashFlowJournals(NORMStatementEnhancements.LoadCashFlowJournals(SelectedRunId));
            WorkflowHtml = BuildWorkflow(NORMReportingFramework.LoadWorkflow(SelectedRunId));
            int openChecks = disclosureChecks.FindAll(check => !check.Passed).Count;
            ReadinessLabel = disclosureChecks.Count > 0
                ? openChecks.ToString() + " catalogue checks remain open"
                : "No mandatory validation catalogue is configured";
        }

        private string BuildCapabilities(NORMReportingFramework.ReportingProfile profile)
        {
            StringBuilder html = new StringBuilder();
            List<NORMReportingFramework.CapabilityDefinition> values = NORMReportingFramework.CapabilityDefinitions();
            for (int i = 0; i < values.Count; i++)
            {
                NORMReportingFramework.CapabilityDefinition item = values[i];
                bool selected = profile.Requirements.ContainsKey(item.Code) && profile.Requirements[item.Code];
                html.Append("<label class=\"norm-capability\"><input type=\"checkbox\" name=\"cap_")
                    .Append(Enc(item.Code)).Append("\" value=\"1\"")
                    .Append(selected ? " checked" : "").Append("><span><strong>")
                    .Append(Enc(item.Label)).Append("</strong><small>").Append(Enc(item.Detail))
                    .Append("</small></span><i></i></label>");
            }
            return html.ToString();
        }

        private string BuildDisclosures(List<NORMReportingFramework.Disclosure> values)
        {
            StringBuilder html = new StringBuilder();
            string section = null;
            for (int i = 0; i < values.Count; i++)
            {
                NORMReportingFramework.Disclosure item = values[i];
                if (!String.Equals(section, item.SectionTitle, StringComparison.Ordinal))
                {
                    if (section != null) { html.Append("</div></section>"); }
                    section = item.SectionTitle;
                    html.Append("<section><h3>").Append(Enc(section)).Append("</h3><div>");
                }
                string statusClass = CssStatus(item.CompletionStatus);
                html.Append("<article class=\"norm-disclosure-row ").Append(item.Required ? "required" : "not-applicable").Append("\">")
                    .Append("<span class=\"norm-disclosure-ref\">").Append(Enc(item.NoteRef ?? item.SectionCode)).Append("</span><div><strong>")
                    .Append(Enc(item.Title)).Append("</strong><small>").Append(Enc(item.Guidance)).Append("</small></div>")
                    .Append("<span class=\"norm-disclosure-trigger\">").Append(item.Required ? "Required" : (item.Suggested ? "Suggested" : "Not applicable")).Append("</span>")
                    .Append("<span class=\"norm-disclosure-status ").Append(statusClass).Append("\">").Append(Enc(item.CompletionStatus)).Append("</span></article>");
                html.Append("<div class=\"norm-disclosure-reason\"><span>").Append(Enc(item.RequirementReason)).Append("</span>")
                    .Append(item.PotentiallyImmaterial ? "<em>Below overall materiality—assess qualitative factors</em>" : "").Append("</div>");
                if (!String.IsNullOrEmpty(item.CompletenessDetail))
                    html.Append("<div class=\"norm-disclosure-reason\"><span>").Append(Enc(item.CompletenessDetail)).Append("</span></div>");
                if (item.Required)
                {
                    RequiredCount++;
                    if (item.CompletionStatus == NORMDisclosureCompleteness.Complete) { CompleteCount++; }
                    else { NeedsInputCount++; }
                }
                else { NotApplicableCount++; }
            }
            if (section != null) { html.Append("</div></section>"); }
            return html.ToString();
        }

        private string BuildDisclosureChecks(List<NORMDisclosureCompleteness.Finding> checks)
        {
            if (checks.Count == 0) return "";
            StringBuilder html = new StringBuilder("<h3>Working disclosure catalogue</h3><ul>");
            foreach (NORMDisclosureCompleteness.Finding check in checks)
            {
                html.Append("<li><strong>").Append(Enc(check.Check.Destination + " · " + check.Check.Title))
                    .Append("</strong> ").Append(Enc(check.Result + ". " + check.Detail)).Append("</li>");
            }
            return html.Append("</ul>").ToString();
        }

        private string BuildNarratives(List<NORMReportingFramework.Disclosure> values)
        {
            StringBuilder html = new StringBuilder();
            for (int i = 0; i < values.Count; i++)
            {
                NORMReportingFramework.Disclosure item = values[i];
                if (!item.Required || !item.RequiresNarrative) { continue; }
                string narrative = item.Narrative ?? "";
                string preparationStatus = String.IsNullOrEmpty(item.NarrativeStatus) ? "Draft" : item.NarrativeStatus;
                html.Append("<details class=\"norm-policy-card\"")
                    .Append(item.Code == "OVERVIEW" || String.IsNullOrWhiteSpace(narrative) ? " open" : "")
                    .Append("><summary><span><b>").Append(Enc(item.NoteRef ?? item.SectionCode)).Append("</b><strong>")
                    .Append(Enc(item.Title)).Append("</strong></span><em class=\"").Append(CssStatus(preparationStatus)).Append("\">")
                    .Append(Enc(preparationStatus)).Append("</em></summary><div><label><span>Entity wording</span><textarea rows=\"7\" name=\"narrative_")
                    .Append(Enc(item.Code)).Append("\">").Append(Enc(narrative)).Append("</textarea></label>")
                    .Append("<label class=\"norm-policy-status\"><span>Preparation status</span><select name=\"narrativeStatus_")
                    .Append(Enc(item.Code)).Append("\">").Append(StatusOptions(item.NarrativeStatus)).Append("</select></label>")
                    .Append("<p>").Append(Enc(item.Guidance)).Append("</p></div></details>");
            }
            return html.Length == 0 ? "<div class=\"norm-empty\">No narrative disclosures are required by the selected profile.</div>" : html.ToString();
        }

        private string BuildWorkflow(DataTable table)
        {
            if (table.Rows.Count == 0) { return "<div class=\"norm-empty\">Workflow items will appear for the selected run.</div>"; }
            StringBuilder html = new StringBuilder("<table><thead><tr><th>Module and deliverable</th><th>Preparer</th><th>Reviewer</th><th>Status</th><th>Working note</th></tr></thead><tbody>");
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow row = table.Rows[i];
                string id = NORMHelper.Long(row, "WorkflowItemId").ToString();
                html.Append("<tr><td><small>").Append(Enc(NORMHelper.Str(row, "ModuleCode").Replace("_", " "))).Append("</small><strong>")
                    .Append(Enc(NORMHelper.Str(row, "ItemLabel"))).Append("</strong></td><td><input name=\"workflowOwner_").Append(id)
                    .Append("\" value=\"").Append(Enc(NORMHelper.Str(row, "OwnerUserId"))).Append("\" placeholder=\"Assign preparer\"></td><td><input name=\"workflowReviewer_")
                    .Append(id).Append("\" value=\"").Append(Enc(NORMHelper.Str(row, "ReviewerUserId"))).Append("\" placeholder=\"Assign reviewer\"></td><td><select name=\"workflowStatus_")
                    .Append(id).Append("\">").Append(WorkflowStatusOptions(NORMHelper.Str(row, "StatusCode"))).Append("</select></td><td><input name=\"workflowComment_")
                    .Append(id).Append("\" value=\"").Append(Enc(NORMHelper.Str(row, "Commentary"))).Append("\" placeholder=\"Decision, blocker or next step\"></td></tr>");
            }
            html.Append("</tbody></table>");
            return html.ToString();
        }

        private string BuildManualInputs(DataTable table)
        {
            if (!EnhancementsInstalled)
                return "<div class=\"norm-empty\">Run <code>sql/NORM_05_StatementDemoEnhancements.sql</code> to enable controlled manual schedules.</div>";
            StringBuilder html = new StringBuilder("<div class=\"norm-manual-grid\">");
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow row = table.Rows[i];
                string id = NORMHelper.Long(row, "ManualInputId").ToString(CultureInfo.InvariantCulture);
                string type = NORMHelper.Str(row, "InputTypeCode");
                html.Append("<article class=\"norm-manual-card\"><header><div><span>")
                    .Append(Enc(type.Replace("Analysis", " analysis"))).Append("</span><strong>")
                    .Append(Enc(NORMHelper.Str(row, "InputLabel"))).Append("</strong></div><em>")
                    .Append(Enc(NORMHelper.Str(row, "DisclosureCode"))).Append("</em></header>");
                if (!String.Equals(type, "Commentary", StringComparison.OrdinalIgnoreCase))
                {
                    html.Append("<div class=\"norm-manual-values\"><label><span>Current year ($'000)</span><input type=\"number\" step=\"0.001\" name=\"manualCurrent_")
                        .Append(id).Append("\" value=\"").Append(NumberValue(row, "AmountCurrent")).Append("\"></label>")
                        .Append("<label><span>Comparative ($'000)</span><input type=\"number\" step=\"0.001\" name=\"manualPrior_")
                        .Append(id).Append("\" value=\"").Append(NumberValue(row, "AmountPrior")).Append("\"></label></div>");
                }
                html.Append("<label><span>Evidence / workbook reference</span><input name=\"manualEvidence_").Append(id)
                    .Append("\" value=\"").Append(Enc(NORMHelper.Str(row, "EvidenceReference"))).Append("\" placeholder=\"Workbook, tab, cell or attachment\"></label>")
                    .Append("<label><span>").Append(String.Equals(type, "Commentary", StringComparison.OrdinalIgnoreCase) ? "Commentary" : "Preparation note")
                    .Append("</span><textarea rows=\"3\" name=\"manualCommentary_").Append(id).Append("\">")
                    .Append(Enc(NORMHelper.Str(row, "Commentary"))).Append("</textarea></label>")
                    .Append("<label><span>Status</span><select name=\"manualStatus_").Append(id).Append("\">")
                    .Append(ManualStatusOptions(NORMHelper.Str(row, "StatusCode"))).Append("</select></label></article>");
            }
            html.Append("</div>");
            return html.ToString();
        }

        private string BuildBudgetFigures(DataTable table)
        {
            if (!EnhancementsInstalled)
                return "<div class=\"norm-empty\">Install the NORM statement enhancement objects to enable Original Budget inputs.</div>";
            StringBuilder html = new StringBuilder("<div class=\"norm-workflow-table norm-budget-register\"><table><thead><tr><th>Statement line</th><th>Original Budget ($'000)</th><th>Source system</th><th>Source reference / report</th><th>Status</th></tr></thead><tbody>");
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow row = table.Rows[i];
                string id = NORMHelper.Long(row, "BudgetFigureId").ToString(CultureInfo.InvariantCulture);
                html.Append("<tr><td><small>").Append(Enc(NORMHelper.Str(row, "StatementCode"))).Append("</small><strong>")
                    .Append(Enc(NORMHelper.Str(row, "LineCode"))).Append("</strong></td><td><input type=\"number\" step=\"0.001\" name=\"budgetAmount_")
                    .Append(id).Append("\" value=\"").Append(NumberValue(row, "OriginalBudget")).Append("\"></td><td><input name=\"budgetSystem_")
                    .Append(id).Append("\" value=\"").Append(Enc(NORMHelper.Str(row, "SourceSystem"))).Append("\" placeholder=\"ERP / budget system\"></td><td><input name=\"budgetReference_")
                    .Append(id).Append("\" value=\"").Append(Enc(NORMHelper.Str(row, "SourceReference"))).Append("\" placeholder=\"Approved budget report or extract\"></td><td><select name=\"budgetStatus_")
                    .Append(id).Append("\">").Append(BudgetStatusOptions(NORMHelper.Str(row, "StatusCode"))).Append("</select></td></tr>");
            }
            html.Append("</tbody></table></div>");
            return html.ToString();
        }

        private string BuildCashFlowJournals(DataTable table)
        {
            if (!EnhancementsInstalled)
                return "<div class=\"norm-empty\">Install the NORM statement enhancement objects to enable cash-flow journals.</div>";
            StringBuilder html = new StringBuilder("<div class=\"norm-workflow-table norm-cf-journals\"><table><thead><tr><th>Journal and description</th><th>Cash-flow category</th><th>Amount ($'000)</th><th>Evidence</th><th>Status</th></tr></thead><tbody>");
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow row = table.Rows[i];
                string id = NORMHelper.Long(row, "CashFlowJournalId").ToString(CultureInfo.InvariantCulture);
                html.Append(CashFlowJournalRow(id, NORMHelper.Str(row, "JournalReference"), NORMHelper.Str(row, "JournalDescription"),
                    NORMHelper.Str(row, "CashFlowClass"), NumberValue(row, "Amount"), NORMHelper.Str(row, "EvidenceReference"),
                    NORMHelper.Str(row, "StatusCode"), false));
            }
            html.Append(CashFlowJournalRow("new", "", "", "Payments to suppliers", "", "", "Draft", true));
            html.Append("</tbody></table></div>");
            return html.ToString();
        }

        private string CashFlowJournalRow(string id, string reference, string description, string cashClass,
            string amount, string evidence, string status, bool isNew)
        {
            return "<tr" + (isNew ? " class=\"norm-new-row\"" : "") + "><td><input name=\"cfReference_" + id + "\" value=\"" + Enc(reference) + "\" placeholder=\"" + (isNew ? "New journal reference" : "Reference") + "\"><input name=\"cfDescription_" + id + "\" value=\"" + Enc(description) + "\" placeholder=\"Non-cash adjustment or reclassification\"></td>" +
                "<td><select name=\"cfClass_" + id + "\">" + CashClassOptions(cashClass) + "</select></td>" +
                "<td><input type=\"number\" step=\"0.001\" name=\"cfAmount_" + id + "\" value=\"" + Enc(amount) + "\"></td>" +
                "<td><input name=\"cfEvidence_" + id + "\" value=\"" + Enc(evidence) + "\" placeholder=\"Working paper reference\"></td>" +
                "<td><select name=\"cfStatus_" + id + "\">" + CashStatusOptions(status) + "</select></td></tr>";
        }

        private string CashClassOptions(string selected)
        {
            return Options(new string[,] {
                { "Receipts from Government", "Operating - receipts from Government" },
                { "Receipts from customers", "Operating - customer receipts" },
                { "Payments to employees", "Operating - employees" },
                { "Payments to suppliers", "Operating - suppliers" },
                { "Purchase of property plant and equipment", "Investing - PPE purchases" },
                { "Proceeds from sales of property plant and equipment", "Investing - PPE sales" },
                { "Contributed equity", "Financing - contributed equity" },
                { "Principal payments of lease liabilities", "Financing - lease principal" }
            }, selected);
        }

        private string ManualStatusOptions(string selected)
        {
            return Options(new string[,] { { "NotStarted", "Not started" }, { "Draft", "Draft" }, { "Prepared", "Prepared" }, { "Validated", "Validated" } }, selected);
        }

        private string CashStatusOptions(string selected)
        {
            return Options(new string[,] { { "Draft", "Draft" }, { "Prepared", "Prepared" }, { "Approved", "Approved" }, { "Posted", "Posted" } }, selected);
        }

        private string BudgetStatusOptions(string selected)
        {
            return Options(new string[,] { { "Loaded", "Loaded" }, { "Prepared", "Prepared" }, { "Validated", "Validated" } }, selected);
        }

        private string NumberValue(DataRow row, string column)
        {
            return row.IsNull(column) ? "" : Convert.ToDecimal(row[column]).ToString("0.###", CultureInfo.InvariantCulture);
        }

        private decimal? DecimalValue(string value)
        {
            decimal parsed;
            if (Decimal.TryParse(value, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out parsed)) return parsed;
            if (Decimal.TryParse(value, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out parsed)) return parsed;
            return null;
        }

        private string Options(string[,] values, string selected)
        {
            StringBuilder html = new StringBuilder();
            for (int i = 0; i < values.GetLength(0); i++)
            {
                html.Append("<option value=\"").Append(Enc(values[i, 0])).Append("\"")
                    .Append(String.Equals(values[i, 0], selected, StringComparison.OrdinalIgnoreCase) ? " selected" : "")
                    .Append(">").Append(Enc(values[i, 1])).Append("</option>");
            }
            return html.ToString();
        }

        private string StatusOptions(string selected)
        {
            return Options(new string[,] { { "RolledForward", "Rolled forward—confirm" }, { "Template", "PRIMA template—edit" }, { "Draft", "Draft" }, { "Prepared", "Prepared" }, { "Reviewed", "Reviewed" }, { "Approved", "Approved" } }, selected);
        }

        private string WorkflowStatusOptions(string selected)
        {
            return Options(new string[,] { { "NotStarted", "Not started" }, { "InProgress", "In progress" }, { "Prepared", "Prepared" }, { "Reviewed", "Reviewed" }, { "Approved", "Approved" }, { "Blocked", "Blocked" } }, selected);
        }

        private string CssStatus(string value)
        {
            return (value ?? "").ToLowerInvariant().Replace(" ", "-");
        }

        private string Enc(string value) { return HttpUtility.HtmlEncode(value ?? ""); }

        private string DecimalText(decimal? value)
        {
            return value.HasValue ? value.Value.ToString("0.###", CultureInfo.InvariantCulture) : "";
        }
    }
}
