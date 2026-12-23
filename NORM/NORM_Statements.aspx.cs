using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

namespace CPlatform.NORM
{
    public partial class NORM_Statements : NORMBasePage
    {
        protected override bool RequiresPrepareAccess { get { return false; } }
        protected string NormDataJson = "{}";
        protected bool CanPrepare = false;
        protected bool IsDraftReview;
        protected int selectedReleaseId;
        protected int selectedRunId;
        protected string AccountingMessage = "";
        protected bool ReconciliationRequested
        {
            get { return Request.QueryString["reconcile"] == "soci"; }
        }

        private Dictionary<string, int?[]> references;
        protected bool EligibleDraft;

        private string stageReply;
        private bool sendingReferenceWorkbook;
        protected override void Render(System.Web.UI.HtmlTextWriter writer)
        {
            if(sendingReferenceWorkbook) return;
            if(stageReply==null) base.Render(writer);
            else {Response.ContentType="application/json";writer.Write(stageReply);}
        }
        private bool Staging {
            get {return Request.HttpMethod=="POST" && Request.Form["stage"]=="1" &&
                new[]{"rounding","journal","removeJournal","map","equityMap","cash","removeCash","calculate"}.Contains(Request.Form["accountingAction"]);}
        }

        protected void Page_Load(object sender, EventArgs e)
        {
            CanPrepare = NORMHelper.HasPrepareAccess();
            if(Staging){
                Context.Items["NORM.Stage"]=true;
                if(Request.Form["accountingAction"]!="calculate")Context.Items["NORM.CountStage"]=true;
            }
            selectedRunId = ResolveRunId();
            int stale;
            if(!Staging && selectedRunId==0 && CanPrepare && ReconciliationRequested && Int32.TryParse(Request.QueryString["run"],out stale) && Session["NORM.Staged."+NORMHelper.CurrentUserId()+"."+stale]!=null){
                int r=Convert.ToInt32(NORMHelper.Scalar("SELECT ConfigurationReleaseId FROM dbo.tblNORM_CalculationRun WHERE CalculationRunId=@r",NORMHelper.P("@r",stale)));
                Response.Redirect("NORM_Mapping.aspx?release="+r+"&reconcile=soci&pending=1",true);
            }
            if (Request.HttpMethod == "POST" && Request.Form["accountingAction"] != null)
            {
                bool publication=Request.Form["accountingAction"]=="layout";
                bool layout=publication && Request.Form["inline"]=="1";
                if(publication && ReconciliationRequested && CanPrepare && selectedRunId>0 &&
                   (String.IsNullOrEmpty(Request.Form["accountingToken"]) ||
                    Request.Form["accountingToken"]!=Session["NORM.AccountingToken."+NORMHelper.CurrentUserId()] as string)){
                    Response.StatusCode=403;
                    Response.TrySkipIisCustomErrors=true;
                    if(layout){
                        stageReply=new JavaScriptSerializer().Serialize(new {expired=true});
                        return;
                    }
                    // A pre-upgrade form still has its attempted settings in the same tab.
                    AccountingMessage="Editing session expired. Review the restored publication settings and save again.";
                }
                else EditAccounting();
                if(layout){
                    stageReply=new JavaScriptSerializer().Serialize(new {saved=layoutSaved,message=AccountingMessage});
                    return;
                }
                if(Staging){
                    stageReply=new JavaScriptSerializer().Serialize(new {message=AccountingMessage,run=batchRun,pending=NORMMappingManagement.PendingCount(batchRelease)});
                    return;
                }
                if(sendingReferenceWorkbook || Response.IsRequestBeingRedirected) return;
            }
            if (selectedRunId > 0)
            {
                var payload = BuildPayload(selectedRunId);
                if (IsDraftReview && !NORMHelper.CanAccessStatementRun(selectedRunId))
                    throw new System.Web.HttpException(403, "The draft changed. Calculate a fresh review from Mapping.");
                if (CanPrepare && payload.ContainsKey("meta")) Session["NORM.ActiveRun." + NORMHelper.CurrentUserId()] = selectedRunId;
                NormDataJson = NORMPublication.Describe(Serialise(payload),displayNames);
            }
        }

        private bool layoutSaved;
        private int batchRun,batchRelease;
        private void EditAccounting()
        {
            string user = NORMHelper.CurrentUserId();
            if (!ReconciliationRequested || !CanPrepare || selectedRunId <= 0 ||
                !String.Equals(Session["NORM.AccountingToken." + user] as string, Request.Form["accountingToken"], StringComparison.Ordinal) ||
                String.IsNullOrEmpty(Request.Form["accountingToken"]))
                throw new System.Web.HttpException(403, "Open the current reconciliation before changing the draft.");
            int release = Convert.ToInt32(NORMHelper.Scalar(
                "SELECT ConfigurationReleaseId FROM dbo.tblNORM_CalculationRun WHERE CalculationRunId=@run",
                NORMHelper.P("@run", selectedRunId)));
            batchRelease=release;
            bool prior = Request.Form["accountingPrior"] == "1";
            string action = Request.Form["accountingAction"];
            string cashSelection = "";
            try
            {
                if(Staging && action=="calculate"){
                    NORMMappingManagement.VerifyBatch(selectedRunId,release);
                    batchRun=NORMMappingManagement.CalculateDraftReview(release,user);
                    NORMMappingManagement.FinishBatch(selectedRunId);
                    return;
                }
                if(action=="layout"){
                    string json=Request.Unvalidated.Form["layout"];
                    if(Request.Form["inline"]=="1")
                        json=System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(Request.Form["layout64"]));
                    NORMMappingManagement.SaveLayout(selectedRunId,release,Request.Form["version"],json);
                    layoutSaved=true;
                    AccountingMessage="Publication settings saved. Check Publication preview.";
                    return;
                }
                if(action=="scope")
                {
                    NORMMappingManagement.Applicability(selectedRunId,release,Request.Form["topic"],Request.Form["include"]=="1",Request.Form["reason"]);
                    AccountingMessage="Disclosure profile saved. Review the applicable content in Publication preview.";
                    return;
                }
                if(action=="assets")
                {
                    NORMMappingManagement.SaveAssets(selectedRunId,release,prior,Request.Form["register"]);
                    AccountingMessage="Asset register saved. Check the movements and cash reconciliation.";
                    return;
                }
                if(action=="acknowledge")
                {
                    NORMMappingManagement.AcknowledgeDifference(selectedRunId,release,Request.Form["decisionKey"],Request.Form["reason"]);
                    string source=Request.Form["accountingReturn"]??"";
                    if(!System.Text.RegularExpressions.Regex.IsMatch(source,"^(note-[a-z0-9-]{1,12}|sofp|soce|scf|soci)$")) source="soci";
                    Response.Redirect("NORM_Statements.aspx?reconcile=soci&run="+selectedRunId+"#"+source,false);
                    Context.ApplicationInstance.CompleteRequest();
                    return;
                }
                if(action=="preview" || action=="template")
                {
                    ReferenceBook(release,action=="preview");
                    return;
                }
                if(action=="adopt")
                {
                    NORMMappingManagement.AdoptCash(selectedRunId,release,Request.Form["reason"]);
                    AccountingMessage="Published comparative cash adopted.";
                    return;
                }
                if (action == "reference")
                {
                    int year;
                    Int32.TryParse(Request.Form["referenceYear"], out year);
                    NORMMappingManagement.SaveReference(selectedRunId, release, year, Request.Form["version"], Request.Form["reason"], Request.Form["figures"]);
                    AccountingMessage = "Reference saved. Calculated figures are unchanged.";
                    return;
                }
                if(action=="adoptEquity")
                    NORMMappingManagement.AdoptEquity(selectedRunId,release,Request.Form["reason"],
                        new[]{Request.Form["con"],Request.Form["ret"],Request.Form["res"]},Request.Form["formal"]=="1");
                else if(action=="cash" || action=="removeCash")
                {
                    int id;
                    string json=Request.Form["accountingEntries"]??"[]";
                    if(!Int32.TryParse(Request.Form["accountingJournalId"],out id)||json.Length>24000) throw new NORMMappingManagement.DraftAccountingException("Check journal and line count.");
                    int saved=NORMMappingManagement.SaveCash(selectedRunId,release,prior,id,Request.Form["reason"],Request.Form["nonCash"]=="1",
                        new JavaScriptSerializer().Deserialize<NORMMappingManagement.CashEntry[]>(json),action=="removeCash");
                    cashSelection="&cashJournal="+saved+"&cashPrior="+(prior?"1":"0");
                }
                else if (action == "rounding")
                {
                    int amount;
                    if (!Int32.TryParse(Request.Form["accountingAmount"], NumberStyles.Integer, CultureInfo.InvariantCulture, out amount))
                        throw new InvalidOperationException("Enter a whole number in A$ thousands. Enter zero to remove the adjustment.");
                    NORMMappingManagement.SavePresentationAdjustment(selectedRunId, release, prior, Request.Form["accountingLine"], amount);
                }
                else if(action=="equityMap")
                {
                    string json=Request.Form["accountingEntries"];
                    if(String.IsNullOrEmpty(json) || json.Length>32000) throw new NORMMappingManagement.DraftAccountingException("Check the equity mappings.");
                    var edits=new JavaScriptSerializer().Deserialize<NORMMappingManagement.EquityRule[]>(json);
                    NORMMappingManagement.MapEquity(selectedRunId,release,edits,Request.Form["accountingReason"]);
                }
                else if (action == "map")
                    NORMMappingManagement.MapDraftAccount(selectedRunId, release, prior, Request.Form["accountingGl"],
                        Request.Form["accountingTarget"], Request.Form["accountingCash"], Request.Form["accountingReason"]);
                else if (action == "journal" || action == "removeJournal")
                {
                    int id;
                    if (!Int32.TryParse(Request.Form["accountingJournalId"], out id) || id < 0)
                        throw new InvalidOperationException("Select a draft journal.");
                    string json = action == "journal" ? Request.Form["accountingEntries"] : "[]";
                    if (String.IsNullOrEmpty(json) || json.Length > 24000) throw new InvalidOperationException("Journal lines are unavailable.");
                    var entries = new JavaScriptSerializer().Deserialize<NORMMappingManagement.DraftJournalLine[]>(json);
                    int saved=NORMMappingManagement.SaveAccountingJournal(selectedRunId, release, prior, id,
                        Request.Form["accountingDescription"], entries, action == "removeJournal", Request.Form["formal"]=="1");
                    cashSelection="&journal="+(action=="journal"?saved:0)+"&journalPrior="+(prior?"1":"0");
                }
                else throw new InvalidOperationException("This accounting action is unavailable.");
            }
            catch (NORMMappingManagement.DraftAccountingException error)
            {
                Response.StatusCode = 400;
                Response.TrySkipIisCustomErrors = true;
                AccountingMessage = error.Message;
                return;
            }
            catch (Exception error)
            {
                AccountingMessage = NORMErrorHandling.UserMessage(error, Context, "Mapping");
                return;
            }
            if(Staging)return;
            int updated = NORMMappingManagement.CalculateDraftReview(release, user);
            string fragment = Request.Form["accountingReturn"] ?? "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(fragment, "^(note-[a-z0-9-]{1,12}|sofp|soce|scf|soci)$")) fragment = "soci";
            Response.Redirect("NORM_Statements.aspx?reconcile=soci&run=" + updated.ToString(CultureInfo.InvariantCulture) + cashSelection + "#" + fragment, true);
        }

        private object preview;
        private void ReferenceBook(int release,bool upload)
        {
            if(!NORMHelper.HasAdminAccess() || !NORMHelper.CanAccessStatementRun(selectedRunId))
                throw new UnauthorizedAccessException();
            var context=NORMHelper.Query("SELECT EntityCode,FinancialYear FROM dbo.tblNORM_ConfigurationRelease WHERE ConfigurationReleaseId=@r",NORMHelper.P("@r",release)).Rows[0];
            int fy=NORMHelper.Int(context,"FinancialYear");
            string heading=context["EntityCode"]+" #"+release+" FY"+fy+" A$000";
            var labels=new Dictionary<string,string>();
            foreach(DataRow r in NORMHelper.Query("SELECT LineCode,LineLabel FROM dbo.tblNORM_StatementLine WHERE ConfigurationReleaseId=@r AND IsDeactivated=0 AND LineCode IS NOT NULL ORDER BY StatementCode,SeqNo",NORMHelper.P("@r",release)).Rows)
                labels[NORMHelper.Str(r,"LineCode")]=NORMHelper.Str(r,"LineLabel");
            labels["CF_CSH_OPEN"]="Opening cash";
            labels["CF_CSH_CLOSE"]="Closing cash";
            labels["CF_CSH_CHANGE"]="Movement in cash";
            foreach(var code in NORMReconciliationReference.EquityCodes) if(!labels.ContainsKey(code)) labels[code]=code.Replace('_',' ');
            if(!upload)
            {
                using(var book=new OfficeOpenXml.ExcelPackage())
                {
                    var sheet=book.Workbook.Worksheets.Add("References");
                    sheet.Cells[1,1].Value=heading;
                    sheet.Cells[1,2].Value="Description";
                    sheet.Cells[1,3].Value=fy;
                    sheet.Cells[1,4].Value=fy-1;
                    int i=1;
                    foreach(var pair in labels){sheet.Cells[++i,1].Value=pair.Key;sheet.Cells[i,2].Value=pair.Value;}
                    sheet.Column(1).Width=42;sheet.Column(2).Width=65;sheet.Column(3).Width=sheet.Column(4).Width=17;
                    sheet.View.FreezePanes(2,3);
                    byte[] content=book.GetAsByteArray();
                    string filename=NORMDownloads.Release(release,true);
                    Response.Clear();
                    Response.ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                    Response.AddHeader("Content-Disposition","attachment; filename="+filename);
                    Response.BinaryWrite(content);
                    // Response.End aborts the request thread and enters the accounting error handler.
                    sendingReferenceWorkbook=true;
                    Context.ApplicationInstance.CompleteRequest();
                }
                return;
            }
            var file=Request.Files["book"];
            if(file==null || file.ContentLength>2000000 || !file.FileName.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase))
                throw new NORMMappingManagement.DraftAccountingException("Use the reference .xlsx template up to 2 MB.");
            using(var book=new OfficeOpenXml.ExcelPackage(new System.IO.MemoryStream(new System.IO.BinaryReader(file.InputStream).ReadBytes(file.ContentLength))))
            {
                var sheet=book.Workbook.Worksheets["References"];
                if(sheet==null || sheet.Dimension==null || sheet.Dimension.End.Row>5000 || sheet.Cells[1,1].Text!=heading ||
                    sheet.Cells[1,3].Text!=fy.ToString() || sheet.Cells[1,4].Text!=(fy-1).ToString())
                    throw new NORMMappingManagement.DraftAccountingException("Download the template for "+heading+" and check both years.");
                var rows=new List<object>();
                for(int i=2;i<=sheet.Dimension.End.Row;i++)
                {
                    string code=sheet.Cells[i,1].Text.Trim();
                    string label;
                    bool matched=labels.TryGetValue(code,out label);
                    for(int j=3;j<=4;j++)
                    {
                        var cell=sheet.Cells[i,j];
                        if(!String.IsNullOrEmpty(cell.Formula)) throw new NORMMappingManagement.DraftAccountingException("Paste values only. Check row "+i+".");
                        if(cell.Value!=null) rows.Add(new {year=fy+3-j,code,label,matched,value=Convert.ToString(cell.Value,CultureInfo.InvariantCulture)});
                    }
                }
                preview=rows;
            }
        }

        private int ResolveRunId()
        {
            string value = Request.QueryString["run"];
            int requested;
            if (ReconciliationRequested)
            {
                if (value == null && CanPrepare)
                {
                    int match=NORMDisclosureEvidence.FindNihracsDraftStatementRun(null);
                    if(match>0) return match;
                }
                if (Int32.TryParse(value, out requested) && requested > 0 &&
                    (NORMMappingManagement.BatchRevision(requested)!=null || NORMDisclosureEvidence.FindNihracsDraftStatementRun(requested) == requested))
                    return requested;
                Response.StatusCode = 403;
                Response.TrySkipIisCustomErrors = true;
                return 0;
            }
            if (value == null)
            {
                object active = Session["NORM.ActiveRun." + NORMHelper.CurrentUserId()];
                if (CanPrepare && active is int && NORMHelper.CanAccessStatementRun((int)active)) return (int)active;
                if (CanPrepare) Response.Redirect("NORM_Workspace.aspx#configuration", true);
                return NORMHelper.LatestAccessibleCompletedRun();
            }
            if (!Int32.TryParse(value, out requested) || requested <= 0 || !NORMHelper.CanAccessStatementRun(requested))
            { throw new System.Web.HttpException(403, "This calculation is unavailable. If the mapping draft changed, calculate a fresh review from Mapping."); }
            return requested;
        }

        private string displayNames;
        private Dictionary<string, object> BuildPayload(int runId)
        {
            DataTable contextTable = NORMHelper.Query(
                "SELECT r.CalculationRunId,r.RunGuid,r.InputFingerprint,r.CompletedUtc," +
                "i.ImportId,i.FinancialYear,i.EntityCode,i.SourceType,i.SourceFileName,i.SourceFileHash,i.[RowCount] AS [RowCount]," +
                "i.TotalDebit,i.TotalCredit,i.NetBalance,i.ImportedUtc,i.IsTestBreak,i.ParentImportId," +
                "c.ConfigurationReleaseId,c.VersionCode,c.ReleaseLabel,COALESCE(r.ReportingEntityName,i.EntityCode) AS EntityName," +
                "CASE WHEN " + NORMHelper.StandardRunPredicate + " THEN 0 ELSE 1 END AS IsDraftReview " +
                "FROM dbo.tblNORM_CalculationRun r " +
                "INNER JOIN dbo.tblNORM_Import i ON i.ImportId = r.ImportId " +
                "INNER JOIN dbo.tblNORM_ConfigurationRelease c ON c.ConfigurationReleaseId = r.ConfigurationReleaseId " +
                "WHERE r.CalculationRunId = @run AND r.StatusCode = 'Complete' AND r.IsDeactivated = 0",
                NORMHelper.P("@run", runId));
            if (contextTable.Rows.Count == 0) { return new Dictionary<string, object>(); }
            DataRow context = contextTable.Rows[0];
            int releaseId = NORMHelper.Int(context, "ConfigurationReleaseId");
            selectedReleaseId = releaseId;
            IsDraftReview = Convert.ToBoolean(context["IsDraftReview"]);

            Dictionary<string, object> payload = new Dictionary<string, object>();
            Dictionary<string, object> meta = new Dictionary<string, object>();
            int fy = NORMHelper.Int(context, "FinancialYear");
            string entityCode = NORMHelper.Str(context, "EntityCode");
            int importId = NORMHelper.Int(context, "ImportId");
            bool hierarchy = NORMReportingFramework.UsesNihracsHierarchy(entityCode, fy, releaseId);
            EligibleDraft = hierarchy && IsDraftReview && NORMDisclosureEvidence.FindNihracsDraftStatementRun(runId) == runId;
            if (EligibleDraft)
            {
                references = NORMReconciliationReference.Load(releaseId);
                payload["baseline"] = references;
                var annual=NORMHelper.Query("SELECT s.ReportingStream,a.CalculationRunId FROM dbo.tblNORM_AnnualSet s LEFT JOIN dbo.tblNORM_AnnualApproval a ON a.ConfigurationReleaseId=s.PreviousReleaseId WHERE s.ConfigurationReleaseId=@r",NORMHelper.P("@r",releaseId));
                if(annual.Rows.Count==1)
                {
                    meta["stream"]=annual.Rows[0]["ReportingStream"];
                    if(!annual.Rows[0].IsNull("CalculationRunId")) meta["approvedPrior"]=annual.Rows[0]["CalculationRunId"];
                }
            }
            if (ReconciliationRequested)
            {
                if (!EligibleDraft)
                    throw new System.Web.HttpException(403, "The selected draft is unavailable.");
                payload["reconciliation"] = references;
                payload["referenceHistory"] = NORMReconciliationReference.History(releaseId).AsEnumerable().Select(r=> new {
                    year=r["FinancialYear"], code=r["LineCode"], value=r["Amount"], version=r["VersionLabel"],
                    source=r["SourceLocation"], actor=r["Actor"], recorded=NORMHelper.Canberra(Convert.ToDateTime(r["RecordedUtc"]).ToString("u")) }).ToList();
                payload["canReference"] = NORMHelper.HasAdminAccess() && Convert.ToInt32(NORMHelper.Scalar(
                    "SELECT COUNT(*) FROM dbo.tblNORM_AnnualSet WHERE ConfigurationReleaseId=@id AND AllowExternal=1 AND PreviousReleaseId IS NULL",NORMHelper.P("@id",releaseId)))==1;
            }
            int comparativeRun = hierarchy ? NORMStatementEngine.ComparativeRunId(runId) : 0;
            meta["comparativeRun"] = comparativeRun;
            if(EligibleDraft) {
                payload["preview"]=preview;
                var adoption=NORMReconciliationReference.Adoption(releaseId,comparativeRun);
                if(adoption.Rows.Count>0) payload["adopted"]=adoption.Rows[0]["SourceLocation"];
            }
            Dictionary<long, List<Dictionary<string, object>>> lineage = LoadLineage(runId);
            if (comparativeRun > 0)
            {
                foreach (var item in LoadLineage(comparativeRun)) lineage.Add(item.Key, item.Value);
                DataRow prior = NORMHelper.Query("SELECT i.ImportId,i.SourceFileName,i.SourceFileHash,r.InputFingerprint " +
                    "FROM dbo.tblNORM_CalculationRun r JOIN dbo.tblNORM_Import i ON i.ImportId=r.ImportId " +
                    "WHERE r.CalculationRunId=@run", NORMHelper.P("@run", comparativeRun)).Rows[0];
                meta["priorImportId"] = NORMHelper.Int(prior, "ImportId");
                meta["priorFile"] = NORMHelper.Str(prior, "SourceFileName");
                meta["priorFileHash"] = NORMHelper.Str(prior, "SourceFileHash");
                meta["priorFingerprint"] = NORMHelper.Str(prior, "InputFingerprint");
            }
            Dictionary<string, decimal> budgets = NORMStartOfYearSetup.LoadOriginalBudgetFigures(entityCode, fy);
            Dictionary<string, decimal> priorFigures = NORMStartOfYearSetup.LoadPriorActualFigures(entityCode, fy);
            Dictionary<string, decimal> priorAssetMovements = NORMStartOfYearSetup.LoadPriorAssetMovementFigures(entityCode, fy);
            meta["runId"] = runId;
            meta["statementFile"] = NORMDownloads.Name(NORMHelper.Str(context,"EntityCode"),fy,"Financial_Statements","Draft","Run"+runId,"");
            meta["runGuid"] = Convert.ToString(context["RunGuid"]);
            meta["fingerprint"] = NORMHelper.Str(context, "InputFingerprint");
            meta["importId"] = importId;
            meta["entity"] = NORMHelper.Str(context, "EntityName") ?? NORMHelper.Str(context, "EntityCode");
            meta["fy"] = (fy - 1).ToString() + "\u2013" + (fy % 100).ToString("D2");
            meta["yearCurrent"] = fy;
            meta["yearPrior"] = fy - 1;
            meta["release"] = NORMHelper.Str(context, "VersionCode");
            meta["releaseLabel"] = EligibleDraft ? context["EntityName"]+" FY"+fy : NORMHelper.Str(context,"ReleaseLabel");
            meta["file"] = NORMHelper.Str(context, "SourceFileName");
            meta["fileHash"] = NORMHelper.Str(context, "SourceFileHash");
            meta["sourceType"] = NORMHelper.Str(context, "SourceType");
            meta["rowCount"] = NORMHelper.Int(context, "RowCount");
            meta["netBalance"] = NORMHelper.Dec(context, "NetBalance");
            meta["isTestBreak"] = Convert.ToBoolean(context["IsTestBreak"]);
            meta["parentImportId"] = context.IsNull("ParentImportId") ? (object)null : NORMHelper.Int(context, "ParentImportId");
            meta["completedUtc"] = Convert.ToString(context["CompletedUtc"]);
            meta["draftReview"] = IsDraftReview;
            if (Request.QueryString["manual"] == "1") meta["draftReview"] = true;
            meta["canPrepare"] = CanPrepare && !IsDraftReview;
            meta["reportingUrl"] = CanPrepare && !IsDraftReview ? "NORM_Reporting.aspx?run=" + runId.ToString() : "";
            payload["meta"] = meta;
            payload["sourceFiles"] = LoadSourceFiles(importId, runId);

            // Share the authorised read snapshot within this response only. Decisions
            // always read current sources again in their own transaction.
            NORMReportingReview.View snapshot=null;
            if(CanPrepare && EligibleDraft && meta.ContainsKey("stream"))
                try {snapshot=NORMReportingReview.Load(runId);}catch(UnauthorizedAccessException){}
            NORMReportingFramework.ReportingProfile profile = NORMReportingFramework.LoadProfile(releaseId);
            List<object> statements = new List<object>();
            statements.Add(BuildStatement(releaseId, runId, "SOCI", "Statement of Comprehensive Income", lineage, budgets, priorFigures, comparativeRun));
            statements.Add(BuildStatement(releaseId, runId, "SOFP", "Statement of Financial Position", lineage, budgets, priorFigures, comparativeRun));
            if (!hierarchy)
            {
                statements.Add(BuildEquityStatement(runId, releaseId, lineage, budgets, priorFigures));
                statements.Add(BuildCashFlowStatement(runId, releaseId, lineage, budgets, priorFigures));
                payload["assetMovement"] = BuildAssetMovementStatement(runId, releaseId, lineage,
                    priorAssetMovements, priorFigures);
            }
            else if (EligibleDraft || (IsDraftReview && comparativeRun > 0))
            {
                var cashFlow = BuildDraftCashFlowStatement(runId, comparativeRun, lineage);
                if (cashFlow != null) statements.Add(cashFlow);
                if (EligibleDraft)
                {
                    equityPeriods=snapshot!=null && snapshot.Periods!=null ? snapshot.Periods : NORMEquity.Calculate(runId,comparativeRun);
                    AddDraftEquity(statements);
                    payload["openingEquity"]=equityPeriods[1].Adoption;
                    payload["equityChecks"]=equityPeriods.Select(p=>new {
                        year=p.Year, issues=p.Issues, difference=p.Difference, accounting=p.Accounting, presentation=p.Presentation, ok=p.Balanced,
                        displayOk=p.DisplayDifference==0, notes=p.Notes
                    }).ToArray();
                }
            }

            if (NORMAdministeredStatements.Required(profile))
            {
                NORMAdministeredStatements.Model administered = NORMAdministeredStatements.Load(runId, releaseId, entityCode);
                for (int i = 0; i < administered.Statements.Count; i++) statements.Add(AdministeredStatementPayload(administered.Statements[i]));
                statements.Add(AdministeredNotesPayload(administered.Notes));
                meta["administeredCurrentFallback"] = administered.UsesPublishedCurrentFallback;
            }
            List<NORMDisclosureCompleteness.Finding> disclosureChecks=snapshot==null?null:snapshot.Checks;
            var disclosures=disclosureChecks==null ? NORMReportingFramework.LoadDisclosures(runId,releaseId,profile,out disclosureChecks) : snapshot.Notes;
            if (ReconciliationRequested)
            {
                payload["reconciliationNotes"] = BuildReconciliationNotes(disclosures, releaseId, runId, comparativeRun, lineage);
                payload["accounting"] = BuildAccountingControls(fy, releaseId, importId,
                    meta.ContainsKey("priorImportId") ? (int)meta["priorImportId"] : 0);
            }
            NORMStatementEnhancements.ApplyManualInputs(runId, disclosures);
            var notes = BuildNotesStatement(disclosures);
            if (Convert.ToBoolean(meta["draftReview"])) AddManualSchedules(notes, runId, disclosureChecks);
            statements.Add(notes);
            payload["statements"] = statements;
            payload["profile"] = BuildProfilePayload(profile);
            payload["disclosures"] = BuildDisclosurePayload(disclosures);
            payload["narrativeBlocks"] = NORMNarrativeBlocks.Load(releaseId);
            if (CanPrepare && NORMNarrativeBlocks.Installed())
                meta["narrativeUrl"] = "NORM_Reporting.aspx?narratives=1&run=" + runId.ToString(CultureInfo.InvariantCulture);
            List<object> validations = LoadValidations(runId, comparativeRun > 0 ? fy : 0);
            if (comparativeRun > 0) validations.AddRange(LoadValidations(comparativeRun, fy - 1));
            if(snapshot==null || !snapshot.Annual)AppendDisclosureValidations(validations, disclosures, disclosureChecks);
            AppendDemoNoteReconciliations(validations, runId, disclosures);
            if(equityPeriods!=null) validations.RemoveAll(x=>{
                var entry=x as Dictionary<string,object>;
                return entry!=null && entry.ContainsKey("code") && new[]{"SOFP_BALANCES","NET_ASSETS_EQUAL_EQUITY"}.Contains(Convert.ToString(entry["code"]));
            });
            AppendEnhancementValidations(validations, runId);
            if (meta.ContainsKey("administeredCurrentFallback") && Convert.ToBoolean(meta["administeredCurrentFallback"]))
            {
                Dictionary<string, object> warning = new Dictionary<string, object>();
                warning["code"] = "ADMIN_CURRENT_PROVENANCE";
                warning["label"] = "Administered current-year source";
                warning["detail"] = "Published administered figures are being used as a controlled fallback until administered trial-balance mappings are activated.";
                warning["result"] = "Warning";
                warning["severity"] = "Review";
                validations.Add(warning);
            }
            if(equityPeriods!=null && meta.ContainsKey("stream"))
            {
                var assets=snapshot!=null && snapshot.Assets!=null?snapshot.Assets:NORMAssets.Load(releaseId,fy,runId,comparativeRun);
                payload["assets"]=assets;
                payload["publication"]=NORMPublication.Payload(releaseId);
                displayNames=NORMPublication.Descriptions(releaseId);
                if(snapshot!=null){
                    payload["amounts"]=snapshot.Amounts;
                    payload["underlying"]=snapshot.Underlying;
                    if(!String.IsNullOrEmpty(snapshot.PackHash))
                        meta["statementFile"]=NORMDownloads.Name(entityCode,fy,"Financial_Statements","Draft","Run"+runId+"_"+snapshot.PackHash.Substring(0,12),"");
                }
                payload["zeroDetails"]=NORMHelper.Query("SELECT LineCode FROM dbo.tblNORM_LineResult WHERE CalculationRunId IN (@r,@p) AND IsDeactivated=0 GROUP BY LineCode HAVING COUNT(*)=2 AND COUNT(DISTINCT CalculationRunId)=2 AND SUM(CASE WHEN ComputedAmount=0 AND ReportedAmount=0 THEN 1 ELSE 0 END)=2",NORMHelper.P("@r",runId),NORMHelper.P("@p",comparativeRun)).AsEnumerable().Select(x=>NORMHelper.Str(x,"LineCode")).ToArray();
                payload["scope"]=NORMReportingFramework.CapabilityDefinitions().Select(d=>new {
                    code=d.Code,label=d.Label,detail=d.Detail,
                    selected=profile.Requirements.ContainsKey(d.Code)?(bool?)profile.Requirements[d.Code]:null,
                    reason=profile.Rationales.ContainsKey(d.Code)?profile.Rationales[d.Code]:null
                }).ToArray();
                foreach(var period in assets)
                    AddEnhancementValidation(validations,"PPE_"+period.year,"FY"+period.year+" · Asset movements","Blocking",period.issues.Count==0?"Pass":"Fail",String.Join(". ",period.issues));
                var choices=snapshot!=null && snapshot.Choices!=null?snapshot.Choices:NORMReconciliationDecision.Load(runId,releaseId,equityPeriods);
                if(CanPrepare)
                {
                    try
                    {
                        var review=snapshot;
                        if(review==null)throw new UnauthorizedAccessException();
                        payload["approvalBlockers"]=review.Blockers;
                        payload["reviewCount"]=review.Disclosures.Count(d=>d.Gap!=null);
                        if(review.Approval==null){
                            var accepted=review.PackState=="Reviewed";
                            AddEnhancementValidation(validations,"PACK_REVIEW","Complete reporting pack","Review",accepted?"Pass":"Warning",
                                accepted?"Review accepted. Final approval is separate.":review.PackState=="Prepared"?"Awaiting review. Check the findings list for questions.":"Review the draft and confirm the disclosure judgements when submitting the complete pack.");
                        }
                        if(review.NeedsCashEvidence)
                            AddEnhancementValidation(validations,"CASH_EVIDENCE","FY"+(fy-1)+" · Comparative cash incomplete","Blocking","Fail","Check the adopted source, closing cash and net movement in Cash flows.");
                        foreach(var gap in review.Disclosures.Where(d=>d.Gap!=null))
                            AddEnhancementValidation(validations,"DISCLOSURE_"+gap.Code,gap.Title,"Blocking","Fail",gap.Gap);
                        if(NORMReportingReview.OpenFindings(review).Any())
                            AddEnhancementValidation(validations,"REVIEW_FINDINGS","FY"+fy+" · Resolve review findings","Blocking","Fail","Open the findings in Submit and review.");
                    }
                    catch(UnauthorizedAccessException)
                    {
                        AddEnhancementValidation(validations,"REVIEW_ACCESS","Check annual review access","Warning","Warning","Approval status unavailable for this user.");
                    }
                }
                foreach(var item in validations.OfType<Dictionary<string,object>>())
                {
                    string code=Convert.ToString(item["code"]);
                    if(Equals(item["result"],"Pass")) continue;
                    var d=choices.FirstOrDefault(x=>x.Code==code && (!item.ContainsKey("year") || Equals(item["year"],x.Year)));
                    if(d!=null) { item["decision"]=d; item["year"]=d.Year; }
                    if(d!=null || code=="DRAFT_MAPPING_REVIEW")
                    {
                        item["rawResult"]=item["result"];
                        item["result"]=d!=null && d.Accepted?"Pass":"Warning";
                    }
                }
            }
            if(snapshot!=null && snapshot.Annual && snapshot.Approval==null && snapshot.PackHash!=null){
                payload["packState"]=snapshot.PackState;
                payload["submissionId"]=snapshot.History.Where(x=>x.Check=="PACK"&&x.Decision=="Submitted"&&x.Detail.Book!=null).Select(x=>x.Id).FirstOrDefault();
                if(!ReconciliationRequested){
                    // Only the server-created publication model can be attached to a submission.
                    var copy=new Dictionary<string,object>();
                    foreach(string key in new[]{"statements","narrativeBlocks","publication","assets","scope","amounts","underlying","zeroDetails","baseline","adopted"})
                        if(payload.ContainsKey(key))copy[key]=payload[key];
                    copy["meta"]=new {entity=meta["entity"],yearCurrent=fy,yearPrior=fy-1,runId=runId};
                    Session["NORM.Pack."+NORMHelper.CurrentUserId()+"."+runId]=new[]{snapshot.PackHash,NORMPublication.Describe(NORMReportingReview.CompactBook(Serialise(copy)),displayNames)};
                }
            }
            payload["validations"] = validations;
            payload["unmapped"] = BuildUnmapped(runId, lineage);
            if (comparativeRun > 0) payload["priorUnmapped"] = BuildUnmapped(comparativeRun, lineage);
            return payload;
        }

        private object BuildAccountingControls(int fy, int releaseId, int importId, int priorImport)
        {
            string key = "NORM.AccountingToken." + NORMHelper.CurrentUserId();
            string token = Session[key] as string;
            if (String.IsNullOrEmpty(token)) Session[key] = token = Guid.NewGuid().ToString("N");
            bool installed = NORMStatementEngine.HasDraftAccounting(null, null);
            var rules=NORMHelper.Query("SELECT GlCode,Component,Mandatory FROM dbo.tblNORM_EquityAccount WHERE ConfigurationReleaseId=@r",NORMHelper.P("@r",releaseId))
                .AsEnumerable().ToDictionary(r=>NORMHelper.Str(r,"GlCode"),r=>new {code=NORMHelper.Str(r,"Component"),mandatory=Convert.ToBoolean(r["Mandatory"])});
            // Keep configured accounts separate from the imported journal population.
            var configured=NORMHelper.Query(
                "SELECT COALESCE(m.GlCode,q.GlCode) GlCode,m.GlDescription,m.AccountType,m.StatementLine,m.NoteSubLine,m.CashFlowClass "+
                "FROM (SELECT * FROM dbo.tblNORM_AccountMap WHERE ConfigurationReleaseId=@r AND IsDeactivated=0) m "+
                "FULL JOIN (SELECT GlCode FROM dbo.tblNORM_EquityAccount WHERE ConfigurationReleaseId=@eq) q ON m.GlCode=q.GlCode ORDER BY 1",
                NORMHelper.P("@r",releaseId),NORMHelper.P("@eq",releaseId)).AsEnumerable().Select(row=>{
                    string gl=NORMHelper.Str(row,"GlCode");
                    return new {gl,label=NORMHelper.Str(row,"GlDescription"),kind=NORMHelper.Str(row,"AccountType"),
                        line=NORMHelper.Str(row,"StatementLine"),note=NORMHelper.Str(row,"NoteSubLine"),cash=NORMHelper.Str(row,"CashFlowClass"),
                        equity=rules.ContainsKey(gl)?rules[gl]:null};
                }).ToList();
            var accounts = NORMHelper.Query(
                "SELECT b.ImportId,b.GlAccount,MAX(b.GlText) GlText,SUM(b.AccumBalance) Balance,m.AccountType,m.StatementLine,m.CashFlowClass " +
                "FROM dbo.tblNORM_TrialBalanceRow b LEFT JOIN dbo.tblNORM_AccountMap m ON m.GlCode=b.GlAccount " +
                "AND m.ConfigurationReleaseId=@release AND m.IsDeactivated=0 WHERE b.ImportId IN (@current,@prior) " +
                "AND b.IsDeactivated=0 GROUP BY b.ImportId,b.GlAccount,m.AccountType,m.StatementLine,m.CashFlowClass ORDER BY b.GlAccount",
                NORMHelper.P("@release", releaseId), NORMHelper.P("@current", importId), NORMHelper.P("@prior", priorImport))
                .AsEnumerable().Select(row => new {
                    equity=rules.ContainsKey(NORMHelper.Str(row,"GlAccount"))?rules[NORMHelper.Str(row,"GlAccount")]:null,
                    balance=NORMHelper.Dec(row,"Balance"), kind=NORMHelper.Str(row,"AccountType"),
                    prior = NORMHelper.Int(row, "ImportId") == priorImport,
                    gl = NORMHelper.Str(row, "GlAccount"), label = NORMHelper.Str(row, "GlText"),
                    line = NORMHelper.Str(row, "StatementLine"), cash = NORMHelper.Str(row, "CashFlowClass")
                }).ToList();
            var options = NORMHelper.Query("SELECT LineCode,LineLabel FROM dbo.tblNORM_StatementLine WHERE ConfigurationReleaseId=@release " +
                "AND StatementCode IN ('SOCI','SOFP') AND CalculationKind='Mapped' AND IsDeactivated=0 ORDER BY StatementCode,SeqNo",
                NORMHelper.P("@release", releaseId)).AsEnumerable().Select(row => new {
                    code = NORMHelper.Str(row, "LineCode"), label = NORMHelper.Str(row, "LineLabel")
                }).ToList();
            var journals = installed ? NORMHelper.Query(
                "SELECT j.JournalId,j.FinancialYear,j.Description,l.GlCode,l.SignedAud,l.EquityMovement FROM dbo.tblNORM_AccountingJournal j " +
                "JOIN dbo.tblNORM_AccountingJournalLine l ON l.JournalId=j.JournalId WHERE j.ConfigurationReleaseId=@release " +
                "AND j.IsDeactivated=0 ORDER BY j.JournalId,l.Sequence", NORMHelper.P("@release", releaseId)).AsEnumerable()
                .GroupBy(row => NORMHelper.Int(row, "JournalId")).Select(journal => new {
                    id = journal.Key, prior = NORMHelper.Int(journal.First(), "FinancialYear") == fy-1,
                    description = NORMHelper.Str(journal.First(), "Description"),
                    entries = journal.Select(row => new {
                        movement=NORMHelper.Str(row,"EquityMovement"), gl = NORMHelper.Str(row, "GlCode"), signed = NORMHelper.Dec(row, "SignedAud")
                    }).ToList()
                }).ToList() : null;
            var cashOptions = NORMMappingManagement.CashFlowOptions(releaseId).Select(entry =>
                new { code = entry.Key, label = entry.Value }).ToList();
            int opening=NORMMappingManagement.OpeningImport(releaseId);
            var balances=opening==0?null:NORMHelper.Query("SELECT GlAccount,SUM(AccumBalance) Balance FROM dbo.tblNORM_TrialBalanceRow WHERE ImportId=@i AND IsDeactivated=0 GROUP BY GlAccount",NORMHelper.P("@i",opening)).AsEnumerable()
                .ToDictionary(r=>NORMHelper.Str(r,"GlAccount"),r=>NORMHelper.Dec(r,"Balance"));
            var cashBooks=NORMReconciliationReference.CashJournals(releaseId).AsEnumerable().Select(r=>new {
                id=r["JournalId"],year=r["FinancialYear"],description=r["Description"],nonCash=r["NonCash"],entries=r["Entries"] }).ToList();
            var exceptions=NORMHelper.Query("SELECT a.FinancialYear,LineLabel,AmountThousands FROM dbo.tblNORM_PresentationAdjustment a JOIN dbo.tblNORM_StatementLine l ON l.StatementLineId=a.StatementLineId WHERE a.ConfigurationReleaseId=@r AND ABS(a.AmountThousands)>1",NORMHelper.P("@r",releaseId)).AsEnumerable()
                .Select(r=>"FY"+r["FinancialYear"]+" "+r["LineLabel"]+" "+r["AmountThousands"]+" A$000").ToArray();
            var tree=NORMHelper.Query("SELECT LineCode,ParentLineCode FROM dbo.tblNORM_StatementLine WHERE ConfigurationReleaseId=@r AND IsDeactivated=0 AND LineCode IS NOT NULL",NORMHelper.P("@r",releaseId)).AsEnumerable()
                .GroupBy(r=>NORMHelper.Str(r,"LineCode")).ToDictionary(g=>g.Key,g=>NORMHelper.Str(g.First(),"ParentLineCode"));
            return new { token, installed, accounts, configured, equityOptions=NORMEquity.Accounts, movements=NORMEquity.Movements, options, cashOptions, journals,cashBooks,balances,exceptions,tree, hasPrior = priorImport > 0 };
        }

        private Dictionary<string, object> AdministeredStatementPayload(NORMAdministeredStatements.Statement source)
        {
            Dictionary<string, object> statement = new Dictionary<string, object>();
            statement["code"] = source.Code;
            statement["title"] = source.Title;
            statement["layout"] = "standard";
            statement["administered"] = true;
            statement["atDate"] = source.AtDate;
            List<object> rows = new List<object>();
            for (int i = 0; i < source.Rows.Count; i++) rows.Add(AdministeredRowPayload(source.Rows[i]));
            statement["rows"] = rows;
            return statement;
        }

        private Dictionary<string, object> AdministeredNotesPayload(List<NORMAdministeredStatements.NoteSection> notes)
        {
            Dictionary<string, object> statement = new Dictionary<string, object>();
            statement["code"] = "ADMIN_NOTES";
            statement["title"] = "Administered Notes to the Financial Statements";
            statement["layout"] = "adminNotes";
            statement["administered"] = true;
            List<object> sections = new List<object>();
            for (int i = 0; i < notes.Count; i++)
            {
                Dictionary<string, object> section = new Dictionary<string, object>();
                section["code"] = notes[i].Code;
                section["title"] = notes[i].Title;
                List<object> rows = new List<object>();
                for (int r = 0; r < notes[i].Rows.Count; r++) rows.Add(AdministeredRowPayload(notes[i].Rows[r]));
                section["rows"] = rows;
                sections.Add(section);
            }
            statement["sections"] = sections;
            return statement;
        }

        private Dictionary<string, object> AdministeredRowPayload(NORMAdministeredStatements.Row source)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["type"] = source.Type;
            row["code"] = source.Code;
            row["label"] = source.Label;
            row["note"] = source.Note;
            row["computed"] = source.Current.HasValue ? (object)source.Current.Value : null;
            row["prior"] = source.Prior.HasValue ? (object)source.Prior.Value : null;
            row["budget"] = source.Budget.HasValue ? (object)source.Budget.Value : null;
            row["published"] = source.Published.HasValue ? (object)source.Published.Value : null;
            row["variance"] = source.Current.HasValue && source.Published.HasValue
                ? (object)(source.Current.Value - source.Published.Value) : null;
            row["status"] = source.Status;
            row["clickable"] = source.ResultId > 0;
            row["resultId"] = source.ResultId;
            row["sources"] = new List<Dictionary<string, object>>();
            row["administered"] = true;
            row["source"] = source.Source;
            return row;
        }

        private Dictionary<string, object> BuildProfilePayload(NORMReportingFramework.ReportingProfile profile)
        {
            Dictionary<string, object> value = new Dictionary<string, object>();
            value["entityType"] = profile.EntityType;
            value["reportingBasis"] = profile.ReportingBasis;
            value["disclosureTier"] = profile.DisclosureTier;
            value["materiality"] = profile.MaterialityBasis;
            value["overallMateriality"] = profile.OverallMateriality;
            value["performanceMateriality"] = profile.PerformanceMateriality;
            value["clearlyTrivialThreshold"] = profile.ClearlyTrivialThreshold;
            value["budgetVarianceThreshold"] = profile.BudgetVarianceThreshold;
            value["qualitativeConsiderations"] = profile.QualitativeConsiderations;
            List<object> requirements = new List<object>();
            List<NORMReportingFramework.CapabilityDefinition> definitions = NORMReportingFramework.CapabilityDefinitions();
            for (int i = 0; i < definitions.Count; i++)
            {
                NORMReportingFramework.CapabilityDefinition definition = definitions[i];
                if (!profile.Requirements.ContainsKey(definition.Code) || !profile.Requirements[definition.Code]) { continue; }
                Dictionary<string, object> item = new Dictionary<string, object>();
                item["code"] = definition.Code;
                item["label"] = definition.Label;
                requirements.Add(item);
            }
            value["requirements"] = requirements;
            value["configured"] = NORMReportingFramework.IsInstalled();
            return value;
        }

        private object BuildReconciliationNotes(List<NORMReportingFramework.Disclosure> disclosures, int releaseId,
            int runId, int comparativeRun,
            Dictionary<long, List<Dictionary<string, object>>> lineage)
        {
            bool installed = NORMStatementEngine.HasDraftAccounting(null, null);
            var results = NORMHelper.Query(
                "SELECT r.CalculationRunId,r.LineCode,r.LineResultId,r.ComputedAmount,r.ReportedAmount," +
                (installed ? "ISNULL(r.ManualPresentationAdjustment,0)" : "0") + " AS ManualPresentation," +
                "t.ParentLineCode,t.LineLabel,t.CalculationKind,t.FormulaSpec,t.NaturalSign " +
                "FROM dbo.tblNORM_LineResult r JOIN dbo.tblNORM_StatementLine t ON t.StatementLineId=r.StatementLineId " +
                "WHERE r.CalculationRunId IN (@run,@prior) AND r.StatementCode IN ('SOCI','SOFP') " +
                "AND r.IsDeactivated=0 AND r.ReportedAmount IS NOT NULL",
                NORMHelper.P("@run", runId), NORMHelper.P("@prior", comparativeRun)).AsEnumerable();
            var current = results.Where(row => NORMHelper.Int(row, "CalculationRunId") == runId)
                .ToDictionary(row => NORMHelper.Str(row, "LineCode"), StringComparer.OrdinalIgnoreCase);
            var prior = results.Where(row => NORMHelper.Int(row, "CalculationRunId") == comparativeRun)
                .ToDictionary(row => NORMHelper.Str(row, "LineCode"), StringComparer.OrdinalIgnoreCase);
            var structure = NORMHelper.Query("SELECT StatementCode,LineCode,LineLabel,NoteRef,ParentLineCode,LineType FROM dbo.tblNORM_StatementLine " +
                "WHERE ConfigurationReleaseId=@release AND StatementCode IN ('SOCI','SOFP') AND LineCode IS NOT NULL AND IsDeactivated=0 ORDER BY StatementCode,SeqNo",
                NORMHelper.P("@release", releaseId)).AsEnumerable().ToList();
            var notes = new List<object>();
            var used = new HashSet<string>();
            foreach(var root in structure.Where(r=>NORMHelper.Str(r,"LineType")=="line"))
            {
                string face=NORMHelper.Str(root,"LineCode");
                string id=NORMHelper.Str(root,"NoteRef");
                if(String.IsNullOrWhiteSpace(id)) id=face=="Finance costs"?"Finance":face=="IS_REV_INT"?"Interest":face;
                if(NORMHelper.Str(root,"StatementCode")=="SOFP" && structure.Any(x=>NORMHelper.Str(x,"StatementCode")=="SOCI" && NORMHelper.Str(x,"NoteRef")==id)) id+="-assets";
                if(!used.Add(id)) continue;
                bool position=NORMHelper.Str(root,"StatementCode")=="SOFP";
                var children=new List<DataRow>();
                var seen=new HashSet<string>();
                Action<DataRow> visit=null;
                visit=r=>{
                    string key=NORMHelper.Str(r,"LineCode");
                    if(!seen.Add(key)) return;
                    foreach(var child in structure.Where(x=>NORMHelper.Str(x,"ParentLineCode")==key)) visit(child);
                    children.Add(r);
                };
                var roots=structure.Where(x=>NORMHelper.Str(x,"StatementCode")==NORMHelper.Str(root,"StatementCode") && !String.IsNullOrEmpty(NORMHelper.Str(root,"NoteRef")) && NORMHelper.Str(x,"NoteRef")==NORMHelper.Str(root,"NoteRef") && NORMHelper.Str(x,"LineType")=="line").ToList();
                if(roots.Count==0) roots.Add(root);
                foreach(var member in roots) visit(member);
                if(children.Count<2) continue;
                bool bridge=position && face=="Other payables";
                if(bridge) children.AddRange(structure.Where(r=>new[]{"Total liabilities","Net assets"}.Contains(NORMHelper.Str(r,"LineCode"))));
                notes.Add(new { note=id,title=String.Join(", ",roots.Select(x=>NORMHelper.Str(x,"LineLabel"))),comparativeRun,balanceSheet=position,
                    currentGap=bridge ? PresentationMovementGap(current) : null, priorGap=bridge ? PresentationMovementGap(prior) : null,
                    rows=children.Select(r=>{
                        string code=NORMHelper.Str(r,"LineCode");
                        int?[] expected;
                        references.TryGetValue(code,out expected);
                        DataRow parent;
                        bool total=r==root || structure.Any(x=>NORMHelper.Str(x,"ParentLineCode")==code);
                        return new {code,label=NORMHelper.Str(r,"LineLabel"),type=total?"total":"detail",
                            group=!total && current.TryGetValue(NORMHelper.Str(r,"ParentLineCode")??"",out parent)?NORMHelper.Str(parent,"LineLabel"):null,
                            reference=expected,current=ReconciliationNotePeriod(code,runId,current,lineage,code!="Net assets"),
                            prior=ReconciliationNotePeriod(code,comparativeRun,prior,lineage,code!="Net assets")};
                    }).ToList() });
            }
            return notes;
        }

        private static decimal? PresentationMovementGap(Dictionary<string, DataRow> results)
        {
            DataRow assets, operating;
            if (!results.TryGetValue("Net assets", out assets) || !results.TryGetValue("Operating result", out operating)) return null;
            return NORMHelper.Dec(operating, "ManualPresentation") - NORMHelper.Dec(assets, "ManualPresentation");
        }

        private object ReconciliationNotePeriod(string code, int runId, Dictionary<string, DataRow> results,
            Dictionary<long, List<Dictionary<string, object>>> lineage, bool additive)
        {
            DataRow result;
            if (!results.TryGetValue(code, out result)) return null;
            var sources = SourcesFor(result, lineage);
            decimal? underlying = null;
            var trace = sources;
            if (additive)
            {
                var exact = new List<Dictionary<string, object>>();
                foreach (var source in sources)
                {
                    if (source.ContainsKey("journal"))
                    {
                        exact.Add(source);
                        continue;
                    }
                    DataRow leaf;
                    if (!results.TryGetValue(Convert.ToString(source["statementLine"]), out leaf) ||
                        NORMHelper.Str(leaf, "CalculationKind") != "Mapped") break;
                    var item = new Dictionary<string, object>(source);
                    item["amount"] = NORMStatementEngine.PresentMappedSourceAmount((decimal)source["sourceAmount"],
                        Convert.ToString(source["accountType"]), NORMHelper.Str(leaf, "NaturalSign"));
                    exact.Add(item);
                }
                decimal total = exact.Sum(source => (decimal)source["amount"]);
                if (exact.Count == sources.Count &&
                    Math.Round(total, 3, MidpointRounding.AwayFromZero) == NORMHelper.Dec(result, "ComputedAmount"))
                {
                    trace = exact;
                    underlying = total;
                }
            }
            decimal reported = NORMHelper.Dec(result, "ReportedAmount");
            decimal manual = NORMHelper.Dec(result, "ManualPresentation");
            return new { runId, reported, underlying, manual, rounding = reported - manual - underlying,
                canRound = NORMHelper.Str(result, "CalculationKind") == "Mapped", sources = trace };
        }

        private List<object> BuildDisclosurePayload(List<NORMReportingFramework.Disclosure> disclosures)
        {
            List<object> values = new List<object>();
            for (int i = 0; i < disclosures.Count; i++)
            {
                NORMReportingFramework.Disclosure source = disclosures[i];
                Dictionary<string, object> item = new Dictionary<string, object>();
                item["code"] = source.Code;
                item["face"]=source.FaceCode;
                item["sectionCode"] = source.SectionCode;
                item["section"] = source.SectionTitle;
                item["note"] = source.NoteRef;
                item["title"] = source.Title;
                item["trigger"] = source.TriggerCode;
                item["guidance"] = source.Guidance;
                item["required"] = source.Required;
                item["suggested"] = source.Suggested;
                item["potentiallyImmaterial"] = source.PotentiallyImmaterial;
                item["requirementReason"] = source.RequirementReason;
                item["status"] = source.CompletionStatus;
                item["completenessDetail"] = source.CompletenessDetail;
                item["sourceCount"] = source.SourceCount;
                item["amount"] = source.Amount;
                item["reported"] = source.ReportedAmount;
                item["priorAmount"] = source.PriorAmount.HasValue ? (object)source.PriorAmount.Value : null;
                item["narrative"] = source.Narrative;
                item["narrativeStatus"] = source.NarrativeStatus;
                item["demoSeeded"] = source.DemoSeeded;
                item["currentSourceReference"] = source.CurrentSourceReference;
                List<object> lines = new List<object>();
                for (int l = 0; l < source.Lines.Count; l++)
                {
                    Dictionary<string, object> line = new Dictionary<string, object>();
                    line["key"]=source.Lines[l].SourceLineCode;
                    line["label"] = source.Lines[l].Label;
                    line["amount"] = source.Lines[l].Amount;
                    line["reported"] = source.Lines[l].ReportedAmount;
                    line["prior"] = source.Lines[l].Prior.HasValue ? (object)source.Lines[l].Prior.Value : null;
                    line["sourceCount"] = source.Lines[l].SourceCount;
                    line["type"] = source.Lines[l].LineType;
                    line["order"] = source.Lines[l].SortOrder;
                    line["contributesToTotal"] = source.Lines[l].ContributesToTotal;
                    lines.Add(line);
                }
                item["lines"] = lines;
                values.Add(item);
            }
            return values;
        }

        private Dictionary<string, object> BuildNotesStatement(List<NORMReportingFramework.Disclosure> disclosures)
        {
            List<NORMReportingFramework.Disclosure> departmental = disclosures.FindAll(delegate(NORMReportingFramework.Disclosure item)
            {
                return item.Code != "N2" && item.Code != "N4" && item.Code != "N7_3";
            });
            Dictionary<string, object> value = new Dictionary<string, object>();
            value["code"] = "NOTES";
            value["title"] = "Notes to and forming part of the financial statements";
            value["layout"] = "notes";
            value["rows"] = new List<object>();
            value["disclosures"] = BuildDisclosurePayload(departmental);
            return value;
        }

        private static void AddManualSchedules(Dictionary<string, object> notes, int runId,
            List<NORMDisclosureCompleteness.Finding> disclosureChecks)
        {
            var destinations = (List<object>)notes["disclosures"];
            foreach (var schedule in NORMManualEntry.Read(runId))
            {
                var layout = schedule.Layout;
                var destination = destinations.Cast<Dictionary<string, object>>()
                    .FirstOrDefault(note => String.Equals(Convert.ToString(note["note"]), layout.Note, StringComparison.OrdinalIgnoreCase));
                if (destination == null)
                {
                    destination = new Dictionary<string, object> {
                        { "code", "MANUAL_" + schedule.Code }, { "note", layout.Note }, { "title", layout.Title },
                        { "sectionCode", layout.Section }, { "section", layout.SectionTitle }, { "status", "Draft schedule" }
                    };
                    destinations.Add(destination);
                }
                object existingDetail;
                destination.TryGetValue("completenessDetail", out existingDetail);
                string detail = Convert.ToString(existingDetail) ?? "";
                foreach (var finding in disclosureChecks.Where(check => !check.Passed &&
                    String.Equals(check.Check.Destination, layout.Note, StringComparison.OrdinalIgnoreCase)))
                {
                    string outstanding = NORMDisclosureCompleteness.OutstandingDetail(finding);
                    if (!detail.Contains(outstanding)) detail = (detail + " " + outstanding).Trim();
                    destination["status"] = NORMDisclosureCompleteness.Incomplete;
                }
                if (detail.Length != 0) destination["completenessDetail"] = detail;

                var splits = layout.Splits ?? new NORMManualEntry.Split[0];
                var rows = layout.Rows.ToList();
                foreach (var split in splits)
                {
                    var group = new[] { split.Residual, split.Entered, split.Linked }
                        .Select(key => rows.Find(row => row.Key == key)).ToArray();
                    int first = group.Min(row => rows.IndexOf(row));
                    foreach (var row in group) rows.Remove(row);
                    rows.InsertRange(first, group);
                }
                destination["manualSchedule"] = new {
                    title = layout.Title, unit = layout.Unit, precision = layout.Precision,
                    editUrl = "NORM_ManualEntry.aspx?run=" + runId + "&schedule=" + System.Web.HttpUtility.UrlEncode(schedule.Code),
                    rows = rows.Select(row => new {
                        key=row.Key, label = DraftScheduleLabel(row, splits), total = row.Total,
                        current = DraftScheduleAmount(row, schedule.Current, splits),
                        prior = DraftScheduleAmount(row, schedule.Prior, splits),
                        currentIssue = schedule.Current[row.Key].Issue, priorIssue = schedule.Prior[row.Key].Issue
                    }).ToArray()
                };
            }
        }

        private static string DraftScheduleLabel(NORMManualEntry.Row row, NORMManualEntry.Split[] splits)
        {
            const string linkedTotal = " \u2014 linked total";
            string label = row.Label ?? "";
            if (!label.EndsWith(linkedTotal, StringComparison.Ordinal) || !splits.Any(split => split.Linked == row.Key))
                return label;
            label = label.Substring(0, label.Length - linkedTotal.Length);
            return "Total " + (label.Length == 0 ? label : Char.ToLowerInvariant(label[0]) + label.Substring(1));
        }

        private static decimal? DraftScheduleAmount(NORMManualEntry.Row row,
            Dictionary<string, NORMManualEntry.Cell> cells, NORMManualEntry.Split[] splits)
        {
            return splits.Any(split => split.Entered == row.Key && NORMManualEntry.FailedSplit(cells[split.Residual]))
                ? null : cells[row.Key].Presented;
        }

        private void AppendDisclosureValidations(List<object> validations, List<NORMReportingFramework.Disclosure> disclosures,
            List<NORMDisclosureCompleteness.Finding> checks)
        {
            int required = 0;
            int complete = 0;
            int missing = 0;
            for (int i = 0; i < disclosures.Count; i++)
            {
                if (!disclosures[i].Required) { continue; }
                required++;
                if (disclosures[i].CompletionStatus == NORMDisclosureCompleteness.Complete) { complete++; }
                else { missing++; }
            }
            if (required == 0 && checks.Count == 0) { return; }
            foreach (NORMDisclosureCompleteness.Finding check in checks)
            {
                validations.Add(new Dictionary<string, object> {
                    { "code", "DISCLOSURE_" + check.Check.Id },
                    { "label", check.Check.Destination + " · " + check.Check.Title },
                    { "severity", "Disclosure review" },
                    { "result", check.Result == "Not Run" ? "Warning" : check.Result },
                    { "detail", NORMDisclosureCompleteness.OutstandingDetail(check) }
                });
            }
            int openChecks = checks.FindAll(check => !check.Passed).Count;
            Dictionary<string, object> item = new Dictionary<string, object>();
            item["code"] = "PRIMA_DISCLOSURE_COMPLETENESS";
            item["label"] = "Disclosure completeness review";
            item["severity"] = "Warning";
            item["result"] = missing == 0 && openChecks == 0 ? "Pass" : "Warning";
            item["actual"] = complete;
            item["expected"] = required;
            item["difference"] = complete - required;
            item["tolerance"] = 0;
            item["detail"] = complete.ToString() + " of " + required.ToString() + " required register entries passed all applicable checks. " +
                (checks.Count == 0 ? "No mandatory validation catalogue is configured. " :
                    openChecks.ToString() + " of " + checks.Count.ToString() + " catalogue checks remain open. ") +
                "Disclosure checks are separate from accounting approval.";
            validations.Add(item);
        }

        private void AppendDemoNoteReconciliations(List<object> validations, int runId,
            List<NORMReportingFramework.Disclosure> disclosures)
        {
            string[,] checks = new string[,] {
                { "N1_1B", "Supplier expenses", "Supplier note reconciles to the Statement of Comprehensive Income" },
                { "N3_1A", "Cash and cash equivalents", "Cash note reconciles to the Statement of Financial Position" }
            };
            for (int c = 0; c < checks.GetLength(0); c++)
            {
                NORMReportingFramework.Disclosure disclosure = disclosures.Find(delegate(NORMReportingFramework.Disclosure item)
                {
                    return item.DemoSeeded && String.Equals(item.Code, checks[c, 0], StringComparison.OrdinalIgnoreCase);
                });
                if (disclosure == null) { continue; }
                object faceValue = NORMHelper.Scalar(
                    "SELECT TOP 1 ComputedAmount FROM dbo.tblNORM_LineResult WHERE CalculationRunId=@run " +
                    "AND LineCode=@line AND IsDeactivated=0 ORDER BY LineResultId DESC",
                    NORMHelper.P("@run", runId), NORMHelper.P("@line", checks[c, 1]));
                if (faceValue == null || faceValue == DBNull.Value) { continue; }
                decimal face = Convert.ToDecimal(faceValue, CultureInfo.InvariantCulture);
                decimal difference = disclosure.Amount - face;
                AddEnhancementValidation(validations, "DEMO_NOTE_" + checks[c, 0] + "_RECONCILIATION", checks[c, 2],
                    "Blocking", Math.Abs(difference) <= 0.5m ? "Pass" : "Fail",
                    "Published-note reconstruction " + disclosure.Amount.ToString("N3") + "; TB-driven face statement " +
                    face.ToString("N3") + "; difference " + difference.ToString("N3") + " ($'000). " +
                    (String.IsNullOrWhiteSpace(disclosure.CurrentSourceReference) ? "" : disclosure.CurrentSourceReference + "."));
            }
        }

        private Dictionary<string, object> BuildEquityStatement(int runId, int releaseId,
            Dictionary<long, List<Dictionary<string, object>>> lineage, Dictionary<string, decimal> budgets,
            Dictionary<string, decimal> priorFigures)
        {
            DataTable table = NORMHelper.Query(
                "SELECT r.LineCode,r.LineResultId,r.ComputedAmount FROM dbo.tblNORM_LineResult r " +
                "WHERE r.CalculationRunId=@run AND r.IsDeactivated=0 AND r.LineCode IN ('Operating result','Statement of Changes in Equity')",
                NORMHelper.P("@run", runId));
            DataRow result = FindLine(table, "Operating result");
            DataRow equity = FindLine(table, "Statement of Changes in Equity");
            decimal currentResult = result == null ? 0m : NORMHelper.Dec(result, "ComputedAmount");
            decimal priorResult = NORMStartOfYearSetup.FigureValue(priorFigures, "SOCE", "Operating result",
                NORMStartOfYearSetup.FigureValue(priorFigures, "SOCI", "Operating result", null)) ?? 0m;
            decimal closing = equity == null ? 0m : NORMHelper.Dec(equity, "ComputedAmount");
            decimal opening = NORMStartOfYearSetup.FigureValue(priorFigures, "SOFP", "EQUITY_TOTAL",
                NORMStartOfYearSetup.FigureValue(priorFigures, "SOFP", "Statement of Changes in Equity",
                    NORMStartOfYearSetup.FigureValue(priorFigures, "SOCE", "Statement of Changes in Equity", null))) ?? 0m;
            List<Dictionary<string, object>> equitySources = SourcesFor(equity, lineage);
            List<Dictionary<string, object>> contributedSources = FilterEquitySources(equitySources, "Contributed equity");
            List<Dictionary<string, object>> retainedSources = FilterEquitySources(equitySources, "Retained surplus/(Accumulated deficit)");
            List<Dictionary<string, object>> reserveSources = FilterEquitySources(equitySources, "Reserves");
            decimal contributedClose = SumSources(contributedSources);
            decimal retainedClose = SumSources(retainedSources);
            decimal reserveClose = SumSources(reserveSources);

            Dictionary<string, decimal> prior = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, decimal> item in priorFigures)
                if (item.Key.StartsWith("SOCE|", StringComparison.OrdinalIgnoreCase)) prior[item.Key.Substring(5)] = item.Value;
            decimal contributedOpen = NORMStartOfYearSetup.FigureValue(priorFigures, "SOFP", "EQUITY_CONTRIBUTED", contributedClose) ?? contributedClose;
            decimal retainedOpen = NORMStartOfYearSetup.FigureValue(priorFigures, "SOFP", "EQUITY_RETAINED", retainedClose - currentResult) ?? (retainedClose - currentResult);
            decimal reserveOpen = NORMStartOfYearSetup.FigureValue(priorFigures, "SOFP", "EQUITY_RESERVES", reserveClose) ?? reserveClose;
            decimal contributedMovement = contributedClose - contributedOpen;
            decimal retainedMovement = retainedClose - retainedOpen;
            decimal reserveMovement = reserveClose - reserveOpen;
            decimal comprehensiveIncome = retainedMovement + reserveMovement;
            decimal ownerTransactions = closing - opening - comprehensiveIncome;

            List<object> rows = new List<object>();
            AddEquityClassSection(rows, "CONTRIBUTED", "CONTRIBUTED EQUITY", contributedOpen, contributedMovement,
                contributedClose, prior, contributedSources);
            AddEquityClassSection(rows, "RETAINED", "(ACCUMULATED DEFICIT) / RETAINED SURPLUSES", retainedOpen,
                retainedMovement, retainedClose, prior, retainedSources);
            AddEquityClassSection(rows, "RESERVE", "ASSET REVALUATION RESERVE", reserveOpen, reserveMovement,
                reserveClose, prior, reserveSources);
            rows.Add(SimpleRow("major", null, "TOTAL EQUITY", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("subsection", null, "Opening balance", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("line", "SOCE_TOTAL_OPEN", "Balance carried forward from previous period", null, opening,
                SourceFigureNullable(prior, "SOCE_TOTAL_OPEN"), false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("subsection", null, "Comprehensive (loss) / income", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("line", "SOCE_TOTAL_RESULT", "(Deficit) / Surplus for the period as reported", "1", currentResult,
                SourceFigureNullable(prior, "SOCE_TOTAL_RESULT") ?? (decimal?)priorResult, result != null,
                result == null ? 0L : NORMHelper.Long(result, "LineResultId"), SourcesFor(result, lineage)));
            rows.Add(SimpleRow("line", "SOCE_TOTAL_OCI", "Other comprehensive income / (loss)", "1.3", reserveMovement,
                SourceFigureNullable(prior, "SOCE_TOTAL_OCI"), false, 0L, reserveSources));
            rows.Add(SimpleRow("total", "SOCE_TOTAL_COMPREHENSIVE", "Total comprehensive (loss) / income", null,
                comprehensiveIncome, SourceFigureNullable(prior, "SOCE_TOTAL_COMPREHENSIVE"), false, 0L,
                new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("subsection", null, "Transactions with owners", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("line", "SOCE_TOTAL_OWNER", "Transactions with owners in their capacity as owners", null,
                ownerTransactions, SourceFigureNullable(prior, "SOCE_TOTAL_OWNER"), false, 0L, contributedSources));
            rows.Add(SimpleRow("total", "SOCE_TOTAL_CLOSE", "Closing balance as at 30 June", null, closing,
                SourceFigureNullable(prior, "SOCE_TOTAL_CLOSE") ?? (decimal?)opening,
                equity != null, equity == null ? 0L : NORMHelper.Long(equity, "LineResultId"), equitySources));
            ApplyBudget(rows, "SOCE", budgets);
            Dictionary<string, object> statement = new Dictionary<string, object>();
            statement["code"] = "SOCE";
            statement["title"] = "Statement of Changes in Equity";
            statement["layout"] = "standard";
            statement["rows"] = rows;
            return statement;
        }

        private void AddEquityClassSection(List<object> rows, string code, string label, decimal opening,
            decimal movement, decimal closing, Dictionary<string, decimal> prior,
            List<Dictionary<string, object>> sources)
        {
            string prefix = "SOCE_" + code;
            rows.Add(SimpleRow("major", null, label, null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("subsection", null, "Opening balance", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("line", prefix + "_OPEN", "Balance carried forward from previous period", null,
                opening, SourceFigureNullable(prior, prefix + "_OPEN"), false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("subsection", null, code == "CONTRIBUTED" ? "Transactions with owners" :
                (code == "RETAINED" ? "Comprehensive (loss) / income" : "Other comprehensive income"),
                null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
            string movementLabel = code == "CONTRIBUTED" ? "Contributions by owners" :
                (code == "RETAINED" ? "(Deficit) / Surplus for the period as reported" : "Other comprehensive income / (loss)");
            string movementCode = prefix + (code == "CONTRIBUTED" ? "_OWNER" : (code == "RETAINED" ? "_RESULT" : "_OCI"));
            rows.Add(SimpleRow("line", movementCode, movementLabel, code == "RESERVE" ? "1.3" : null,
                movement, SourceFigureNullable(prior, movementCode), false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("total", movementCode, code == "CONTRIBUTED" ? "Total transactions with owners" :
                "Total comprehensive (loss) / income", null, movement, SourceFigureNullable(prior, movementCode),
                false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("total", prefix + "_CLOSE", "Closing balance as at 30 June", null, closing,
                SourceFigureNullable(prior, prefix + "_CLOSE"), sources.Count > 0, -1L, sources));
        }

        private decimal SourceFigure(Dictionary<string, decimal> values, string code, decimal fallback)
        {
            decimal amount;
            return values != null && values.TryGetValue(code, out amount) ? amount : fallback;
        }

        private decimal? SourceFigureNullable(Dictionary<string, decimal> values, string code)
        {
            decimal amount;
            return values != null && values.TryGetValue(code, out amount) ? (decimal?)amount : null;
        }

        private decimal? LineResultAmount(int runId, string lineCode)
        {
            object value = NORMHelper.Scalar(
                "SELECT TOP 1 ComputedAmount FROM dbo.tblNORM_LineResult WHERE CalculationRunId=@run " +
                "AND LineCode=@line AND IsDeactivated=0 ORDER BY LineResultId DESC",
                NORMHelper.P("@run", runId), NORMHelper.P("@line", lineCode));
            return value == null || value == DBNull.Value ? (decimal?)null : Convert.ToDecimal(value);
        }

        private List<Dictionary<string, object>> FilterEquitySources(List<Dictionary<string, object>> sources, string label)
        {
            List<Dictionary<string, object>> values = new List<Dictionary<string, object>>();
            for (int i = 0; i < sources.Count; i++)
                if (String.Equals(EquityClassLabel(Convert.ToString(sources[i]["note"])), label, StringComparison.OrdinalIgnoreCase)) values.Add(sources[i]);
            return values;
        }

        private Dictionary<string, object> BuildCashFlowStatement(int runId, int releaseId,
            Dictionary<long, List<Dictionary<string, object>>> lineage, Dictionary<string, decimal> budgets,
            Dictionary<string, decimal> priorFigures)
        {
            Dictionary<string, List<Dictionary<string, object>>> grouped = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<long, List<Dictionary<string, object>>> pair in lineage)
            {
                for (int i = 0; i < pair.Value.Count; i++)
                {
                    Dictionary<string, object> source = pair.Value[i];
                    if (!String.Equals(Convert.ToString(source["derivation"]), "GL_MAPPING", StringComparison.OrdinalIgnoreCase)) { continue; }
                    string cash = CanonicalCashClass(Convert.ToString(source["cash"]));
                    if (!IsSafeCashClass(cash)) { continue; }
                    if (!grouped.ContainsKey(cash)) { grouped[cash] = new List<Dictionary<string, object>>(); }
                    grouped[cash].Add(source);
                }
            }

            DataTable journals = NORMStatementEnhancements.LoadCashFlowJournals(runId);
            for (int i = 0; i < journals.Rows.Count; i++)
            {
                DataRow journal = journals.Rows[i];
                string status = NORMHelper.Str(journal, "StatusCode");
                if (!String.Equals(status, "Approved", StringComparison.OrdinalIgnoreCase) &&
                    !String.Equals(status, "Posted", StringComparison.OrdinalIgnoreCase)) { continue; }
                string cash = CanonicalCashClass(NORMHelper.Str(journal, "CashFlowClass"));
                if (String.IsNullOrWhiteSpace(cash)) { continue; }
                if (!grouped.ContainsKey(cash)) { grouped[cash] = new List<Dictionary<string, object>>(); }
                Dictionary<string, object> source = new Dictionary<string, object>();
                source["row"] = 0;
                source["ledger"] = "NORM cash-flow journal";
                source["gl"] = NORMHelper.Str(journal, "JournalReference");
                source["text"] = NORMHelper.Str(journal, "JournalDescription");
                source["sourceAmount"] = NORMHelper.Dec(journal, "Amount") * 1000m;
                source["movement"] = NORMHelper.Dec(journal, "Amount") * 1000m;
                source["amount"] = NORMHelper.Dec(journal, "Amount");
                source["derivation"] = "CASH_FLOW_JOURNAL";
                source["mappingId"] = null;
                source["mapping"] = status + " controlled cash-flow adjustment";
                source["accountType"] = "Journal";
                source["note"] = NORMHelper.Str(journal, "EvidenceReference");
                source["cash"] = cash;
                source["synthetic"] = true;
                source["sapUrl"] = "";
                grouped[cash].Add(source);
            }

            List<object> rows = new List<object>();
            AddCashSection(rows, grouped, "Operating activities", "OPERATING");
            AddCashSection(rows, grouped, "Investing activities", "INVESTING");
            AddCashSection(rows, grouped, "Financing activities", "FINANCING");
            decimal classifiedNet = 0m;
            for (int i = 0; i < rows.Count; i++)
            {
                Dictionary<string, object> row = (Dictionary<string, object>)rows[i];
                if (Convert.ToString(row["type"]) == "line") { classifiedNet += Convert.ToDecimal(row["computed"]); }
            }

            DataTable cashTable = NORMHelper.Query(
                "SELECT r.LineResultId,r.ComputedAmount FROM dbo.tblNORM_LineResult r " +
                "WHERE r.CalculationRunId=@run AND r.LineCode='Cash and cash equivalents' AND r.IsDeactivated=0",
                NORMHelper.P("@run", runId));
            DataRow cashRow = cashTable.Rows.Count == 0 ? null : cashTable.Rows[0];
            decimal ending = cashRow == null ? 0m : NORMHelper.Dec(cashRow, "ComputedAmount");
            decimal? comparativeCash = NORMStartOfYearSetup.FigureValue(priorFigures, "SOFP", "Cash and cash equivalents",
                NORMStartOfYearSetup.FigureValue(priorFigures, "CASH", "Cash and cash equivalents", null));
            decimal beginning = comparativeCash ?? (ending - classifiedNet);
            rows.Add(SimpleRow("total", "CF_NET", "Net increase/(decrease) in cash held", "5.5", classifiedNet, null, false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("line", "CF_OPEN", "Cash and cash equivalents at the beginning of the reporting period", null, beginning, null, false, 0L, new List<Dictionary<string, object>>()));
            rows.Add(SimpleRow("total", "CF_CLOSE", "Cash and cash equivalents at the end of the reporting period", "3.1A", ending,
                comparativeCash, cashRow != null,
                cashRow == null ? 0L : NORMHelper.Long(cashRow, "LineResultId"), SourcesFor(cashRow, lineage)));
            ApplyBudget(rows, "CASH", budgets);
            Dictionary<string, object> statement = new Dictionary<string, object>();
            statement["code"] = "CASH";
            statement["title"] = "Cash Flow Statement";
            statement["layout"] = "standard";
            statement["rows"] = rows;
            statement["classifiedNet"] = classifiedNet;
            return statement;
        }

        private void AddCashSection(List<object> rows,
            Dictionary<string, List<Dictionary<string, object>>> grouped, string label, string category)
        {
            rows.Add(SimpleRow("section", null, label, null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
            decimal total = 0m;
            List<string> keys = new List<string>();
            foreach (string key in grouped.Keys) if (String.Equals(CashCategory(key), category, StringComparison.Ordinal)) keys.Add(key);
            keys.Sort(delegate(string left, string right) { return CashSortOrder(category, left).CompareTo(CashSortOrder(category, right)); });
            bool outflowHeadingAdded = false;
            if (keys.Count > 0 && !IsCashOutflow(keys[0])) rows.Add(SimpleRow("subsection", null, "Cash received", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
            for (int k = 0; k < keys.Count; k++)
            {
                KeyValuePair<string, List<Dictionary<string, object>>> pair =
                    new KeyValuePair<string, List<Dictionary<string, object>>>(keys[k], grouped[keys[k]]);
                decimal amount = 0m;
                decimal original = 0m;
                decimal adjustment = 0m;
                bool outflow = IsCashOutflow(pair.Key);
                if (outflow && !outflowHeadingAdded)
                {
                    rows.Add(SimpleRow("subsection", null, "Cash used", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                    outflowHeadingAdded = true;
                }
                for (int i = 0; i < pair.Value.Count; i++)
                {
                    decimal source = Convert.ToDecimal(pair.Value[i]["movement"]) / 1000m;
                    decimal presented = outflow ? -Math.Abs(source) : Math.Abs(source);
                    amount += presented;
                    if (String.Equals(Convert.ToString(pair.Value[i]["derivation"]), "CASH_FLOW_JOURNAL", StringComparison.OrdinalIgnoreCase))
                        adjustment += presented;
                    else
                        original += presented;
                }
                total += amount;
                Dictionary<string, object> cashRow = SimpleRow("line", "CF_" + pair.Key, pair.Key, null, amount, null, true, -1L, pair.Value);
                cashRow["original"] = original;
                cashRow["adjustment"] = adjustment;
                rows.Add(cashRow);
            }
            rows.Add(SimpleRow("total", "CF_TOTAL_" + category, "Net cash from/(used by) " + label.ToLowerInvariant(), null,
                total, null, false, 0L, new List<Dictionary<string, object>>()));
        }

        private string CashCategory(string label)
        {
            string value = (label ?? "").ToLowerInvariant();
            if (value.IndexOf("purchase") >= 0 || value.IndexOf("proceeds from sale") >= 0 ||
                value.IndexOf("proceeds from investment") >= 0 || value.IndexOf("investing") >= 0) { return "INVESTING"; }
            if (value.IndexOf("contributed equity") >= 0 || value.IndexOf("borrow") >= 0 ||
                value.IndexOf("principal payments of lease") >= 0 || value.IndexOf("return of equity") >= 0 ||
                value.IndexOf("financing") >= 0) { return "FINANCING"; }
            return "OPERATING";
        }

        private string CanonicalCashClass(string label)
        {
            string value = (label ?? "").Trim().ToLowerInvariant();
            if (!IsSafeCashClass(label)) return null;
            if (value.IndexOf("section 74") >= 0 || value.IndexOf("transferred to opa") >= 0) return "Section 74 receipts transferred to the OPA";
            if (value.IndexOf("gst received") >= 0) return "GST received";
            if (value.IndexOf("gst paid") >= 0) return "GST paid";
            if (value.IndexOf("appropriation") >= 0) return "Appropriations";
            if (value.IndexOf("receipt") >= 0 && value.IndexOf("government") >= 0) return "Receipts from Government";
            if (value.IndexOf("customer") >= 0 || value.IndexOf("goods and services") >= 0 || value.IndexOf("rendering of services") >= 0) return "Sale of goods and rendering of services";
            if (value.IndexOf("employee") >= 0 || value.IndexOf("salary") >= 0) return "Employees";
            if (value.IndexOf("supplier") >= 0) return "Suppliers";
            if (value.IndexOf("borrowing cost") >= 0) return "Borrowing costs";
            if (value.IndexOf("interest") >= 0 && value.IndexOf("lease") >= 0) return "Interest payments on lease liabilities";
            if (value.IndexOf("income tax") >= 0) return "Income taxes paid";
            if (value.IndexOf("dividend") >= 0 && IsCashOutflow(label)) return "Dividends paid";
            if (value.IndexOf("dividend") >= 0) return "Dividends";
            if (value.IndexOf("interest") >= 0) return "Interest";
            if (value.IndexOf("grant") >= 0) return "Grants";
            if (value.IndexOf("purchase") >= 0 && (value.IndexOf("property") >= 0 || value.IndexOf("asset") >= 0 || value.IndexOf("equipment") >= 0)) return "Purchase of property, plant and equipment";
            if ((value.IndexOf("sale") >= 0 || value.IndexOf("proceeds") >= 0) && (value.IndexOf("asset") >= 0 || value.IndexOf("property") >= 0 || value.IndexOf("equipment") >= 0)) return "Proceeds from sale of property, plant and equipment";
            if (value.IndexOf("contributed equity") >= 0 || value.IndexOf("equity injection") >= 0) return "Contributed equity";
            if (value.IndexOf("principal") >= 0 && value.IndexOf("lease") >= 0) return "Principal payments of lease liabilities";
            if (value.IndexOf("return") >= 0 && value.IndexOf("equity") >= 0) return "Return of equity";
            if (value.IndexOf("repay") >= 0 && value.IndexOf("borrow") >= 0) return "Repayments of borrowings";
            if (value.IndexOf("borrow") >= 0) return "Borrowings";
            if (value.IndexOf("investing") >= 0) return IsCashOutflow(label) ? "Other investing cash used" : "Other investing cash received";
            if (value.IndexOf("financing") >= 0) return IsCashOutflow(label) ? "Other financing cash used" : "Other financing cash received";
            return IsCashOutflow(label) ? "Other cash used" : "Other cash received";
        }

        private int CashSortOrder(string category, string label)
        {
            string[] operating = new string[] { "Appropriations", "Receipts from Government", "Sale of goods and rendering of services", "Interest", "Dividends", "GST received", "Other cash received", "Employees", "Suppliers", "Borrowing costs", "Interest payments on lease liabilities", "Income taxes paid", "GST paid", "Section 74 receipts transferred to the OPA", "Grants", "Other cash used" };
            string[] investing = new string[] { "Proceeds from sale of property, plant and equipment", "Other investing cash received", "Purchase of property, plant and equipment", "Other investing cash used" };
            string[] financing = new string[] { "Contributed equity", "Borrowings", "Other financing cash received", "Return of equity", "Repayments of borrowings", "Principal payments of lease liabilities", "Dividends paid", "Other financing cash used" };
            string[] order = category == "INVESTING" ? investing : (category == "FINANCING" ? financing : operating);
            for (int i = 0; i < order.Length; i++) if (String.Equals(order[i], label, StringComparison.OrdinalIgnoreCase)) return i;
            return order.Length;
        }

        private bool IsSafeCashClass(string label)
        {
            string value = (label ?? "").Trim().ToLowerInvariant();
            if (value.Length == 0 || value.StartsWith("clearing -")) { return false; }
            return value.IndexOf("depreciation") < 0 && value.IndexOf("amortisation") < 0 &&
                value.IndexOf("equity movement") < 0 && value.IndexOf("asset movement") < 0 &&
                value.IndexOf("cash and cash equivalents") < 0;
        }

        private bool IsCashOutflow(string label)
        {
            string value = (label ?? "").ToLowerInvariant();
            return value.IndexOf("payment") >= 0 || value.IndexOf("purchase") >= 0 || value.IndexOf("used") >= 0 ||
                value.IndexOf("paid") >= 0 || value.IndexOf("return") >= 0 || value.IndexOf("selling cost") >= 0;
        }

        private DataRow FindLine(DataTable table, string lineCode)
        {
            for (int i = 0; i < table.Rows.Count; i++)
            {
                if (String.Equals(NORMHelper.Str(table.Rows[i], "LineCode"), lineCode, StringComparison.OrdinalIgnoreCase)) { return table.Rows[i]; }
            }
            return null;
        }

        private List<Dictionary<string, object>> SourcesFor(DataRow row,
            Dictionary<long, List<Dictionary<string, object>>> lineage)
        {
            if (row == null) { return new List<Dictionary<string, object>>(); }
            long resultId = NORMHelper.Long(row, "LineResultId");
            return resultId > 0 && lineage.ContainsKey(resultId) ? lineage[resultId] : new List<Dictionary<string, object>>();
        }

        private Dictionary<string, object> SimpleRow(string type, string code, string label, string note,
            decimal computed, decimal? prior, bool clickable, long resultId, List<Dictionary<string, object>> sources)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["type"] = type;
            row["code"] = code;
            row["label"] = label;
            row["note"] = note;
            row["sign"] = null;
            row["clickable"] = clickable;
            row["resultId"] = resultId;
            row["computed"] = computed;
            row["published"] = null;
            row["prior"] = prior.HasValue ? (object)prior.Value : null;
            row["budget"] = null;
            row["variance"] = null;
            row["status"] = "Mapped";
            row["sources"] = sources;
            return row;
        }

        private NORMEquity.Period[] equityPeriods;

        private void AddDraftEquity(List<object> statements)
        {
            var income = (List<object>)((Dictionary<string, object>)statements[0])["rows"];
            var position = (List<object>)((Dictionary<string, object>)statements[1])["rows"];
            var result = income.Cast<Dictionary<string, object>>().FirstOrDefault(x => (string)x["code"] == "Operating result");
            var rows = new List<object>();
            var periods=equityPeriods;
            var empty=new NORMEquity.Value(0);
            if(result!=null)
            {
                for(int i=0;i<2;i++)
                {
                    string field=i==0?"sources":"priorSources";
                    if(!result.ContainsKey(field)) continue;
                    var sources=(List<Dictionary<string,object>>)result[field];
                    foreach(string code in new[]{"EQU_RET_TCI_DEF","EQU_RET_TCI","EQU_RET","EQU_TOT_TCL","EQU_TOT"})
                        periods[i].Lines[code].Sources.AddRange(sources);
                    if(i==1)
                        foreach(string code in new[]{"EQU_RET_AOB","EQU_RET","EQU_TOT_ADJ_OPB","EQU_TOT_ADJ","EQU_TOT"})
                            periods[0].Lines[code].Sources.AddRange(sources);
                }
            }
            position.Add(SimpleRow("section", null, "Equity", null, 0, null, false, 0, null));
            Action<string,string,bool> add = (code, label, closing) => {
                var a = periods[0].Lines.ContainsKey(code)?periods[0].Lines[code]:empty;
                var b = periods[1].Lines.ContainsKey(code)?periods[1].Lines[code]:empty;
                var row = SimpleRow(closing ? "total" : "line", code, label, null, a.Amount ?? 0, b.Reported,
                    a.Reported.HasValue, a.Reported.HasValue ? -1 : 0, a.Sources);
                row["equity"] = true;
                row["limited"]=new[]{a.Limited,b.Limited};
                row["manual"]=periods.Select(p=>p.Manual.ContainsKey(code)?p.Manual[code]:0).ToArray();
                row["canRound"]=new[]{NORMEquity.CanRound(code,false) && a.Sources.Count>0,
                    NORMEquity.CanRound(code,true) && b.Sources.Count>0 && (periods[1].Adoption==null || !code.EndsWith("_OPB") || periods[1].Manual.ContainsKey(code))};
                row["computed"] = a.Amount;
                row["reported"] = a.Reported;
                row["priorComputed"] = b.Amount;
                if (b.Reported.HasValue) row["priorSources"] = b.Sources;
                rows.Add(row);
                if (closing) position.Add(row);
            };
            Action<string> section=label=>rows.Add(SimpleRow("section",null,label,null,0,null,false,0,null));
            Action<string> movement=code=>{
                if(periods.Any(p=>p.Lines[code].Sources.Count>0 || p.Manual.ContainsKey(code) || !p.Lines[code].Amount.HasValue))
                    add(code,NORMEquity.Movements[code],false);
            };
            Action<string> opening=code=>{
                add(code+"_AOB_OPB","Opening balance",false);
                movement(code+"_ADJ");
                add(code+"_AOB","Adjusted opening balance",false);
            };
            section("Contributed equity");
            opening("EQU_CON");
            movement("EQU_CON_TWO_CAP");
            movement("EQU_CON_DIST");
            movement("EQU_CON_RESTRUCT");
            add("EQU_CON_TWO","Total transactions with owners",false);
            movement("EQU_CON_TRANSFER");
            movement("EQU_CON_OTHER");
            add("EQU_CON","Contributed equity",true);
            section("Retained earnings");
            opening("EQU_RET");
            add("EQU_RET_TCI_DEF","Operating surplus / (deficit)",false);
            movement("EQU_RET_OCI");
            add("EQU_RET_TCI","Total comprehensive income / (loss)",false);
            movement("EQU_RET_TRANSFER");
            movement("EQU_RET_OTHER");
            add("EQU_RET","Retained earnings",true);
            section("Asset revaluation reserve");
            opening("EQU_RES");
            if(periods.Any(p=>p.Lines.ContainsKey("EQU_RES_PRECISION")))
                add("EQU_RES_PRECISION","Reserve difference within opening precision",false);
            if(periods.Any(p=>p.Lines.ContainsKey("EQU_RES_UNCLASSIFIED")))
                add("EQU_RES_UNCLASSIFIED","Unclassified reserve change",false);
            movement("EQU_RES_MVT");
            movement("EQU_RES_TRANSFER");
            movement("EQU_RES_OTHER");
            add("EQU_RES","Reserves",true);
            section("Total equity");
            add("EQU_TOT_ADJ_OPB","Opening balance",false);
            add("EQU_TOT_ADJ","Adjusted opening balance",false);
            add("EQU_TOT_TCL_DFP","Operating surplus / (deficit)",false);
            add("EQU_TOT_TCL_COI","Other comprehensive income",false);
            add("EQU_TOT_TCL","Total comprehensive income / (loss)",false);
            add("EQU_TOT_TWO_RES","Restructures",false);
            add("EQU_TOT_TWO","Total transactions with owners",false);
            add("EQU_TOT_TRANSFER","Net transfers between components",false);
            add("EQU_TOT_OTHER","Other equity movements",false);
            add("EQU_TOT","Total equity",true);
            statements.Insert(2, new Dictionary<string,object> {
                { "code", "SOCE" }, { "title", "Statement of Changes in Equity" }, { "layout", "standard" }, { "rows", rows }
            });
        }

        private Dictionary<string, object> BuildDraftCashFlowStatement(int runId, int comparativeRun,
            Dictionary<long, List<Dictionary<string, object>>> lineage)
        {
            DataTable results = NORMHelper.Query(
                "SELECT r.CalculationRunId,r.LineResultId,r.LineCode,r.ComputedAmount,r.ReportedAmount,t.LineLabel,t.LineType,t.SeqNo " +
                "FROM dbo.tblNORM_LineResult r LEFT JOIN dbo.tblNORM_StatementLine t ON t.StatementLineId=r.StatementLineId " +
                "WHERE r.CalculationRunId IN (@run,@prior) AND r.StatementCode='SCF' AND r.IsDeactivated=0 " +
                "ORDER BY ISNULL(t.SeqNo,CASE r.LineCode WHEN 'CF_CSH_OPEN' THEN 122 WHEN 'CF_CSH_CLOSE' THEN 123 " +
                "WHEN 'CF_CSH_CHANGE' THEN 124 ELSE 125 END),r.CalculationRunId",
                NORMHelper.P("@run", runId), NORMHelper.P("@prior", comparativeRun));
            if (results.Rows.Count == 0 && !EligibleDraft) return null;
            if (EligibleDraft)
            {
                // Preserve the face and its references even when neither period has a calculation.
                foreach (DataRow template in NORMHelper.Query(
                    "SELECT LineCode, LineLabel, LineType, SeqNo FROM dbo.tblNORM_StatementLine " +
                    "WHERE ConfigurationReleaseId=@release AND StatementCode='SCFREF' AND IsDeactivated=0 " +
                    "AND LineType IN ('cashflow-detail','cashflow-total') ORDER BY SeqNo",
                    NORMHelper.P("@release", selectedReleaseId)).Rows)
                {
                    string key = NORMHelper.Str(template, "LineCode");
                    if (results.AsEnumerable().Any(x => NORMHelper.Str(x,"LineCode") == key)) continue;
                    results.Rows.Add(-1, -1L, key, DBNull.Value, DBNull.Value, template["LineLabel"], template["LineType"], template["SeqNo"]);
                }
                foreach (string key in new[] { "CF_CSH_OPEN", "CF_CSH_CLOSE", "CF_CSH_CHANGE", "CF_CSH_RECON" })
                    if (!results.AsEnumerable().Any(x => NORMHelper.Str(x,"LineCode") == key))
                        results.Rows.Add(-1, -1L, key, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value);
            }
            var rows = new List<object>();
            foreach (var group in results.AsEnumerable().OrderBy(x => x.IsNull("SeqNo") ? Int32.MaxValue : NORMHelper.Int(x,"SeqNo")).GroupBy(row => NORMHelper.Str(row, "LineCode"), StringComparer.OrdinalIgnoreCase))
            {
                string code = group.Key;
                DataRow current = group.SingleOrDefault(row => NORMHelper.Int(row, "CalculationRunId") == runId);
                DataRow prior = group.SingleOrDefault(row => NORMHelper.Int(row, "CalculationRunId") == comparativeRun);
                DataRow definition = current ?? prior ?? group.First();
                if (current != null && (current.IsNull("ComputedAmount") || current.IsNull("ReportedAmount"))) current = null;
                if (prior != null && (prior.IsNull("ComputedAmount") || prior.IsNull("ReportedAmount"))) prior = null;
                string label = NORMHelper.Str(definition, "LineLabel");
                string type = NORMHelper.Str(definition, "LineType") == "cashflow-detail" ? "line" : "total";
                switch (code)
                {
                    case "CF_OPA_REC_RAG":
                        rows.Add(SimpleRow("section", null, "Operating activities", null, 0m, null, false, 0L, SourcesFor(null, lineage)));
                        break;
                    case "CF_INV_REC_PPE":
                        rows.Add(SimpleRow("section", null, "Investing activities", null, 0m, null, false, 0L, SourcesFor(null, lineage)));
                        break;
                    case "CF_FIN_USE_LEL":
                        rows.Add(SimpleRow("section", null, "Financing activities", null, 0m, null, false, 0L, SourcesFor(null, lineage)));
                        break;
                    case "CF_CSH_OPEN": label = "Cash and cash equivalents at the beginning of the period"; break;
                    case "CF_CSH_CLOSE": label = "Cash and cash equivalents at the end of the period"; break;
                    case "CF_CSH_CHANGE": label = "Movement in cash balances"; break;
                    case "CF_CSH_RECON": label = "Unreconciled difference (classified activity less cash movement)"; break;
                }
                var sources = SourcesFor(current, lineage);
                var rowPayload = SimpleRow(type, code, label, null, current == null ? 0m : NORMHelper.Dec(current, "ComputedAmount"),
                    prior == null ? (decimal?)null : NORMHelper.Dec(prior, "ReportedAmount"), sources.Count > 0,
                    current == null ? 0L : NORMHelper.Long(current, "LineResultId"), sources);
                rowPayload["computed"] = current == null ? null : rowPayload["computed"];
                if (current != null) rowPayload["reported"] = NORMHelper.Dec(current, "ReportedAmount");
                if (prior != null)
                {
                    rowPayload["priorComputed"] = NORMHelper.Dec(prior, "ComputedAmount");
                    var priorSources = SourcesFor(prior, lineage);
                    if (priorSources.Count > 0) rowPayload["priorSources"] = priorSources;
                }
                rows.Add(rowPayload);
            }
            return new Dictionary<string, object> {
                { "code", "SCF" }, { "title", "Statement of Cash Flows" }, { "layout", "standard" }, { "rows", rows }
            };
        }

        private Dictionary<string, object> BuildStatement(int releaseId, int runId, string statementCode,
            string title, Dictionary<long, List<Dictionary<string, object>>> lineage, Dictionary<string, decimal> budgets,
            Dictionary<string, decimal> priorFigures, int comparativeRun)
        {
            DataTable table = NORMHelper.Query(
                "SELECT t.StatementLineId,t.SeqNo,t.LineType,t.LineCode,t.LineLabel,t.NoteRef,t.NaturalSign,t.IsClickable," +
                "r.LineResultId,r.ComputedAmount,r.PublishedAmount,r.Variance,r.StatusCode," + NORMReportingFramework.HierarchyFaceMarker + " " +
                "FROM dbo.tblNORM_StatementLine t " +
                "LEFT JOIN dbo.tblNORM_LineResult r ON r.StatementLineId = t.StatementLineId AND r.CalculationRunId = @run AND r.IsDeactivated = 0 " +
                "WHERE t.ConfigurationReleaseId = @release AND t.StatementCode = @statement AND t.IsDeactivated = 0 " +
                "AND t.LineType<>'employee-detail' AND t.LineType<>'hierarchy-detail' ORDER BY t.SeqNo",
                NORMHelper.P("@run", runId), NORMHelper.P("@release", releaseId),
                NORMHelper.P("@statement", statementCode));
            List<object> rows = new List<object>();
            if (NORMReportingFramework.IsHierarchyFace(table))
            {
                Dictionary<string, decimal> reported = NORMReportingFramework.LoadReportedHierarchyFace(runId, statementCode);
                var priorResults = comparativeRun == 0 ? null : NORMHelper.Query(
                    "SELECT LineCode,LineResultId,ComputedAmount,ReportedAmount FROM dbo.tblNORM_LineResult " +
                    "WHERE CalculationRunId=@run AND StatementCode=@statement AND IsDeactivated=0 AND ReportedAmount IS NOT NULL",
                    NORMHelper.P("@run", comparativeRun), NORMHelper.P("@statement", statementCode)).AsEnumerable()
                    .ToDictionary(result => NORMHelper.Str(result, "LineCode"), StringComparer.OrdinalIgnoreCase);
                foreach (DataRow source in table.Rows)
                {
                    string code = NORMHelper.Str(source, "LineCode");
                    long resultId = source.IsNull("LineResultId") ? 0L : NORMHelper.Long(source, "LineResultId");
                    List<Dictionary<string, object>> contributions;
                    if (!lineage.TryGetValue(resultId, out contributions)) contributions = new List<Dictionary<string, object>>();
                    string type = NORMHelper.Str(source, "LineType");
                    var row = SimpleRow(type == "section" ? "subsection" : type, code,
                        NORMHelper.Str(source, "LineLabel"), NORMHelper.Str(source, "NoteRef"),
                        source.IsNull("ComputedAmount") ? 0m : NORMHelper.Dec(source, "ComputedAmount"), null,
                        resultId > 0, resultId, contributions);
                    decimal amount;
                    if (code != null && reported.TryGetValue(code, out amount)) row["reported"] = amount;
                    if (!row.ContainsKey("reported") || source.IsNull("ComputedAmount")) row["computed"] = null;
                    if (EligibleDraft && ReconciliationRequested && statementCode=="SOFP" && !String.IsNullOrEmpty(Convert.ToString(row["note"])) &&
                        Convert.ToInt32(NORMHelper.Scalar("SELECT COUNT(*) FROM dbo.tblNORM_StatementLine WHERE ConfigurationReleaseId=@r AND StatementCode='SOCI' AND NoteRef=@n AND IsDeactivated=0",NORMHelper.P("@r",releaseId),NORMHelper.P("@n",row["note"])))>0)
                        row["note"] = row["note"]+"-assets";
                    if (EligibleDraft && ReconciliationRequested && String.IsNullOrEmpty(Convert.ToString(row["note"])))
                    {
                        if (code == "Finance costs") row["note"] = "Finance";
                        if (code == "IS_REV_INT") row["note"] = "Interest";
                    }
                    DataRow prior;
                    if (code != null && priorResults != null && priorResults.TryGetValue(code, out prior) && !prior.IsNull("ComputedAmount"))
                    {
                        row["prior"] = NORMHelper.Dec(prior, "ReportedAmount");
                        row["priorComputed"] = NORMHelper.Dec(prior, "ComputedAmount");
                        List<Dictionary<string, object>> priorContributions;
                        if (lineage.TryGetValue(NORMHelper.Long(prior, "LineResultId"), out priorContributions))
                            row["priorSources"] = priorContributions;
                    }
                    rows.Add(row);
                }
                return new Dictionary<string, object> {
                    { "code", statementCode }, { "title", title }, { "layout", "standard" }, { "rows", rows }
                };
            }
            bool hasForeignExchangeGains = false;
            bool hasFinancialAssetsHeading = false;
            for (int i = 0; i < table.Rows.Count; i++)
            {
                if (String.Equals(NORMHelper.Str(table.Rows[i], "LineCode"), "Foreign exchange gains", StringComparison.OrdinalIgnoreCase))
                    hasForeignExchangeGains = true;
                if (statementCode == "SOFP" && String.Equals(NORMHelper.Str(table.Rows[i], "LineType"), "section", StringComparison.OrdinalIgnoreCase))
                {
                    string sectionLabel = NORMHelper.Str(table.Rows[i], "LineLabel");
                    if (String.Equals(sectionLabel, "Financial assets", StringComparison.OrdinalIgnoreCase)) hasFinancialAssetsHeading = true;
                }
            }
            decimal ownSourceRevenue = 0m;
            decimal gains = 0m;
            bool revenueTotalAdded = false;
            bool gainsTotalAdded = false;
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow source = table.Rows[i];
                string lineCode = NORMHelper.Str(source, "LineCode");
                string lineType = NORMHelper.Str(source, "LineType");
                decimal computed = source.IsNull("ComputedAmount") ? 0m : NORMHelper.Dec(source, "ComputedAmount");
                if (statementCode == "SOCI" && rows.Count == 0)
                    rows.Add(SimpleRow("major", null, "NET COST OF SERVICES", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                if (statementCode == "SOCI" && lineType == "section" &&
                    String.Equals(NORMHelper.Str(source, "LineLabel"), "Own-source income", StringComparison.OrdinalIgnoreCase))
                {
                    rows.Add(SimpleRow("lead", null, "LESS:", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                    rows.Add(SimpleRow("lead", null, "INCOME", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                    continue;
                }
                if (statementCode == "SOCI" && lineCode == "Revenue from contracts with customers")
                {
                    rows.Add(SimpleRow("subsection", null, "Own-source revenue", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                }
                if (statementCode == "SOCI" && lineCode == "Gain on sale of asset")
                {
                    rows.Add(SimpleRow("total", "TOTAL_OSR", "Total own-source revenue", null, ownSourceRevenue, null, false, 0L, new List<Dictionary<string, object>>()));
                    revenueTotalAdded = true;
                    rows.Add(SimpleRow("subsection", null, "Gains", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                }
                if (statementCode == "SOCI" && lineCode == "Total own-source income" && !gainsTotalAdded)
                {
                    rows.Add(SimpleRow("total", "TOTAL_GAINS", "Total gains", null, gains, null, false, 0L, new List<Dictionary<string, object>>()));
                    gainsTotalAdded = true;
                }
                if (statementCode == "SOCI" && lineCode == "Other gains" && !hasForeignExchangeGains)
                {
                    Dictionary<string, object> foreignExchangeGain = SimpleRow("line", "Foreign exchange gains",
                        "Net foreign exchange gains", "1.2F", 0m,
                        NORMStartOfYearSetup.FigureValue(priorFigures, "SOCI", "Foreign exchange gains", null),
                        false, 0L, new List<Dictionary<string, object>>());
                    foreignExchangeGain["computed"] = null;
                    foreignExchangeGain["budget"] = BudgetFor(budgets, "SOCI", "Foreign exchange gains");
                    rows.Add(foreignExchangeGain);
                }
                if (statementCode == "SOCI" && lineCode == "Revenue from Government")
                {
                    rows.Add(SimpleRow("major", null, "REVENUE FROM GOVERNMENT", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                }
                if (statementCode == "SOFP" && rows.Count == 0)
                    rows.Add(SimpleRow("major", null, "ASSETS", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                if (statementCode == "SOFP" && lineType == "section" &&
                    String.Equals(NORMHelper.Str(source, "LineLabel"), "Financial assets", StringComparison.OrdinalIgnoreCase))
                {
                    rows.Add(SimpleRow("subsection", "HEADING_FINANCIAL_ASSETS", "Financial assets", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                    continue;
                }
                if (statementCode == "SOFP" && lineType == "section" &&
                    String.Equals(NORMHelper.Str(source, "LineLabel"), "Non-financial assets", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (statementCode == "SOFP" && lineCode == "Cash and cash equivalents" && !hasFinancialAssetsHeading)
                    rows.Add(SimpleRow("subsection", "HEADING_FINANCIAL_ASSETS", "Financial assets", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                if (statementCode == "SOFP" && lineCode == "Property plant and equipment")
                    rows.Add(SimpleRow("subsection", "HEADING_NON_FINANCIAL_ASSETS", "Non-financial assets", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                if (statementCode == "SOFP" && lineType == "section" && String.Equals(NORMHelper.Str(source, "LineLabel"), "Liabilities", StringComparison.OrdinalIgnoreCase))
                {
                    rows.Add(SimpleRow("major", null, "LIABILITIES", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                    rows.Add(SimpleRow("subsection", null, "Payables", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                    continue;
                }
                if (statementCode == "SOFP" && lineType == "section" && String.Equals(NORMHelper.Str(source, "LineLabel"), "Equity", StringComparison.OrdinalIgnoreCase))
                {
                    rows.Add(SimpleRow("major", null, "EQUITY", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                    continue;
                }
                if (statementCode == "SOFP" && lineCode == "Leases")
                {
                    rows.Add(SimpleRow("subsection", "HEADING_INTEREST_LIABILITIES", "Interest-bearing liabilities", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                }
                if (statementCode == "SOFP" && lineCode == "Employee provisions")
                {
                    rows.Add(SimpleRow("subsection", "HEADING_PROVISIONS", "Provisions", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                }
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["type"] = lineType == "section" ? "subsection" : lineType;
                row["code"] = lineCode;
                string label = NORMHelper.Str(source, "LineLabel");
                if (statementCode == "SOCI" && lineCode == "Total own-source income") label = "Total income";
                if (statementCode == "SOCI" && lineCode == "Net cost of services") label = "Net cost of services";
                if (statementCode == "SOCI" && lineCode == "Operating result") label = "(Deficit) / Surplus";
                row["label"] = label;
                row["note"] = PrimaNoteRef(statementCode, lineCode, NORMHelper.Str(source, "NoteRef"));
                row["sign"] = NORMHelper.Str(source, "NaturalSign");
                row["clickable"] = Convert.ToBoolean(source["IsClickable"]);
                long resultId = source.IsNull("LineResultId") ? 0L : NORMHelper.Long(source, "LineResultId");
                row["resultId"] = resultId;
                row["computed"] = computed;
                row["published"] = source.IsNull("PublishedAmount") ? (object)null : NORMHelper.Dec(source, "PublishedAmount");
                decimal? effectivePrior = NORMStartOfYearSetup.FigureValue(priorFigures, statementCode, lineCode, null);
                row["prior"] = effectivePrior.HasValue ? (object)effectivePrior.Value : null;
                row["budget"] = BudgetFor(budgets, statementCode, lineCode);
                row["variance"] = source.IsNull("Variance") ? (object)null : NORMHelper.Dec(source, "Variance");
                row["status"] = source.IsNull("StatusCode") ? "Mapped" : NORMHelper.Str(source, "StatusCode");
                row["sources"] = resultId > 0 && lineage.ContainsKey(resultId)
                    ? (object)lineage[resultId] : new List<Dictionary<string, object>>();
                if (statementCode == "SOFP" && lineCode == "Property plant and equipment")
                {
                    AddAssetSplitRows(rows, row, releaseId, budgets, priorFigures);
                }
                else if (statementCode == "SOFP" && lineCode == "Statement of Changes in Equity")
                {
                    AddEquityRows(rows, row, releaseId, budgets, priorFigures);
                }
                else { rows.Add(row); }
                if (statementCode == "SOCI")
                {
                    if (lineCode == "Revenue from contracts with customers" || lineCode == "Revenue in relation to special accounts" ||
                        lineCode == "Rental income" || lineCode == "Other revenue") ownSourceRevenue += computed;
                    if (lineCode == "Gain on sale of asset" || lineCode == "Reversals of previous asset write-downs" ||
                        lineCode == "Foreign exchange gains" || lineCode == "Other gains") gains += computed;
                }
            }
            if (statementCode == "SOCI" && !revenueTotalAdded)
                rows.Add(SimpleRow("total", "TOTAL_OSR", "Total own-source revenue", null, ownSourceRevenue, null, false, 0L, new List<Dictionary<string, object>>()));
            if (statementCode == "SOCI" && !gainsTotalAdded)
                rows.Add(SimpleRow("total", "TOTAL_GAINS", "Total gains", null, gains, null, false, 0L, new List<Dictionary<string, object>>()));
            if (statementCode == "SOCI")
            {
                decimal? ociCurrent = LineResultAmount(runId, "SOCE_TOTAL_OCI") ?? LineResultAmount(runId, "OCI_REVALUATION");
                decimal? ociPrior = NORMStartOfYearSetup.FigureValue(priorFigures, "SOCE", "SOCE_TOTAL_OCI", null);
                ociPrior = NORMStartOfYearSetup.FigureValue(priorFigures, "SOCI", "OCI_REVALUATION", ociPrior);
                decimal? ociBudget = NORMStartOfYearSetup.FigureValue(budgets, "SOCE", "SOCE_TOTAL_OCI", null);
                ociBudget = NORMStartOfYearSetup.FigureValue(budgets, "SOCI", "OCI_REVALUATION", ociBudget);
                rows.Add(SimpleRow("major", null, "OTHER COMPREHENSIVE INCOME / (LOSS)", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                rows.Add(SimpleRow("subsection", null, "Items not subject to subsequent reclassification to net cost of services", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                Dictionary<string, object> revaluation = SimpleRow("line", "OCI_REVALUATION",
                    "Changes in asset revaluation reserves", "1.3", ociCurrent ?? 0m, ociPrior,
                    false, 0L, new List<Dictionary<string, object>>());
                revaluation["computed"] = ociCurrent.HasValue ? (object)ociCurrent.Value : null;
                revaluation["budget"] = ociBudget.HasValue ? (object)ociBudget.Value : null;
                rows.Add(revaluation);
                rows.Add(SimpleRow("total", "OCI_SUBTOTAL", "Total other comprehensive income / (loss)", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                rows.Add(SimpleRow("total", "OCI_TOTAL", "Total comprehensive (loss) / income", null, 0m, null, false, 0L, new List<Dictionary<string, object>>()));
                ApplyAggregate(rows, "TOTAL_OSR", new string[] { "Revenue from contracts with customers", "Revenue in relation to special accounts", "Rental income", "Other revenue" });
                ApplyAggregate(rows, "TOTAL_GAINS", new string[] { "Gain on sale of asset", "Reversals of previous asset write-downs", "Foreign exchange gains", "Other gains" });
                ApplyAggregate(rows, "Total own-source income", new string[] { "TOTAL_OSR", "TOTAL_GAINS" });
                ApplyDifference(rows, "Operating result", "Revenue from Government", "Net cost of services");
                ApplyAggregate(rows, "OCI_SUBTOTAL", new string[] { "OCI_REVALUATION" });
                ApplyAggregate(rows, "OCI_TOTAL", new string[] { "Operating result", "OCI_REVALUATION" });
                Dictionary<string, decimal> reported = NORMReportingFramework.LoadReportedIncomeStatement(runId);
                foreach (Dictionary<string, object> row in rows)
                {
                    decimal amount;
                    if (reported.TryGetValue(Convert.ToString(row["code"]), out amount)) row["reported"] = amount;
                }
            }
            if (statementCode == "SOFP") AddSofpSubtotals(rows);
            Dictionary<string, object> statement = new Dictionary<string, object>();
            statement["code"] = statementCode;
            statement["title"] = title;
            statement["layout"] = "standard";
            statement["rows"] = rows;
            return statement;
        }

        private object BudgetFor(Dictionary<string, decimal> budgets, string statementCode, string lineCode)
        {
            if (budgets == null || String.IsNullOrWhiteSpace(lineCode)) { return null; }
            decimal value;
            return budgets.TryGetValue(statementCode + "|" + lineCode, out value) ? (object)value : null;
        }

        private void AddSofpSubtotals(List<object> rows)
        {
            InsertAggregateBefore(rows, "HEADING_NON_FINANCIAL_ASSETS", "TOTAL_FINANCIAL_ASSETS", "Total financial assets",
                new string[] { "Cash and cash equivalents", "Trade and other receivables" });
            InsertAggregateBefore(rows, "Assets held for sale", "TOTAL_NON_FINANCIAL_ASSETS", "Total non-financial assets",
                new string[] { "PPE_*", "Inventories", "Prepayments" });
            ApplyAggregate(rows, "Total assets", new string[] { "TOTAL_FINANCIAL_ASSETS", "TOTAL_NON_FINANCIAL_ASSETS", "Assets held for sale" });
            InsertAggregateBefore(rows, "HEADING_INTEREST_LIABILITIES", "TOTAL_PAYABLES", "Total payables",
                new string[] { "Suppliers payables", "Employee payables", "Other payables" });
            InsertAggregateBefore(rows, "HEADING_PROVISIONS", "TOTAL_INTEREST_LIABILITIES", "Total interest-bearing liabilities",
                new string[] { "Leases" });
            InsertAggregateBefore(rows, "Total liabilities", "TOTAL_PROVISIONS", "Total provisions",
                new string[] { "Employee provisions", "Asset restoration provisions", "Other provisions" });
        }

        private void InsertAggregateBefore(List<object> rows, string beforeCode, string code, string label, string[] componentCodes)
        {
            int index = rows.Count;
            for (int i = 0; i < rows.Count; i++)
            {
                Dictionary<string, object> row = rows[i] as Dictionary<string, object>;
                if (row == null) { continue; }
                string rowCode = Convert.ToString(row["code"]);
                bool matches = beforeCode.EndsWith("*", StringComparison.Ordinal)
                    ? rowCode.StartsWith(beforeCode.Substring(0, beforeCode.Length - 1), StringComparison.OrdinalIgnoreCase)
                    : String.Equals(rowCode, beforeCode, StringComparison.OrdinalIgnoreCase);
                if (matches) { index = i; break; }
            }
            Dictionary<string, object> total = SimpleRow("total", code, label, null, 0m, null, false, 0L, new List<Dictionary<string, object>>());
            rows.Insert(index, total);
            ApplyAggregate(rows, code, componentCodes);
        }

        private void ApplyAggregate(List<object> rows, string targetCode, string[] componentCodes)
        {
            Dictionary<string, object> target = null;
            decimal current = 0m, prior = 0m, budget = 0m;
            bool hasPrior = false, hasBudget = false;
            for (int i = 0; i < rows.Count; i++)
            {
                Dictionary<string, object> row = rows[i] as Dictionary<string, object>;
                if (row == null) { continue; }
                string code = Convert.ToString(row["code"]);
                if (String.Equals(code, targetCode, StringComparison.OrdinalIgnoreCase)) { target = row; continue; }
                bool include = false;
                for (int c = 0; c < componentCodes.Length; c++)
                {
                    string component = componentCodes[c];
                    include = component.EndsWith("*", StringComparison.Ordinal)
                        ? code.StartsWith(component.Substring(0, component.Length - 1), StringComparison.OrdinalIgnoreCase)
                        : String.Equals(code, component, StringComparison.OrdinalIgnoreCase);
                    if (include) break;
                }
                if (!include) { continue; }
                if (row["computed"] != null) current += Convert.ToDecimal(row["computed"]);
                if (row["prior"] != null) { prior += Convert.ToDecimal(row["prior"]); hasPrior = true; }
                if (row["budget"] != null) { budget += Convert.ToDecimal(row["budget"]); hasBudget = true; }
            }
            if (target == null) { return; }
            target["computed"] = current;
            target["prior"] = hasPrior ? (object)prior : null;
            target["budget"] = hasBudget ? (object)budget : null;
        }

        private void ApplyDifference(List<object> rows, string targetCode, string positiveCode, string negativeCode)
        {
            Dictionary<string, object> target = null;
            Dictionary<string, object> positive = null;
            Dictionary<string, object> negative = null;
            for (int i = 0; i < rows.Count; i++)
            {
                Dictionary<string, object> row = rows[i] as Dictionary<string, object>;
                if (row == null) { continue; }
                string code = Convert.ToString(row["code"]);
                if (String.Equals(code, targetCode, StringComparison.OrdinalIgnoreCase)) target = row;
                else if (String.Equals(code, positiveCode, StringComparison.OrdinalIgnoreCase)) positive = row;
                else if (String.Equals(code, negativeCode, StringComparison.OrdinalIgnoreCase)) negative = row;
            }
            if (target == null || positive == null || negative == null) { return; }
            ApplyDifferenceColumn(target, positive, negative, "computed");
            ApplyDifferenceColumn(target, positive, negative, "prior");
            ApplyDifferenceColumn(target, positive, negative, "budget");
        }

        private void ApplyDifferenceColumn(Dictionary<string, object> target, Dictionary<string, object> positive,
            Dictionary<string, object> negative, string column)
        {
            if (positive[column] == null || negative[column] == null) { return; }
            if (!String.Equals(column, "computed", StringComparison.OrdinalIgnoreCase) && target[column] != null) { return; }
            target[column] = Convert.ToDecimal(positive[column]) - Convert.ToDecimal(negative[column]);
        }

        private void ApplyBudget(List<object> rows, string statementCode, Dictionary<string, decimal> budgets)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                Dictionary<string, object> row = rows[i] as Dictionary<string, object>;
                if (row == null) { continue; }
                row["budget"] = BudgetFor(budgets, statementCode, Convert.ToString(row["code"]));
            }
        }

        private void AddSplitRows(List<object> rows, Dictionary<string, object> original, Func<string, string> classifier)
        {
            List<Dictionary<string, object>> sources = original["sources"] as List<Dictionary<string, object>>;
            if (sources == null || sources.Count == 0) { rows.Add(original); return; }
            Dictionary<string, List<Dictionary<string, object>>> groups =
                new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < sources.Count; i++)
            {
                string label = classifier(Convert.ToString(sources[i]["note"]));
                if (String.IsNullOrWhiteSpace(label)) { label = "Other"; }
                if (!groups.ContainsKey(label)) { groups[label] = new List<Dictionary<string, object>>(); }
                groups[label].Add(sources[i]);
            }
            List<string> groupKeys = new List<string>(groups.Keys);
            groupKeys.Sort(delegate(string left, string right) { return SplitSortOrder(left).CompareTo(SplitSortOrder(right)); });
            for (int g = 0; g < groupKeys.Count; g++)
            {
                KeyValuePair<string, List<Dictionary<string, object>>> group =
                    new KeyValuePair<string, List<Dictionary<string, object>>>(groupKeys[g], groups[groupKeys[g]]);
                decimal amount = 0m;
                for (int i = 0; i < group.Value.Count; i++) amount += Convert.ToDecimal(group.Value[i]["amount"]);
                Dictionary<string, object> split = new Dictionary<string, object>(original);
                split["code"] = Convert.ToString(original["code"]) + "_" + group.Key.Replace(" ", "_");
                split["label"] = group.Key;
                split["computed"] = amount;
                split["published"] = null;
                split["prior"] = null;
                split["budget"] = null;
                split["variance"] = null;
                split["sources"] = group.Value;
                rows.Add(split);
            }
        }

        private void AddAssetSplitRows(List<object> rows, Dictionary<string, object> original, int releaseId,
            Dictionary<string, decimal> budgets, Dictionary<string, decimal> priorFigures)
        {
            List<Dictionary<string, object>> sources = original["sources"] as List<Dictionary<string, object>>
                ?? new List<Dictionary<string, object>>();
            Dictionary<string, List<Dictionary<string, object>>> groups =
                new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < sources.Count; i++)
            {
                string label = AssetClassLabel(Convert.ToString(sources[i]["note"]));
                if (!groups.ContainsKey(label)) groups[label] = new List<Dictionary<string, object>>();
                groups[label].Add(sources[i]);
            }
            Dictionary<string, decimal> published = NORMStatementEnhancements.LoadSourceFigures(releaseId, "SOFP", "AuditedActual");
            string[,] classes = new string[,]
            {
                { "PPE_LAND", "Land" }, { "PPE_BUILDINGS", "Buildings" },
                { "PPE_SPECIALIST_MILITARY_EQUIPMENT", "Specialist military equipment" },
                { "PPE_INFRASTRUCTURE", "Infrastructure" }, { "PPE_PLANT_AND_EQUIPMENT", "Plant and equipment" },
                { "PPE_HERITAGE_AND_CULTURAL_ASSETS", "Heritage and cultural assets" }, { "PPE_INTANGIBLES", "Intangibles" }
            };
            for (int c = 0; c < classes.GetLength(0); c++)
            {
                string code = classes[c, 0];
                string label = classes[c, 1];
                List<Dictionary<string, object>> classSources;
                if (!groups.TryGetValue(label, out classSources)) classSources = new List<Dictionary<string, object>>();
                decimal mapped = 0m;
                for (int i = 0; i < classSources.Count; i++) mapped += Convert.ToDecimal(classSources[i]["amount"]);
                decimal? mappedCurrent = classSources.Count > 0 ? (decimal?)mapped : null;
                decimal? publishedCurrent = SourceFigureNullable(published, code);
                decimal? controlledPrior = NORMStartOfYearSetup.FigureValue(priorFigures, "SOFP", code, null);
                decimal? controlledBudget = NORMStartOfYearSetup.FigureValue(budgets, "SOFP", code, null);
                Dictionary<string, object> split = new Dictionary<string, object>(original);
                split["type"] = "line";
                split["code"] = code;
                split["label"] = label;
                split["computed"] = mappedCurrent.HasValue ? (object)mappedCurrent.Value : null;
                split["published"] = publishedCurrent.HasValue ? (object)publishedCurrent.Value : null;
                split["prior"] = controlledPrior.HasValue ? (object)controlledPrior.Value : null;
                split["budget"] = controlledBudget.HasValue ? (object)controlledBudget.Value : null;
                split["variance"] = mappedCurrent.HasValue && publishedCurrent.HasValue
                    ? (object)(mappedCurrent.Value - publishedCurrent.Value) : null;
                split["status"] = !publishedCurrent.HasValue ? "Mapped" :
                    (mappedCurrent.HasValue && Math.Abs(mappedCurrent.Value - publishedCurrent.Value) <= 0.001m ? "Tied" : "Variance");
                split["sources"] = classSources;
                rows.Add(split);
            }
        }

        private void AddEquityRows(List<object> rows, Dictionary<string, object> original, int releaseId,
            Dictionary<string, decimal> budgets, Dictionary<string, decimal> priorFigures)
        {
            Dictionary<string, decimal> published = NORMStatementEnhancements.LoadSourceFigures(releaseId, "SOFP", "AuditedActual");
            List<Dictionary<string, object>> sources = original["sources"] as List<Dictionary<string, object>>
                ?? new List<Dictionary<string, object>>();
            string[,] classes = new string[,]
            {
                { "EQUITY_CONTRIBUTED", "Contributed equity", "Contributed equity" },
                { "EQUITY_RETAINED", "(Accumulated Deficit) / Retained surpluses", "Retained surplus/(Accumulated deficit)" },
                { "EQUITY_RESERVES", "Reserves", "Reserves" }
            };
            decimal priorTotal = 0m, budgetTotal = 0m;
            bool hasPriorTotal = false, hasBudgetTotal = false;
            for (int c = 0; c < classes.GetLength(0); c++)
            {
                string code = classes[c, 0];
                string label = classes[c, 1];
                List<Dictionary<string, object>> classSources = FilterEquitySources(sources, classes[c, 2]);
                decimal mapped = SumSources(classSources);
                decimal? mappedCurrent = classSources.Count > 0 ? (decimal?)mapped : null;
                decimal? publishedCurrent = SourceFigureNullable(published, code);
                decimal? controlledPrior = NORMStartOfYearSetup.FigureValue(priorFigures, "SOFP", code, null);
                decimal? controlledBudget = NORMStartOfYearSetup.FigureValue(budgets, "SOFP", code, null);
                Dictionary<string, object> split = new Dictionary<string, object>(original);
                split["type"] = "line";
                split["code"] = code;
                split["label"] = label;
                split["note"] = null;
                split["computed"] = mappedCurrent.HasValue ? (object)mappedCurrent.Value : null;
                split["published"] = publishedCurrent.HasValue ? (object)publishedCurrent.Value : null;
                split["prior"] = controlledPrior.HasValue ? (object)controlledPrior.Value : null;
                split["budget"] = controlledBudget.HasValue ? (object)controlledBudget.Value : null;
                split["variance"] = mappedCurrent.HasValue && publishedCurrent.HasValue
                    ? (object)(mappedCurrent.Value - publishedCurrent.Value) : null;
                split["status"] = !publishedCurrent.HasValue ? "Mapped" :
                    (mappedCurrent.HasValue && Math.Abs(mappedCurrent.Value - publishedCurrent.Value) <= 0.001m ? "Tied" : "Variance");
                split["sources"] = classSources;
                rows.Add(split);
                if (controlledPrior.HasValue) { priorTotal += controlledPrior.Value; hasPriorTotal = true; }
                if (controlledBudget.HasValue) { budgetTotal += controlledBudget.Value; hasBudgetTotal = true; }
            }
            decimal? mappedTotal = original["computed"] == null ? (decimal?)null : Convert.ToDecimal(original["computed"]);
            decimal? publishedTotal = SourceFigureNullable(published, "EQUITY_TOTAL");
            decimal? controlledPriorTotal = NORMStartOfYearSetup.FigureValue(priorFigures, "SOFP", "EQUITY_TOTAL",
                hasPriorTotal ? (decimal?)priorTotal : null);
            decimal? controlledBudgetTotal = NORMStartOfYearSetup.FigureValue(budgets, "SOFP", "EQUITY_TOTAL",
                hasBudgetTotal ? (decimal?)budgetTotal : null);
            original["type"] = "total";
            original["label"] = "Total equity";
            original["note"] = null;
            original["computed"] = mappedTotal.HasValue ? (object)mappedTotal.Value : null;
            original["published"] = publishedTotal.HasValue ? (object)publishedTotal.Value : original["published"];
            original["prior"] = controlledPriorTotal.HasValue ? (object)controlledPriorTotal.Value : null;
            original["budget"] = controlledBudgetTotal.HasValue ? (object)controlledBudgetTotal.Value : null;
            original["variance"] = mappedTotal.HasValue && publishedTotal.HasValue
                ? (object)(mappedTotal.Value - publishedTotal.Value) : null;
            original["status"] = !publishedTotal.HasValue ? "Mapped" :
                (mappedTotal.HasValue && Math.Abs(mappedTotal.Value - publishedTotal.Value) <= 0.001m ? "Tied" : "Variance");
            rows.Add(original);
        }

        private int SplitSortOrder(string label)
        {
            string[] order = new string[] { "Land", "Buildings", "Specialist military equipment", "Infrastructure", "Plant and equipment", "Heritage and cultural assets", "Intangibles", "Contributed equity", "Retained surplus/(Accumulated deficit)", "Reserves" };
            for (int i = 0; i < order.Length; i++) if (String.Equals(order[i], label, StringComparison.OrdinalIgnoreCase)) return i;
            return order.Length;
        }

        private string AssetClassLabel(string note)
        {
            string value = (note ?? "").ToUpperInvariant();
            if (value.StartsWith("LAND")) return "Land";
            if (value.StartsWith("BUILD")) return "Buildings";
            if (value.StartsWith("SME")) return "Specialist military equipment";
            if (value.StartsWith("IFA")) return "Infrastructure";
            if (value.StartsWith("P&E")) return "Plant and equipment";
            if (value.StartsWith("HCA")) return "Heritage and cultural assets";
            if (value.StartsWith("CS") || value.IndexOf("INTANGIBLE") >= 0) return "Intangibles";
            return "Plant and equipment";
        }

        private string EquityClassLabel(string note)
        {
            string value = (note ?? "").ToLowerInvariant();
            if (value.IndexOf("contributed") >= 0) return "Contributed equity";
            if (value.IndexOf("reserve") >= 0) return "Reserves";
            if (value.IndexOf("retained") >= 0 || value.IndexOf("accumulated") >= 0) return "Retained surplus/(Accumulated deficit)";
            return "Other equity";
        }

        private Dictionary<string, object> BuildAssetMovementStatement(int runId, int releaseId,
            Dictionary<long, List<Dictionary<string, object>>> lineage,
            Dictionary<string, decimal> priorAssetMovements, Dictionary<string, decimal> priorFigures)
        {
            DataTable table = NORMHelper.Query(
                "SELECT r.LineCode,r.LineResultId,r.ComputedAmount FROM dbo.tblNORM_LineResult r " +
                "WHERE r.CalculationRunId=@run AND r.IsDeactivated=0 " +
                "AND r.LineCode IN ('Property plant and equipment','Depreciation and amortisation')",
                NORMHelper.P("@run", runId));
            DataRow closingRow = FindLine(table, "Property plant and equipment");
            DataRow depreciationRow = FindLine(table, "Depreciation and amortisation");
            List<Dictionary<string, object>> closing = SourcesFor(closingRow, lineage);
            List<Dictionary<string, object>> depreciation = SourcesFor(depreciationRow, lineage);
            string[,] classes = new string[,]
            {
                { "LAND", "Land", "PPE_LAND" },
                { "BUILDINGS", "Buildings", "PPE_BUILDINGS" },
                { "SPECIALIST_MILITARY_EQUIPMENT", "Specialist military equipment", "PPE_SPECIALIST_MILITARY_EQUIPMENT" },
                { "INFRASTRUCTURE", "Infrastructure", "PPE_INFRASTRUCTURE" },
                { "PLANT_EQUIPMENT", "Plant and equipment", "PPE_PLANT_AND_EQUIPMENT" },
                { "HERITAGE_CULTURAL", "Heritage and cultural assets", "PPE_HERITAGE_AND_CULTURAL_ASSETS" },
                { "COMPUTER_SOFTWARE_PURCHASED", "Computer software - purchased", "" },
                { "COMPUTER_SOFTWARE_INTERNALLY_GENERATED", "Computer software - internally generated", "" },
                { "OTHER_INTANGIBLES_PURCHASED", "Other intangibles - purchased", "" },
                { "OTHER_INTANGIBLES_INTERNALLY_GENERATED", "Other intangibles - internally generated", "" }
            };
            List<object> rows = new List<object>();
            for (int c = 0; c < classes.GetLength(0); c++)
            {
                string classCode = classes[c, 0];
                string classLabel = classes[c, 1];
                string faceCode = classes[c, 2];
                List<Dictionary<string, object>> closeSources = FilterAssetMovementByClass(closing, classLabel);
                List<Dictionary<string, object>> depSources = FilterAssetMovementByClass(depreciation, classLabel);
                List<Dictionary<string, object>> grossSources = closeSources.FindAll(delegate(Dictionary<string, object> source)
                {
                    return !IsAccumulatedAssetSource(source);
                });
                List<Dictionary<string, object>> accumulatedSources = closeSources.FindAll(delegate(Dictionary<string, object> source)
                {
                    return IsAccumulatedAssetSource(source);
                });
                decimal? closeAmount = closeSources.Count > 0 ? (decimal?)SumSources(closeSources) : null;
                decimal? closeGross = grossSources.Count > 0 ? (decimal?)SumSources(grossSources) : null;
                decimal? closeAccumulated = accumulatedSources.Count > 0 ? (decimal?)SumSources(accumulatedSources) : null;
                decimal? depAmount = depSources.Count > 0 ? (decimal?)-Math.Abs(SumSources(depSources)) : null;
                decimal? openingGross = AssetMovementValue(priorAssetMovements, "CLOSING_GROSS", classCode, null);
                decimal? openingAccumulated = AssetMovementValue(priorAssetMovements, "CLOSING_ACCUMULATED", classCode, null);
                decimal? opening = AssetMovementValue(priorAssetMovements, "CLOSING_CARRYING", classCode,
                    String.IsNullOrWhiteSpace(faceCode) ? null : NORMStartOfYearSetup.FigureValue(priorFigures, "SOFP", faceCode, null));
                decimal? totalMovements = closeAmount.HasValue && opening.HasValue
                    ? (decimal?)(closeAmount.Value - opening.Value) : null;
                decimal? otherMovements = totalMovements.HasValue
                    ? (decimal?)(totalMovements.Value - (depAmount ?? 0m)) : null;
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["code"] = classCode;
                row["label"] = classLabel;
                row["note"] = "3.2A";
                row["openingGross"] = openingGross.HasValue ? (object)openingGross.Value : null;
                row["openingAccumulated"] = openingAccumulated.HasValue ? (object)openingAccumulated.Value : null;
                row["opening"] = opening.HasValue ? (object)opening.Value : null;
                row["additions"] = null;
                row["rightOfUseAdditions"] = null;
                row["revaluations"] = null;
                row["reclassification"] = null;
                row["depreciation"] = depAmount.HasValue ? (object)depAmount.Value : null;
                row["rightOfUseDepreciation"] = null;
                row["writeDowns"] = null;
                row["reversals"] = null;
                row["transfers"] = null;
                row["heldForSale"] = null;
                row["remeasurement"] = null;
                row["otherMovements"] = otherMovements.HasValue ? (object)otherMovements.Value : null;
                row["disposals"] = null;
                row["totalMovements"] = totalMovements.HasValue ? (object)totalMovements.Value : null;
                row["closing"] = closeAmount.HasValue ? (object)closeAmount.Value : null;
                row["closingGross"] = closeGross.HasValue ? (object)closeGross.Value : null;
                row["closingAccumulated"] = closeAccumulated.HasValue ? (object)closeAccumulated.Value : null;
                decimal? priorRou = AssetMovementValue(priorAssetMovements, "RIGHT_OF_USE_CARRYING", classCode, null);
                row["priorRightOfUseCarrying"] = priorRou.HasValue ? (object)priorRou.Value : null;
                row["rightOfUseCarrying"] = null;
                row["closingSources"] = closeSources;
                row["closingGrossSources"] = grossSources;
                row["closingAccumulatedSources"] = accumulatedSources;
                row["depreciationSources"] = depSources;
                rows.Add(row);
            }
            Dictionary<string, object> total = new Dictionary<string, object>();
            total["label"] = "Total property, plant and equipment and intangibles";
            total["note"] = "3.2A";
            string[] amountKeys = new string[] { "openingGross", "openingAccumulated", "opening", "additions",
                "rightOfUseAdditions", "revaluations", "reclassification", "depreciation", "rightOfUseDepreciation",
                "writeDowns", "reversals", "transfers", "heldForSale", "remeasurement", "otherMovements", "disposals",
                "totalMovements", "closing", "closingGross", "closingAccumulated", "priorRightOfUseCarrying", "rightOfUseCarrying" };
            for (int k = 0; k < amountKeys.Length; k++) total[amountKeys[k]] = SumAssetMovementRows(rows, amountKeys[k]);
            total["closingSources"] = closing;
            total["closingGrossSources"] = closing.FindAll(delegate(Dictionary<string, object> source)
            {
                return !IsAccumulatedAssetSource(source);
            });
            total["closingAccumulatedSources"] = closing.FindAll(delegate(Dictionary<string, object> source)
            {
                return IsAccumulatedAssetSource(source);
            });
            total["depreciationSources"] = depreciation;
            total["total"] = true;
            rows.Add(total);
            Dictionary<string, object> statement = new Dictionary<string, object>();
            statement["code"] = "ASSET_MOVEMENT";
            statement["title"] = "Asset movement table";
            statement["layout"] = "assetMovement";
            statement["rows"] = rows;
            return statement;
        }

        private object SumAssetMovementRows(List<object> rows, string key)
        {
            decimal total = 0m;
            bool hasValue = false;
            for (int i = 0; i < rows.Count; i++)
            {
                Dictionary<string, object> row = rows[i] as Dictionary<string, object>;
                if (row == null || !row.ContainsKey(key) || row[key] == null) { continue; }
                total += Convert.ToDecimal(row[key]);
                hasValue = true;
            }
            return hasValue ? (object)total : null;
        }

        private decimal? AssetMovementValue(Dictionary<string, decimal> values, string rowCode,
            string assetClassCode, decimal? fallback)
        {
            decimal value;
            if (values != null && values.TryGetValue(rowCode + "|" + assetClassCode, out value)) return value;
            return fallback;
        }

        private List<Dictionary<string, object>> FilterAssetMovementByClass(
            List<Dictionary<string, object>> sources, string label)
        {
            List<Dictionary<string, object>> values = new List<Dictionary<string, object>>();
            for (int i = 0; i < sources.Count; i++)
                if (String.Equals(AssetMovementClassLabel(Convert.ToString(sources[i]["note"])), label,
                    StringComparison.OrdinalIgnoreCase)) values.Add(sources[i]);
            return values;
        }

        private string AssetMovementClassLabel(string note)
        {
            string value = (note ?? "").ToUpperInvariant();
            if (value.StartsWith("LAND")) return "Land";
            if (value.StartsWith("BUILD")) return "Buildings";
            if (value.StartsWith("SME")) return "Specialist military equipment";
            if (value.StartsWith("IFA")) return "Infrastructure";
            if (value.StartsWith("P&E")) return "Plant and equipment";
            if (value.StartsWith("HCA")) return "Heritage and cultural assets";
            if (value.StartsWith("CS PURCHASED")) return "Computer software - purchased";
            if (value.StartsWith("CS INTERNALLY")) return "Computer software - internally generated";
            if (value.StartsWith("OTHER INTANGIBLES PURCHASED")) return "Other intangibles - purchased";
            if (value.StartsWith("OTHER INTANGIBLES INTERNALLY")) return "Other intangibles - internally generated";
            if (value.StartsWith("CS")) return "Computer software - purchased";
            if (value.IndexOf("INTANGIBLE") >= 0) return "Other intangibles - purchased";
            return "Plant and equipment";
        }

        private bool IsAccumulatedAssetSource(Dictionary<string, object> source)
        {
            string value = (Convert.ToString(source["note"]) + " " + Convert.ToString(source["text"])).ToLowerInvariant();
            return value.IndexOf("accum") >= 0 || value.IndexOf("amortisation") >= 0 ||
                value.IndexOf("amortization") >= 0;
        }

        private List<Dictionary<string, object>> FilterByClass(List<Dictionary<string, object>> sources, string label)
        {
            List<Dictionary<string, object>> values = new List<Dictionary<string, object>>();
            for (int i = 0; i < sources.Count; i++)
                if (String.Equals(AssetClassLabel(Convert.ToString(sources[i]["note"])), label, StringComparison.OrdinalIgnoreCase)) values.Add(sources[i]);
            return values;
        }

        private decimal SumSources(List<Dictionary<string, object>> sources)
        {
            decimal total = 0m;
            for (int i = 0; i < sources.Count; i++) total += Convert.ToDecimal(sources[i]["amount"]);
            return total;
        }

        private void AppendEnhancementValidations(List<object> validations, int runId)
        {
            if (!NORMStatementEnhancements.IsInstalled())
            {
                AddEnhancementValidation(validations, "NORM_ENHANCEMENTS", "Statement input controls are installed", "Warning", "Warning",
                    "Run sql/NORM_05_StatementDemoEnhancements.sql to enable budget, manual-input and cash-flow journal controls.");
                return;
            }
            DataTable inputs = NORMStatementEnhancements.LoadManualInputs(runId);
            int validated = 0;
            int incomplete = 0;
            for (int i = 0; i < inputs.Rows.Count; i++)
            {
                string status = NORMHelper.Str(inputs.Rows[i], "StatusCode");
                if (String.Equals(status, "Validated", StringComparison.OrdinalIgnoreCase)) validated++;
                else incomplete++;
            }
            AddEnhancementValidation(validations, "MANUAL_INPUT_READINESS", "Legacy manual input register status", "Warning",
                incomplete == 0 ? "Pass" : "Warning", validated + " legacy register inputs validated; " + incomplete +
                " require preparation or validation. Check Manual Entry schedules and their disclosure evidence separately.");

            for (int i = 0; i < inputs.Rows.Count; i++)
            {
                if (!String.Equals(NORMHelper.Str(inputs.Rows[i], "InputTypeCode"), "Reconciliation", StringComparison.OrdinalIgnoreCase)) { continue; }
                if (inputs.Rows[i].IsNull("AmountCurrent"))
                {
                    AddEnhancementValidation(validations, "ASSET_REGISTER_RECONCILIATION", "Asset register reconciles to the Statement of Financial Position",
                        "Blocking", "Warning", "Enter the asset-register closing carrying amount and retain the evidence reference to run this reconciliation.");
                    continue;
                }
                string lineCode = NORMHelper.Str(inputs.Rows[i], "ReconcileLineCode");
                object expectedValue = NORMHelper.Scalar(
                    "SELECT TOP 1 ComputedAmount FROM dbo.tblNORM_LineResult WHERE CalculationRunId=@run " +
                    "AND LineCode=@line AND IsDeactivated=0", NORMHelper.P("@run", runId), NORMHelper.P("@line", lineCode));
                decimal actual = NORMHelper.Dec(inputs.Rows[i], "AmountCurrent");
                decimal expected = expectedValue == null || expectedValue == DBNull.Value ? 0m : Convert.ToDecimal(expectedValue);
                decimal difference = actual - expected;
                AddEnhancementValidation(validations, "ASSET_REGISTER_RECONCILIATION", "Asset register reconciles to the Statement of Financial Position",
                    "Blocking", Math.Abs(difference) <= 0.5m ? "Pass" : "Fail",
                    "Controlled register input " + actual.ToString("N3") + "; statement balance " + expected.ToString("N3") + "; difference " + difference.ToString("N3") + " ($'000).");
            }

            DataTable journals = NORMStatementEnhancements.LoadCashFlowJournals(runId);
            int journalGaps = 0;
            for (int i = 0; i < journals.Rows.Count; i++)
            {
                string status = NORMHelper.Str(journals.Rows[i], "StatusCode");
                if (!String.Equals(status, "Approved", StringComparison.OrdinalIgnoreCase) &&
                    !String.Equals(status, "Posted", StringComparison.OrdinalIgnoreCase)) journalGaps++;
            }
            AddEnhancementValidation(validations, "CASH_JOURNAL_APPROVAL", "Cash-flow journals are approved", "Warning",
                journalGaps == 0 ? "Pass" : "Warning", journals.Rows.Count + " journal(s); " + journalGaps + " are not yet approved and are excluded from the cash-flow statement.");

            string entityCode = Convert.ToString(NORMHelper.Scalar(
                "SELECT TOP 1 i.EntityCode FROM dbo.tblNORM_CalculationRun r INNER JOIN dbo.tblNORM_Import i " +
                "ON i.ImportId=r.ImportId WHERE r.CalculationRunId=@run", NORMHelper.P("@run", runId)));
            int reportingYear = NORMStartOfYearSetup.RunFinancialYear(runId);
            Dictionary<string, decimal> budgets = NORMStartOfYearSetup.LoadOriginalBudgetFigures(entityCode, reportingYear);
            Dictionary<string, decimal> comparatives = NORMStartOfYearSetup.LoadPriorActualFigures(entityCode, reportingYear);
            bool budgetComplete = budgets.Count > 0;
            AddEnhancementValidation(validations, "ORIGINAL_BUDGET_INPUT", "Original Budget figures are loaded", "Warning",
                budgetComplete ? "Pass" : "Warning", budgets.Count +
                " figures were extracted from the current Portfolio Budget Statements upload; unmatched cells show dashes.");

            if(equityPeriods!=null)
            {
                foreach(var period in equityPeriods)
                {
                    bool limited=period.Balanced && period.Limited;
                    AddEnhancementValidation(validations,"NET_ASSETS_EQUAL_EQUITY_"+period.Year,"Net assets equal closing equity FY"+period.Year,limited?"Warning":"Blocking",
                        limited?"Warning":period.Balanced?"Pass":"Fail",period.Accounting);
                    AddEnhancementValidation(validations,"EQUITY_PRESENTATION_"+period.Year,"Rounded equity FY"+period.Year,"Blocking",
                        period.DisplayDifference==0?"Pass":"Fail",period.Presentation);
                }
            }
            else
            {
                var check=NORMHelper.Query("SELECT LineCode,ComputedAmount FROM dbo.tblNORM_LineResult WHERE CalculationRunId=@run AND LineCode IN ('Net assets','Statement of Changes in Equity') AND IsDeactivated=0",NORMHelper.P("@run",runId));
                var assets=FindLine(check,"Net assets");
                var total=FindLine(check,"Statement of Changes in Equity");
                bool complete=assets!=null && total!=null && !assets.IsNull("ComputedAmount") && !total.IsNull("ComputedAmount");
                decimal? diff=complete?(decimal?)(NORMHelper.Dec(assets,"ComputedAmount")-NORMHelper.Dec(total,"ComputedAmount")):null;
                AddEnhancementValidation(validations,"NET_ASSETS_EQUAL_EQUITY","Net assets equal total equity","Blocking",
                    diff.HasValue && Math.Abs(diff.Value)<=0.001m?"Pass":"Fail",complete?"Difference (A$000) "+diff:"Incomplete equity sources");
            }

            bool setupSourcesComplete = comparatives.Count > 0 && budgets.Count > 0;
            AddEnhancementValidation(validations, "COMPARATIVE_BUDGET_PROVENANCE", "Comparatives and budget retain setup-document provenance", "Warning",
                setupSourcesComplete ? "Pass" : "Warning", comparatives.Count +
                " comparative figures come from the Prior Year Financial Statements upload; " + budgets.Count +
                " Original Budget figures come from the Portfolio Budget Statements upload.");
        }

        private void AddEnhancementValidation(List<object> validations, string code, string label, string severity, string result, string detail)
        {
            Dictionary<string, object> item = new Dictionary<string, object>();
            item["code"] = code;
            item["label"] = label;
            item["severity"] = severity;
            item["result"] = result;
            item["actual"] = null;
            item["expected"] = null;
            item["difference"] = null;
            item["tolerance"] = null;
            item["detail"] = detail;
            validations.Add(item);
        }

        private string PrimaNoteRef(string statementCode, string lineCode, string configured)
        {
            if (statementCode == "SOCI")
            {
                Dictionary<string, string> notes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                notes["Employee benefits"] = "1.1A";
                notes["Supplier expenses"] = "1.1B";
                notes["Grants"] = "1.1C";
                notes["Finance costs"] = "1.1D";
                notes["Impairment loss on financial instruments"] = "1.1E";
                notes["Write-down of non-financial assets"] = "1.1F";
                notes["Foreign exchange"] = "1.2F";
                notes["Foreign exchange losses"] = "1.2F";
                notes["Foreign exchange gains"] = "1.2F";
                notes["Other expenses"] = "1.1H";
                notes["Revenue from contracts with customers"] = "1.2A";
                notes["Rental income"] = "1.2E";
                notes["Other revenue"] = "1.2F";
                notes["Reversals of previous asset write-downs"] = "1.2H";
                notes["Other gains"] = "1.2I";
                notes["Revenue from Government"] = "1.2J";
                string value;
                if (lineCode != null && notes.TryGetValue(lineCode, out value)) { return value; }
            }
            if (statementCode == "SOFP")
            {
                if (lineCode == "Prepayments") { return "3.2C"; }
                if (lineCode == "Assets held for sale") { return "3.2D"; }
                if (lineCode == "Employee payables") { return "3.3B"; }
                if (lineCode == "Other payables") { return "3.3C"; }
                if (lineCode == "Employee provisions") { return "3.5A"; }
                if (lineCode == "Asset restoration provisions") { return "3.5B"; }
                if (lineCode == "Other provisions") { return "3.5C"; }
            }
            return configured;
        }

        private Dictionary<long, List<Dictionary<string, object>>> LoadLineage(int runId)
        {
            DataTable table = NORMHelper.Query(
                "SELECT l.LineResultId,l.AccountMapId,l.SourceAmount,l.PresentedContribution,l.DerivationCode,l.MappingSnapshot," +
                "l.AccountTypeSnapshot,l.NoteSubLineSnapshot,l.CashFlowClassSnapshot,l.StatementLineSnapshot," +
                "tb.SourceRowNo,tb.SourceCompanyCode,tb.SourceLedger,tb.GlAccount,tb.GlText,tb.DebitMovement,tb.CreditMovement,tb.IsSynthetic,i.SourceType,i.ImportId,i.FinancialYear " +
                "FROM dbo.tblNORM_Lineage l INNER JOIN dbo.tblNORM_TrialBalanceRow tb ON tb.TbRowId = l.TbRowId " +
                "INNER JOIN dbo.tblNORM_Import i ON i.ImportId=tb.ImportId " +
                "WHERE l.CalculationRunId = @run ORDER BY l.LineResultId,ABS(l.PresentedContribution) DESC,tb.GlAccount",
                NORMHelper.P("@run", runId));
            Dictionary<long, List<Dictionary<string, object>>> values =
                new Dictionary<long, List<Dictionary<string, object>>>();
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow source = table.Rows[i];
                long resultId = NORMHelper.Long(source, "LineResultId");
                if (!values.ContainsKey(resultId)) { values[resultId] = new List<Dictionary<string, object>>(); }
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["row"] = NORMHelper.Int(source, "SourceRowNo");
                row["importId"] = NORMHelper.Int(source, "ImportId");
                row["year"] = NORMHelper.Int(source, "FinancialYear");
                row["company"] = NORMHelper.SourceCompany(source);
                row["ledger"] = NORMHelper.SourceLedgerLabel(source);
                row["gl"] = NORMHelper.Str(source, "GlAccount");
                row["text"] = NORMHelper.Str(source, "GlText");
                row["sourceAmount"] = NORMHelper.Dec(source, "SourceAmount");
                row["movement"] = NORMHelper.Dec(source, "DebitMovement") + NORMHelper.Dec(source, "CreditMovement");
                row["amount"] = NORMHelper.Dec(source, "PresentedContribution");
                row["derivation"] = NORMHelper.Str(source, "DerivationCode");
                row["mappingId"] = source.IsNull("AccountMapId") ? (object)null : NORMHelper.Int(source, "AccountMapId");
                row["mapping"] = NORMHelper.Str(source, "MappingSnapshot");
                row["accountType"] = NORMHelper.Str(source, "AccountTypeSnapshot");
                if (ReconciliationRequested) row["statementLine"] = NORMHelper.Str(source, "StatementLineSnapshot");
                row["note"] = NORMHelper.Str(source, "NoteSubLineSnapshot");
                row["cash"] = NORMHelper.Str(source, "CashFlowClassSnapshot");
                row["synthetic"] = Convert.ToBoolean(source["IsSynthetic"]);
                row["sapUrl"] = Convert.ToBoolean(source["IsSynthetic"]) ? "" :
                    NORMHelper.SapGlLineItemsLink(
                        NORMHelper.Str(source, "GlAccount"),
                        NORMHelper.SourceCompany(source),
                        NORMHelper.Int(source, "FinancialYear"));
                values[resultId].Add(row);
            }
            if (IsDraftReview && NORMStatementEngine.HasDraftAccounting(null, null))
                foreach (DataRow source in NORMHelper.Query(
                    "SELECT j.* FROM dbo.tblNORM_AccountingJournalResult j " +
                    "JOIN dbo.tblNORM_LineResult r ON r.LineResultId=j.LineResultId WHERE r.CalculationRunId=@run AND r.IsDeactivated=0 " +
                    "ORDER BY j.JournalResultId", NORMHelper.P("@run", runId)).Rows)
                {
                    long id = NORMHelper.Long(source, "LineResultId");
                    if (!values.ContainsKey(id)) values[id] = new List<Dictionary<string, object>>();
                    values[id].Add(new Dictionary<string, object> {
                        { "journal", NORMHelper.Int(source, "JournalId") },
                        { "journalDescription", NORMHelper.Str(source, "Description") },
                        { "gl", NORMHelper.Str(source, "GlCode") }, { "text", NORMHelper.Str(source, "GlDescription") },
                        { "sourceAmount", NORMHelper.Dec(source, "SignedAud") },
                        { "amount", NORMHelper.Dec(source, "ContributionThousands") },
                        { "mappingId", NORMHelper.Int(source, "AccountMapId") },
                        { "accountType", NORMHelper.Str(source, "AccountType") },
                        { "statementLine", NORMHelper.Str(source, "StatementLine") },
                        { "cash", NORMHelper.Str(source, "CashFlowClass") }
                    });
                }
            return values;
        }

        private List<object> LoadSourceFiles(int importId, int runId)
        {
            DataTable table = NORMHelper.Query(
                "SELECT ImportFileId,SourceType,SourceFileName,SourceFileHash,SourceFileBytes," +
                "PeriodStart,PeriodEnd,CoverageStart,CoverageEnd,IsFullYear,[RowCount],IsStatementInput,CreatedUtc " +
                "FROM dbo.tblNORM_ImportFile WHERE ImportId = @import ORDER BY PeriodStart,SourceType",
                NORMHelper.P("@import", importId));
            List<object> values = new List<object>();
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow source = table.Rows[i];
                Dictionary<string, object> item = new Dictionary<string, object>();
                int fileId = NORMHelper.Int(source, "ImportFileId");
                item["id"] = fileId;
                item["type"] = NORMHelper.Str(source, "SourceType");
                item["file"] = NORMHelper.Str(source, "SourceFileName");
                item["hash"] = NORMHelper.Str(source, "SourceFileHash");
                item["bytes"] = NORMHelper.Long(source, "SourceFileBytes");
                item["periodStart"] = source.IsNull("PeriodStart") ? (object)null : NORMHelper.Int(source, "PeriodStart");
                item["periodEnd"] = source.IsNull("PeriodEnd") ? (object)null : NORMHelper.Int(source, "PeriodEnd");
                item["coverageStart"] = source.IsNull("CoverageStart") ? null :
                    ((DateTime)source["CoverageStart"]).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                item["coverageEnd"] = source.IsNull("CoverageEnd") ? null :
                    ((DateTime)source["CoverageEnd"]).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                item["isFullYear"] = source.IsNull("IsFullYear") ? (object)null : Convert.ToBoolean(source["IsFullYear"]);
                item["rows"] = NORMHelper.Int(source, "RowCount");
                item["statementInput"] = Convert.ToBoolean(source["IsStatementInput"]);
                item["createdUtc"] = Convert.ToString(source["CreatedUtc"]);
                item["downloadUrl"] = CanPrepare
                    ? "NORM_SourceFile.ashx?run=" + runId.ToString() + "&file=" + fileId.ToString()
                    : "";
                values.Add(item);
            }
            return values;
        }

        private List<object> LoadValidations(int runId, int year)
        {
            DataTable table = NORMHelper.Query(
                "SELECT CheckCode,CheckLabel,SeverityCode,ResultCode,ActualValue,ExpectedValue,DifferenceValue,ToleranceValue,DetailText " +
                "FROM dbo.tblNORM_ValidationResult WHERE CalculationRunId = @run " +
                "ORDER BY CASE SeverityCode WHEN 'Blocking' THEN 1 WHEN 'Warning' THEN 2 ELSE 3 END,ValidationResultId",
                NORMHelper.P("@run", runId));
            List<object> values = new List<object>();
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow source = table.Rows[i];
                string code = NORMHelper.Str(source, "CheckCode");
                if (code == NORMStatementEngine.ComparativePeriodCheckCode) continue;
                Dictionary<string, object> item = new Dictionary<string, object>();
                item["code"] = code;
                item["year"] = year;
                string period = year == 0 ? "" : "FY" + year + ": ";
                item["label"] = period + NORMHelper.Str(source, "CheckLabel").Replace("\u00c2\u00b7","\u00b7");
                item["severity"] = NORMHelper.Str(source, "SeverityCode");
                item["result"] = NORMHelper.Str(source, "ResultCode");
                item["actual"] = source.IsNull("ActualValue") ? (object)null : NORMHelper.Dec(source, "ActualValue");
                item["expected"] = source.IsNull("ExpectedValue") ? (object)null : NORMHelper.Dec(source, "ExpectedValue");
                item["difference"] = source.IsNull("DifferenceValue") ? (object)null : NORMHelper.Dec(source, "DifferenceValue");
                item["tolerance"] = source.IsNull("ToleranceValue") ? (object)null : NORMHelper.Dec(source, "ToleranceValue");
                item["detail"] = code == NORMStatementEngine.DraftReviewCheckCode
                    ? "This calculation uses a draft mapping release. Review the source and mapping checks in preparation for a new, approved calculation."
                    : period + NORMHelper.Str(source, "DetailText").Replace("\u00c2\u00b7","\u00b7");
                values.Add(item);
            }
            return values;
        }

        private Dictionary<string, object> BuildUnmapped(int runId,
            Dictionary<long, List<Dictionary<string, object>>> lineage)
        {
            DataTable table = NORMHelper.Query(
                "SELECT TOP 1 LineResultId,ComputedAmount FROM dbo.tblNORM_LineResult " +
                "WHERE CalculationRunId = @run AND LineCode = 'UNMAPPED' AND IsDeactivated = 0",
                NORMHelper.P("@run", runId));
            Dictionary<string, object> item = new Dictionary<string, object>();
            if (table.Rows.Count == 0)
            {
                item["amount"] = 0m; item["sources"] = new List<object>(); return item;
            }
            long resultId = NORMHelper.Long(table.Rows[0], "LineResultId");
            item["amount"] = NORMHelper.Dec(table.Rows[0], "ComputedAmount");
            item["sources"] = lineage.ContainsKey(resultId)
                ? (object)lineage[resultId] : new List<Dictionary<string, object>>();
            return item;
        }

        private string Serialise(object value)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 50 * 1024 * 1024;
            return serializer.Serialize(value).Replace("</", "<\\/");
        }
    }
}
