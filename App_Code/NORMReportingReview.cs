using System;
using System.Collections.Generic;
using System.Data;
using System.Data.OleDb;
using System.Globalization;
using System.Linq;
using System.Web;
using System.Web.Script.Serialization;

public static class NORMReportingReview
{
    private const string Pack = "PACK";

    public sealed class InputException : InvalidOperationException
    {
        public InputException(string message) : base(message) { }
    }

    public sealed class Target
    {
        public string Kind, Key, Label, Version, Original, Unit, Source;
        public bool Prior, Editable;
        public decimal? Value;
    }

    public sealed class Detail
    {
        public string Type, Reference, Proposal, Applied, ResultVersion, Basis, Book;
        public int PriorRun;
        public long EvidenceId;
        public Target Target;
        public List<Target> Content;
        public long[] CurrentEvidence;
    }

    public sealed class Event
    {
        public long Id, FindingId;
        public int Run;
        public string Check, Decision, Hash, Reason, Actor, Utc, DisplayName;
        public Detail Detail;
    }

    public sealed class Disclosure
    {
        public string Code, Destination, Title, Hash, State, Basis;
        public int PriorRun;
        public bool Documented, Independent;
        public string Gap;
        public List<Target> Targets = new List<Target>();
        public List<NORMDisclosureEvidence.Record> Evidence;
        internal HashSet<string> Preparers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    public static string Progress(Disclosure d)
    {
        var last=d.Evidence==null?null:d.Evidence.FirstOrDefault();
        if(last==null || !last.Current)return "Supporting evidence outstanding";
        if(last.Evidence.Result=="Fail")return "Validation failed · correct the exception and record fresh evidence";
        if(!d.Documented)return "Preparation incomplete · check figures, required wording and current evidence";
        if(d.State=="Reviewed")return "Review completed";
        if(d.State=="Prepared")return "Prepared and awaiting review";
        return "Evidence recorded · submit for independent review";
    }

    public sealed class View
    {
        public int Run, Release, Year, Prior;
        public string Entity, Stream, Exception, Manifest, Inventory, Approval;
        public bool Annual, Administrator, Rolled, NeedsCashOwner, NeedsCashEvidence;
        public List<NORMReportingFramework.Disclosure> Notes;
        public List<NORMDisclosureCompleteness.Finding> Checks;
        public NORMAssets.Period[] Assets;
        internal List<NORMManualEntry.Schedule> Schedules=new List<NORMManualEntry.Schedule>();
        public Dictionary<string,decimal?[]> Amounts,Underlying;
        public NORMEquity.Period[] Periods;
        public List<NORMReconciliationDecision> Choices;
        public List<string> Figures=new List<string>();
        public List<NORMReconciliationDecision> Decisions=new List<NORMReconciliationDecision>();
        public bool Prepare, Review, Approve, Draft, PackIndependent;
        public string Token, PackHash, PackState;
        public List<Disclosure> Disclosures = new List<Disclosure>();
        public List<Event> History;
        public int Passed;
        public bool ExternalCash,OwnerVerification;
        public List<string> Judgement=new List<string>();
        public List<string> Warnings=new List<string>();
        public List<string> Blockers = new List<string>();
        public List<string> Validation;
    }

    public sealed class Request
    {
        public string Action, Token, Check, Type, TargetKey, Reason, Proposal, Reference, Response, Modified, Source;
        public long FindingId, EvidenceId;
        public bool Declared;
        public string Book,BookHash;
    }

    public static bool Installed()
    {
        return Convert.ToInt32(NORMHelper.Scalar("SELECT CASE WHEN OBJECT_ID('dbo.tblNORM_ReportingGrant','U') IS NOT NULL" +
            " AND OBJECT_ID('dbo.tblNORM_ReportingReviewEvent','U') IS NOT NULL THEN 1 ELSE 0 END")) == 1;
    }

    private static string Actor()
    {
        var identity = HttpContext.Current == null || HttpContext.Current.User == null ? null : HttpContext.Current.User.Identity;
        if (identity == null || !identity.IsAuthenticated || String.IsNullOrWhiteSpace(identity.Name))
            throw new UnauthorizedAccessException();
        return identity.Name;
    }

    private static bool HasGrant(View view, string actor, string action, OleDbConnection connection, OleDbTransaction transaction)
    {
        return Convert.ToInt32(NORMHelper.Scalar(connection, transaction,
            "SELECT COUNT(*) FROM dbo.tblNORM_ReportingGrant g JOIN dbo.tblNORM_AdminUser u ON u.AdminUserId=g.AdminUserId" +
            " WHERE u.IsDeactivated=0 AND LOWER(u.UserId)=LOWER(@actor) AND g.EntityCode=@entity" +
            " AND g.ReportingStream=@stream AND g.ActionCode=@action",
            NORMHelper.P("@actor", actor), NORMHelper.P("@entity", view.Entity),
            NORMHelper.P("@stream", view.Stream), NORMHelper.P("@action", action))) != 0;
    }

    public static View Load(int run, long bookId = 0)
    {
        string actor = Actor();
        using (var connection = NORMHelper.OpenConnection())
        using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
        {
            View view = Read(run, actor, connection, transaction, false, bookId);
            transaction.Commit();
            return view;
        }
    }

    private const string ContextColumns="r.CalculationRunId,c.VersionCode,c.StatusCode,c.EntityCode,c.FinancialYear,"+
        "(SELECT MAX(t.ReportingStream) FROM dbo.tblNORM_TrialBalanceRow t WHERE t.ImportId=i.ImportId AND t.IsDeactivated=0) AS ReportingStream";
    private static View Context(DataRow row,string actor,OleDbConnection c,OleDbTransaction t)
    {
        var view=new View {Run=NORMHelper.Int(row,"CalculationRunId"),Entity=NORMHelper.Str(row,"EntityCode"),
            Year=NORMHelper.Int(row,"FinancialYear"),Stream=NORMHelper.Str(row,"ReportingStream")};
        view.Prepare=NORMHelper.CanPrepareEntity(view.Entity,c,t);
        view.Review=HasGrant(view,actor,"Review",c,t);
        view.Approve=HasGrant(view,actor,"Approve",c,t);
        return view;
    }
    public static DataTable Runs()
    {
        string actor=Actor();
        using(var c=NORMHelper.OpenConnection())
        using(var t=c.BeginTransaction(IsolationLevel.Serializable))
        {
            var rows=NORMHelper.Query(c,t,"SELECT "+ContextColumns+NORMDisclosureEvidence.EligibleScope+
                " AND "+NORMHelper.AccessibleStatementRunPredicate+" ORDER BY r.CalculationRunId DESC");
            foreach(var row in rows.AsEnumerable().ToArray())
            {
                var v=Context(row,actor,c,t);
                if(!v.Prepare && !v.Approve && !v.Review) rows.Rows.Remove(row);
            }
            t.Commit();
            return rows;
        }
    }

    public static List<Event> Archive()
    {
        var events=new List<Event>();
        using(var c=NORMHelper.OpenConnection())
        using(var t=c.BeginTransaction(IsolationLevel.Serializable))
        {
            foreach(DataRow row in NORMHelper.Query(c,t,"SELECT DISTINCT 0 AS CalculationRunId,EntityCode,FinancialYear,ReportingStream FROM dbo.tblNORM_ReportingReviewEvent").Rows)
            {
                var v=Context(row,Actor(),c,t);
                if(v.Prepare || v.Approve || v.Review) events.AddRange(History(v,c,t));
            }
            t.Commit();
            return events.OrderByDescending(e=>e.Id).ToList();
        }
    }

    private static View Read(int run, string actor, OleDbConnection connection, OleDbTransaction transaction, bool writing, long bookId = 0)
    {
        var rows=NORMHelper.Query(connection,transaction,"SELECT "+ContextColumns+NORMDisclosureEvidence.EligibleScope+" AND r.CalculationRunId=@id",NORMHelper.P("@id",run));
        if(rows.Rows.Count!=1) throw new UnauthorizedAccessException();
        var view=Context(rows.Rows[0],actor,connection,transaction);
        if(!view.Prepare && !view.Approve && !view.Review) throw new UnauthorizedAccessException();
        // Coordinate decisions across replacement runs for the same reporting scope.
        DataTable entity = NORMHelper.Query(connection, transaction, "SELECT ReportingEntityId FROM dbo.tblNORM_ReportingEntity" +
            (writing ? " WITH (UPDLOCK)" : "") + " WHERE EntityCode=@entity AND FinancialYear=@year AND IsDeactivated=0",
            NORMHelper.P("@entity", view.Entity), NORMHelper.P("@year", view.Year));
        if (entity.Rows.Count != 1) throw new UnauthorizedAccessException();
        DataTable runs = NORMHelper.Query(connection, transaction,
            "SELECT r.ConfigurationReleaseId FROM dbo.tblNORM_CalculationRun r WHERE r.CalculationRunId=@run",
            NORMHelper.P("@run", run));
        if (runs.Rows.Count != 1) throw new UnauthorizedAccessException();
        view.Release = NORMHelper.Int(runs.Rows[0], "ConfigurationReleaseId");
        DataTable scope = NORMHelper.Query(connection, transaction,
            "SELECT c.StatusCode,r.StartedBy,r.InputFingerprint" + NORMDisclosureEvidence.EligibleRun +
            " AND " + NORMHelper.AccessibleStatementRunPredicate, NORMHelper.P("@run", run), NORMHelper.P("@release", view.Release));
        if (scope.Rows.Count != 1) throw new UnauthorizedAccessException();
        view.Draft = NORMHelper.Str(scope.Rows[0], "StatusCode") == "Draft";
        view.History = History(view,connection,transaction);
        var annual=NORMHelper.Query(connection,transaction,"SELECT s.*,a.Actor,a.Reason,a.CalculationRunId,a.ContentHash,a.Manifest FROM dbo.tblNORM_AnnualSet s LEFT JOIN dbo.tblNORM_AnnualApproval a ON a.ConfigurationReleaseId=s.ConfigurationReleaseId WHERE s.ConfigurationReleaseId=@r",NORMHelper.P("@r",view.Release));
        if(annual.Rows.Count==1)
        {
            var row=annual.Rows[0];
            if(view.Stream!=NORMHelper.Str(row,"ReportingStream")) throw new UnauthorizedAccessException();
            view.Annual=true;
            view.Inventory=NORMHelper.Str(row,"InventoryAuthority");
            view.Rolled=!row.IsNull("PreviousReleaseId");
            view.Administrator=Convert.ToInt32(NORMHelper.Scalar(connection,transaction,"SELECT COUNT(*) FROM dbo.tblNORM_AdminUser WHERE UserId=@u AND RoleCode='Administrator' AND IsDeactivated=0",NORMHelper.P("@u",actor)))==1;
            if(view.Administrator && !view.Rolled && String.Equals(actor,NORMHelper.Str(row,"BaselineOwner"),StringComparison.OrdinalIgnoreCase))
                view.Exception=NORMHelper.Str(row,"ExceptionAuthority");
            // Private DEV baseline testing only. An ordinary entity grant covers every year.
            // Use the explicit entity@year:release key only for Review on an existing baseline.
            if(view.Administrator && view.Prepare && !view.Approve && !view.Rolled &&
                view.Entity=="DOOR" && view.Year==2025 && view.Stream=="Departmental" &&
                (view.Release==20 || view.Release==24) && !row.IsNull("BaselineOwner") &&
                !String.IsNullOrWhiteSpace(NORMHelper.Str(row,"ExceptionAuthority")) &&
                Convert.ToInt32(NORMHelper.Scalar(connection,transaction,
                    "SELECT COUNT(*) FROM dbo.tblNORM_ReportingGrant g JOIN dbo.tblNORM_AdminUser u ON u.AdminUserId=g.AdminUserId"+
                    " WHERE DB_NAME()='NORM_DEV_STEVE' AND u.UserId=@actor AND u.IsDeactivated=0 AND u.RoleCode='Administrator'"+
                    " AND g.EntityCode=@scope AND g.ReportingStream='Departmental' AND g.ActionCode='Review'",
                    NORMHelper.P("@actor",actor),NORMHelper.P("@scope","DOOR@2025:"+view.Release)))==1)
            {
                view.Review=true;
                view.Exception="Owner-authorised private DEV baseline review testing only";
            }
            if(!row.IsNull("Actor"))
            {
                if(run!=NORMHelper.Int(row,"CalculationRunId")) throw new UnauthorizedAccessException();
                view.Approval=NORMHelper.Str(row,"Actor")+" · "+NORMHelper.Str(row,"Reason");
                view.Manifest=NORMHelper.Str(row,"Manifest");
                view.PackHash=NORMHelper.Str(row,"ContentHash");
                view.PackState="Approved";
                view.Validation=new List<string>();
                view.Token=Hash(new[]{view.PackHash,"Approved"});
                return view;
            }
        }

        if(bookId!=0){
            var selected=view.History.SingleOrDefault(h=>h.Id==bookId && h.Check==Pack && h.Decision=="Submitted" && h.Detail.Book!=null);
            if(!view.Annual || selected==null)throw new UnauthorizedAccessException();
            var raw=Convert.ToString(NORMHelper.Scalar(connection,transaction,
                "SELECT Payload FROM dbo.tblNORM_ReportingReviewEvent WHERE ReviewEventId=@id",NORMHelper.P("@id",bookId)));
            selected.Detail.Book=CompactBook(Serializer().Deserialize<Detail>(raw).Book);
            return view;
        }
        NORMHelper.ReadForReportingDecision(connection, transaction, () =>
        {
            List<NORMDisclosureCompleteness.Finding> findings;
            var profile = NORMReportingFramework.LoadProfile(view.Release);
            var notes = NORMReportingFramework.LoadDisclosures(run, view.Release, profile, out findings, connection, transaction);
            view.Notes=notes;view.Checks=findings;
            var blocks = NORMNarrativeBlocks.ReviewPreparers(view.Release);
            foreach (var finding in findings.Where(item => item.PilotEvidence != null))
            {
                var disclosure = BuildDisclosure(view, finding, findings, scope.Rows[0], blocks);
                disclosure.Independent = view.Exception!=null || !disclosure.Preparers.Contains(actor);
                view.Disclosures.Add(disclosure);
            }
            SetPackReadiness(view, findings, notes, profile);
            return true;
        });
        view.PackIndependent = view.Exception!=null || (!view.Decisions.Any(d=>String.Equals(d.Actor,actor,StringComparison.OrdinalIgnoreCase)) && IndependentOfPack(view, actor) && !String.Equals(actor,NORMHelper.Str(scope.Rows[0],"StartedBy"),StringComparison.OrdinalIgnoreCase));
        view.Token = VersionToken(view);
        return view;
    }

    private static Disclosure BuildDisclosure(View view, NORMDisclosureCompleteness.Finding finding,
        List<NORMDisclosureCompleteness.Finding> findings, DataRow run, Dictionary<string, string[]> authors)
    {
        var pilot = finding.PilotEvidence;
        var result = new Disclosure { Code = finding.Check.Id, Destination = finding.Check.Destination,
            Title = finding.Check.Title, PriorRun = pilot.ComparativeRun, Evidence = pilot.History };
        var related = view.Annual ? new List<NORMDisclosureCompleteness.Finding>{finding} : findings.Where(item => item.Check.Destination == result.Destination ||
            (result.Code == "CASH-SUPPORT" && (item.Check.Id == "SCF26" || item.Check.Id == "SCF25"))).ToList();
        result.Basis = String.Join("\n", related.Select(NORMDisclosureCompleteness.OutstandingDetail));
        result.Preparers.Add(NORMHelper.Str(run, "StartedBy"));
        if(result.Code=="AN-INVENTORY"){
            foreach(DataRow change in NORMHelper.Query("SELECT DISTINCT PerformedBy FROM dbo.tblNORM_AuditEvent WHERE EntityType IN ('AssetSchedule','Publication','ReportingProfile') AND EntityId=@r",NORMHelper.P("@r",view.Release.ToString())).Rows)
                result.Preparers.Add(NORMHelper.Str(change,"PerformedBy"));
        }
        var latest = pilot.History.FirstOrDefault();
        result.Preparers.UnionWith(pilot.History.Where(entry => entry.Current).Select(entry => entry.Author));
        result.Preparers.UnionWith(view.History.Where(item => item.Run == view.Run && item.Check == result.Code &&
            (item.Decision == "Submitted" || item.Decision == "Responded")).Select(item => item.Actor));
        foreach (var block in pilot.Blocks)
        {
            result.Preparers.UnionWith(authors[block.Id]);
            result.Targets.Add(new Target { Kind = "Narrative", Key = "N:" + block.Id, Label = block.Key + " \u00b7 block " + block.Id,
                Version = block.EditToken, Original = block.Html, Editable = true });
        }
        if (pilot.Disclosure != null)
        {
            var note = pilot.Disclosure;
            if (!String.IsNullOrWhiteSpace(note.Narrative))
            {
                const string legacy = "SELECT UpdatedBy FROM dbo.tblNORM_RunNarrative WHERE CalculationRunId=@run AND DisclosureCode=@code AND IsDeactivated=0";
                var legacyRows = NORMHelper.Query(legacy, NORMHelper.P("@run", view.Run), NORMHelper.P("@code", note.Code));
                foreach (DataRow row in legacyRows.Rows)
                    result.Preparers.Add(NORMHelper.Str(row, "UpdatedBy"));
                if (legacyRows.Rows.Count > 0)
                    result.Preparers.UnionWith(NORMHelper.Query(
                        "SELECT PerformedBy FROM dbo.tblNORM_AuditEvent WHERE EventCode='REPORTING_WORKSPACE_SAVED'" +
                        " AND EntityType='CalculationRun' AND EntityId=@run", NORMHelper.P("@run", view.Run.ToString(CultureInfo.InvariantCulture)))
                        .AsEnumerable().Select(row => NORMHelper.Str(row, "PerformedBy")));
                result.Targets.Add(new Target { Kind = "Text", Key = "NOTE", Label = "Current note wording", Original = note.Narrative });
            }
            int lineIndex = 0;
            foreach (var line in note.Lines)
                result.Targets.Add(new Target { Kind = "Amount", Key = "A:" + (++lineIndex), Label = line.Label,
                    Unit = "AUD thousands", Value = line.ReportedAmount ?? line.Amount, Original = "Comparative: " + Number(line.Prior) });
        }
        var schedule = pilot.Schedule;
        if(schedule!=null)view.Schedules.Add(schedule);
        if (schedule != null)
        {
            result.Preparers.UnionWith(NORMManualEntry.ReviewPreparers(schedule,view.Rolled));
            foreach (var row in schedule.Layout.Rows)
                foreach (bool prior in new[] { false, true })
                {
                    var cell = (prior ? schedule.Prior : schedule.Current)[row.Key];
                    if(!prior || !view.Rolled || cell.Amendment) result.Preparers.Add(cell.User);
                    result.Targets.Add(new Target { Kind = "Manual", Key = (prior ? "P:" : "C:") + row.Key,
                        Label = row.Label + " \u00b7 FY" + (prior ? view.Year - 1 : view.Year), Prior = prior, Editable = row.Kind == "Manual",
                        Version = schedule.ContextToken, Value = row.Kind == "Manual" ? cell.Entered : cell.Presented,
                        Unit = schedule.Layout.Unit, Source = cell.Source, Original = cell.Issue });
                }
        }
        foreach (var item in related)
            result.Targets.Add(new Target { Kind = "Check", Key = "V:" + item.Check.Id, Label = item.Check.Title,
                Original = NORMDisclosureCompleteness.OutstandingDetail(item) });
        foreach (var target in result.Targets.Where(target => target.Version == null))
            target.Version = pilot.Binding;
        var targetVersions = result.Targets.Select(target => new object[] { target.Kind, target.Key, target.Label, target.Version,
            target.Original, target.Unit, target.Source, target.Prior, target.Editable, Number(target.Value) }).ToArray();
        result.Hash = pilot.Binding == null ? null : Hash(new object[] { pilot.Binding,
            NORMHelper.Str(run, "InputFingerprint"), String.Join("\n",related.Select(f=>f.OriginalBasis??NORMDisclosureCompleteness.OutstandingDetail(f))), latest == null ? 0 : latest.Id, targetVersions });
        result.State = State(view, result.Code, result.Hash);
        bool scheduleReady = schedule == null ? (view.Annual ? (result.Code.StartsWith("AN-") || result.Code=="CASH-SUPPORT") : result.Code != "KMP" && result.Code != "MATURITY") :
            NORMManualEntry.Result(schedule.Current) == NORMManualEntry.Outcome.Reconciled &&
            NORMManualEntry.Result(schedule.Prior) == NORMManualEntry.Outcome.Reconciled &&
            NORMManualEntry.Evidence(schedule).AsEnumerable().Any(row => NORMHelper.Int(row, "CalculationRunId") == view.Run &&
                NORMHelper.Str(row, "EvidenceHash") == schedule.ContextToken);
        bool wordingReady = result.Code != "GOING-CONCERN" || pilot.Blocks.Any(block => !String.IsNullOrWhiteSpace(block.Html));
        if(view.Annual && pilot.Disclosure!=null && pilot.Disclosure.UsesHierarchyAmounts && (!pilot.Disclosure.ReportedAmount.HasValue || !pilot.Disclosure.PriorAmount.HasValue))
            scheduleReady=false;
        if(view.Annual && pilot.Disclosure!=null && pilot.Disclosure.RequiresNarrative)
            wordingReady=!String.IsNullOrWhiteSpace(pilot.Disclosure.Narrative) || pilot.Blocks.Any(b=>!String.IsNullOrWhiteSpace(b.Html));
        if(view.Annual){
            bool complete=schedule==null?scheduleReady:
                NORMManualEntry.Result(schedule.Current)==NORMManualEntry.Outcome.Reconciled &&
                NORMManualEntry.Result(schedule.Prior)==NORMManualEntry.Outcome.Reconciled;
            if(!complete)result.Gap="Complete and reconcile both periods in "+(schedule==null?"Supporting notes":"Manual Entry")+".";
            else if(!wordingReady)result.Gap="Add the required wording using Edit text and policies.";
            else if(finding.Result=="Fail" || (latest!=null&&latest.Current&&latest.Evidence.Result=="Fail"))
                result.Gap="Resolve the failed check and update its supporting evidence.";
            else if(schedule!=null&&!scheduleReady)view.Judgement.Add(result.Title+" · Check the sources for both reconciled periods.");
        }
        result.Documented = latest != null && latest.Current && latest.Evidence.Result == "Pass" && scheduleReady && wordingReady &&
            finding.Result != "Fail" && related.Where(item => item != finding && item.Check.ValidationCode != null).All(item => item.Passed);
        return result;
    }

    private static void SetPackReadiness(View view, List<NORMDisclosureCompleteness.Finding> findings,
        List<NORMReportingFramework.Disclosure> notes, NORMReportingFramework.ReportingProfile profile)
    {
        int prior = NORMStatementEngine.ComparativeRunId(view.Run);
        if(prior==0 && !view.Draft) prior=view.Disclosures.Select(item => item.PriorRun).FirstOrDefault();
        var checks = NORMHelper.Query("SELECT CalculationRunId,CheckCode,SeverityCode,ResultCode,ActualValue,ExpectedValue,DifferenceValue,DetailText" +
            " FROM dbo.tblNORM_ValidationResult WHERE CalculationRunId IN (@run,@prior) ORDER BY CalculationRunId,CheckCode",
            NORMHelper.P("@run", view.Run), NORMHelper.P("@prior", prior));
        var periods=view.Draft || view.Annual ? NORMEquity.Calculate(view.Run,prior) : new NORMEquity.Period[0];
        view.Periods=periods;
        if(view.Annual){
            view.Choices=NORMReconciliationDecision.Load(view.Run,view.Release,periods);
            view.Decisions=view.Choices.Where(d=>d.Accepted).ToList();
        }
        var failed = checks.AsEnumerable().Where(row => NORMHelper.Str(row, "SeverityCode") == "Blocking" &&
            !view.Decisions.Any(d=>d.Run==NORMHelper.Int(row,"CalculationRunId") && d.Code==NORMHelper.Str(row,"CheckCode")) &&
            (!view.Draft || NORMHelper.Str(row,"CheckCode")!="NET_ASSETS_EQUAL_EQUITY") &&
            NORMHelper.Str(row, "ResultCode") != "Pass").ToList();
        view.Validation = findings.Where(f=>!f.Passed).Select(NORMDisclosureCompleteness.OutstandingDetail).Concat(failed.Select(row =>
            "Run #" + NORMHelper.Int(row, "CalculationRunId") + " \u00b7 " + NORMHelper.Str(row, "CheckCode") + " \u00b7 " +
            NORMHelper.Str(row, "ResultCode") + ". " + NORMHelper.Str(row, "DetailText"))).ToList();
        if (view.Disclosures.Count != 0 && view.Disclosures.All(item => item.Hash != null))
        {
            // This is a provisional submission version. The accounting pack still needs
            // an approved inventory and an independently reproducible input manifest.
            var noteVersions = notes.Select(note => new object[] { note.Code, note.NoteRef, note.Title, note.Required,
                note.Narrative, note.NarrativeStatus, note.Guidance,
                note.Lines.Select(line => new[] { line.SourceLineCode, line.Label, Number(line.Amount),
                    Number(line.ReportedAmount), Number(line.Prior) }).OrderBy(line => Serializer().Serialize(line), StringComparer.Ordinal).ToArray() }).ToArray();
            var requirements = profile.Requirements.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new object[] { pair.Key, pair.Value, profile.Rationales.ContainsKey(pair.Key) ? profile.Rationales[pair.Key] : null }).ToArray();
            view.PackHash = Hash(new object[] { view.Run, view.Release, view.Disclosures.Select(item => item.Hash).ToArray(),
                findings.Select(NORMDisclosureCompleteness.OutstandingDetail).ToArray(), noteVersions, requirements,
                profile.EntityType, profile.ReportingBasis, profile.DisclosureTier, profile.MaterialityBasis, profile.QualitativeConsiderations,
                Number(profile.OverallMateriality), Number(profile.PerformanceMateriality), Number(profile.ClearlyTrivialThreshold),
                Number(profile.BudgetVarianceThreshold), NORMNarrativeBlocks.Load(view.Release).Select(block => new[] { block.Id, block.EditToken }).ToArray(),
                RowValues(checks),
                RowValues(NORMStatementEnhancements.LoadBudgetRegister(view.Run)),
                RowValues(NORMStatementEnhancements.LoadManualInputs(view.Run)),
                RowValues(NORMStatementEnhancements.LoadCashFlowJournals(view.Run)) });
        }
        if(view.Decisions.Count>0 && view.PackHash!=null) view.PackHash=Hash(new object[]{view.PackHash,view.Decisions});
        view.Validation.AddRange(view.Decisions.Select(d=>d.Evidence));
        foreach(var period in periods)
        {
            if(!view.Decisions.Any(d=>d.Code=="NET_ASSETS_EQUAL_EQUITY_"+period.Year)) view.Blockers.AddRange(period.Blockers());
            view.Validation.Add(period.Accounting);
            view.Validation.Add(period.Presentation);
            view.Validation.AddRange(period.Notes);
        }
        if(view.Annual)
        {
            AnnualReadiness(view,prior,checks,failed,notes,periods);
            view.PackState=State(view,Pack,view.PackHash);
            if(view.NeedsCashOwner && view.History.Any(h=>h.Check==Pack && h.Decision=="Accepted" && h.Hash==view.PackHash && h.Detail.Reference=="Owner cash verified"))view.NeedsCashOwner=false;
            return;
        }
        view.PackState = State(view, Pack, view.PackHash);
        if (view.Draft) view.Blockers.Add("The selected calculation uses a draft mapping configuration.");
        if (view.PackHash == null) view.Blockers.Add("The current reporting sources or run versions are unavailable.");
        if (findings.Count == 0 || findings.Any(item => !item.Passed) || failed.Count != 0)
            view.Blockers.Add("Mandatory validations, reconciliations or applicability decisions are unresolved.");
        if (view.Disclosures.Count != 5 || view.Disclosures.Any(item => item.State != "Reviewed" || !item.Documented))
            view.Blockers.Add("Required independent disclosure reviews or current evidence are outstanding.");
        if (OpenFindings(view).Any()) view.Blockers.Add("Review findings or evidence requests are outstanding.");
        if (view.PackState != "Reviewed") view.Blockers.Add("Independent review of the complete reporting pack is outstanding.");
        // The pilot catalogue cannot establish full-pack completeness. No approved immutable pack
        // manifest or authoritative NIHRACS approved-path cash result is produced by this baseline.
        view.Blockers.Add("Final approval requires the authorised annual inventory, authoritative approved-path cash flow and a retrievable exact pack manifest.");
    }

    private static void AnnualReadiness(View v,int prior,DataTable checks,List<DataRow> failed,List<NORMReportingFramework.Disclosure> notes,NORMEquity.Period[] periods)
    {
        v.Prior=prior;
        var lines=NORMHelper.Query("SELECT CalculationRunId,StatementCode,LineCode,ComputedAmount,ReportedAmount,ManualPresentationAdjustment FROM dbo.tblNORM_LineResult WHERE CalculationRunId IN (@r,@p) AND IsDeactivated=0 ORDER BY CalculationRunId,LineResultId",
            NORMHelper.P("@r",v.Run),NORMHelper.P("@p",prior));
        var equity=new DataTable();
        equity.Columns.Add("Run",typeof(int));
        equity.Columns.Add("Line");
        equity.Columns.Add("Underlying",typeof(decimal));
        equity.Columns.Add("Reported",typeof(decimal));
        equity.Columns.Add("Rounding",typeof(int));
        foreach(var period in periods)
        {
            foreach(var item in period.Lines.OrderBy(x=>x.Key))
                equity.Rows.Add(period.Run,item.Key,item.Value.Amount,item.Value.Reported,
                    period.Manual.ContainsKey(item.Key)?period.Manual[item.Key]:0);
        }
        var refs=NORMReconciliationReference.History(v.Release);
        var cash=NORMReconciliationReference.Load(v.Release);
        bool external=!v.Rolled && failed.Any(r=>NORMHelper.Int(r,"CalculationRunId")==prior && NORMHelper.Str(r,"CheckCode")=="CASH_FLOW_SOURCE" && NORMHelper.Str(r,"DetailText").StartsWith("No accepted "));
        v.ExternalCash=external;
        v.Passed=checks.AsEnumerable().Count(row=>NORMHelper.Str(row,"ResultCode")=="Pass");
        v.Warnings.AddRange(checks.AsEnumerable().Where(row=>NORMHelper.Str(row,"SeverityCode")!="Blocking"&&NORMHelper.Str(row,"ResultCode")!="Pass").Select(row=>NORMHelper.Str(row,"CheckCode")+" · "+NORMHelper.Str(row,"DetailText")));
        var adoption=NORMReconciliationReference.Adoption(v.Release,prior);
        var cashEntries=NORMReconciliationReference.CashJournals(v.Release);
        if(Convert.ToInt32(NORMHelper.Scalar("SELECT COUNT(*) FROM dbo.tblNORM_PresentationAdjustment WHERE ConfigurationReleaseId=@r AND ABS(AmountThousands)>1",NORMHelper.P("@r",v.Release)))>0)
            v.Blockers.Add("Review presentation adjustments outside +/-1 A$000.");
        if(external && adoption.Rows.Count==0) v.Blockers.Add("Adopt the validated published comparative in Cash Flows.");
        if(external)
        {
            var owner=Convert.ToString(NORMHelper.Scalar("SELECT BaselineOwner FROM dbo.tblNORM_AnnualSet WHERE ConfigurationReleaseId=@id",NORMHelper.P("@id",v.Release)));
            v.OwnerVerification=(v.Review && v.Exception!=null) || String.Equals(owner,NORMHelper.CurrentUserId(),StringComparison.OrdinalIgnoreCase);
            if(String.IsNullOrWhiteSpace(owner) || !v.Disclosures.Any(d=>d.Code=="CASH-SUPPORT" && v.History.Any(h=>h.Check==d.Code && h.Hash==d.Hash && h.Decision=="Accepted" && String.Equals(h.Actor,owner,StringComparison.OrdinalIgnoreCase))))
            {
                v.NeedsCashOwner=true;
                v.Judgement.Add("Verify the adopted comparative cash source, opening balance and closing balance. Baseline Owner verification is required before approval.");
            }
            var codes=NORMHelper.Query("SELECT LineCode FROM dbo.tblNORM_StatementLine WHERE ConfigurationReleaseId=@r AND StatementCode='SCFREF' AND IsDeactivated=0 AND LineType IN ('cashflow-detail','cashflow-total')",NORMHelper.P("@r",v.Release))
                .AsEnumerable().Select(r=>NORMHelper.Str(r,"LineCode")).Concat(new[]{"CF_CSH_NET","CF_CSH_OPEN","CF_CSH_CLOSE"});
            var close=lines.AsEnumerable().FirstOrDefault(r=>NORMHelper.Int(r,"CalculationRunId")==prior && NORMHelper.Str(r,"LineCode")=="CF_CSH_CLOSE");
            if(codes.Any(code=>!cash.ContainsKey(code)||!cash[code][1].HasValue) || close==null || close.IsNull("ReportedAmount") ||
                cash["CF_CSH_CLOSE"][1]!=NORMHelper.Dec(close,"ReportedAmount") || cash["CF_CSH_NET"][1]!=cash["CF_CSH_CLOSE"][1]-cash["CF_CSH_OPEN"][1])
            {
                v.NeedsCashEvidence=true;
                v.Blockers.Add("Complete the sourced comparative cash statement, check closing cash and confirm its evidence in review.");
            }
        }
        foreach(var row in failed)
        {
            string code=NORMHelper.Str(row,"CheckCode");
            if(code=="DRAFT_MAPPING_REVIEW" || (external && code=="CASH_FLOW_SOURCE" && NORMHelper.Int(row,"CalculationRunId")==prior)) continue;
            v.Blockers.Add(code+" · "+NORMHelper.Str(row,"DetailText"));
        }
        foreach(int id in new[]{v.Run,prior})
        {
            if(!(external && id==prior) && !failed.Any(r=>NORMHelper.Int(r,"CalculationRunId")==id && NORMHelper.Str(r,"CheckCode")==NORMStatementEngine.CashFlowReconciliationCheckCode) && !v.Decisions.Any(d=>d.Run==id && d.Code==NORMStatementEngine.CashFlowReconciliationCheckCode) && !checks.AsEnumerable().Any(r=>NORMHelper.Int(r,"CalculationRunId")==id && NORMHelper.Str(r,"CheckCode")==NORMStatementEngine.CashFlowReconciliationCheckCode && NORMHelper.Str(r,"ResultCode")=="Pass"))
                v.Blockers.Add("Reconcile cash for run #"+id+".");
        }
        if(!v.Draft || v.PackHash==null || prior==0 || !notes.Any(n=>n.Required)) v.Blockers.Add("A verified annual draft, comparative and required disclosure inventory are needed.");
        foreach(var d in v.Disclosures.Where(d=>d.Gap!=null))v.Blockers.Add(d.Title+" · "+d.Gap);
        v.Judgement.Add("Check disclosure applicability, policies, material omissions and supporting records. Passing arithmetic checks does not establish compliance.");
        var journals=NORMHelper.Query("SELECT j.JournalId,j.FinancialYear,j.Description,l.Sequence,l.GlCode,l.SignedAud,l.EquityMovement FROM dbo.tblNORM_AccountingJournal j JOIN dbo.tblNORM_AccountingJournalLine l ON l.JournalId=j.JournalId WHERE j.ConfigurationReleaseId=@r AND j.IsDeactivated=0 ORDER BY j.JournalId,l.Sequence",NORMHelper.P("@r",v.Release));
        if(external && adoption.Rows.Count==1)
        {
            v.Figures.Add("Published comparative cash adopted from "+adoption.Rows[0]["SourceLocation"]);
            foreach(var r in lines.AsEnumerable().Where(r=>NORMHelper.Int(r,"CalculationRunId")==prior && NORMHelper.Str(r,"StatementCode")=="SCF").ToList()) lines.Rows.Remove(r);
            foreach(var pair in cash.Where(x=>x.Key.StartsWith("CF_") && x.Value[1].HasValue))
                lines.Rows.Add(prior,"SCF",pair.Key,DBNull.Value,pair.Value[1].Value,0);
        }
        foreach(DataRow journal in cashEntries.Rows)
            foreach(var entry in Serializer().Deserialize<CPlatform.NORM.NORMMappingManagement.CashEntry[]>(NORMHelper.Str(journal,"Entries")))
                v.Figures.Add("Cash FY"+journal["FinancialYear"]+" #"+journal["JournalId"]+" · "+journal["Description"]+" · "+entry.Category+" A$ "+entry.Effect.ToString("#,##0.00;(#,##0.00);0.00"));
        foreach(var table in new[]{lines,equity,journals})
            foreach(DataRow row in table.Rows) v.Figures.Add(String.Join(" · ",row.ItemArray.Select(x=>x==DBNull.Value?"—":x is decimal ? ((decimal)x).ToString("N5",CultureInfo.InvariantCulture):Convert.ToString(x))));
        var content=v.Disclosures.Select(d=>new object[]{d.Code,d.Hash,d.Targets.Select(x=>new object[]{x.Kind,x.Key,x.Label,x.Version,x.Original,x.Unit,x.Source,x.Prior,x.Editable,Number(x.Value)}).ToArray(),
            d.Evidence.Where(x=>x.Current).Select(x=>new object[]{x.Id,x.Author,x.RecordedUtc,x.Evidence.Binding,x.Evidence.Result,x.Evidence.Reference,x.Evidence.Reason}).ToArray()}).ToArray();
        var manifest=new List<object>{"Annual statements",v.Entity,v.Stream,v.Year,v.Release,v.Run,v.Prior,v.Inventory,v.PackHash,
            "Statements",RowValues(lines),"Equity",RowValues(equity),"Adjustments",RowValues(journals),"Cash journals",RowValues(cashEntries),"Published cash (payments positive)",RowValues(adoption),"References",RowValues(refs),external,"Disclosures",content};
        var assets=NORMAssets.Load(v.Release,v.Year,v.Run,prior);
        v.Assets=assets;
        var template=NORMPublication.Load(v.Release);
        var descriptions=NORMPublication.Descriptions(v.Release);
        if(!String.IsNullOrEmpty(descriptions))manifest.Add(new[]{"Descriptions",descriptions});
        v.Amounts=NORMPublication.Sources(v,lines,notes,periods,assets,adoption.Rows.Count>0);
        var layout=String.IsNullOrEmpty(template)?new NORMPublication.Layout():Serializer().Deserialize<NORMPublication.Layout>(template);
        if(template.Length>0){
            NORMPublication.CheckLinks(layout,v.Amounts,v.Blockers,v.Year);
            manifest.AddRange(new object[]{"Publication",template,"Reported amounts",v.Amounts.OrderBy(k=>k.Key,StringComparer.Ordinal).ToArray()});
        }
        NORMPublication.Freeze(v,notes,template,manifest);
        manifest.Add(assets);
        foreach(var asset in assets){
            if(asset.issues.Count>0) v.Blockers.Add("FY"+asset.year+" · Asset movements · "+String.Join(". ",asset.issues));
            v.Figures.Add((asset.adopted?"Adopted closing assets · "+asset.limitation+" · FY":"Asset movements FY")+asset.year+" · "+asset.source);
            foreach(var row in asset.rows) v.Figures.Add(row.Key+" (land, buildings, equipment) "+String.Join(", ",row.Value));
        }
        if(v.Decisions.Count>0) manifest.AddRange(new object[]{"Acknowledgements",v.Decisions});
        v.Manifest=Serializer().Serialize(manifest);
        if(v.PackHash!=null) v.PackHash=NORMCrypto.Sha256(v.Manifest);
    }

    private static object[][] RowValues(DataTable rows)
    {
        return rows.AsEnumerable().Select(row => row.ItemArray.Select(value => value == DBNull.Value ? null : value).ToArray()).ToArray();
    }

    private static string State(View view, string check, string hash)
    {
        Event latest = view.History.FirstOrDefault(item => item.Check == check &&
            (item.Decision == "Submitted" || item.Decision == "Accepted" || item.Decision == "ReviewReturned"));
        if (latest == null || latest.Run != view.Run || hash == null || latest.Hash != hash) return "Draft";
        if (latest.Decision == "ReviewReturned") return "Draft";
        if (latest.Decision == "Accepted" && view.History.Any(item =>
            item.Id > latest.Id && item.Check == check && item.Decision == "Raised")) return "Prepared";
        return latest.Decision == "Accepted" ? "Reviewed" : "Prepared";
    }

    public static IEnumerable<Event> OpenFindings(View view)
    {
        return view.History.Where(item => item.Decision == "Raised" && !IsClosed(view,
            view.Disclosures.SingleOrDefault(disclosure => disclosure.Code == item.Check), Latest(view, item.Id)));
    }

    public static Event Latest(View view, long id)
    {
        return view.History.First(item => item.Id == id || item.FindingId == id);
    }

    public static NORMDisclosureEvidence.Record CurrentResponseEvidence(Disclosure item)
    {
        var latest = item.Evidence.FirstOrDefault();
        return latest != null && latest.Current ? latest : null;
    }

    private static bool IsCurrent(View view, Disclosure item, Event decision)
    {
        return item != null && item.Hash != null && decision.Run == view.Run && decision.Hash == item.Hash &&
            (decision.Detail.EvidenceId == 0 || EvidenceMatches(item, decision.Detail.EvidenceId));
    }

    private static bool EvidenceMatches(Disclosure item, long id)
    {
        var latest = CurrentResponseEvidence(item);
        return latest != null && latest.Id == id;
    }

    public static bool IsClosed(View view, Disclosure item, Event latest)
    {
        return latest.Decision == "Closed" && (latest.Check==Pack || IsCurrent(view, item, latest));
    }

    public static bool CanClose(View view, Disclosure item, Event latest)
    {
        return latest.Decision == "Responded" && IsCurrent(view, item, latest);
    }

    public static bool NeedsResponse(View view, Disclosure item, Event latest)
    {
        return !CanClose(view, item, latest) && !IsClosed(view, item, latest);
    }

    // Only the presentation needs to travel to the browser. Ledger drill-down stays in preparation.
    public static string CompactBook(string json)
    {
        var serializer=Serializer();
        var data=serializer.Deserialize<Dictionary<string,object>>(json);
        foreach(Dictionary<string,object> statement in (System.Collections.IEnumerable)data["statements"])
            foreach(Dictionary<string,object> row in (System.Collections.IEnumerable)statement["rows"]){
                row.Remove("sources");
                row.Remove("priorSources");
            }
        return serializer.Serialize(data);
    }

    public static string Decide(int run, Request request, Action<View> updated=null)
    {
        string actor = Actor();
        using (var connection = NORMHelper.OpenConnection())
        using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
        {
            View view = Read(run, actor, connection, transaction, true);
            if (request.Token != view.Token) throw new InputException("The reporting content or findings changed. Refresh before taking a decision.");
            bool submit=view.Annual&&request.Check==Pack&&request.Action=="Submit";
            if(submit&&!request.Declared)throw new InputException("Confirm that the statements, disclosures and policies are ready for review.");
            string reason = submit?"Reviewed the statements, disclosures, accounting policies and matters requiring judgement. Ready for review. "+Limited(request.Reason,850):
                Required(request.Reason, 1000, "Enter a reason or finding.");
            if(view.Approval!=null)
            {
                if(request.Action!="Rollover" || request.Check!=Pack || !view.Administrator || !view.Approve) throw new UnauthorizedAccessException();
                int target=CPlatform.NORM.NORMMappingManagement.RollForward(connection,transaction,view.Release,actor);
                transaction.Commit();
                return "Created FY"+(view.Year+1)+" configuration #"+target+".";
            }
            var item = view.Disclosures.SingleOrDefault(check => check.Code == request.Check);
            var root = view.History.SingleOrDefault(entry => entry.Id == request.FindingId && entry.Decision == "Raised");
            if (request.FindingId != 0 && (root == null || root.Check != request.Check)) throw new UnauthorizedAccessException();
            string decision;
            var detail = new Detail();
            string message = "Decision recorded.";
            if (request.Action == "Approve" && request.Check == Pack && root == null)
            {
                if (!view.Approve || !view.PackIndependent)
                    throw new UnauthorizedAccessException();
                if(view.Annual && view.PackState=="Reviewed" && view.Blockers.Count==0 && !view.NeedsCashOwner && !OpenFindings(view).Any() && view.PackHash!=null)
                {
                    var manifest=NORMHelper.P("@manifest",view.Manifest);
                    manifest.OleDbType=OleDbType.LongVarWChar;
                    NORMHelper.Exec(connection,transaction,"INSERT dbo.tblNORM_AnnualApproval(ConfigurationReleaseId,CalculationRunId,PriorRunId,Manifest,ContentHash,Actor,Reason,ExceptionAuthority) VALUES(@r,@id,@p,@manifest,@hash,@actor,@reason,@exception)",
                        NORMHelper.P("@r",view.Release),NORMHelper.P("@id",view.Run),NORMHelper.P("@p",view.Prior),manifest,NORMHelper.P("@hash",view.PackHash),
                        NORMHelper.P("@actor",actor),NORMHelper.P("@reason",reason),NORMHelper.P("@exception",view.Exception));
                    transaction.Commit();
                    return "Reporting set approved.";
                }
                decision = "ApprovalRejected";
                message = String.Join(" ", view.Blockers);
                detail.Basis = message;
            }
            else if(view.Annual && request.Check==Pack && (root!=null || request.Action=="Raise")){
                if(view.PackHash==null || view.PackState=="Reviewed")throw new InputException("Open a current reporting pack.");
                if(root==null){
                    if(!view.Review||!view.PackIndependent||view.PackState!="Prepared"||!view.History.Any(h=>h.Check==Pack&&h.Decision=="Submitted"&&h.Hash==view.PackHash&&h.Detail.Book!=null))throw new UnauthorizedAccessException();
                    detail.Type=Required(request.Type,60,"Choose the finding type.");
                    detail.Target=new Target{Kind="Publication",Key=Required(request.TargetKey,400,"Select a statement item."),Label=Required(request.Reference,500,"Identify the affected content."),Version=view.PackHash};
                    decision="Raised";
                }else{
                    var last=Latest(view,root.Id);
                    if(last.Decision=="Closed")throw new InputException("This finding has already been resolved.");
                    if(request.Action=="Respond"&&view.Prepare)decision="Responded";
                    else if(view.Review&&view.PackIndependent&&view.PackState=="Prepared"&&last.Decision=="Responded"&&
                        view.History.Any(h=>h.Check==Pack&&h.Decision=="Submitted"&&h.Hash==view.PackHash&&h.Id>last.Id)&&
                        (request.Action=="Close"||request.Action=="ReturnFinding"))
                        decision=request.Action=="Close"?"Closed":"Returned";
                    else throw new UnauthorizedAccessException();
                    detail.Target=root.Detail.Target;
                }
            }
            else if (request.Check == Pack && root == null)
            {
                decision = PackDecision(view, request.Action);
                detail.Basis = String.Join(" ", view.Blockers);
                if(submit){
                    if(request.BookHash!=view.PackHash || String.IsNullOrEmpty(request.Book))
                        throw new InputException("Reopen Full draft statements to review the latest figures before submitting.");
                    detail.Book=request.Book;
                    detail.Basis=String.Join(" ",view.Judgement.Concat(view.Warnings));
                }
                if(decision=="Accepted"&&view.ExternalCash&&view.OwnerVerification)detail.Reference="Owner cash verified";
            }
            else if (item == null || item.Hash == null)
                throw new InputException("Select current reporting content before taking a decision.");
            else
            {
                detail.PriorRun = item.PriorRun;
                detail.Basis = item.Basis;
                decision = NORMHelper.ReadForReportingDecision(connection, transaction,
                    () => DecideDisclosure(view, item, root, request, reason, actor, detail, connection, transaction));
                if (decision == "Responded" && detail.Applied != null)
                {
                    // Sign off the version the amendment actually produced in this transaction.
                    item = Read(run, actor, connection, transaction, false).Disclosures.Single(check => check.Code == request.Check);
                    if (item.Hash == null) throw new InputException("The amended reporting version could not be verified.");
                    detail.Basis = item.Basis;
                }
                if (decision == "Submitted" || decision == "Accepted" || decision == "Closed" || decision == "Raised")
                {
                    detail.Content = item.Targets;
                    detail.CurrentEvidence = item.Evidence.Where(entry => entry.Current).Select(entry => entry.Id).ToArray();
                }
            }
            if(view.Exception!=null && decision=="Accepted") detail.Basis+=" Owner baseline exception: "+view.Exception;
            Append(view, item, root, decision, reason, actor, detail, connection, transaction);
            if(updated!=null && view.Annual && request.Check==Pack){
                view.History=History(view,connection,transaction);
                view.PackState=State(view,Pack,view.PackHash);
                if(decision=="Accepted" && detail.Reference=="Owner cash verified")view.NeedsCashOwner=false;
                view.Token=VersionToken(view);
                updated(view);
            }
            transaction.Commit();
            return message;
        }
    }

    private static bool IndependentOfPack(View view, string actor)
    {
        var submission = view.History.FirstOrDefault(entry => entry.Run == view.Run && entry.Check == Pack && entry.Decision == "Submitted");
        return !view.Disclosures.Any(check => check.Preparers.Contains(actor)) &&
            (submission == null || submission.Run != view.Run || !String.Equals(submission.Actor, actor, StringComparison.OrdinalIgnoreCase));
    }

    private static string PackDecision(View view, string action)
    {
        if (action == "Submit")
        {
            if (!view.Prepare) throw new UnauthorizedAccessException();
            if(view.Annual){
                if(view.Blockers.Count>0)throw new InputException(String.Join(" ",view.Blockers));
                var open=OpenFindings(view).ToList();
                if(open.Any(x=>Latest(view,x.Id).Decision!="Responded"))throw new InputException("Respond to each open finding before resubmitting.");
                if(view.PackState=="Prepared"&&open.Any()&&open.Any(x=>Latest(view,x.Id).Id>view.History.First(e=>e.Check==Pack&&e.Decision=="Submitted").Id))return "Submitted";
            }
            if (view.PackHash == null || view.PackState != "Draft") throw new InputException("Select a current draft reporting pack.");
            return "Submitted";
        }
        if (!view.Review || !view.PackIndependent) throw new UnauthorizedAccessException();
        if (action == "ReturnReview" && view.PackState == "Prepared") return "ReviewReturned";
        if (action == "Accept" && view.PackState == "Prepared")
        {
            if(OpenFindings(view).Any())throw new InputException("Resolve the outstanding findings first.");
            if(view.Annual && view.Blockers.Count==0 && view.History.First(h=>h.Check==Pack&&h.Decision=="Submitted").Detail.Book!=null) return "Accepted";
            throw new InputException(String.Join(" ",view.Blockers));
        }
        throw new InputException("The reporting pack has no current submission for this decision.");
    }

    private static string DecideDisclosure(View view, Disclosure item, Event root, Request request, string reason, string actor,
        Detail detail, OleDbConnection connection, OleDbTransaction transaction)
    {
        if (request.Action == "Submit" && root == null)
        {
            if (!view.Prepare) throw new UnauthorizedAccessException();
            if (item.State != "Draft") throw new InputException("This disclosure already has a current submission.");
            return "Submitted";
        }
        if (request.Action == "Respond" && root != null)
        {
            if (!view.Prepare) throw new UnauthorizedAccessException();
            var last = Latest(view, root.Id);
            if (!NeedsResponse(view, item, last)) throw new InputException("This finding is awaiting reviewer action or is closed.");
            Respond(view, item, root, request, reason, detail, connection, transaction);
            return "Responded";
        }
        if (!view.Review || !item.Independent) throw new UnauthorizedAccessException();
        detail.Reference = Limited(request.Reference, 500);
        if (request.Action == "Raise" && root == null)
        {
            if (item.State != "Prepared" && item.State != "Reviewed") throw new InputException("The preparer must submit the current disclosure before review.");
            Raise(item, request, detail);
            return "Raised";
        }
        if (root != null && (request.Action == "Close" || request.Action == "ReturnFinding"))
        {
            var response = Latest(view, root.Id);
            if (response.Decision != "Responded") throw new InputException("A preparer response is required before reassessment.");
            if (String.Equals(response.Actor, actor, StringComparison.OrdinalIgnoreCase)) throw new UnauthorizedAccessException();
            if (request.Action == "Close")
            {
                if (!CanClose(view, item, response))
                    throw new InputException("The response is from an earlier reporting or evidence version. Request a response on the current version.");
                detail.EvidenceId = response.Detail.EvidenceId;
            }
            return request.Action == "Close" ? "Closed" : "Returned";
        }
        if (root == null && (request.Action == "Accept" || request.Action == "ReturnReview"))
        {
            if (item.State != "Prepared" && (request.Action != "ReturnReview" || item.State != "Reviewed"))
                throw new InputException("The disclosure has no current submission for this decision.");
            if (request.Action == "Accept" && (!item.Documented || OpenFindings(view).Any(entry => entry.Check == item.Code)))
                throw new InputException("Current supporting evidence, reconciliations and resolution of all review findings are required.");
            return request.Action == "Accept" ? "Accepted" : "ReviewReturned";
        }
        throw new InputException("Choose an available reporting action.");
    }

    private static void Raise(Disclosure item, Request request, Detail detail)
    {
        if (request.Type != "Review comment" && request.Type != "Evidence request" && request.Type != "Proposed amendment")
            throw new InputException("Select a finding type.");
        detail.Type = request.Type;
        detail.Target = item.Targets.SingleOrDefault(target => target.Key == request.TargetKey);
        if (!String.IsNullOrEmpty(request.TargetKey) && detail.Target == null) throw new InputException("The target is unavailable.");
        if (request.Type != "Proposed amendment") return;
        if (detail.Target == null) throw new InputException("Select the specific target for the amendment.");
        string proposal = Required(request.Proposal, 20000, "Enter the proposed amendment.");
        detail.Proposal = detail.Target.Kind == "Narrative" ? NORMNarrativeBlocks.Sanitize(proposal) : proposal;
        if (detail.Target.Kind == "Manual" && detail.Target.Editable)
            detail.Proposal = ProposedAmount(proposal);
    }

    private static void Respond(View view, Disclosure item, Event root, Request request, string reason, Detail detail,
        OleDbConnection connection, OleDbTransaction transaction)
    {
        detail.Type = request.Response;
        if (request.Response == "Evidence")
        {
            if (!EvidenceMatches(item, request.EvidenceId))
                throw new InputException("Select a current supporting evidence record from this disclosure.");
            detail.EvidenceId = request.EvidenceId;
            return;
        }
        if (request.Response == "Explain" || (request.Response == "Decline" && root.Detail.Type == "Proposed amendment")) return;
        if ((request.Response != "Apply" && request.Response != "Modify") || root.Detail.Type != "Proposed amendment")
            throw new InputException("Choose an available preparer response.");
        var original = root.Detail.Target;
        var target = item.Targets.SingleOrDefault(candidate => candidate.Key == original.Key && candidate.Kind == original.Kind);
        if (!view.Draft || root.Run != view.Run || target == null || !target.Editable || target.Version != original.Version)
            throw new InputException("The amendment target changed or is read-only. Request a new proposal on the current version.");
        string replacement = request.Response == "Apply" ? root.Detail.Proposal : Required(request.Modified, 20000, "Enter the modified amendment.");
        detail.Target = target;
        if (target.Kind == "Narrative")
        {
            var block = NORMNarrativeBlocks.Load(view.Release).Single(row => "N:" + row.Id == target.Key);
            detail.Applied = NORMNarrativeBlocks.Sanitize(replacement);
            NORMNarrativeBlocks.Save(connection, transaction, view.Release, Int64.Parse(block.Id, CultureInfo.InvariantCulture),
                target.Version, block.Kind + "|" + block.Key, block.Type, block.Placement, block.Sequence, detail.Applied, "Draft");
            detail.ResultVersion = NORMNarrativeBlocks.Load(view.Release).Single(row => row.Id == block.Id).EditToken;
        }
        else
        {
            detail.Applied = ProposedAmount(replacement);
            string source = Limited(request.Source, 500) ?? target.Source;
            long id = NORMManualEntry.Save(connection, transaction, view.Run, item.Code, target.Version, reason,
                (schedule, key, prior) =>
                {
                    var cell = (prior ? schedule.Prior : schedule.Current)[key];
                    bool selected = target.Prior == prior && target.Key.Substring(2) == key;
                    return new NORMManualEntry.Entry { Amount = selected ? detail.Applied : Number(cell.Entered),
                        Source = selected ? source ?? "" : cell.Source ?? "" };
                });
            detail.Reference = source;
            detail.ResultVersion = "Manual Entry evidence #" + id.ToString(CultureInfo.InvariantCulture);
        }
    }

    private static string ProposedAmount(string value)
    {
        decimal amount;
        if (!Decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount) ||
            Math.Abs(amount) > 999999999999999.999m)
            throw new InputException("Enter a numeric proposed value in the displayed units.");
        return amount.ToString("0.############################", CultureInfo.InvariantCulture);
    }

    public static string Number(decimal? value)
    {
        return value.HasValue ? value.Value.ToString("0.############################", CultureInfo.InvariantCulture) : "";
    }

    private static string VersionToken(View view)
    {
        return Hash(new object[] {view.Run,view.PackHash,view.Disclosures.Select(item=>item.Hash).ToArray(),
            view.History.Select(item=>item.Id).FirstOrDefault()});
    }

    private static List<Event> History(View view, OleDbConnection connection, OleDbTransaction transaction)
    {
        return NORMHelper.Query(connection, transaction,
            "SELECT ReviewEventId,FindingId,CalculationRunId,CheckCode,Decision,ContentHash,Reason," +
            "CASE WHEN CheckCode='PACK' AND Decision='Submitted' AND CHARINDEX('\"Book\":\"',Payload)>0 THEN N'{\"Book\":\"available\"}' ELSE Payload END Payload," +
            "(SELECT DisplayName FROM dbo.tblNORM_AdminUser WHERE UserId=Actor) DisplayName,Actor,DecisionUtc" +
            " FROM dbo.tblNORM_ReportingReviewEvent WHERE EntityCode=@entity AND FinancialYear=@year AND ReportingStream=@stream" +
            " AND (@all=0 OR CalculationRunId IN (SELECT CalculationRunId FROM dbo.tblNORM_CalculationRun WHERE ConfigurationReleaseId=@release))" +
            " ORDER BY ReviewEventId DESC", NORMHelper.P("@entity", view.Entity), NORMHelper.P("@year", view.Year), NORMHelper.P("@stream", view.Stream),
            NORMHelper.P("@all", view.Release), NORMHelper.P("@release", view.Release))
            .AsEnumerable().Select(row => new Event {
                Id = NORMHelper.Long(row, "ReviewEventId"), FindingId = NORMHelper.Long(row, "FindingId"),
                Run = NORMHelper.Int(row, "CalculationRunId"), Check = NORMHelper.Str(row, "CheckCode"),
                Decision = NORMHelper.Str(row, "Decision"), Hash = NORMHelper.Str(row, "ContentHash"),
                DisplayName=NORMHelper.Str(row,"DisplayName"), Reason = NORMHelper.Str(row, "Reason"), Actor = NORMHelper.Str(row, "Actor"),
                Utc = Convert.ToDateTime(row["DecisionUtc"], CultureInfo.InvariantCulture).ToString("u", CultureInfo.InvariantCulture),
                Detail = Serializer().Deserialize<Detail>(NORMHelper.Str(row, "Payload"))
            }).ToList();
    }

    private static void Append(View view, Disclosure item, Event root, string decision, string reason, string actor, Detail detail,
        OleDbConnection connection, OleDbTransaction transaction)
    {
        string payload = Serializer().Serialize(detail);
        OleDbParameter json = NORMHelper.P("@payload", payload);
        json.OleDbType = OleDbType.LongVarWChar;
        NORMHelper.Exec(connection, transaction,
            "INSERT dbo.tblNORM_ReportingReviewEvent(EntityCode,FinancialYear,ReportingStream,CalculationRunId,CheckCode," +
            "FindingId,Decision,ContentHash,Reason,Payload,Actor) VALUES(@entity,@year,@stream,@run,@check,@finding,@decision,@hash,@reason,@payload,@actor)",
            NORMHelper.P("@entity", view.Entity), NORMHelper.P("@year", view.Year), NORMHelper.P("@stream", view.Stream),
            NORMHelper.P("@run", view.Run), NORMHelper.P("@check", item == null ? Pack : item.Code),
            NORMHelper.P("@finding", root == null ? null : (object)root.Id), NORMHelper.P("@decision", decision),
            NORMHelper.P("@hash", item == null ? view.PackHash ?? Hash(view.Run) : item.Hash),
            NORMHelper.P("@reason", reason), json, NORMHelper.P("@actor", actor));
    }

    private static string Required(string value, int length, string message)
    {
        string text = Limited(value, length);
        if (text == null) throw new InputException(message);
        return text;
    }

    private static string Limited(string value, int length)
    {
        value = (value ?? "").Trim();
        if (value.Length > length) throw new InputException("An entered value exceeds " + length + " characters.");
        return value.Length == 0 ? null : value;
    }

    private static JavaScriptSerializer Serializer() { return new JavaScriptSerializer{MaxJsonLength=16000000}; }

    private static string Hash(object input) { return NORMCrypto.Sha256(Serializer().Serialize(input)); }
}
