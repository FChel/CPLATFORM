using System;
using System.Data;
using System.Data.OleDb;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Web;

namespace CPlatform.NORM
{
    public partial class NORM_ReportingReview : NORMBasePage
    {
        protected override bool RequiresPrepareAccess { get { return false; } }
        protected string ReviewHtml = "", Notice = "";
        private NORMReportingReview.View view;
        private string csrf, check;
        private int run;

        private string bookJson;
        protected override void Render(System.Web.UI.HtmlTextWriter writer)
        {
            if(bookJson==null)base.Render(writer);
            else { Response.ContentType="application/json"; writer.Write(bookJson); }
        }

        protected void Page_Load(object sender, EventArgs e)
        {
            try
            {
                if (Context.User == null || Context.User.Identity == null || !Context.User.Identity.IsAuthenticated)
                    throw new UnauthorizedAccessException();
                if (!NORMReportingReview.Installed())
                {
                    Response.StatusCode = 503;
                    Notice = "Reporting review is unavailable until its schema is installed.";
                    return;
                }
                if (Request.QueryString["run"] == null && Request.HttpMethod == "GET")
                {
                    if (Request.QueryString["history"] == "1")
                    {
                        ReviewHtml = RenderArchive();
                        return;
                    }
                    var list = new StringBuilder("<h2>Choose a calculation</h2><ul>");
                    foreach (DataRow row in NORMReportingReview.Runs().Rows)
                    {
                        int id = NORMHelper.Int(row, "CalculationRunId");
                        Link(list, "NORM_ReportingReview.aspx?run=" + id, "Run #" + id + " \u00b7 " +
                            NORMHelper.Str(row,"EntityCode")+" FY"+row["FinancialYear"]+" "+row["ReportingStream"]+" "+NORMHelper.Str(row, "VersionCode") + " \u00b7 " + NORMHelper.Str(row, "StatusCode"));
                    }
                    ReviewHtml = list.Append("</ul><p><a href=\"NORM_ReportingReview.aspx?history=1\">Decision archive</a></p>").ToString();
                    return;
                }
                if (!Int32.TryParse(Request.QueryString["run"], out run) || run <= 0)
                    throw new UnauthorizedAccessException();
                Response.Cache.SetNoStore();
                Response.ContentEncoding=Encoding.UTF8;
                check = Request.QueryString["check"];
                long bookId;
                if(Request.HttpMethod=="GET" && Int64.TryParse(Request.QueryString["book"],out bookId) && bookId>0){
                    var loaded=NORMReportingReview.Load(run,bookId);
                    bookJson=loaded.History.Single(h=>h.Id==bookId).Detail.Book;
                    return;
                }
                string key = "NORM.ReportingReview.Csrf." + Context.User.Identity.Name;
                if (Session[key] == null) Session[key] = Guid.NewGuid().ToString("N");
                csrf = (string)Session[key];
                if (Request.HttpMethod == "POST")
                {
                    if (Request.Form["csrf"] != csrf) throw new UnauthorizedAccessException();
                    Post();
                    if (Response.IsRequestBeingRedirected) return;
                }
                else if (Request.HttpMethod != "GET") throw new UnauthorizedAccessException();
                if (Request.QueryString["saved"] == "1" && Notice.Length == 0) Notice = "Decision recorded.";
                if(view==null)view = NORMReportingReview.Load(run);
                check = view.Annual && (check==null||check=="PACK")?"PACK":view.Disclosures.Any(item => item.Code == check) ? check :
                    view.Disclosures.Select(item => item.Code).FirstOrDefault();
                var chosen=view.Disclosures.FirstOrDefault(d=>d.Code==check);
                if(Notice=="Decision recorded." && chosen!=null && Request.QueryString["check"]!="PACK")
                    Notice+=" "+NORMReportingReview.Progress(chosen)+". "+(chosen.State=="Prepared"?"The eligible reviewer can accept after evidence and open findings are resolved.":"Check the current disclosure below.");
                ReviewHtml = RenderReview();
            }
            catch (UnauthorizedAccessException)
            {
                Response.StatusCode = 403;
                Response.TrySkipIisCustomErrors = true;
                Notice = "The reporting scope or action is unavailable to your account.";
                ReviewHtml = "";
            }
        }

        private string RenderArchive()
        {
            var html = new StringBuilder("<h2>Decision archive</h2>");
            foreach (var entry in NORMReportingReview.Archive())
            {
                html.Append("<details><summary>").Append(Enc("#" + entry.Id + " \u00b7 " + entry.Check + " \u00b7 " + entry.Decision))
                    .Append("</summary>");
                RenderEvent(html, entry);
                if (entry.Detail.Target != null) RenderTarget(html, entry.Detail.Target);
                Text(html, "Proposed amendment", entry.Detail.Proposal);
                RenderSnapshot(html, entry);
                html.Append("</details>");
            }
            return html.ToString();
        }

        private void Post()
        {
            long finding, evidence;
            Int64.TryParse(Request.Form["finding"], out finding);
            Int64.TryParse(Request.Form["evidence"], out evidence);
            var saved=Session["NORM.Pack."+NORMHelper.CurrentUserId()+"."+run] as string[];
            var request = new NORMReportingReview.Request {
                Declared=Request.Form["declaration"]=="yes",Book=saved==null?null:saved[1],BookHash=saved==null?null:saved[0],
                Action = Request.Form["action"], Token = Request.Form["version"], Check = Request.Form["check"],
                FindingId = finding, EvidenceId = evidence, Reason = Request.Form["reason"], Type = Request.Form["type"],
                TargetKey = Request.Form["target"], Proposal = Request.Unvalidated.Form["proposal"],
                Reference = Request.Form["reference"], Response = Request.Form["response"],
                Modified = Request.Unvalidated.Form["modified"], Source = Request.Form["source"]
            };
            try
            {
                bool partial=Request.Headers["X-Norm-Panel"]=="1" && check=="PACK" && request.Check=="PACK" && request.Action!="Approve" && request.Action!="Rollover";
                Notice = NORMReportingReview.Decide(run, request, partial ? new Action<NORMReportingReview.View>(result=>view=result) : null);
                if(partial && view!=null)return;
                if (request.Action == "Approve" || request.Action=="Rollover") return;
                Response.Redirect(Url(check) + "&saved=1" + (finding > 0 ? "#finding-" + finding : ""), false);
                Context.ApplicationInstance.CompleteRequest();
            }
            catch (NORMMappingManagement.DraftAccountingException error) { Reject(error.Message); }
            catch (NORMReportingReview.InputException error) { Reject(error.Message); }
            catch (NORMNarrativeBlocks.InputException error) { Reject(error.Message); }
            catch (NORMManualEntry.InputException error) { Reject(error.Message); }
            catch (OleDbException error)
            {
                if (!error.Errors.Cast<OleDbError>().Any(item => item.NativeError == 1205 || item.NativeError == 1222)) throw;
                Reject("Another reporting change overlapped this decision. Refresh and review the current content.");
            }
        }

        private void Reject(string message)
        {
            Response.StatusCode = 409;
            Response.TrySkipIisCustomErrors = true;
            Notice = message;
        }

        private string RenderReview()
        {
            var html = new StringBuilder("<h2>Run #").Append(run).Append(" \u00b7 configuration #").Append(view.Release)
                .Append("</h2><ul>");
            html.Append("<li>").Append(Enc(view.Entity+" · "+view.Stream+" · FY"+view.Year)).Append("</li>");
            if(view.Prepare) html.Insert(0,"<p><a class='norm-button norm-button-dark' href='NORM_Statements.aspx?reconcile=soci&amp;run="+run+"&amp;fromReview=1'>Statements and adjustments</a></p>");
            if(view.Exception!=null) html.Append("<li>").Append(Enc("Owner baseline exception · "+view.Exception)).Append("</li>");
            if(view.Annual&&check=="PACK"&&view.Approval==null){
                html.Clear();
                AnnualPack(html);
                return html.ToString();
            }
            if(view.Annual)Link(html,Url("PACK"),"Complete reporting pack and findings");
            foreach (var item in view.Disclosures)
                Link(html, Url(item.Code) + "#disclosure", item.Destination + " · " + item.Title + " · " + NORMReportingReview.Progress(item));
            html.Append("</ul><h2>Review findings register</h2><div class=\"norm-workflow-table\"><table><thead><tr>")
                .Append("<th>Finding</th><th>Destination</th><th>Type</th><th>Description</th><th>Reviewer</th><th>Status and next action</th></tr></thead><tbody>");
            foreach (var root in view.History.Where(item => item.Decision == "Raised" && item.Check!="PACK"))
            {
                var latest = NORMReportingReview.Latest(view, root.Id);
                var destination = view.Disclosures.SingleOrDefault(item => item.Code == root.Check);
                html.Append("<tr><td><a href=\"").Append(Enc(Url(root.Check))).Append("#finding-").Append(root.Id).Append("\">#")
                    .Append(root.Id).Append("</a></td>");
                Cell(html, destination == null ? root.Check : destination.Destination + " \u00b7 " + destination.Title);
                Cell(html, root.Detail.Type);
                Cell(html, root.Reason);
                Cell(html, root.Actor);
                Cell(html, Status(destination, latest));
                html.Append("</tr>");
            }
            html.Append("</tbody></table></div>");
            var selected = view.Disclosures.SingleOrDefault(item => item.Code == check);
            if (selected != null) RenderDisclosure(html, selected);
            RenderPack(html);
            return html.ToString();
        }

        private void RenderDisclosure(StringBuilder html, NORMReportingReview.Disclosure item)
        {
            html.Append("<section id=\"disclosure\"><h2>").Append(Enc(item.Destination + " \u00b7 " + item.Title))
                .Append("</h2><p>").Append(Enc(item.State + " \u00b7 Comparative run #" + item.PriorRun)).Append("</p>");
            if (item.Hash == null) html.Append("<p>The current calculation or supporting sources could not be verified.</p>");
            html.Append("<p><strong>").Append(Enc(NORMReportingReview.Progress(item))).Append("</strong></p>");
            if(item.Code=="CASH-SUPPORT" && view.Annual)html.Append("<p>Verify the comparative source and both cash reconciliations. Record supporting evidence with a Pass when satisfied. Submit the disclosure. For an adopted comparative the baseline Owner must accept the review. Check for Reviewed and clearance of the comparative cash requirements below.</p>");
            html.Append("<h3>Checks and support</h3><ul>");
            foreach (string result in item.Basis.Split('\n')) html.Append("<li>").Append(Enc(result)).Append("</li>");
            html.Append("</ul><details open><summary>Reporting content</summary>");
            foreach (var target in item.Targets.Where(target => target.Kind != "Check"))
                RenderTarget(html, target);
            html.Append("</details><details open><summary>Supporting evidence</summary><ul>");
            var currentEvidence = NORMReportingReview.CurrentResponseEvidence(item);
            foreach (var evidence in item.Evidence)
            {
                string status = !evidence.Current ? "Superseded version" :
                    evidence == currentEvidence ? "Latest current record" : "Earlier record for this version";
                html.Append("<li>").Append(Enc("#" + evidence.Id + " \u00b7 " + status + " \u00b7 " +
                    evidence.Author + " \u00b7 " + NORMHelper.Canberra(evidence.RecordedUtc) + " \u00b7 " + evidence.Evidence.Result + " \u00b7 " +
                    evidence.Evidence.Reference + " \u00b7 " + evidence.Evidence.Reason)).Append("</li>");
            }
            html.Append("</ul></details>");
            if (view.Prepare && view.Draft)
                html.Append("<p><a href=\"").Append(Enc("NORM_Reporting.aspx?run=" + run + "&evidence=1&check=" + item.Code))
                    .Append("\">Record supporting evidence</a></p>");
            foreach (var root in view.History.Where(entry => entry.Decision == "Raised" && entry.Check == item.Code))
                RenderFinding(html, item, root);
            if (item.Hash != null)
            {
                if (view.Prepare && item.State == "Draft")
                    DecisionForm(html, item.Code, "Submit", "Submit for independent review");
                if (view.Review && item.Independent && (item.State == "Prepared" || item.State == "Reviewed"))
                {
                    if (item.State == "Prepared" && item.Documented && !NORMReportingReview.OpenFindings(view).Any(entry => entry.Check == item.Code))
                        DecisionForm(html, item.Code, "Accept", "Accept disclosure review");
                    DecisionForm(html, item.Code, "ReturnReview", "Return disclosure for correction");
                    StartForm(html, item.Code, "Raise", 0);
                    html.Append("<h3>Raise a finding</h3><label>Finding type <select name=\"type\">");
                    foreach (string type in new[] { "Review comment", "Proposed amendment", "Evidence request" })
                        Option(html, type, type);
                    html.Append("</select></label> <label>Target <select name=\"target\">");
                    Option(html, "", "Disclosure");
                    foreach (var target in item.Targets) Option(html, target.Key, target.Label);
                    html.Append("</select></label>");
                    TextArea(html, "proposal", "Proposed wording, value or correction", 20000, Request.Unvalidated.Form["proposal"]);
                    TextBox(html, "reference", "Supporting reference", 500);
                    EndForm(html, "Raise finding");
                }
            }
            RenderDecisions(html, item.Code, item.Hash);
            html.Append("</section>");
        }

        private void RenderFinding(StringBuilder html, NORMReportingReview.Disclosure item, NORMReportingReview.Event root)
        {
            var latest = NORMReportingReview.Latest(view, root.Id);
            html.Append("<details id=\"finding-").Append(root.Id).Append("\" open><summary>")
                .Append(Enc("#" + root.Id + " \u00b7 " + root.Detail.Type + " \u00b7 " + Status(item, latest))).Append("</summary>");
            foreach (var entry in view.History.Where(row => row.Id == root.Id || row.FindingId == root.Id).Reverse())
            {
                RenderEvent(html, entry);
                if (entry.Decision == "Closed")
                {
                    html.Append("<details><summary>Content on closure</summary>");
                    RenderSnapshot(html, entry);
                    html.Append("</details>");
                }
            }
            if (root.Detail.Target != null) RenderTarget(html, root.Detail.Target);
            Text(html, "Proposed amendment", root.Detail.Proposal);
            var original = root.Detail.Target;
            if (original != null && original.Kind == "Manual" && original.Editable && original.Value.HasValue && root.Detail.Proposal != null)
            {
                decimal proposal;
                if (Decimal.TryParse(root.Detail.Proposal, NumberStyles.Number, CultureInfo.InvariantCulture, out proposal))
                    Text(html, "Movement", NORMReportingReview.Number(proposal - original.Value.Value) + " " + original.Unit);
            }
            html.Append("<details><summary>Original content and validation \u00b7 ").Append(Enc(root.Hash)).Append("</summary>");
            RenderSnapshot(html, root);
            html.Append("</details>");
            if (view.Prepare && item.Hash != null && NORMReportingReview.NeedsResponse(view, item, latest))
            {
                StartForm(html, item.Code, "Respond", root.Id);
                html.Append("<label>Response <select name=\"response\">");
                Option(html, "Explain", "Respond with explanation");
                Option(html, "Evidence", "Link supporting evidence");
                if (root.Detail.Type == "Proposed amendment")
                {
                    Option(html, "Decline", "Decline proposal");
                    if (CanApply(item, root))
                    {
                        Option(html, "Apply", "Apply proposal");
                        Option(html, "Modify", "Apply modified proposal");
                    }
                }
                html.Append("</select></label> <label>Supporting evidence <select name=\"evidence\">");
                Option(html, "", "Choose a current record");
                var supporting = NORMReportingReview.CurrentResponseEvidence(item);
                if (supporting != null)
                    Option(html, supporting.Id.ToString(CultureInfo.InvariantCulture), "#" + supporting.Id + " \u00b7 " + supporting.Evidence.Reference);
                html.Append("</select></label>");
                if (root.Detail.Type == "Proposed amendment" && CanApply(item, root))
                {
                    TextArea(html, "modified", "Modified wording or value", 20000, root.Detail.Proposal);
                    if (original.Kind == "Manual") TextBox(html, "source", "Manual Entry source reference", 500);
                }
                EndForm(html, "Record response");
            }
            if (view.Review && item.Independent && item.Hash != null && latest.Decision == "Responded")
            {
                if (NORMReportingReview.CanClose(view, item, latest))
                    DecisionForm(html, item.Code, "Close", "Close finding", root.Id);
                DecisionForm(html, item.Code, "ReturnFinding", "Return finding", root.Id);
            }
            html.Append("</details>");
        }

        private static void RenderEvent(StringBuilder html, NORMReportingReview.Event entry)
        {
            html.Append("<p>").Append(Enc(entry.Decision + " \u00b7 " + entry.Actor + " \u00b7 " + NORMHelper.Canberra(entry.Utc) + " \u00b7 Run #" + entry.Run + " \u00b7 " + entry.Reason)).Append("</p>");
            Text(html, "Content version", entry.Hash);
            Text(html, "Evidence reference", entry.Detail.Reference);
            if (entry.Detail.EvidenceId > 0) Text(html, "Supporting evidence", "#" + entry.Detail.EvidenceId);
            Text(html, "Applied amendment", entry.Detail.Applied);
            Text(html, "New version", entry.Detail.ResultVersion);
        }

        private static void RenderSnapshot(StringBuilder html, NORMReportingReview.Event entry)
        {
            if (entry.Detail.Content != null)
                foreach (var target in entry.Detail.Content) RenderTarget(html, target);
            if (entry.Detail.CurrentEvidence != null && entry.Detail.CurrentEvidence.Length > 0)
                Text(html, "Supporting records", String.Join(", ", entry.Detail.CurrentEvidence.Select(id => "#" + id)));
            Text(html, "Decision basis", entry.Detail.Basis);
        }

        private bool CanApply(NORMReportingReview.Disclosure item, NORMReportingReview.Event root)
        {
            var target = root.Detail.Target;
            return view.Draft && root.Run == view.Run && target != null && target.Editable &&
                item.Targets.Any(current => current.Key == target.Key && current.Version == target.Version);
        }

        private void AnnualPack(StringBuilder html)
        {
            var versions=view.History.Where(x=>x.Check=="PACK"&&x.Decision=="Submitted"&&x.Detail.Book!=null).ToList();
            var current=versions.FirstOrDefault();
            var open=NORMReportingReview.OpenFindings(view).ToList();
            string draft="NORM_Statements.aspx?run="+run;
            string edit="NORM_Statements.aspx?reconcile=soci&amp;run="+run;
            bool prepared=view.PackState=="Prepared", accepted=view.PackState=="Reviewed";
            bool reviewer=view.Review && view.PackIndependent;
            var cache=Session["NORM.Pack."+NORMHelper.CurrentUserId()+"."+run] as string[];
            bool ready=view.Prepare && cache!=null && view.PackHash!=null && cache[0]==view.PackHash;
            bool changed=current!=null&&!prepared&&!accepted;
            bool pending=current!=null&&open.Any(x=>NORMReportingReview.Latest(view,x.Id).Id>current.Id && NORMReportingReview.Latest(view,x.Id).Decision=="Responded");
            string state=accepted?"Review accepted":changed?"Draft changed · resubmit for review":pending?"Response saved · resubmit for review":prepared?"Submitted · awaiting review":"Working draft";
            html.Append("<div id='annualReview' data-stage='"+(accepted?"accepted":prepared?"submitted":"draft")+"' data-mode='"+(view.Prepare&&(!prepared&&!accepted||pending)?"prepare":"review")+"'>");
            html.Append("<nav class='packBar'><strong>"+Enc(view.Entity+" · FY"+view.Year+" · "+state)+"</strong><span id='context'></span><div>");
            if(view.Prepare)html.Append("<button type='button' data-mode='prepare'>Prepare statements</button>");
            if(current!=null)html.Append("<button type='button' data-mode='review'>Review submitted statements</button>");
            html.Append("<a href='#findings'>Findings ("+open.Count+" open)</a>");
            if(current!=null)html.Append("<a href='#reviewBook' data-read>Contents</a>");
            html.Append("<a href='#nextStep'>Actions</a><button type='button' hidden id='backFinding'>Return to finding</button></div><p role='status' id='feedback'></p></nav>");
            html.Append("<div id='nextStep'>");
            if(view.Prepare)html.Append("<p class='prep'><a href='"+draft+"'>Full draft statements</a> · <a href='"+edit+"&amp;fromReview=1'>Statements and adjustments</a> · <a href='"+edit+"&amp;assurance=1'>Financial checks</a> · <a href='"+edit+"#scf'>Cash flows</a> · <a href='NORM_ManualEntry.aspx?run="+run+"'>Manual Entry</a></p>");
            if(changed)html.Append("<p>The working draft differs from submission #"+current.Id+". The submitted copy is read-only. "+(view.Prepare?"Choose Prepare statements, check the full draft and resubmit.":"Await the preparer's resubmission.")+"</p>");
            if(current!=null && !reviewer && !accepted)html.Append("<p class='reviewOnly'>Only an eligible reviewer can raise or resolve findings. Contact the reporting administrator for reviewer access.</p>");
            if(prepared && reviewer)html.Append("<p class='reviewOnly'>Select a heading, row or paragraph in the latest submission to <b>Raise finding</b>. "+(open.Any()?"Resolve open findings before accepting the pack.":"")+"</p>");
            if(open.Any(x=>NORMReportingReview.Latest(view,x.Id).Decision!="Responded"))html.Append("<p class='prep'>Respond to the <a href='#findings'>open findings</a> before resubmitting.</p>");
            if(pending)html.Append("<p>Resubmit the responses before the reviewer can resolve them.</p>");
            html.Append("<details "+(view.Blockers.Count>0?"open":"")+"><summary>"+view.Passed+" financial controls passed · "+view.Blockers.Count+" blockers · "+view.Warnings.Count+" warnings · Professional judgement</summary>");
            foreach(var issue in view.Blockers)html.Append("<p class='layoutError'>"+Enc(issue)+"</p>");
            foreach(var d in view.Disclosures.Where(x=>x.Gap!=null))Link(html,Url(d.Code)+"#disclosure","Check "+d.Title+" and supporting records");
            foreach(var issue in view.Warnings)html.Append("<p>Warning · "+Enc(issue)+"</p>");
            foreach(var issue in view.Judgement)html.Append("<p>"+Enc(issue)+"</p>");
            if(view.ExternalCash)foreach(var line in view.Figures.Where(x=>x.StartsWith("Published comparative")))Text(html,"Source",line);
            html.Append("</details><div class='prep'>");
            if(!accepted && view.Prepare && (!prepared || (current!=null&&open.Any(x=>NORMReportingReview.Latest(view,x.Id).Id>current.Id)))){
                if(!ready)html.Append("<p>Open <a href='"+draft+"'>Full draft statements</a> and choose Submit for review to load the current version.</p>");
                else if(view.Blockers.Count==0&&open.All(x=>NORMReportingReview.Latest(view,x.Id).Decision=="Responded")){
                    StartForm(html,"PACK","Submit",0);
                    html.Append("<label class='inlineCheck'><input type='checkbox' required name='declaration' value='yes'> I have reviewed the financial statements, disclosures, accounting policies and matters above and consider this pack ready for review.</label><label>Optional comments<textarea name='reason' maxlength='850'></textarea></label><button class='norm-button norm-button-dark'>"+(current==null?"Submit for review":"Resubmit for review")+"</button></form>");
                }
            }
            html.Append("</div>");
            if(accepted){
                if(view.NeedsCashOwner)Link(html,Url("CASH-SUPPORT"),"Baseline Owner verification of comparative cash required before approval");
                if(view.Approve&&view.PackIndependent&&!view.NeedsCashOwner&&view.Blockers.Count==0&&open.Count==0)DecisionForm(html,"PACK","Approve","Request approval");
            }
            if(current!=null && prepared && reviewer && open.Count==0 && view.Blockers.Count==0){
                html.Append("<details class='reviewOnly latest'><summary>Accept complete pack</summary><p>Confirm the complete submitted version including disclosure judgements"+(view.OwnerVerification&&view.ExternalCash?" and verification of the adopted comparative cash source":"")+". Final approval is separate.</p>");
                DecisionForm(html,"PACK","Accept","Accept complete pack");
                html.Append("</details>");
            }
            html.Append("</div><h2 id='findings'>Review findings</h2>");
            foreach(var root in view.History.Where(x=>x.Decision=="Raised")){
                var latest=NORMReportingReview.Latest(view,root.Id);
                if(root.Check!="PACK"){Link(html,Url(root.Check)+"#finding-"+root.Id,root.Check+" · "+root.Reason);continue;}
                bool closed=latest.Decision=="Closed";
                bool canResolve=prepared&&latest.Decision=="Responded"&&current!=null&&latest.Id<current.Id;
                var status=closed?"Resolved":latest.Decision!="Responded"?"Response needed":canResolve?"Awaiting reviewer":"Awaiting resubmission";
                html.Append("<details class='issue' id='finding-"+root.Id+"' "+(closed?"":"open")+"><summary>#"+root.Id+" · <span>"+Enc(root.Detail.Type)+"</span> · "+status+"</summary>");
                html.Append("<p data-location>"+Enc(root.Detail.Target.Label)+"</p><button type='button' data-jump='"+Enc(root.Detail.Target.Key)+"'>Show affected content</button>");
                if(view.Prepare&&!accepted&&!closed)html.Append(" <a class='prep' href='"+edit+"&amp;focusItem="+HttpUtility.UrlEncode(root.Detail.Target.Key)+"'>Amend in preparation</a>");
                foreach(var entry in view.History.Where(x=>x.Id==root.Id||x.FindingId==root.Id).Reverse()){
                    string who=String.IsNullOrWhiteSpace(entry.DisplayName)?entry.Actor.Split((char)92).Last():entry.DisplayName;
                    string action=entry.Decision=="Responded"?"Response":entry.Decision=="Closed"?"Resolved":entry.Decision;
                    html.Append("<p><b>"+Enc(action+" · "+who+" · "+NORMHelper.Canberra(entry.Utc))+"</b><br>"+Enc(entry.Reason)+"</p>");
                }
                if(!closed&&!accepted&&view.Prepare){
                    html.Append("<details class='prep'><summary>Respond</summary>");
                    DecisionForm(html,"PACK","Respond","Save response",root.Id);
                    html.Append("</details>");
                }
                if(!closed&&canResolve&&reviewer){
                    foreach(var action in new[]{"Close","ReturnFinding"}){
                        string label=action=="Close"?"Resolve finding":"Request further amendment";
                        html.Append("<details class='reviewOnly latest'><summary>"+label+"</summary>");
                        DecisionForm(html,"PACK",action,label,root.Id);
                        html.Append("</details>");
                    }
                }
                html.Append("</details>");
            }
            html.Append("<details><summary>Audit history</summary>");
            if(view.Exception!=null)html.Append("<p>"+Enc(view.Exception)+"</p>");
            foreach(var entry in view.History.Where(x=>x.Check=="PACK"))RenderEvent(html,entry);
            html.Append("</details>");
            if(current!=null){
                html.Append("<div class='reviewOnly'><h2 id='submitted'>Submitted statements</h2><label>Version <select id='packVersion'>");
                foreach(var version in versions)html.Append("<option value='"+version.Id+"'>#"+version.Id+" · "+Enc(NORMHelper.Canberra(version.Utc))+"</option>");
                html.Append("</select></label><p id='bookStatus' role='status'>Loading submitted statements…</p>");
                if(reviewer&&prepared){
                    html.Append("<dialog id='packActions'><button type='button' id='dismiss'>Cancel</button><h2>Raise finding</h2>");
                    StartForm(html,"PACK","Raise",0);
                    html.Append("<input type='hidden' name='target'><label>Selected item<input name='reference' readonly required></label><label>Finding type<select name='type'><option>Question</option><option>Numerical amendment</option><option>Narrative amendment</option><option>Evidence request</option></select></label>");
                    EndForm(html,"Raise finding");
                    html.Append("<p role='status'></p></dialog>");
                }
                html.Append("<div id='reviewBook' class='annual'></div></div>");
            }
            html.Append("</div>");
        }

        private void RenderPack(StringBuilder html)
        {
            html.Append("<h2>Financial reporting approval</h2><p>").Append(Enc(view.PackState)).Append("</p>");
            if(view.Prepare && view.Annual && view.Approval==null)
                html.Append("<p><a href=\"NORM_Statements.aspx?reconcile=soci&amp;run=").Append(run).Append("&amp;assurance=1\">Investigate statement checks</a></p>");
            if(view.Annual)Link(html,Url("PACK"),"Open pack submission, findings and acceptance");
            else html.Append("<p>Review outstanding disclosure, cash and schedule requirements below.</p>");
            html.Append("<details><summary>Approval blockers (").Append(view.Blockers.Count).Append(")</summary><ul>");
            foreach (string blocker in view.Blockers) html.Append("<li>").Append(Enc(blocker)).Append("</li>");
            html.Append("</ul></details><details><summary>Reporting validations and acknowledgement evidence</summary><ul>");
            foreach (string result in view.Validation) html.Append("<li>").Append(Enc(result)).Append("</li>");
            html.Append("</ul></details>");
            if(view.Approval!=null)
            {
                html.Append("<p>").Append(Enc(view.Approval)).Append("</p><details><summary>Approved snapshot</summary><pre>").Append(Enc(view.Manifest)).Append("</pre></details>");
                if(view.Administrator && view.Approve) DecisionForm(html,"PACK","Rollover","Roll forward to FY"+(view.Year+1));
                return;
            }
            if(view.Annual)
            {
                html.Append("<details><summary>Statement lines, equity and journals</summary><p>Run · statement · code · calculated · presented · rounding (A$000). Equity by account in A$000. Journals in dollars.</p>");
                foreach(string line in view.Figures) html.Append("<div>").Append(Enc(line)).Append("</div>");
                html.Append("</details>");
                if(view.Review && view.PackIndependent && view.PackState=="Prepared" && view.Blockers.Count==0) DecisionForm(html,"PACK","Accept","Accept pack review");
            }
            if (!view.Annual && view.Prepare && view.PackHash != null && view.PackState == "Draft")
                DecisionForm(html, "PACK", "Submit", "Submit pack for review");
            if (view.Review && view.PackIndependent && view.PackState == "Prepared")
                DecisionForm(html, "PACK", "ReturnReview", "Return pack for correction");
            if (view.Approve && view.PackIndependent && !view.NeedsCashOwner && !NORMReportingReview.OpenFindings(view).Any() && (!view.Annual || (view.PackState=="Reviewed" && view.Blockers.Count==0))) DecisionForm(html, "PACK", "Approve", "Request approval");
            RenderDecisions(html, "PACK", view.PackHash);
        }

        private void RenderDecisions(StringBuilder html, string code, string hash)
        {
            html.Append("<details><summary>Decision history</summary><ul>");
            foreach (var entry in view.History.Where(item => item.Check == code && item.FindingId == 0 && item.Decision != "Raised"))
            {
                html.Append("<li>").Append(Enc("#" + entry.Id + " \u00b7 " + entry.Decision +
                    (entry.Hash == hash && entry.Run == view.Run ? "" : " \u00b7 Superseded version") +
                    " \u00b7 " + entry.Actor + " \u00b7 " + NORMHelper.Canberra(entry.Utc) + " \u00b7 Run #" + entry.Run + " \u00b7 " + entry.Reason));
                Text(html, "Content version", entry.Hash);
                RenderSnapshot(html, entry);
                html.Append("</li>");
            }
            html.Append("</ul></details>");
        }

        private void DecisionForm(StringBuilder html, string code, string action, string label, long id = 0)
        {
            StartForm(html, code, action, id);
            if (id != 0 && !(view.Annual && code=="PACK")) TextBox(html, "reference", "Supporting reference", 500);
            EndForm(html, label);
        }

        private void StartForm(StringBuilder html, string code, string action, long id)
        {
            html.Append("<form method=\"post\" action=\"").Append(Enc(Url(check))).Append("\">");
            Hidden(html, "check", code);
            Hidden(html, "action", action);
            Hidden(html, "finding", id.ToString(CultureInfo.InvariantCulture));
            Hidden(html, "csrf", csrf);
            Hidden(html, "version", view.Token);
        }

        private static void EndForm(StringBuilder html, string label)
        {
            TextArea(html, "reason", "Reason or finding", 1000, "");
            html.Append("<button class=\"norm-button\" type=\"submit\">").Append(Enc(label)).Append("</button></form>");
        }

        private static void RenderTarget(StringBuilder html, NORMReportingReview.Target target)
        {
            html.Append("<p><strong>").Append(Enc(target.Label)).Append("</strong> ")
                .Append(Enc(NORMReportingReview.Number(target.Value) + " " + target.Unit)).Append("</p>");
            if (target.Kind == "Narrative" && !String.IsNullOrWhiteSpace(target.Original)) html.Append(NORMNarrativeBlocks.Sanitize(target.Original));
            else Text(html, "Content", target.Original);
            Text(html, "Source", target.Source);
        }

        private static void Text(StringBuilder html, string label, string value)
        {
            if (!String.IsNullOrWhiteSpace(value))
                html.Append("<p><strong>").Append(Enc(label)).Append("</strong> ").Append(Enc(value)).Append("</p>");
        }

        private static void TextArea(StringBuilder html, string name, string label, int max, string value)
        {
            html.Append("<p><label>").Append(Enc(label)).Append("<br><textarea name=\"").Append(name)
                .Append("\" rows=\"3\" cols=\"60\" maxlength=\"").Append(max).Append("\">").Append(Enc(value)).Append("</textarea></label></p>");
        }

        private static void TextBox(StringBuilder html, string name, string label, int max)
        {
            html.Append("<p><label>").Append(Enc(label)).Append(" <input name=\"").Append(name)
                .Append("\" maxlength=\"").Append(max).Append("\"></label></p>");
        }

        private static void Hidden(StringBuilder html, string name, string value)
        {
            html.Append("<input type=\"hidden\" name=\"").Append(name).Append("\" value=\"").Append(Enc(value)).Append("\">");
        }

        private static void Link(StringBuilder html, string url, string label)
        {
            html.Append("<li><a href=\"").Append(Enc(url)).Append("\">").Append(Enc(label)).Append("</a></li>");
        }

        private static void Cell(StringBuilder html, string value) { html.Append("<td>").Append(Enc(value)).Append("</td>"); }
        private static void Option(StringBuilder html, string value, string label)
        { html.Append("<option value=\"").Append(Enc(value)).Append("\">").Append(Enc(label)).Append("</option>"); }
        private string Url(string code) { return "NORM_ReportingReview.aspx?run=" + run + "&check=" + HttpUtility.UrlEncode(code); }
        private static string Enc(string value) { return HttpUtility.HtmlEncode(value ?? ""); }

        private string Status(NORMReportingReview.Disclosure item, NORMReportingReview.Event latest)
        {
            if (NORMReportingReview.IsClosed(view, item, latest)) return "Closed";
            if (NORMReportingReview.CanClose(view, item, latest)) return "Awaiting reviewer \u00b7 reassess response";
            return latest.Decision == "Responded" || latest.Decision == "Closed"
                ? "Open \u00b7 reporting version changed; refresh response" : "Open \u00b7 preparer action required";
        }
    }
}
