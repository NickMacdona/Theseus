using Theseus.Core.Review;
using Theseus.Tests.Events;

namespace Theseus.Tests.ReviewDiff;

/// <summary>Whether a thread's picked lines still stand: the rule alone, then against a real repository.</summary>
[TestFixture]
public class BoardThreadPositionTests
{
    private static readonly string[] Picked = ["for (int index = 1; index < count; index++)", "{"];

    [Test]
    public void Judge_IsCurrentWhenThePickedLinesStandAtTheRecordedLines()
    {
        Assert.That(BoardThreadPosition.Judge(Thread(3), Content(3)), Is.EqualTo(new BoardPosition(BoardPositionKind.Current)));
    }

    [Test]
    public void Judge_IsMovedWithTheNewLinesWhenTheSameTextStandsNearby()
    {
        BoardPosition position = BoardThreadPosition.Judge(Thread(3), Content(9));

        Assert.That((position.Kind, position.StartLine, position.EndLine, position.Words), Is.EqualTo((BoardPositionKind.Moved, (int?)9, (int?)10, "moved to lines 9-10")));
    }

    [Test]
    public void Judge_IsOutdatedWhenAPickedLineChanged()
    {
        List<string> changed = [.. Content(3)];
        changed[2] = "for (int index = 0; index < count; index++)";

        BoardPosition position = BoardThreadPosition.Judge(Thread(3), changed);

        Assert.That((position.Kind, position.IsOutdated), Is.EqualTo((BoardPositionKind.Outdated, true)));
    }

    [Test]
    public void Judge_IsOutdatedWhenThePickedLinesWereDeleted()
    {
        List<string> deleted = [.. Content(3)];
        deleted.RemoveRange(2, 2);

        Assert.That(BoardThreadPosition.Judge(Thread(3), deleted).Kind, Is.EqualTo(BoardPositionKind.Outdated));
    }

    [Test]
    public void Judge_SaysTheFileIsGoneWhenItIs()
    {
        BoardPosition position = BoardThreadPosition.Judge(Thread(3), null);

        Assert.That((position.Kind, position.IsOutdated, position.Word), Is.EqualTo((BoardPositionKind.FileGone, true, "file-gone")));
    }

    [Test]
    public void Judge_IsOutdatedWhenTheSameTextStandsFurtherAwayThanTheWindow()
    {
        Assert.That(BoardThreadPosition.Judge(Thread(3), Content(3 + BoardThreadPosition.MoveWindow + 1)).Kind, Is.EqualTo(BoardPositionKind.Outdated));
    }

    [Test]
    public void Judge_TakesTheNearestOfTwoPlacesTheTextStands()
    {
        List<string> twice = [.. Content(60)];
        twice.InsertRange(10, Picked);

        BoardPosition position = BoardThreadPosition.Judge(Thread(50), twice);

        Assert.That((position.Kind, position.StartLine), Is.EqualTo((BoardPositionKind.Moved, (int?)62)));
    }

    [Test]
    public void Judge_DoesNotJudgeAThreadOnRemovedLines()
    {
        BoardThread removed = Thread(3) with { Side = BoardSide.Old };

        Assert.That(BoardThreadPosition.Judge(removed, Content(3)).Kind, Is.EqualTo(BoardPositionKind.RemovedLines));
    }

    [Test]
    public async Task ViewAsync_FollowsACommittedThreadThroughMovedChangedAndDeletedInARealRepository()
    {
        using BoardRig rig = new();
        string clone = rig.Git.CreateRepo("sample-repo");
        rig.Git.Git(clone, "checkout", "-b", "sample/card");
        ReviewDiffRepo.Write(clone, "src/Loop.cs", "alpha\nbeta\ngamma\ndelta\nepsilon\n");
        rig.Git.Git(clone, "add", "-A");
        rig.Git.Git(clone, "commit", "-m", "Loop");
        DiffRepositoryChanges changes = await rig.Diffs.ChangesAsync(new DiffRepositoryTarget("sample-repo", clone), CancellationToken.None);
        DiffFile file = await rig.Diffs.FileAsync(changes, DiffSet.Committed, changes.Committed.Single(), CancellationToken.None);
        await rig.Service.CreateThreadAsync(BoardRig.Card, clone, "sample/card", file, BoardRig.Lines(file, 3, 4), BoardRig.Ask, CancellationToken.None);

        BoardPosition atFirst = (await rig.ViewAsync(withPositions: true)).Threads.Single().Position!;

        ReviewDiffRepo.Write(clone, "src/Loop.cs", "alpha\nbeta\nnot committed\ngamma\ndelta\nepsilon\n");
        BoardPosition uncommittedEdit = (await rig.ViewAsync(withPositions: true)).Threads.Single().Position!;

        rig.Git.Git(clone, "commit", "-am", "Insert");
        BoardPosition moved = (await rig.ViewAsync(withPositions: true)).Threads.Single().Position!;

        ReviewDiffRepo.Write(clone, "src/Loop.cs", "alpha\nbeta\nnot committed\ngamma, changed\ndelta\nepsilon\n");
        rig.Git.Git(clone, "commit", "-am", "Change");
        BoardPosition changed = (await rig.ViewAsync(withPositions: true)).Threads.Single().Position!;

        rig.Git.Git(clone, "rm", "-q", "src/Loop.cs");
        rig.Git.Git(clone, "commit", "-m", "Delete");
        BoardPosition gone = (await rig.ViewAsync(withPositions: true)).Threads.Single().Position!;

        Assert.Multiple(() =>
        {
            Assert.That(atFirst.Kind, Is.EqualTo(BoardPositionKind.Current));
            Assert.That(uncommittedEdit.Kind, Is.EqualTo(BoardPositionKind.Current), "a committed thread is judged against the head commit, not the worktree");
            Assert.That((moved.Kind, moved.StartLine, moved.EndLine), Is.EqualTo((BoardPositionKind.Moved, (int?)4, (int?)5)));
            Assert.That(changed.Kind, Is.EqualTo(BoardPositionKind.Outdated));
            Assert.That(gone.Kind, Is.EqualTo(BoardPositionKind.FileGone));
        });
    }

    [Test]
    public async Task ViewAsync_JudgesAThreadOnUncommittedChangesAgainstTheWorktreeFile()
    {
        using BoardRig rig = new();
        string clone = rig.Git.CreateRepo("sample-repo");
        ReviewDiffRepo.Write(clone, "notes.txt", "one\ntwo\nthree\n");
        DiffRepositoryChanges changes = await rig.Diffs.ChangesAsync(new DiffRepositoryTarget("sample-repo", clone), CancellationToken.None);
        DiffFile file = await rig.Diffs.FileAsync(changes, DiffSet.Uncommitted, changes.Uncommitted.Single(), CancellationToken.None);
        await rig.Service.CreateThreadAsync(BoardRig.Card, clone, "main", file, BoardRig.Lines(file, 2, 2), BoardRig.Ask, CancellationToken.None);

        BoardPosition atFirst = (await rig.ViewAsync(withPositions: true)).Threads.Single().Position!;
        ReviewDiffRepo.Write(clone, "notes.txt", "zero\none\ntwo\nthree\n");
        BoardPosition moved = (await rig.ViewAsync(withPositions: true)).Threads.Single().Position!;
        ReviewDiffRepo.Write(clone, "notes.txt", "zero\none\ntwo, changed\nthree\n");
        BoardPosition changed = (await rig.ViewAsync(withPositions: true)).Threads.Single().Position!;
        File.Delete(Path.Combine(clone, "notes.txt"));
        BoardPosition gone = (await rig.ViewAsync(withPositions: true)).Threads.Single().Position!;

        Assert.That(new[] { atFirst.Kind, moved.Kind, changed.Kind, gone.Kind }, Is.EqualTo(new[]
        {
            BoardPositionKind.Current, BoardPositionKind.Moved, BoardPositionKind.Outdated, BoardPositionKind.FileGone,
        }));
    }

    private static BoardThread Thread(int startLine) =>
        new("B1", "sample-repo", "worktree", null, "src/Loop.cs", null, DiffSet.Committed, BoardSide.New, startLine, startLine + 1, Pr.Head, null,
        [
            new BoardSnapshotLine(DiffLineKind.Context, startLine - 1, startLine - 1, "before", false),
            new BoardSnapshotLine(DiffLineKind.Added, null, startLine, Picked[0], true),
            new BoardSnapshotLine(DiffLineKind.Added, null, startLine + 1, Picked[1], true),
        ], BoardThreadStatus.Open, Pr.T0, []);

    /// <summary>A file of numbered filler lines with the picked text starting at a line.</summary>
    private static IReadOnlyList<string> Content(int pickedAt)
    {
        List<string> lines = [.. Enumerable.Range(1, pickedAt - 1).Select(number => $"filler {number}")];

        lines.AddRange(Picked);
        lines.AddRange(Enumerable.Range(1, 5).Select(number => $"after {number}"));

        return lines;
    }
}
