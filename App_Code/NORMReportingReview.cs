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
    private const string Entity = "NIHRACS", Stream = "Departmental";
    private const int Year = 2026;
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
        public string Type, Reference, Proposal, Applied, ResultVersion, Basis;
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
        public string Check, Decision, Hash, Reason, Actor, Utc;
        public Detail Detail;
    }

    public sealed class Disclosure
    {
        public string Code, Destination, Title, Hash, State, Basis;
        public int PriorRun;
        public bool Documented, Independent;
        public List<Target> Targets = new List<Target>();
        public List<NORMDisclosureEvidence.Record> Evidence;
        internal HashSet<string> Preparers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class View
    {
        public int Run, Release;
        public bool Prepare, Review, Approve, Draft, PackIndependent;
        public string Token, PackHash, PackState;
        public List<Disclosure> Disclosures = new List<Disclosure>();
        public List<Event> History;
        public List<string> Blockers = new List<string>();
        public List<string> Validation;
    }

    public sealed class Request
    {
        public string Action, Token, Check, Type, TargetKey, Reason, Proposal, Reference, Response, Modified, Source;
        public long FindingId, EvidenceId;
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

    private static bool HasGrant(string actor, string action, OleDbConnection connection, OleDbTransaction transaction)
    {
        return Convert.ToInt32(NORMHelper.Scalar(connection, transaction,
            "SELECT COUNT(*) FROM dbo.tblNORM_ReportingGrant g JOIN dbo.tblNORM_AdminUser u ON u.AdminUserId=g.AdminUserId" +
            " WHERE u.IsDeactivated=0 AND LOWER(u.UserId)=LOWER(@actor) AND g.EntityCode=@entity" +
            " AND g.ReportingStream=@stream AND g.ActionCode=@action",
            NORMHelper.P("@actor", actor), NORMHelper.P("@entity", Entity),
            NORMHelper.P("@stream", Stream), NORMHelper.P("@action", action))) != 0;
    }

    public static View Load(int run)
    {
        string actor = Actor();
        using (var connection = NORMHelper.OpenConnection())
        using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
        {
            View view = Read(run, actor, connection, transaction, false);
            transaction.Commit();
            return view;
        }
    }

    public static DataTable Runs()
    {
        string actor = Actor();
        using (var connection = NORMHelper.OpenConnection())
        using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
        {
            RequireReadAccess(actor, connection, transaction);
            var runs = NORMHelper.Query(connection, transaction, "SELECT r.CalculationRunId,c.VersionCode,c.StatusCode" +
                NORMDisclosureEvidence.EligibleScope + " AND " + NORMHelper.AccessibleStatementRunPredicate + " ORDER BY r.CalculationRunId DESC");
            transaction.Commit();
            return runs;
        }
    }

    public static List<Event> Archive()
    {
        string actor = Actor();
        using (var connection = NORMHelper.OpenConnection())
        using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
        {
            RequireReadAccess(actor, connection, transaction);
            var events = History(connection, transaction);
            transaction.Commit();
            return events;
        }
    }

    private static void RequireReadAccess(string actor, OleDbConnection connection, OleDbTransaction transaction)
    {
        if (!NORMHelper.CanPrepareEntity(Entity, connection, transaction) &&
            !HasGrant(actor, "Review", connection, transaction) && !HasGrant(actor, "Approve", connection, transaction))
            throw new UnauthorizedAccessException();
    }

    private static View Read(int run, string actor, OleDbConnection connection, OleDbTransaction transaction, bool writing)
    {
        var view = new View { Run = run };
        view.Prepare = NORMHelper.CanPrepareEntity(Entity, connection, transaction);
        view.Review = HasGrant(actor, "Review", connection, transaction);
        view.Approve = HasGrant(actor, "Approve", connection, transaction);
        if (!view.Prepare && !view.Review && !view.Approve) throw new UnauthorizedAccessException();

        // Coordinate decisions across replacement runs for the same reporting scope.
        DataTable entity = NORMHelper.Query(connection, transaction, "SELECT ReportingEntityId FROM dbo.tblNORM_ReportingEntity" +
            (writing ? " WITH (UPDLOCK)" : "") + " WHERE EntityCode=@entity AND FinancialYear=@year AND IsDeactivated=0",
            NORMHelper.P("@entity", Entity), NORMHelper.P("@year", Year));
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
        view.History = History(connection, transaction);

        NORMHelper.ReadForReportingDecision(connection, transaction, () =>
        {
            List<NORMDisclosureCompleteness.Finding> findings;
            var profile = NORMReportingFramework.LoadProfile(view.Release);
            var notes = NORMReportingFramework.LoadDisclosures(run, view.Release, profile, out findings, connection, transaction);
            var blocks = NORMNarrativeBlocks.ReviewPreparers(view.Release);
            foreach (var finding in findings.Where(item => item.PilotEvidence != null))
            {
                var disclosure = BuildDisclosure(view, finding, findings, scope.Rows[0], blocks);
                disclosure.Independent = !disclosure.Preparers.Contains(actor);
                view.Disclosures.Add(disclosure);
            }
            SetPackReadiness(view, findings, notes, profile);
            return true;
        });
        view.PackIndependent = IndependentOfPack(view, actor);
        view.Token = Hash(new object[] { view.Run, view.PackHash, view.Disclosures.Select(item => item.Hash).ToArray(),
            view.History.Select(item => item.Id).FirstOrDefault() });
        return view;
    }

    private static Disclosure BuildDisclosure(View view, NORMDisclosureCompleteness.Finding finding,
        List<NORMDisclosureCompleteness.Finding> findings, DataRow run, Dictionary<string, string[]> authors)
    {
        var pilot = finding.PilotEvidence;
        var result = new Disclosure { Code = finding.Check.Id, Destination = finding.Check.Destination,
            Title = finding.Check.Title, PriorRun = pilot.ComparativeRun, Evidence = pilot.History };
        var related = findings.Where(item => item.Check.Destination == result.Destination ||
            (result.Code == "CASH-SUPPORT" && (item.Check.Id == "SCF26" || item.Check.Id == "SCF25"))).ToList();
        result.Basis = String.Join("\n", related.Select(NORMDisclosureCompleteness.OutstandingDetail));
        result.Preparers.Add(NORMHelper.Str(run, "StartedBy"));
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
        if (schedule != null)
        {
            result.Preparers.UnionWith(NORMManualEntry.ReviewPreparers(schedule));
            foreach (var row in schedule.Layout.Rows)
                foreach (bool prior in new[] { false, true })
                {
                    var cell = (prior ? schedule.Prior : schedule.Current)[row.Key];
                    result.Preparers.Add(cell.User);
                    result.Targets.Add(new Target { Kind = "Manual", Key = (prior ? "P:" : "C:") + row.Key,
                        Label = row.Label + " \u00b7 FY" + (prior ? Year - 1 : Year), Prior = prior, Editable = row.Kind == "Manual",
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
            NORMHelper.Str(run, "InputFingerprint"), result.Basis, latest == null ? 0 : latest.Id, targetVersions });
        result.State = State(view, result.Code, result.Hash);
        bool scheduleReady = schedule == null ? result.Code != "KMP" && result.Code != "MATURITY" :
            NORMManualEntry.Result(schedule.Current) == NORMManualEntry.Outcome.Reconciled &&
            NORMManualEntry.Result(schedule.Prior) == NORMManualEntry.Outcome.Reconciled &&
            NORMManualEntry.Evidence(schedule).AsEnumerable().Any(row => NORMHelper.Int(row, "CalculationRunId") == view.Run &&
                NORMHelper.Str(row, "EvidenceHash") == schedule.ContextToken);
        bool wordingReady = result.Code != "GOING-CONCERN" || pilot.Blocks.Any(block => !String.IsNullOrWhiteSpace(block.Html));
        result.Documented = latest != null && latest.Current && latest.Evidence.Result == "Pass" && scheduleReady && wordingReady &&
            finding.Result != "Fail" && related.Where(item => item != finding && item.Check.ValidationCode != null).All(item => item.Passed);
        return result;
    }

    private static void SetPackReadiness(View view, List<NORMDisclosureCompleteness.Finding> findings,
        List<NORMReportingFramework.Disclosure> notes, NORMReportingFramework.ReportingProfile profile)
    {
        int prior = view.Disclosures.Select(item => item.PriorRun).FirstOrDefault();
        var checks = NORMHelper.Query("SELECT CalculationRunId,CheckCode,SeverityCode,ResultCode,ActualValue,ExpectedValue,DifferenceValue,DetailText" +
            " FROM dbo.tblNORM_ValidationResult WHERE CalculationRunId IN (@run,@prior) ORDER BY CalculationRunId,CheckCode",
            NORMHelper.P("@run", view.Run), NORMHelper.P("@prior", prior));
        var failed = checks.AsEnumerable().Where(row => NORMHelper.Str(row, "SeverityCode") == "Blocking" &&
            NORMHelper.Str(row, "ResultCode") != "Pass").ToList();
        view.Validation = findings.Select(NORMDisclosureCompleteness.OutstandingDetail).Concat(failed.Select(row =>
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
        return latest.Decision == "Closed" && IsCurrent(view, item, latest);
    }

    public static bool CanClose(View view, Disclosure item, Event latest)
    {
        return latest.Decision == "Responded" && IsCurrent(view, item, latest);
    }

    public static bool NeedsResponse(View view, Disclosure item, Event latest)
    {
        return !CanClose(view, item, latest) && !IsClosed(view, item, latest);
    }

    public static string Decide(int run, Request request)
    {
        string actor = Actor();
        using (var connection = NORMHelper.OpenConnection())
        using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
        {
            View view = Read(run, actor, connection, transaction, true);
            if (request.Token != view.Token) throw new InputException("The reporting content or findings changed. Refresh before taking a decision.");
            string reason = Required(request.Reason, 1000, "Enter a reason or finding.");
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
                decision = "ApprovalRejected";
                message = String.Join(" ", view.Blockers);
                detail.Basis = message;
            }
            else if (request.Check == Pack && root == null)
            {
                decision = PackDecision(view, request.Action);
                detail.Basis = String.Join(" ", view.Blockers);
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
            Append(view, item, root, decision, reason, actor, detail, connection, transaction);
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
            if (view.PackHash == null || view.PackState != "Draft") throw new InputException("Select a current draft reporting pack.");
            return "Submitted";
        }
        if (!view.Review || !view.PackIndependent) throw new UnauthorizedAccessException();
        if (action == "ReturnReview" && view.PackState == "Prepared") return "ReviewReturned";
        if (action == "Accept" && view.PackState == "Prepared")
            throw new InputException(String.Join(" ", view.Blockers));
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

    private static List<Event> History(OleDbConnection connection, OleDbTransaction transaction)
    {
        return NORMHelper.Query(connection, transaction,
            "SELECT ReviewEventId,FindingId,CalculationRunId,CheckCode,Decision,ContentHash,Reason,Payload,Actor,DecisionUtc" +
            " FROM dbo.tblNORM_ReportingReviewEvent WHERE EntityCode=@entity AND FinancialYear=@year AND ReportingStream=@stream" +
            " ORDER BY ReviewEventId DESC", NORMHelper.P("@entity", Entity), NORMHelper.P("@year", Year), NORMHelper.P("@stream", Stream))
            .AsEnumerable().Select(row => new Event {
                Id = NORMHelper.Long(row, "ReviewEventId"), FindingId = NORMHelper.Long(row, "FindingId"),
                Run = NORMHelper.Int(row, "CalculationRunId"), Check = NORMHelper.Str(row, "CheckCode"),
                Decision = NORMHelper.Str(row, "Decision"), Hash = NORMHelper.Str(row, "ContentHash"),
                Reason = NORMHelper.Str(row, "Reason"), Actor = NORMHelper.Str(row, "Actor"),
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
            NORMHelper.P("@entity", Entity), NORMHelper.P("@year", Year), NORMHelper.P("@stream", Stream),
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

    private static JavaScriptSerializer Serializer() { return new JavaScriptSerializer(); }

    private static string Hash(object input) { return NORMCrypto.Sha256(Serializer().Serialize(input)); }
}
