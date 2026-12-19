using System;
using System.Collections.Generic;
using System.Data;
using System.Data.OleDb;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

public static class NORMDisclosureEvidence
{
    private const string EventCode = "DISCLOSURE_EVIDENCE";
    private const string EntityType = "DisclosureValidation";
    internal const string EligibleScope =
        " FROM dbo.tblNORM_CalculationRun r JOIN dbo.tblNORM_Import i ON i.ImportId=r.ImportId" +
        " JOIN dbo.tblNORM_ConfigurationRelease c ON c.ConfigurationReleaseId=r.ConfigurationReleaseId" +
        " WHERE r.StatusCode='Complete' AND r.IsDeactivated=0" +
        " AND i.IsDeactivated=0 AND i.IsTestBreak=0 AND c.IsDeactivated=0 AND c.EntityCode=i.EntityCode AND c.FinancialYear=i.FinancialYear" +
        " AND EXISTS (SELECT 1 FROM dbo.tblNORM_StatementLine h WHERE h.ConfigurationReleaseId=c.ConfigurationReleaseId AND h.LineType='hierarchy-detail' AND h.IsDeactivated=0)" +
        " AND (SELECT COUNT(DISTINCT t.ReportingStream) FROM dbo.tblNORM_TrialBalanceRow t WHERE t.ImportId=i.ImportId AND t.IsDeactivated=0)=1" +
        " AND NOT EXISTS (SELECT 1 FROM dbo.tblNORM_TrialBalanceRow t WHERE t.ImportId=i.ImportId AND t.IsDeactivated=0 AND t.ReportingStream IS NULL)";
    internal const string EligibleRun = EligibleScope + " AND r.CalculationRunId=@run AND r.ConfigurationReleaseId=@release";

    public static int FindNihracsDraftStatementRun(int? requestedRunId)
    {
        var rows = NORMHelper.Query("SELECT r.CalculationRunId,i.EntityCode" + EligibleScope +
            " AND c.StatusCode='Draft' AND NOT (" + NORMHelper.StandardRunPredicate + ") AND " + NORMHelper.AccessibleStatementRunPredicate +
            " AND (@run IS NULL OR r.CalculationRunId=@requested) ORDER BY r.CalculationRunId DESC",
            NORMHelper.P("@run", requestedRunId), NORMHelper.P("@requested", requestedRunId));
        int match = 0;
        foreach (DataRow row in rows.Rows)
            if (NORMHelper.CanPrepareEntity(NORMHelper.Str(row,"EntityCode")))
            {
                if (match != 0) return 0;
                match = NORMHelper.Int(row,"CalculationRunId");
            }
        return match;
    }

    public sealed class InputException : InvalidOperationException
    {
        public InputException(string message) : base(message) { }
    }

    public sealed class Pilot
    {
        public string Binding, Automated;
        public int ComparativeRun;
        public bool CanRecord;
        public readonly List<Record> History = new List<Record>();
        internal NORMNarrativeBlocks.Block[] Blocks;
        internal NORMManualEntry.Schedule Schedule;
        internal NORMReportingFramework.Disclosure Disclosure;
    }

    public sealed class Record
    {
        public long Id;
        public string Author, RecordedUtc;
        public Capture Evidence;
        public bool Current;
    }

    public sealed class Capture
    {
        public string Check, Binding, Result, Reference, Reason, Automated;
        public int Run, ComparativeRun;
    }

    private static readonly string[] PilotChecks = { "EMP-CONTENT", "CASH-SUPPORT", "KMP", "MATURITY", "GOING-CONCERN" };

    internal static void Attach(int run, int prior, int release, bool sourcesCurrent,
        List<NORMReportingFramework.Disclosure> disclosures, List<NORMDisclosureCompleteness.Finding> findings,
        OleDbConnection connection, OleDbTransaction transaction)
    {
        DataTable scope = NORMHelper.Query("SELECT c.StatusCode,c.EntityCode" + EligibleRun,
            NORMHelper.P("@run", run), NORMHelper.P("@release", release));
        if (scope.Rows.Count != 1) return;

        bool current = sourcesCurrent;
        bool mayPrepare = NORMHelper.CanPrepareEntity(NORMHelper.Str(scope.Rows[0],"EntityCode"), connection, transaction);
        bool draft = NORMHelper.Str(scope.Rows[0], "StatusCode") == "Draft";
        bool mayRead = mayPrepare || transaction != null; // The reporting service already enforced the scoped grant.
        var history = mayRead ? ReadHistory(release) : new List<Record>();
        var schedules = !current ? new List<NORMManualEntry.Schedule>() :
            transaction == null ? NORMManualEntry.Read(run) : NORMManualEntry.ReadForReportingReview(run, connection, transaction);
        var snapshots = schedules.ToDictionary(schedule => schedule.Code, schedule =>
            NORMManualEntry.Evidence(schedule).AsEnumerable().Where(row =>
                NORMHelper.Int(row, "CalculationRunId") == run && NORMHelper.Str(row, "EvidenceHash") == schedule.ContextToken)
            .Select(row => NORMHelper.Long(row, "EvidenceId")).FirstOrDefault());
        var blocks = current ? NORMNarrativeBlocks.Load(release) : new List<NORMNarrativeBlocks.Block>();
        if(findings.Any(x=>x.Check.Id=="AN-INVENTORY"))
        {
            var refs=NORMReconciliationReference.History(release);
            snapshots["ReferenceVersion"]=refs.AsEnumerable().Select(x=>(long)NORMHelper.Int(x,"ReferenceId")).DefaultIfEmpty(0).Max();
        }
        AttachPilot(run, prior, release, current, mayPrepare && draft, disclosures, findings, schedules, blocks, history, snapshots);
    }

    internal static void AttachPilot(int run, int prior, int release, bool current, bool canPrepare,
        List<NORMReportingFramework.Disclosure> disclosures, List<NORMDisclosureCompleteness.Finding> findings,
        List<NORMManualEntry.Schedule> schedules, List<NORMNarrativeBlocks.Block> blocks, List<Record> history,
        Dictionary<string, long> snapshots)
    {
        var ties = findings.Where(finding => finding.Check.Statement != null).ToList();
        foreach (var finding in findings.Where(item => PilotChecks.Contains(item.Check.Id) || item.Check.Id.StartsWith("AN-") || schedules.Any(x=>x.Code==item.Check.Id)))
        {
            var check = finding.Check;
            var inputs = new List<object> { "disclosure-preparation-v1", run, prior, release, check.Id, check.Title, check.OpenDetail };
            if(check.Id=="AN-INVENTORY" || blocks.Any(b=>b.Key==check.Rule && (b.Html??"").Contains("[[NORM|"))){
                var template=NORMPublication.Load(release);
                if(template.Length>0)inputs.Add(NORMCrypto.Sha256(template));
            }
            if(check.Id=="AN-INVENTORY" || check.Destination=="2.2A"){
                var versions=NORMHelper.Query("SELECT MAX(AuditEventId) AS Revision FROM dbo.tblNORM_AuditEvent WHERE EntityId=@id AND EntityType IN ('AssetSchedule','ReportingProfile')",NORMHelper.P("@id",release.ToString()));
                if(!versions.Rows[0].IsNull("Revision")) inputs.Add(versions.Rows[0]["Revision"]);
            }
            if(check.Id=="CASH-SUPPORT" && snapshots.ContainsKey("ReferenceVersion")) inputs.Add(snapshots["ReferenceVersion"]);
            var note = disclosures.Find(item => item.Code == (check.Id == "GOING-CONCERN" ? "OVERVIEW" : check.Rule));
            if (note != null)
                inputs.Add(new object[] { note.Code, note.NoteRef, note.Required, note.Guidance, note.RequiresNarrative,
                    note.Narrative, note.NarrativeStatus, note.Lines.Select(line => new object[] {
                        line.SourceLineCode, line.Label, line.Amount, line.Prior }).ToArray() });
            var narrative = blocks.Where(block => check.Id == "AN-INVENTORY" || (check.Id == "GOING-CONCERN" ? block.Kind == "Overview" :
                (block.Kind == "Note" || block.Kind == "Schedule") && (block.Key == check.Rule ||
                    disclosures.Any(item => item.Code == block.Key && item.NoteRef == check.Destination))));
            inputs.Add(narrative.Select(block => new[] { block.Id, block.EditToken }).ToArray());

            var related = ties.Where(tie => tie.Check.Destination == check.Destination).ToList();
            foreach (var tie in related)
                inputs.Add(new object[] { tie.Check.Id, tie.Result, tie.Detail });

            var schedule = schedules.SingleOrDefault(item => item.Code == check.Id && item.PriorRun == prior);
            string automated;
            bool failed = false;
            if (!current)
                automated = "Current sources, mappings or calculation could not be verified.";
            else if (related.Count != 0)
            {
                automated = String.Join(" ", related.Select(NORMDisclosureCompleteness.OutstandingDetail));
            }
            else if (schedule!=null || check.Id == "KMP" || check.Id == "MATURITY")
            {
                automated = "Manual Entry schedule has not been evaluated on the linked run pair.";
                if (schedule != null)
                {
                    inputs.Add(schedule.ContextToken);
                    var thisYear = NORMManualEntry.Result(schedule.Current);
                    var comparative = NORMManualEntry.Result(schedule.Prior);
                    failed = thisYear == NORMManualEntry.Outcome.Failed || comparative == NORMManualEntry.Outcome.Failed;
                    automated = "Manual Entry preparation: current " + OutcomeText(thisYear) + ", comparative " + OutcomeText(comparative) + ".";
                    var issues = schedule.Current.Values.Concat(schedule.Prior.Values).Select(cell => cell.Issue)
                        .Where(issue => !String.IsNullOrWhiteSpace(issue)).Distinct();
                    automated += " " + String.Join(" ", issues);
                    long snapshot;
                    if (snapshots.TryGetValue(check.Id, out snapshot) && snapshot > 0)
                        automated += " Saved Manual Entry evidence #" + snapshot.ToString(CultureInfo.InvariantCulture) + " matches this version.";
                    else
                        automated += " No saved Manual Entry evidence matches this version.";
                }
            }
            else
            {
                automated = check.Id!="GOING-CONCERN" ? check.OpenDetail : "The prepared overview does not verify the funding evidence or going-concern conclusion.";
            }

            string binding = current ? NORMCrypto.Sha256(Serialize(inputs)) : null;
            var pilot = new Pilot {
                Binding = binding, Automated = automated, ComparativeRun = prior,
                CanRecord = current && canPrepare && (String.IsNullOrEmpty(check.Rule) || note != null),
                Blocks = narrative.ToArray(), Schedule = schedule, Disclosure = note
            };
            foreach (var row in history.Where(item => item.Evidence.Check == check.Id))
            {
                row.Current = binding != null && row.Evidence.Binding == binding;
                pilot.History.Add(row);
            }
            finding.PilotEvidence = pilot;
            Record latest = pilot.History.FirstOrDefault();
            if(!failed && latest!=null && latest.Current && latest.Evidence.Result=="Pass" && (check.Id.StartsWith("AN-") || (check.Id=="CASH-SUPPORT" && current && related.All(t=>t.Passed) && finding.Result!="Fail"))) finding.Result="Pass";
            if (failed || (latest != null && latest.Current && latest.Evidence.Result == "Fail"))
                finding.Result = "Fail";
            string recorded = latest == null ? "Supporting evidence or a preparer finding is outstanding."
                : latest.Current ? "A current supporting record exists. Independent disclosure review remains outstanding."
                : "The latest supporting record is from a superseded version. Review the current draft before recording again.";
            // Keep the existing content hash for unchanged disclosure submissions.
            finding.OriginalBasis=check.Id+" "+(check.Id=="CASH-SUPPORT" && finding.Passed && related.Count==0?"Not Run":finding.Result)+". "+automated.Trim()+" "+recorded+" "+finding.Detail;
            finding.Detail = automated.Trim() + " " + recorded + (automated.Trim()==finding.Detail?"":" "+finding.Detail);
            if(check.Id=="CASH-SUPPORT" && current && related.Count==0){
                finding.Detail=finding.Passed?"Cash verified manually. Check submission and review status in Submit and review.":
                    "Confirm both years against the cash statements. Cite the comparative source, check opening plus movement equals closing and agree closing to financial position. Record a supported Pass, then submit the cash disclosure for review.";
            }
        }
    }

    private static string OutcomeText(NORMManualEntry.Outcome outcome)
    {
        return outcome.ToString().ToLowerInvariant();
    }

    private static string ReleaseKey(int release) { return release.ToString(CultureInfo.InvariantCulture); }

    private static List<Record> ReadHistory(int release)
    {
        DataTable rows = NORMHelper.Query(
            "SELECT AuditEventId,DetailText,PerformedBy,PerformedUtc FROM dbo.tblNORM_AuditEvent " +
            "WHERE EventCode=@event AND EntityType=@type AND EntityId=@release ORDER BY AuditEventId DESC",
            NORMHelper.P("@event", EventCode), NORMHelper.P("@type", EntityType), NORMHelper.P("@release", ReleaseKey(release)));
        return rows.AsEnumerable().Select(row => new Record {
            Id = NORMHelper.Long(row, "AuditEventId"), Author = NORMHelper.Str(row, "PerformedBy"),
            RecordedUtc = Convert.ToDateTime(row["PerformedUtc"], CultureInfo.InvariantCulture).ToString("u", CultureInfo.InvariantCulture),
            Evidence = new JavaScriptSerializer().Deserialize<Capture>(NORMHelper.Str(row, "DetailText"))
        }).ToList();
    }

    public static void RecordFinding(int run, int release, string checkId, string token, string result, string reference, string reason)
    {
        if (!NORMHelper.CanAccessStatementRun(run)) throw new UnauthorizedAccessException();
        if (String.IsNullOrEmpty(checkId) || (result != "Pass" && result != "Fail" && result != "Not Run"))
            throw new InputException("Select a pilot check and a preparer result.");
        reference = (reference ?? "").Trim();
        reason = (reason ?? "").Trim();
        if (reference.Length == 0 || reference.Length > 200 || reason.Length == 0 || reason.Length > 300)
            throw new InputException("Enter an evidence reference (up to 200 characters) and a finding or reason (up to 300 characters).");

        using (var connection = NORMHelper.OpenConnection())
        using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
        {
            NORMHelper.RequireEntityAccess(Convert.ToString(NORMHelper.Scalar(connection, transaction,
                "SELECT EntityCode FROM dbo.tblNORM_ConfigurationRelease WHERE ConfigurationReleaseId=@release",
                NORMHelper.P("@release", release))), connection, transaction);
            NORMReconciliationReference.RequireOpen(connection,transaction,release);
            int draft = Convert.ToInt32(NORMHelper.Scalar(connection, transaction, "SELECT COUNT(*)" + EligibleRun + " AND c.StatusCode='Draft' AND " +
                NORMHelper.AccessibleStatementRunPredicate,
                NORMHelper.P("@run", run), NORMHelper.P("@release", release)));
            if (draft != 1) throw new InputException("The calculation is no longer an eligible draft.");
            var pilot = NORMHelper.ReadForReportingDecision(connection, transaction, () =>
            {
                List<NORMDisclosureCompleteness.Finding> findings;
                var profile = NORMReportingFramework.LoadProfile(release);
                NORMReportingFramework.LoadDisclosures(run, release, profile, out findings, connection, transaction);
                var finding = findings.SingleOrDefault(item => item.Check.Id == checkId);
                return finding == null ? null : finding.PilotEvidence;
            });
            if (pilot == null || !pilot.CanRecord || !String.Equals(token, pilot.Binding, StringComparison.Ordinal))
                throw new InputException("This draft or its evidence changed. Reopen the current calculation and check before recording.");
            var snapshot = new Capture {
                Check = checkId, Binding = token, Result = result, Reference = reference, Reason = reason,
                Automated = pilot.Automated.Trim(), Run = run, ComparativeRun = pilot.ComparativeRun
            };
            string detail = Serialize(snapshot);
            if (detail.Length > 2000) throw new InputException("Shorten the evidence reference or reason.");
            NORMHelper.Exec(connection, transaction,
                "INSERT dbo.tblNORM_AuditEvent(EventCode,EntityType,EntityId,DetailText,PerformedBy) VALUES (@event,@type,@release,@detail,@user)",
                NORMHelper.P("@event", EventCode), NORMHelper.P("@type", EntityType), NORMHelper.P("@release", ReleaseKey(release)),
                NORMHelper.P("@detail", detail), NORMHelper.P("@user", NORMHelper.CurrentUserId()));
            transaction.Commit();
        }
    }

    private static string Serialize(object value) { return new JavaScriptSerializer().Serialize(value); }
}
