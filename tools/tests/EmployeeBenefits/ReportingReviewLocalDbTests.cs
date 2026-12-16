using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Review = NORMReportingReview;

internal static class ReportingReviewLocalDbTests
{
    private const string Preparer = "Disclosure LocalDB preparer";
    private const string Reviewer = "Review only fixture";
    private const string Combined = "Review and approve fixture";
    private const string Approver = "Approve only fixture";
    private const string Contributor = "Earlier preparer fixture";
    private const string LegacyContributor = "Legacy narrative preparer fixture";

    public static void Run(int run)
    {
        NORMHelper.Exec("INSERT dbo.tblNORM_AdminUser(UserId,DisplayName,RoleCode,CreatedBy) VALUES" +
            "(N'Review only fixture',N'Reviewer','Reporting','fixture'),(N'Review and approve fixture',N'Combined','Reporting','fixture')," +
            "(N'Approve only fixture',N'Approver','Reporting','fixture'),(N'Wrong stream fixture',N'Stream','Reporting','fixture');" +
            "INSERT dbo.tblNORM_ReportingGrant SELECT u.AdminUserId,'NIHRACS',v.Stream,v.Action FROM dbo.tblNORM_AdminUser u" +
            " JOIN (VALUES (N'Review only fixture','Departmental','Review'),(N'Review and approve fixture','Departmental','Review')," +
            " (N'Review and approve fixture','Departmental','Approve'),(N'Approve only fixture','Departmental','Approve')," +
            " (N'Disclosure LocalDB preparer','Departmental','Review'),(N'Disclosure LocalDB preparer','Departmental','Approve')," +
            " (N'Wrong stream fixture','Administered','Review')) v(UserId,Stream,Action) ON u.UserId=v.UserId;");

        Login("Wrong stream fixture");
        Reject<UnauthorizedAccessException>(() => Review.Load(run));
        Login(null);
        Reject<UnauthorizedAccessException>(() => Review.Load(run));
        Login(Preparer);
        var before = Review.Load(run);
        Check(before.Disclosures.Count == 5 && before.Disclosures.All(item => item.Hash != null), "Five current pilot disclosures were required.");
        foreach (var item in before.Disclosures) Do(run, "Submit", item.Code);
        Do(run, "Submit", "PACK");
        Reject<UnauthorizedAccessException>(() => Do(run, "Approve", "PACK"));
        Reject<UnauthorizedAccessException>(() => Do(run, "Raise", "GOING-CONCERN", request => request.Type = "Review comment"));

        Login(Reviewer);
        var review = Review.Load(run);
        Check(review.Review && !review.Prepare && !review.Approve && !NORMHelper.HasPrepareAccess() &&
            !NORMHelper.CanAccessStatementRun(run) && Disclosure(review, "GOING-CONCERN").Evidence.Count == 2,
            "Reviewer-only access must expose evidence without preparation.");
        Reject<UnauthorizedAccessException>(() => Do(run, "Submit", "PACK"));
        Reject<UnauthorizedAccessException>(() => NORMDisclosureEvidence.RecordFinding(run, 11, "GOING-CONCERN", "", "Pass", "Forbidden", "Forbidden"));
        Reject<UnauthorizedAccessException>(() => NORMManualEntry.Save(run, "KMP", "", "Forbidden", (key, prior) => null));
        Reject<UnauthorizedAccessException>(() => NORMNarrativeBlocks.Save(11, 0, null, "Overview|OVERVIEW",
            "EntityOverview", "After", 1, "<p>Forbidden</p>", "Draft"));

        var narrative = Disclosure(review, "GOING-CONCERN").Targets.Single(item => item.Kind == "Narrative");
        long wording = Raise(run, "GOING-CONCERN", "Proposed amendment", narrative.Key, "<p><strong>Revised fixture funding</strong></p>");
        long manual = Raise(run, "KMP", "Proposed amendment", "P:STB", "8");
        long modified = Raise(run, "KMP", "Proposed amendment", "C:PEB", "12");
        long declined = Raise(run, "MATURITY", "Proposed amendment", "C:PRV_NON", "1");
        long evidence = Raise(run, "GOING-CONCERN", "Evidence request", "V:GOING-CONCERN", null);
        long comment = Raise(run, "EMP-CONTENT", "Review comment", null, null);
        string cashCheck = Disclosure(Review.Load(run), "CASH-SUPPORT").Targets.First(target => target.Kind == "Check").Key;
        long cashIssue = Raise(run, "CASH-SUPPORT", "Review comment", cashCheck, null);
        Do(run, "ReturnReview", "MATURITY");
        Check(Review.Load(run).History.Single(item => item.Id == wording).Detail.Target.Original.Contains("Fixture v2"),
            "The original narrative version and content were not retained.");

        Login(Preparer);
        Respond(run, "GOING-CONCERN", wording, "Apply");
        Check(NORMNarrativeBlocks.Load(11).Single().Html == "<p><strong>Revised fixture funding</strong></p>" &&
            Disclosure(Review.Load(run), "GOING-CONCERN").State == "Draft", "Narrative direct reuse lost formatting or review freshness.");
        Respond(run, "KMP", manual, "Apply", request => request.Source = "Fixture comparative schedule");
        var kmp = NORMManualEntry.Read(run).Single(item => item.Code == "KMP");
        Check(kmp.Prior["STB"].Entered == 8 && kmp.Prior["STB"].Amendment &&
            NORMManualEntry.Evidence(kmp).Rows.Count == 1, "The normal Manual Entry save did not retain comparative evidence.");
        Reject<Review.InputException>(() => Respond(run, "KMP", modified, "Modify", request => request.Modified = "13"));
        Respond(run, "KMP", modified, "Decline");
        Respond(run, "MATURITY", declined, "Decline");
        Respond(run, "EMP-CONTENT", comment, "Explain");
        Respond(run, "CASH-SUPPORT", cashIssue, "Explain");
        long supporting = RecordEvidence(run, "GOING-CONCERN");
        Respond(run, "GOING-CONCERN", wording, "Explain");
        Respond(run, "GOING-CONCERN", evidence, "Evidence", request => request.EvidenceId = supporting);
        Do(run, "Submit", "GOING-CONCERN");
        Do(run, "Submit", "KMP");
        Do(run, "Submit", "MATURITY");

        Login(Reviewer);
        Do(run, "ReturnFinding", "GOING-CONCERN", request => request.FindingId = evidence);
        Check(Review.Latest(Review.Load(run), evidence).Decision == "Returned", "Reviewer return did not reopen the evidence request.");
        Do(run, "Close", "GOING-CONCERN", request => request.FindingId = wording);
        Do(run, "Close", "KMP", request => request.FindingId = manual);
        Do(run, "Close", "KMP", request => request.FindingId = modified);
        Do(run, "Close", "MATURITY", request => request.FindingId = declined);
        Do(run, "Close", "EMP-CONTENT", request => request.FindingId = comment);
        Do(run, "Close", "CASH-SUPPORT", request => request.FindingId = cashIssue);
        Reject<Review.InputException>(() => Do(run, "Accept", "CASH-SUPPORT"));
        long revised = Raise(run, "KMP", "Proposed amendment", "C:PEB", "12");
        long badPrecision = Raise(run, "MATURITY", "Proposed amendment", "C:PRV_NON", "1.25");

        Login(Preparer);
        Reject<NORMManualEntry.InputException>(() => Respond(run, "MATURITY", badPrecision, "Apply", request => request.Source = "Fixture"));
        Check(Review.Latest(Review.Load(run), badPrecision).Decision == "Raised", "Validation failure appended a preparer response.");
        Respond(run, "KMP", revised, "Modify", request => { request.Modified = "13"; request.Source = "Revised fixture source"; });
        Check(NORMManualEntry.Read(run).Single(item => item.Code == "KMP").Current["PEB"].Entered == 13, "Modified value did not apply.");
        Respond(run, "GOING-CONCERN", evidence, "Evidence", request => request.EvidenceId = supporting);

        Login(Combined);
        Do(run, "Close", "GOING-CONCERN", request => request.FindingId = evidence);
        Do(run, "Accept", "GOING-CONCERN");
        var reviewed = Review.Load(run);
        Check(Disclosure(reviewed, "GOING-CONCERN").State == "Reviewed", "Independent combined-role reviewer could not accept the eligible disclosure.");
        string blocked = Do(run, "Approve", "PACK");
        Check(blocked.Contains("findings or evidence") && blocked.Contains("Mandatory validations") && blocked.Contains("exact pack manifest"),
            "Pack approval did not report both unresolved findings and mandatory check/manifest blockers.");
        Login(Approver);
        Check(Do(run, "Approve", "PACK").Contains("authorised annual inventory"), "Separate approver did not receive the accounting gate.");
        Check(Review.Load(run).History.Count(item => item.Decision == "ApprovalRejected") == 2 &&
            !NORMHelper.CanAccessCompletedRun(run), "Approval rejection history or publication protection was lost.");

        Login(Preparer);
        var block = NORMNarrativeBlocks.Load(11).Single();
        NORMNarrativeBlocks.Save(11, Int64.Parse(block.Id, CultureInfo.InvariantCulture), block.EditToken,
            "Overview|OVERVIEW", "EntityOverview", "Before", 1, "<p>New fixture version</p>", "Draft");
        var changed = Review.Load(run);
        Check(Disclosure(changed, "GOING-CONCERN").State == "Draft" &&
            changed.History.Any(item => item.Check == "GOING-CONCERN" && item.Decision == "Accepted" &&
                item.Detail.CurrentEvidence.Contains(supporting)), "A changed narrative kept review credit or erased its evidence history.");
        RaceSubmissions(run, changed.Token);
        RaceSupportingEdit(run);
        Check(Review.Archive().Any(item => item.Id == wording && item.Detail.Target.Original.Contains("Fixture v2")),
            "Decision archive lost the original narrative independently of the run view.");
        CheckMultiplePreparers(run);
        CheckEvidenceReassessment(run);
        Login(Reviewer);
        NORMHelper.Exec("DELETE g FROM dbo.tblNORM_ReportingGrant g JOIN dbo.tblNORM_AdminUser u ON u.AdminUserId=g.AdminUserId" +
            " WHERE u.UserId=N'Review only fixture'");
        Check(Review.Runs().Rows.Count == 0 && Review.Archive().Count == 0, "Revoked reviewer retained visible data.");
        Reject<UnauthorizedAccessException>(() => Review.Load(run));
        Console.WriteLine("PASS LocalDB Increment 6: scoped grants, two/three-person duties, five pilot submissions, all finding types, evidence response and review lifecycle.");
        Console.WriteLine("PASS LocalDB Increment 6: direct formatted narrative and comparative Manual Entry reuse, modified and declined proposals, validation rollback, stale versions and concurrent submissions.");
        Console.WriteLine("PASS LocalDB Increment 6: immutable decision history, approval prerequisites, failed checks, open findings and controlled draft exclusion.");
    }

    private static void CheckMultiplePreparers(int run)
    {
        RegisterReviewPreparer(Contributor);
        RegisterReviewPreparer(LegacyContributor);
        // Seed the older audit format, which retained a position but no stable block ID.
        NORMHelper.Exec("INSERT dbo.tblNORM_NarrativeBlock(ConfigurationReleaseId,DestinationKind,DestinationKey,ContentType," +
            " Placement,SequenceNo,ContentHtml,StatusCode,UpdatedBy)" +
            " VALUES(11,'Overview','OVERVIEW','EntityOverview','After',3,'<p>Legacy contribution</p>','Draft',@user);" +
            " INSERT dbo.tblNORM_AuditEvent(EventCode,EntityType,EntityId,DetailText,PerformedBy)" +
            " VALUES('NARRATIVE_BLOCK_SAVED','NarrativeRelease','11','Overview|OVERVIEW, After, sequence 3',@user);",
            NORMHelper.P("@user", LegacyContributor));
        Login(Contributor);
        NORMNarrativeBlocks.Save(11, 0, null, "Overview|OVERVIEW", "EntityOverview", "After", 2, "<p>Original contribution</p>", "Draft");
        SaveComparative(run, "21");
        Login(Preparer);
        var block = NORMNarrativeBlocks.Load(11).Single(item => item.Sequence == 2);
        NORMNarrativeBlocks.Save(11, Int64.Parse(block.Id, CultureInfo.InvariantCulture), block.EditToken,
            "Overview|OVERVIEW", "EntityOverview", "Before", 2, "<p>Original contribution with added explanation</p>", "Draft");
        var legacy = NORMNarrativeBlocks.Load(11).Single(item => item.Sequence == 3);
        NORMNarrativeBlocks.Save(11, Int64.Parse(legacy.Id, CultureInfo.InvariantCulture), legacy.EditToken,
            "Overview|OVERVIEW", "EntityOverview", "Before", 3, "<p>Legacy contribution with added explanation</p>", "Draft");
        SaveComparative(run, "22");
        Do(run, "Submit", "GOING-CONCERN");
        Do(run, "Submit", "KMP");

        Login(Contributor);
        var view = Review.Load(run);
        Check(view.Review && !Disclosure(view, "GOING-CONCERN").Independent && !Disclosure(view, "KMP").Independent,
            "The earlier preparer was treated as independent after later edits.");
        Reject<UnauthorizedAccessException>(() => Do(run, "Accept", "GOING-CONCERN"));
        Reject<UnauthorizedAccessException>(() => Do(run, "Accept", "KMP"));
        Login(LegacyContributor);
        Reject<UnauthorizedAccessException>(() => Do(run, "Accept", "GOING-CONCERN"));
        Login(Combined);
        view = Review.Load(run);
        Check(Disclosure(view, "GOING-CONCERN").Independent && Disclosure(view, "KMP").Independent,
            "The unrelated reviewer lost independent review access.");
        Console.WriteLine("PASS I6-01: earlier narrative author and comparative input preparer cannot independently review after a second preparer edits and resubmits.");
    }

    private static void RegisterReviewPreparer(string actor)
    {
        NORMHelper.Exec("INSERT dbo.tblNORM_AdminUser(UserId,DisplayName,RoleCode,CreatedBy)" +
            " VALUES(@user,@user,'Preparer','fixture');" +
            " INSERT dbo.tblNORM_UserEntity SELECT AdminUserId,'NIHRACS' FROM dbo.tblNORM_AdminUser WHERE UserId=@user;" +
            " INSERT dbo.tblNORM_ReportingGrant SELECT AdminUserId,'NIHRACS','Departmental','Review'" +
            " FROM dbo.tblNORM_AdminUser WHERE UserId=@user;", NORMHelper.P("@user", actor));
    }

    private static void SaveComparative(int run, string amount)
    {
        var schedule = NORMManualEntry.Read(run).Single(item => item.Code == "KMP");
        NORMManualEntry.Save(run, "KMP", schedule.ContextToken, "Amend original comparative contribution", (key, prior) =>
        {
            var previous = (prior ? schedule.Prior : schedule.Current)[key];
            return prior && key == "STB" ? new NORMManualEntry.Entry { Amount = amount, Source = "Fixture comparative" } :
                new NORMManualEntry.Entry { Amount = Review.Number(previous.Entered), Source = previous.Source ?? "" };
        });
    }

    private static void CheckEvidenceReassessment(int run)
    {
        const string code = "GOING-CONCERN";
        Login(Combined);
        long finding = Raise(run, code, "Evidence request", "V:GOING-CONCERN", null);
        Login(Preparer);
        long first = RecordEvidence(run, code);
        Respond(run, code, finding, "Evidence", request => request.EvidenceId = first);
        long newer = RecordEvidence(run, code);
        Login(Combined);
        Reject<Review.InputException>(() => Do(run, "Close", code, request => request.FindingId = finding));
        Check(Review.Latest(Review.Load(run), finding).Detail.EvidenceId == first, "Rejected closure changed the original response.");
        Login(Preparer);
        Reject<Review.InputException>(() => Respond(run, code, finding, "Evidence", request => request.EvidenceId = first));
        Respond(run, code, finding, "Evidence", request => request.EvidenceId = newer);
        var block = NORMNarrativeBlocks.Load(11).Single(item => item.Sequence == 1);
        NORMNarrativeBlocks.Save(11, Int64.Parse(block.Id, CultureInfo.InvariantCulture), block.EditToken,
            "Overview|OVERVIEW", "EntityOverview", "Before", 1, "<p>Corrected for the updated evidence</p>", "Draft");
        Login(Combined);
        Reject<Review.InputException>(() => Do(run, "Close", code, request => request.FindingId = finding));
        Login(Preparer);
        long corrected = RecordEvidence(run, code);
        Respond(run, code, finding, "Evidence", request => request.EvidenceId = corrected);
        Login(Combined);
        Do(run, "Close", code, request => request.FindingId = finding);

        Login(Preparer);
        Do(run, "Submit", code);
        Login(Combined);
        long carried = Raise(run, code, "Evidence request", "V:GOING-CONCERN", null);
        Login(Preparer);
        Respond(run, code, carried, "Evidence", request => request.EvidenceId = corrected);
        NORMHelper.Exec("INSERT dbo.tblNORM_AuditEvent (EventCode,EntityType,EntityId,DetailText,PerformedBy)" +
            " VALUES ('NIHRACS_HIERARCHY_CHANGED','ConfigurationRelease','11','Replacement calculation fixture',@user)",
            NORMHelper.P("@user", Preparer));
        int replacement = NORMStatementEngine.RunAnnualDraftReview(32, 33, 11, Preparer, 34);
        Check(replacement != run, "Expected a replacement calculation.");
        Login(Combined);
        Reject<UnauthorizedAccessException>(() => Review.Load(run));
        var view = Review.Load(replacement);
        Check(Review.OpenFindings(view).Any(item => item.Id == finding), "Historical closure gave credit on the replacement version.");
        Reject<Review.InputException>(() => Do(replacement, "Close", code, request => request.FindingId = carried));
        Do(replacement, "ReturnFinding", code, request => request.FindingId = carried);
        Login(Preparer);
        Reject<Review.InputException>(() => Respond(replacement, code, carried, "Evidence", request => request.EvidenceId = corrected));
        long replacementEvidence = RecordEvidence(replacement, code);
        Respond(replacement, code, carried, "Evidence", request => request.EvidenceId = replacementEvidence);
        Login(Combined);
        Do(replacement, "Close", code, request => request.FindingId = carried);
        view = Review.Load(replacement);
        Check(!Review.OpenFindings(view).Any(item => item.Id == carried) &&
            view.History.Any(item => item.FindingId == finding && item.Decision == "Closed" && item.Run == run && item.Detail.EvidenceId == corrected) &&
            view.History.Any(item => item.FindingId == carried && item.Decision == "Responded" && item.Run == run),
            "Reassessment did not preserve the original closure and response.");
        Login(Preparer);
        Do(replacement, "Submit", code);
        Console.WriteLine("PASS I6-02: obsolete evidence and replacement-run responses cannot close findings; refreshed evidence can, and prior events remain retrievable.");
    }

    private static void RaceSupportingEdit(int run)
    {
        Login(Combined);
        var target = Disclosure(Review.Load(run), "GOING-CONCERN").Targets.Single(item => item.Kind == "Narrative");
        long finding = Raise(run, "GOING-CONCERN", "Proposed amendment", target.Key, "<p>Stale concurrent proposal</p>");
        Login(Preparer);
        string token = Review.Load(run).Token;
        var block = NORMNarrativeBlocks.Load(11).Single();
        using (var connection = NORMHelper.OpenConnection())
        using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
        using (var starting = new ManualResetEventSlim())
        {
            NORMNarrativeBlocks.Save(connection, transaction, 11, Int64.Parse(block.Id, CultureInfo.InvariantCulture),
                block.EditToken, "Overview|OVERVIEW", "EntityOverview", "Before", 1, "<p>Competing authorised edit</p>", "Draft");
            var attempt = Task.Factory.StartNew(() =>
            {
                Login(Preparer);
                starting.Set();
                Reject<Review.InputException>(() => Review.Decide(run, new Review.Request { Action = "Respond",
                    Response = "Apply", Check = "GOING-CONCERN", FindingId = finding, Reason = "Concurrent fixture", Token = token }));
            });
            starting.Wait();
            Check(!attempt.Wait(250), "The decision completed while its supporting write was uncommitted.");
            transaction.Commit();
            attempt.Wait();
        }
        Check(NORMNarrativeBlocks.Load(11).Single().Html == "<p>Competing authorised edit</p>" &&
            Review.Latest(Review.Load(run), finding).Decision == "Raised", "The stale request overwrote content or appended a response.");
        Reject<Review.InputException>(() => Respond(run, "GOING-CONCERN", finding, "Apply"));
        Respond(run, "GOING-CONCERN", finding, "Decline");
        Do(run, "Submit", "GOING-CONCERN");
    }

    private static void RaceSubmissions(int run, string token)
    {
        using (var barrier = new Barrier(2))
        {
            Func<bool> submit = () =>
            {
                Login(Preparer);
                barrier.SignalAndWait();
                try
                {
                    Review.Decide(run, new Review.Request { Action = "Submit", Check = "GOING-CONCERN", Token = token, Reason = "Concurrent test" });
                    return true;
                }
                catch (Review.InputException) { return false; }
            };
            var one = Task.Factory.StartNew(submit);
            var two = Task.Factory.StartNew(submit);
            Task.WaitAll(one, two);
            Check(one.Result != two.Result, "The same expected version permitted two simultaneous submissions.");
        }
    }

    private static long RecordEvidence(int run, string code)
    {
        var profile = NORMReportingFramework.LoadProfile(11);
        System.Collections.Generic.List<NORMDisclosureCompleteness.Finding> findings;
        NORMReportingFramework.LoadDisclosures(run, 11, profile, out findings);
        string binding = findings.Single(item => item.Check.Id == code).PilotEvidence.Binding;
        NORMDisclosureEvidence.RecordFinding(run, 11, code, binding, "Pass", "Controlled fixture reference", "Current fixture evidence.");
        return Disclosure(Review.Load(run), code).Evidence.First().Id;
    }

    private static long Raise(int run, string code, string type, string target, string proposal)
    {
        Do(run, "Raise", code, request => { request.Type = type; request.TargetKey = target; request.Proposal = proposal; });
        return Review.Load(run).History.First().Id;
    }

    private static void Respond(int run, string code, long id, string response, Action<Review.Request> configure = null)
    {
        Do(run, "Respond", code, request =>
        {
            request.FindingId = id;
            request.Response = response;
            if (configure != null) configure(request);
        });
    }

    private static string Do(int run, string action, string code, Action<Review.Request> configure = null)
    {
        var request = new Review.Request { Action = action, Check = code, Token = Review.Load(run).Token, Reason = "Controlled fixture decision" };
        if (configure != null) configure(request);
        try { return Review.Decide(run, request); }
        catch (Review.InputException error)
        {
            if (error.Message.StartsWith("The reporting content or findings changed", StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected token change for " + action + " on " + code, error);
            throw;
        }
    }

    private static Review.Disclosure Disclosure(Review.View view, string code)
    {
        return view.Disclosures.Single(item => item.Code == code);
    }

    private static void Login(string id)
    {
        HttpContext.Current = new HttpContext(new HttpRequest("", "http://localhost/NORM/", ""), new HttpResponse(TextWriter.Null));
        HttpContext.Current.User = new GenericPrincipal(id == null ? new GenericIdentity("") : new GenericIdentity(id, "Fixture"), new string[0]);
    }

    private static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }
}
