using Theseus.Core.Events;

namespace Theseus.Tests.Events;

[TestFixture]
public class PullRequestLedgerTests
{
    private PullRequestLedger _ledger = null!;

    [SetUp]
    public void SetUp() => _ledger = new PullRequestLedger();

    [Test]
    public void Apply_TheFirstStateOfAGreenPullRequestIsKeptAndAnnouncesNothing()
    {
        LedgerChange change = _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Passed)));

        Assert.Multiple(() =>
        {
            Assert.That(change.Changed, Is.True);
            Assert.That(change.Facts, Is.Empty);
            Assert.That(change.Record.Verdict, Is.EqualTo(ChecksVerdict.Passed));
            Assert.That(_ledger.Find(Pr.Repo, 123), Is.SameAs(change.Record));
        });
    }

    [Test]
    public void Apply_TheFirstStateOfAMergedPullRequestAnnouncesNothing()
    {
        LedgerChange change = _ledger.Apply(Pr.State(PullRequestStatus.Merged, merge: Pr.Merge));

        Assert.That(change.Facts, Is.Empty);
    }

    [Test]
    public void Apply_TheFirstStateWithAFailedBuildCheckAnnouncesTheFailure()
    {
        LedgerChange change = _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Failed)));

        Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.ChecksFailed }));
        Assert.That(change.Facts[0].AtBaseline, Is.True);
    }

    [Test]
    public void Apply_TheFirstStateWithAnExpiredBuildCheckAnnouncesStale()
    {
        LedgerChange change = _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Expired)));

        Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.ChecksStale }));
    }

    [Test]
    public void Apply_TheFirstStateWithAPassAgainstAnotherCommitAnnouncesStaleOnceASecondPollAgrees()
    {
        PullRequestState stale = Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Passed, Pr.OldHead));

        LedgerChange first = _ledger.Apply(stale);
        LedgerChange second = _ledger.Apply(stale with { AtUtc = Pr.T0.AddMinutes(1) });
        LedgerChange third = _ledger.Apply(stale with { AtUtc = Pr.T0.AddMinutes(2) });

        Assert.Multiple(() =>
        {
            Assert.That(first.Facts, Is.Empty, "the head a host reports can trail a push, so one sighting is not believed");
            Assert.That(Kinds(second), Is.EqualTo(new[] { PullRequestFactKind.ChecksStale }));
            Assert.That(third.Changed, Is.False);
            Assert.That(third.Facts, Is.Empty);
        });
    }

    [Test]
    public void Apply_TheSameStateAgainChangesNothingWhateverItsTime()
    {
        PullRequestState state = Pr.State(open: 2, checks: [Pr.Build("b1", PullRequestCheckState.Passed), Pr.Policy("p1", PullRequestCheckState.Failed)]);
        _ledger.Apply(state);

        LedgerChange again = _ledger.Apply(state with { AtUtc = Pr.T0.AddMinutes(30) });

        Assert.That(again.Changed, Is.False);
        Assert.That(again.Facts, Is.Empty);
    }

    [Test]
    public void Apply_StatusBecomingMergedAnnouncesMergedOnce()
    {
        _ledger.Apply(Pr.State());
        PullRequestState merged = Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1);

        LedgerChange change = _ledger.Apply(merged);
        LedgerChange again = _ledger.Apply(merged with { AtUtc = Pr.T0.AddMinutes(2) });

        Assert.Multiple(() =>
        {
            Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.Merged }));
            Assert.That(change.Facts[0].Commit, Is.EqualTo(Pr.Merge));
            Assert.That(change.Facts[0].Text(), Is.EqualTo("Pull request 123 \"Add the thing\" in repo sample-repo merged into main as 1a2b3c4."));
            Assert.That(change.Record.StatusChangedUtc, Is.EqualTo(Pr.T0.AddMinutes(1)));
            Assert.That(again.Facts, Is.Empty);
        });
    }

    [Test]
    public void Apply_StatusBecomingAbandonedAnnouncesAbandoned()
    {
        _ledger.Apply(Pr.State());

        LedgerChange change = _ledger.Apply(Pr.State(PullRequestStatus.Abandoned, minute: 1));

        Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.Abandoned }));
        Assert.That(change.Facts[0].Text(), Is.EqualTo("Pull request 123 \"Add the thing\" in repo sample-repo was abandoned."));
    }

    [Test]
    public void Apply_TheTargetMovingUnderAnActivePullRequestAnnouncesTargetMovedAndMarksItsChecks()
    {
        PullRequestCheck passed = Pr.Build("b1", PullRequestCheckState.Passed);
        _ledger.Apply(Pr.State(checks: passed));

        LedgerChange change = _ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 1, checks: passed));
        LedgerChange again = _ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 2, checks: passed));

        Assert.Multiple(() =>
        {
            Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.TargetMoved }));
            Assert.That(change.Facts[0].Commit, Is.EqualTo(Pr.MovedTarget));
            Assert.That(change.Facts[0].Text(), Is.EqualTo(
                "The target branch main of pull request 123 \"Add the thing\" in repo sample-repo moved to 5d6e7f8; the pull request's last validation ran against an older target."));
            Assert.That(change.Record.TargetMovedSinceChecks, Is.True);
            Assert.That(change.Record.Verdict, Is.EqualTo(ChecksVerdict.Passed), "the checks did pass on the head; only the target is newer");
            Assert.That(again.Changed, Is.False);
        });
    }

    [Test]
    public void Apply_ACheckRunningAgainClearsTheTargetMovedMark()
    {
        _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Passed)));
        _ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Passed)));

        LedgerChange requeued = _ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 2, checks: Pr.Build("b1", PullRequestCheckState.Pending)));

        Assert.That(requeued.Record.TargetMovedSinceChecks, Is.False);
        Assert.That(requeued.Facts, Is.Empty);
    }

    [Test]
    public void Apply_ThreeMovesAfterOneGreenSayTargetMovedOnceAndCountEveryMove()
    {
        PullRequestCheck passed = Pr.Build("b1", PullRequestCheckState.Passed);
        _ledger.Apply(Pr.State(checks: passed));

        LedgerChange first = _ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 1, checks: passed));
        LedgerChange second = _ledger.Apply(Pr.State(target: Pr.Merge, minute: 2, checks: passed));
        LedgerChange third = _ledger.Apply(Pr.State(target: Pr.OldHead, minute: 3, checks: passed));

        Assert.Multiple(() =>
        {
            Assert.That(Kinds(first), Is.EqualTo(new[] { PullRequestFactKind.TargetMoved }));
            Assert.That(second.Facts.Concat(third.Facts), Is.Empty);
            Assert.That(third.Record.TargetMovesSinceChecks, Is.EqualTo(3));
            Assert.That(third.Record.State.TargetHeadCommit, Is.EqualTo(Pr.OldHead));
        });
    }

    [Test]
    public void Apply_AFailureOvertakenByTheTargetIsSaidOnceToo()
    {
        PullRequestCheck failed = Pr.Build("b1", PullRequestCheckState.Failed);
        _ledger.Apply(Pr.State(checks: failed));

        LedgerChange first = _ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 1, checks: failed));
        LedgerChange second = _ledger.Apply(Pr.State(target: Pr.Merge, minute: 2, checks: failed));

        Assert.That(Kinds(first), Is.EqualTo(new[] { PullRequestFactKind.TargetMoved }));
        Assert.That(second.Facts, Is.Empty);
    }

    [Test]
    public void Apply_ANewGreenReArmsTargetMovedForTheNextMove()
    {
        _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Passed)));
        LedgerChange said = _ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Passed)));
        _ledger.Apply(Pr.State(target: Pr.Merge, minute: 2, checks: Pr.Build("b1", PullRequestCheckState.Passed)));
        _ledger.Apply(Pr.State(target: Pr.Merge, minute: 3, checks: Pr.Build("b1", PullRequestCheckState.Pending)));
        LedgerChange green = _ledger.Apply(Pr.State(target: Pr.Merge, minute: 4, checks: Pr.Build("b1", PullRequestCheckState.Passed)));

        LedgerChange saidAgain = _ledger.Apply(Pr.State(target: Pr.OldHead, minute: 5, checks: Pr.Build("b1", PullRequestCheckState.Passed)));

        Assert.Multiple(() =>
        {
            Assert.That(Kinds(said), Is.EqualTo(new[] { PullRequestFactKind.TargetMoved }));
            Assert.That(green.Record.TargetMovesSinceChecks, Is.Zero);
            Assert.That(Kinds(saidAgain), Is.EqualTo(new[] { PullRequestFactKind.TargetMoved }));
            Assert.That(saidAgain.Record.TargetMovesSinceChecks, Is.EqualTo(1));
        });
    }

    [Test]
    public void Apply_MovesBeforeAnyValidationHasFinishedSayNothing()
    {
        _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Pending)));

        LedgerChange first = _ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Pending)));
        LedgerChange second = _ledger.Apply(Pr.State(target: Pr.Merge, minute: 2, checks: Pr.Build("b1", PullRequestCheckState.Pending)));

        Assert.That(first.Facts.Concat(second.Facts), Is.Empty);
        Assert.That(second.Record.TargetMovesSinceChecks, Is.Zero);
    }

    [Test]
    public void Apply_AMoveWithNoBuildChecksAtAllSaysNothing()
    {
        _ledger.Apply(Pr.State());

        LedgerChange moved = _ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 1));

        Assert.That(moved.Facts, Is.Empty);
        Assert.That(moved.Record.State.TargetHeadCommit, Is.EqualTo(Pr.MovedTarget));
    }

    [Test]
    public void Apply_AMoveSeenWithTheOldResultExpiringSaysOnlyThatTheChecksAreStale()
    {
        _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Passed, name: "Validate")));

        LedgerChange change = _ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Expired, name: "Validate")));

        Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.ChecksStale }));
        Assert.That(change.Facts[0].Text(), Is.EqualTo(
            "Checks on pull request 123 \"Add the thing\" in repo sample-repo have expired: Validate. Its current commit is 2222222."));
    }

    [Test]
    public void Apply_TheTargetMovingAsThePullRequestMergesAnnouncesOnlyTheMerge()
    {
        _ledger.Apply(Pr.State());

        LedgerChange change = _ledger.Apply(Pr.State(PullRequestStatus.Merged, target: Pr.MovedTarget, merge: Pr.Merge, minute: 1));

        Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.Merged }));
    }

    [Test]
    public void Apply_EveryBuildCheckPassingOnTheHeadAnnouncesChecksPassed()
    {
        _ledger.Apply(Pr.State(checks: [Pr.Build("b1", PullRequestCheckState.Passed), Pr.Build("b2", PullRequestCheckState.Pending)]));

        LedgerChange change = _ledger.Apply(Pr.State(minute: 1, checks: [Pr.Build("b1", PullRequestCheckState.Passed), Pr.Build("b2", PullRequestCheckState.Passed)]));

        Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.ChecksPassed }));
        Assert.That(change.Facts[0].Text(), Is.EqualTo(
            "Checks on pull request 123 \"Add the thing\" in repo sample-repo passed on its current commit 2222222."));
    }

    [Test]
    public void Apply_ABuildCheckFailingOnTheHeadAnnouncesChecksFailedNamingIt()
    {
        _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Pending, name: "Validate")));

        LedgerChange change = _ledger.Apply(Pr.State(minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Failed, name: "Validate")));

        Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.ChecksFailed }));
        Assert.That(change.Facts[0].Text(), Is.EqualTo(
            "Checks on pull request 123 \"Add the thing\" in repo sample-repo failed on its current commit 2222222: Validate."));
    }

    [Test]
    public void Apply_ABuildCheckThatFailedAgainstAnOlderCommitIsNotAFailureOfTheHead()
    {
        _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Pending)));

        LedgerChange change = _ledger.Apply(Pr.State(minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Failed, Pr.OldHead)));

        Assert.That(change.Facts, Is.Empty);
        Assert.That(change.Record.Verdict, Is.EqualTo(ChecksVerdict.Pending));
    }

    [Test]
    public void Apply_ABuildCheckExpiringAnnouncesChecksStaleAtOnce()
    {
        _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Passed, name: "Validate")));

        LedgerChange change = _ledger.Apply(Pr.State(minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Expired, name: "Validate")));

        Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.ChecksStale }));
        Assert.That(change.Facts[0].Text(), Is.EqualTo(
            "Checks on pull request 123 \"Add the thing\" in repo sample-repo have expired: Validate. Its current commit is 2222222."));
    }

    [Test]
    public void Apply_APassLeftBehindByANewHeadIsStaleOnceASecondPollAgrees()
    {
        PullRequestCheck passedOnOld = Pr.Build("b1", PullRequestCheckState.Passed, Pr.OldHead);
        _ledger.Apply(Pr.State(head: Pr.OldHead, checks: passedOnOld));

        LedgerChange pushed = _ledger.Apply(Pr.State(head: Pr.Head, minute: 1, checks: passedOnOld));
        LedgerChange confirmed = _ledger.Apply(Pr.State(head: Pr.Head, minute: 2, checks: passedOnOld));

        Assert.Multiple(() =>
        {
            Assert.That(pushed.Facts, Is.Empty, "a moved head is not announced: the session pushed it");
            Assert.That(Kinds(confirmed), Is.EqualTo(new[] { PullRequestFactKind.ChecksStale }));
            Assert.That(confirmed.Facts[0].Text(), Is.EqualTo(
                "Checks on pull request 123 \"Add the thing\" in repo sample-repo show passed but ran against 1111111, not its current commit 2222222."));
            Assert.That(confirmed.Record.Verdict, Is.EqualTo(ChecksVerdict.Stale));
        });
    }

    [Test]
    public void Apply_AHeadThatTrailsItsChecksForOnePollIsNeverCalledStale()
    {
        _ledger.Apply(Pr.State(head: Pr.OldHead, checks: Pr.Build("b1", PullRequestCheckState.Passed, Pr.OldHead)));

        LedgerChange lagging = _ledger.Apply(Pr.State(head: Pr.OldHead, minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Passed, Pr.Head)));
        LedgerChange caughtUp = _ledger.Apply(Pr.State(head: Pr.Head, minute: 2, checks: Pr.Build("b1", PullRequestCheckState.Passed, Pr.Head)));

        Assert.That(lagging.Facts, Is.Empty);
        Assert.That(Kinds(caughtUp), Is.EqualTo(new[] { PullRequestFactKind.ChecksPassed }));
    }

    [Test]
    public void Apply_ANewHeadLetsTheSameVerdictBeAnnouncedAgain()
    {
        _ledger.Apply(Pr.State(head: Pr.OldHead, checks: Pr.Build("b1", PullRequestCheckState.Pending, Pr.OldHead)));
        LedgerChange failedOnOld = _ledger.Apply(Pr.State(head: Pr.OldHead, minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Failed, Pr.OldHead)));

        LedgerChange failedOnNew = _ledger.Apply(Pr.State(head: Pr.Head, minute: 2, checks: Pr.Build("b1", PullRequestCheckState.Failed, Pr.Head)));

        Assert.Multiple(() =>
        {
            Assert.That(Kinds(failedOnOld), Is.EqualTo(new[] { PullRequestFactKind.ChecksFailed }));
            Assert.That(Kinds(failedOnNew), Is.EqualTo(new[] { PullRequestFactKind.ChecksFailed }));
            Assert.That(failedOnNew.Facts[0].DedupeKey, Is.Not.EqualTo(failedOnOld.Facts[0].DedupeKey));
            Assert.That(failedOnNew.Record.HeadChangedUtc, Is.EqualTo(Pr.T0.AddMinutes(2)));
        });
    }

    [Test]
    public void Apply_APassThatComesBackOnTheSameCommitIsANewFactWithAKeyOfItsOwn()
    {
        _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Pending)));

        LedgerChange passed = _ledger.Apply(Pr.State(minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Passed)));
        LedgerChange pending = _ledger.Apply(Pr.State(minute: 2, checks: Pr.Build("b1", PullRequestCheckState.Pending)));
        LedgerChange passedAgain = _ledger.Apply(Pr.State(minute: 3, checks: Pr.Build("b1", PullRequestCheckState.Passed)));

        Assert.Multiple(() =>
        {
            Assert.That(Kinds(passed), Is.EqualTo(new[] { PullRequestFactKind.ChecksPassed }));
            Assert.That(pending.Facts, Is.Empty);
            Assert.That(Kinds(passedAgain), Is.EqualTo(new[] { PullRequestFactKind.ChecksPassed }));
            Assert.That(passedAgain.Facts[0].DedupeKey, Is.Not.EqualTo(passed.Facts[0].DedupeKey),
                "a pass that went away and came back is news, so the card's sent keys must not hide it");
        });
    }

    [Test]
    public void Apply_TwoChecksWithOneNameAreToldApartById()
    {
        _ledger.Apply(Pr.State(checks:
        [
            Pr.Build("b1", PullRequestCheckState.Pending, name: "Validate"),
            Pr.Build("b2", PullRequestCheckState.Pending, name: "Validate"),
        ]));

        LedgerChange oneFailed = _ledger.Apply(Pr.State(minute: 1, checks:
        [
            Pr.Build("b1", PullRequestCheckState.Passed, name: "Validate"),
            Pr.Build("b2", PullRequestCheckState.Failed, name: "Validate"),
        ]));
        LedgerChange bothPassed = _ledger.Apply(Pr.State(minute: 2, checks:
        [
            Pr.Build("b1", PullRequestCheckState.Passed, name: "Validate"),
            Pr.Build("b2", PullRequestCheckState.Passed, name: "Validate"),
        ]));

        Assert.Multiple(() =>
        {
            Assert.That(Kinds(oneFailed), Is.EqualTo(new[] { PullRequestFactKind.ChecksFailed }));
            Assert.That(Kinds(bothPassed), Is.EqualTo(new[] { PullRequestFactKind.ChecksPassed }));
            Assert.That(bothPassed.Record.CheckChangedUtc["b1"], Is.EqualTo(Pr.T0.AddMinutes(1)));
            Assert.That(bothPassed.Record.CheckChangedUtc["b2"], Is.EqualTo(Pr.T0.AddMinutes(2)));
        });
    }

    [Test]
    public void Apply_AFailedPolicyCheckBesideAPassedBuildCheckIsNotAFailure()
    {
        _ledger.Apply(Pr.State(checks: [Pr.Build("b1", PullRequestCheckState.Pending), Pr.Policy("p1", PullRequestCheckState.Failed)]));

        LedgerChange change = _ledger.Apply(Pr.State(minute: 1, checks: [Pr.Build("b1", PullRequestCheckState.Passed), Pr.Policy("p1", PullRequestCheckState.Failed)]));

        Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.ChecksPassed }));
    }

    [Test]
    public void Apply_APullRequestWithNoBuildChecksHasNoChecksFacts()
    {
        LedgerChange first = _ledger.Apply(Pr.State(checks: Pr.Policy("p1", PullRequestCheckState.Failed)));
        LedgerChange second = _ledger.Apply(Pr.State(minute: 1, checks: Pr.Policy("p1", PullRequestCheckState.Expired)));
        LedgerChange third = _ledger.Apply(Pr.State(minute: 2, checks: Pr.Policy("p1", PullRequestCheckState.Passed)));

        Assert.Multiple(() =>
        {
            Assert.That(first.Facts.Concat(second.Facts).Concat(third.Facts), Is.Empty);
            Assert.That(third.Record.Verdict, Is.EqualTo(ChecksVerdict.None));
        });
    }

    [Test]
    public void Apply_TheTwoAddressFormsOfOnePullRequestAreOneRecord()
    {
        _ledger.Apply(Pr.State(url: Pr.Url));

        LedgerChange other = _ledger.Apply(Pr.State(url: Pr.CanonicalUrl, repo: "Sample-Repo", minute: 1));
        LedgerChange back = _ledger.Apply(Pr.State(url: Pr.Url.ToUpperInvariant() + "/", minute: 2));

        Assert.Multiple(() =>
        {
            Assert.That(other.Facts, Is.Empty);
            Assert.That(back.Changed, Is.False, "an address already known, in another case, is not a change");
            Assert.That(_ledger.Records, Has.Count.EqualTo(1));
            Assert.That(_ledger.FindByUrl(Pr.Url), Is.SameAs(_ledger.FindByUrl(Pr.CanonicalUrl)));
            Assert.That(_ledger.Records[0].Urls, Is.EqualTo(new[] { Pr.Url, Pr.CanonicalUrl }));
        });
    }

    [Test]
    public void Apply_KeepsPullRequestsOfTheSameNumberInDifferentReposApart()
    {
        _ledger.Apply(Pr.State(repo: "sample-repo"));
        _ledger.Apply(Pr.State(repo: "other-repo", url: "https://example.test/sample-org/other-repo/pullrequest/123"));

        LedgerChange change = _ledger.Apply(Pr.State(PullRequestStatus.Merged, repo: "other-repo",
            url: "https://example.test/sample-org/other-repo/pullrequest/123", minute: 1));

        Assert.That(change.Facts.Single().State.Repo, Is.EqualTo("other-repo"));
        Assert.That(_ledger.Find("sample-repo", 123)!.State.Status, Is.EqualTo(PullRequestStatus.Active));
    }

    [Test]
    public void Apply_TheFirstStateWithConflictsAnnouncesThem()
    {
        LedgerChange change = _ledger.Apply(Pr.State(mergeStatus: PullRequestMergeStatus.Conflicts));

        Assert.Multiple(() =>
        {
            Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.HasConflicts }));
            Assert.That(change.Facts[0].AtBaseline, Is.True);
            Assert.That(change.Facts[0].Text(), Is.EqualTo(
                "Pull request 123 \"Add the thing\" in repo sample-repo has conflicts with its target branch main; its current commit is 2222222."));
        });
    }

    [Test]
    public void Apply_TheFirstStateOfACleanPullRequestAnnouncesNothing()
    {
        LedgerChange change = _ledger.Apply(Pr.State(mergeStatus: PullRequestMergeStatus.Clean));

        Assert.That(change.Facts, Is.Empty);
        Assert.That(change.Record.MergeStatus, Is.EqualTo(PullRequestMergeStatus.Clean));
    }

    [TestCase(PullRequestMergeStatus.Clean)]
    [TestCase(PullRequestMergeStatus.Unknown)]
    public void Apply_ConflictsArisingAnnounceHasConflictsOnce(PullRequestMergeStatus before)
    {
        _ledger.Apply(Pr.State(mergeStatus: before));

        LedgerChange change = _ledger.Apply(Pr.State(minute: 1, mergeStatus: PullRequestMergeStatus.Conflicts));
        LedgerChange again = _ledger.Apply(Pr.State(minute: 2, mergeStatus: PullRequestMergeStatus.Conflicts));

        Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.HasConflicts }));
        Assert.That(again.Changed, Is.False);
    }

    [Test]
    public void Apply_ConflictsGivingWayToACleanMergeAnnounceTheyCleared()
    {
        _ledger.Apply(Pr.State(mergeStatus: PullRequestMergeStatus.Conflicts));

        LedgerChange change = _ledger.Apply(Pr.State(minute: 1, mergeStatus: PullRequestMergeStatus.Clean));

        Assert.That(Kinds(change), Is.EqualTo(new[] { PullRequestFactKind.ConflictsCleared }));
        Assert.That(change.Facts[0].Text(), Is.EqualTo(
            "Pull request 123 \"Add the thing\" in repo sample-repo no longer has conflicts with its target branch main; its current commit is 2222222."));
    }

    [Test]
    public void Apply_AnUnknownReadingWhileTheHostRecomputesChangesNothingAboutConflicts()
    {
        _ledger.Apply(Pr.State(mergeStatus: PullRequestMergeStatus.Conflicts));

        LedgerChange unknown = _ledger.Apply(Pr.State(minute: 1, mergeStatus: PullRequestMergeStatus.Unknown));
        LedgerChange conflictsAgain = _ledger.Apply(Pr.State(minute: 2, mergeStatus: PullRequestMergeStatus.Conflicts));
        LedgerChange unknownAgain = _ledger.Apply(Pr.State(minute: 3, mergeStatus: PullRequestMergeStatus.Unknown));
        LedgerChange clean = _ledger.Apply(Pr.State(minute: 4, mergeStatus: PullRequestMergeStatus.Clean));

        Assert.Multiple(() =>
        {
            Assert.That(unknown.Facts.Concat(conflictsAgain.Facts).Concat(unknownAgain.Facts), Is.Empty);
            Assert.That(unknownAgain.Record.MergeStatus, Is.EqualTo(PullRequestMergeStatus.Conflicts));
            Assert.That(Kinds(clean), Is.EqualTo(new[] { PullRequestFactKind.ConflictsCleared }));
        });
    }

    [Test]
    public void Apply_AnUnknownReadingAfterACleanOneNeverAnnouncesACleared()
    {
        _ledger.Apply(Pr.State(mergeStatus: PullRequestMergeStatus.Unknown));

        LedgerChange clean = _ledger.Apply(Pr.State(minute: 1, mergeStatus: PullRequestMergeStatus.Clean));

        Assert.That(clean.Facts, Is.Empty);
    }

    [TestCase(PullRequestStatus.Merged)]
    [TestCase(PullRequestStatus.Abandoned)]
    public void Apply_AClosedPullRequestWithConflictsDerivesNoConflictFact(PullRequestStatus status)
    {
        LedgerChange first = new PullRequestLedger().Apply(Pr.State(status, mergeStatus: PullRequestMergeStatus.Conflicts));
        _ledger.Apply(Pr.State(mergeStatus: PullRequestMergeStatus.Clean));
        LedgerChange closing = _ledger.Apply(Pr.State(status, minute: 1, mergeStatus: PullRequestMergeStatus.Conflicts));

        Assert.That(first.Facts, Is.Empty);
        Assert.That(Kinds(closing), Does.Not.Contain(PullRequestFactKind.HasConflicts));
    }

    [Test]
    public void Restore_PutsBackWhatWasHeldSoTheSameStateDerivesTheSameFactAgain()
    {
        _ledger.Apply(Pr.State());
        PullRequestState merged = Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1);
        LedgerChange change = _ledger.Apply(merged);

        _ledger.Restore(change);
        LedgerChange again = _ledger.Apply(merged);

        Assert.That(Kinds(again), Is.EqualTo(new[] { PullRequestFactKind.Merged }));
        Assert.That(again.Facts[0].DedupeKey, Is.EqualTo(change.Facts[0].DedupeKey), "it is the same derivation, so a card already sent it is not sent it again");
    }

    [Test]
    public void Apply_ALedgerReadBackFromItsRecordsDerivesUnderTheSameKeysAsTheOneThatWroteThem()
    {
        _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Pending)));
        _ledger.Apply(Pr.State(minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Passed)));
        PullRequestLedger readBack = new(_ledger.Records);
        PullRequestState failed = Pr.State(minute: 2, checks: Pr.Build("b1", PullRequestCheckState.Failed));

        Assert.That(readBack.Apply(failed).Facts.Single().DedupeKey, Is.EqualTo(_ledger.Apply(failed).Facts.Single().DedupeKey));
    }

    [Test]
    public void Restore_ForgetsAPullRequestThatWasNewSoItsBaselineIsTakenAgain()
    {
        LedgerChange change = _ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Failed)));

        _ledger.Restore(change);

        Assert.That(_ledger.Records, Is.Empty);
        Assert.That(Kinds(_ledger.Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Failed)))),
            Is.EqualTo(new[] { PullRequestFactKind.ChecksFailed }));
    }

    [Test]
    public void Forget_DropsClosedPullRequestsLastChangedBeforeTheGivenTimeAndKeepsActiveOnes()
    {
        _ledger.Apply(Pr.State(PullRequestStatus.Merged, id: 1, url: "https://example.test/pr/1"));
        _ledger.Apply(Pr.State(PullRequestStatus.Active, id: 2, url: "https://example.test/pr/2"));
        _ledger.Apply(Pr.State(PullRequestStatus.Abandoned, id: 3, url: "https://example.test/pr/3", minute: 90));

        int forgotten = _ledger.Forget(Pr.T0.AddMinutes(60));

        Assert.That(forgotten, Is.EqualTo(1));
        Assert.That(_ledger.Records.Select(record => record.State.PullRequest.Id), Is.EqualTo(new[] { 2, 3 }));
    }

    [Test]
    public void Text_NeverRunsPastTheLengthAMessageMayHave()
    {
        _ledger.Apply(Pr.State());
        PullRequestState merged = Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1);
        merged = merged with { PullRequest = merged.PullRequest with { Title = new string('x', 5000) } };

        string text = _ledger.Apply(merged).Facts.Single().Text();

        Assert.That(text.Length, Is.LessThanOrEqualTo(Theseus.Core.Mailbox.SessionMessage.MaxTextLength));
        Assert.That(text, Does.StartWith("Pull request 123 \"xxx").And.EndWith("in repo sample-repo merged into main as 1a2b3c4."));
    }

    private static PullRequestFactKind[] Kinds(LedgerChange change) => [.. change.Facts.Select(fact => fact.Kind)];
}
