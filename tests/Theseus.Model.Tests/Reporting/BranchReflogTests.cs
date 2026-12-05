using Theseus.Model.Reporting;
using Theseus.Model.Worktrees;

namespace Theseus.Tests.Reporting;

/// <summary>
/// 1.10, criteria 13 and 14: a card's commits come from its branch's reflog, which says exactly what happened to the branch
/// and when; git log over a span counts every commit reachable from it, the trunk's included. A branch that is its repo's
/// trunk counts only commits touching the card's own folder.
/// </summary>
[TestFixture]
public class BranchReflogTests
{
    private static readonly DateTimeOffset From = new(2026, 11, 26, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 11, 27, 0, 0, 0, TimeSpan.Zero);

    private const string Reflog =
        "e5\towner/fix-thing@{2026-11-27T09:00:00Z}\tcommit: Next morning\n"
        + "d4\towner/fix-thing@{2026-11-26T15:28:01+00:00}\tmerge origin/develop: Merge made by the 'ort' strategy.\n"
        + "c3\towner/fix-thing@{2026-11-26T14:50:02Z}\tcommit: Cover the third case\n"
        + "b2\towner/fix-thing@{2026-11-26T14:25:05Z}\tcommit (amend): Scope the cache to one account\n"
        + "a1\towner/fix-thing@{2026-11-26T14:23:09Z}\tcommit: Reproduce the leak\n"
        + "a0\towner/fix-thing@{2026-11-26T14:12:52Z}\tbranch: Created from refs/remotes/origin/develop\n"
        + "90\towner/fix-thing@{2026-11-20T10:00:00Z}\tcommit: Long ago\n";

    [Test]
    public void AReflog_GivesTheCut_TheCommits_AndTheMerges()
    {
        IReadOnlyList<BranchReflogEntry> entries = BranchReflog.Parse(Reflog);

        Assert.That(entries.Select(entry => entry.Kind), Is.EqualTo(new[]
        {
            BranchReflogKind.Commit, BranchReflogKind.Merge, BranchReflogKind.Commit, BranchReflogKind.Commit, BranchReflogKind.Commit,
            BranchReflogKind.Created, BranchReflogKind.Commit,
        }));
        Assert.Multiple(() =>
        {
            Assert.That(entries[1].Detail, Is.EqualTo("origin/develop"));
            Assert.That(entries[2].Detail, Is.EqualTo("Cover the third case"));
            Assert.That(entries[5].Detail, Is.EqualTo("origin/develop"), "refs/remotes/ is dropped");
            Assert.That(entries[1].At, Is.EqualTo(new DateTimeOffset(2026, 11, 26, 15, 28, 1, TimeSpan.Zero)));
        });
    }

    [Test]
    public void AFastForward_IsNamedAsOne()
    {
        BranchReflogEntry entry = BranchReflog.Parse("f1\tb@{2026-11-26T15:30:00Z}\tmerge origin/develop: Fast-forward\n").Single();

        Assert.That(entry is { Kind: BranchReflogKind.FastForward, Detail: "origin/develop" }, Is.True);
    }

    [Test]
    public void APull_IsReadAsAMergeOrFastForward()
    {
        IReadOnlyList<BranchReflogEntry> entries = BranchReflog.Parse("f2\tb@{2026-11-26T15:30:00Z}\tpull: Fast-forward\nf3\tb@{2026-11-26T15:31:00Z}\tpull: Merge made by the 'ort' strategy.\n");

        Assert.That(entries.Select(entry => entry.Kind), Is.EqualTo(new[] { BranchReflogKind.FastForward, BranchReflogKind.Merge }));
    }

    [Test]
    public void AnythingElse_IsKeptAsOther_AndNotCounted()
    {
        BranchReflogEntry entry = BranchReflog.Parse("f4\tb@{2026-11-26T15:30:00Z}\treset: moving to HEAD~1\n").Single();

        Assert.That(entry.Kind, Is.EqualTo(BranchReflogKind.Other));
    }

    [Test]
    public void OnlyEntriesInTheWindow_AreTheMovement()
    {
        BranchMovement movement = BranchMovement.Of("repo", "owner/fix-thing", BranchReflog.Parse(Reflog), From, To);

        Assert.Multiple(() =>
        {
            Assert.That(movement.Cut, Is.Not.Null);
            Assert.That(movement.Commits.Select(commit => commit.Detail),
                Is.EqualTo(new[] { "Reproduce the leak", "Scope the cache to one account", "Cover the third case" }), "oldest first");
            Assert.That(movement.Merges.Single().Detail, Is.EqualTo("origin/develop"));
            Assert.That(movement.IsEmpty, Is.False);
        });
    }

    [Test]
    public void ABranchThatDidNotMove_IsEmpty()
    {
        BranchMovement movement = BranchMovement.Of("repo", "owner/fix-thing", BranchReflog.Parse(Reflog), From.AddDays(-3), From.AddDays(-2));

        Assert.That(movement.IsEmpty, Is.True);
    }

    [Test]
    public void NoReflog_GivesNothing()
    {
        ScriptedGit git = new ScriptedGit(new GitResult(128, string.Empty, "fatal: ambiguous argument"));

        Assert.That(BranchReflog.Read(git, @"C:\repo", "owner/gone"), Is.Empty);
    }

    [Test]
    public void Read_AsksForTheBranchsOwnReflog_WithStrictDates()
    {
        ScriptedGit git = new ScriptedGit(new GitResult(0, Reflog, string.Empty));

        BranchReflog.Read(git, @"C:\repo", "owner/fix-thing");

        Assert.That(git.Arguments, Is.EqualTo(new[]
        {
            "reflog", "show", "--date=iso-strict", "--format=%H%x09%gd%x09%gs", "refs/heads/owner/fix-thing", "--",
        }));
    }

    [Test]
    public void ATrunkBranch_CountsOnlyCommitsTouchingTheCardsFolder()
    {
        ScriptedGit git = new ScriptedGit(new GitResult(0,
            "c9\t2026-11-26T19:34:00+00:00\tEvidence for the fix\nc8\t2026-11-26T07:26:00+00:00\tEvidence round 4\n", string.Empty));

        BranchMovement movement = BranchMovement.OnTrunk(git, @"C:\notes", "main", @"work\fix-thing", From, To);

        Assert.Multiple(() =>
        {
            Assert.That(git.Arguments, Is.EqualTo(new[]
            {
                "log", "--since=2026-11-26T00:00:00.0000000+00:00", "--until=2026-11-27T00:00:00.0000000+00:00",
                "--format=%H%x09%aI%x09%s", "--", @"work\fix-thing",
            }));
            Assert.That(movement.Commits.Select(commit => commit.Detail), Is.EqualTo(new[] { "Evidence round 4", "Evidence for the fix" }));
            Assert.That(movement.Cut, Is.Null);
            Assert.That(movement.Merges, Is.Empty);
            Assert.That(movement.IsTrunk, Is.True);
        });
    }

    private sealed class ScriptedGit(GitResult result) : IGit
    {
        public IReadOnlyList<string> Arguments { get; private set; } = [];

        public GitResult Run(string workingDirectory, params string[] arguments)
        {
            Arguments = arguments;

            return result;
        }
    }
}
