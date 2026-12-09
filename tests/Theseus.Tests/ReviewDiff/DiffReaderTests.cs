using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Review;
using Theseus.Core.Streams;
using Theseus.Tests.Streams;

namespace Theseus.Tests.ReviewDiff;

/// <summary>Reading a branch's changes in real throwaway repositories, through the real git runner.</summary>
[TestFixture]
public class DiffReaderTests
{
    private const string Branch = "sample/card";

    private GitSandbox _git = null!;
    private string _clone = null!;
    private CardDataStore _data = null!;
    private DiffReader _reader = null!;

    [SetUp]
    public void SetUp()
    {
        _git = new GitSandbox();
        _clone = _git.CreateRepo("sample-repo");
        ReviewDiffRepo.Write(_clone, "src/Kept.cs", "one\ntwo\nthree\n");
        ReviewDiffRepo.Write(_clone, "src/Gone.cs", "going\n");
        ReviewDiffRepo.Write(_clone, "old/Name.cs", string.Concat(Enumerable.Range(1, 20).Select(number => $"line {number}\n")));
        _git.Git(_clone, "add", "-A");
        _git.Git(_clone, "commit", "-m", "Base files");
        _git.Git(_clone, "push", "origin", "main");
        _git.Git(_clone, "checkout", "-b", Branch);
        _data = new CardDataStore(Path.Combine(_git.Root, "cards"));
        _reader = new DiffReader(_git.Runner, _data, ["trunk", "main"], DiffLimits.Default);
    }

    [TearDown]
    public void TearDown() => _git?.Dispose();

    private DiffRepositoryTarget Target => new("sample-repo", _clone);

    [Test]
    public async Task ChangesAsync_ListsCommittedChangesAgainstTheMergeBaseWithStatusAndLineCounts()
    {
        string mergeBase = _git.Head(_clone);
        ReviewDiffRepo.Write(_clone, "src/Kept.cs", "one\ntwo, changed\nthree\nfour\n");
        ReviewDiffRepo.Write(_clone, "src/Added.cs", "new\nfile\n");
        _git.Git(_clone, "rm", "-q", "src/Gone.cs");
        _git.Git(_clone, "mv", "old/Name.cs", "src/Name.cs");
        _git.Git(_clone, "add", "-A");
        _git.Git(_clone, "commit", "-m", "Branch work");

        DiffRepositoryChanges changes = await _reader.ChangesAsync(Target, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(changes.Problem, Is.Null);
            Assert.That((changes.Head, changes.MergeBase, changes.Trunk?.Name, changes.Trunk?.Commit),
                Is.EqualTo((_git.Head(_clone), mergeBase, "main", mergeBase)));
            Assert.That(changes.Committed, Is.EqualTo(new[]
            {
                new DiffFileEntry("src/Added.cs", null, DiffFileStatus.Added, 2, 0, false),
                new DiffFileEntry("src/Gone.cs", null, DiffFileStatus.Deleted, 0, 1, false),
                new DiffFileEntry("src/Kept.cs", null, DiffFileStatus.Modified, 2, 1, false),
                new DiffFileEntry("src/Name.cs", "old/Name.cs", DiffFileStatus.Renamed, 0, 0, false),
            }));
            Assert.That(changes.Uncommitted, Is.Empty);
        });
    }

    [Test]
    public async Task ChangesAsync_ListsWhatIsNotCommittedYetApartFromTheCommits()
    {
        _git.Commit(_clone, "committed.txt", "committed\n");
        ReviewDiffRepo.Write(_clone, "src/Kept.cs", "one\ntwo\nthree\nnot committed\n");
        ReviewDiffRepo.Write(_clone, "src/Untracked.cs", "untracked\n");

        DiffRepositoryChanges changes = await _reader.ChangesAsync(Target, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(changes.Committed.Select(entry => entry.Path), Is.EqualTo(new[] { "committed.txt" }));
            Assert.That(changes.Uncommitted, Is.EqualTo(new[]
            {
                new DiffFileEntry("src/Kept.cs", null, DiffFileStatus.Modified, 1, 0, false),
                new DiffFileEntry("src/Untracked.cs", null, DiffFileStatus.Added, null, null, false, IsUntracked: true),
            }));
        });
    }

    [Test]
    public async Task ChangesAsync_OfABranchWithNoChangesListsNothing()
    {
        DiffRepositoryChanges changes = await _reader.ChangesAsync(Target, CancellationToken.None);

        Assert.That((changes.Problem, changes.Committed.Count, changes.Uncommitted.Count), Is.EqualTo(((string?)null, 0, 0)));
    }

    [Test]
    public async Task ChangesAsync_ReadsTheCommittedListingOnceUntilTheHeadMoves()
    {
        _git.Commit(_clone, "first.txt", "first\n");
        DiffRepositoryChanges first = await _reader.ChangesAsync(Target, CancellationToken.None);
        await _reader.FileAsync(first, DiffSet.Committed, first.Committed[0], CancellationToken.None);
        await _reader.ChangesAsync(Target, CancellationToken.None);
        await _reader.FileAsync(first, DiffSet.Committed, first.Committed[0], CancellationToken.None);
        int readsBefore = _reader.CommittedReads;

        _git.Commit(_clone, "second.txt", "second\n");
        DiffRepositoryChanges moved = await _reader.ChangesAsync(Target, CancellationToken.None);
        await _reader.FileAsync(moved, DiffSet.Committed, moved.Committed[0], CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(readsBefore, Is.EqualTo(2), "one listing and one file, each read once over two askings");
            Assert.That(_reader.CommittedReads, Is.EqualTo(4), "the head moved, so both were read again");
            Assert.That(moved.Committed.Select(entry => entry.Path), Is.EqualTo(new[] { "first.txt", "second.txt" }));
            Assert.That(moved.Head, Is.Not.EqualTo(first.Head));
        });
    }

    [Test]
    public async Task ChangesAsync_SaysWhenNoTrunkExistsAsARemoteTrackingBranch()
    {
        DiffReader reader = new(_git.Runner, _data, ["trunk"], DiffLimits.Default);
        ReviewDiffRepo.Write(_clone, "src/Kept.cs", "changed\n");

        DiffRepositoryChanges changes = await reader.ChangesAsync(Target, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(changes.Problem, Does.StartWith("None of the trunk branches (trunk) exists as a remote-tracking branch here"));
            Assert.That(changes.Uncommitted.Select(entry => entry.Path), Is.EqualTo(new[] { "src/Kept.cs" }));
        });
    }

    [Test]
    public async Task ChangesAsync_OfAWorktreeThatWasNeverMadeSaysSo()
    {
        DiffRepositoryChanges changes = await _reader.ChangesAsync(new DiffRepositoryTarget("other", Path.Combine(_git.Root, "missing")), CancellationToken.None);

        Assert.That(changes.Problem, Does.Contain("has not been made"));
    }

    [Test]
    public async Task FileAsync_ReadsOneCommittedFilesDiffAtTheHeadCommit()
    {
        ReviewDiffRepo.Write(_clone, "src/Kept.cs", "one\ntwo, changed\nthree\n");
        _git.Git(_clone, "commit", "-am", "Change");
        DiffRepositoryChanges changes = await _reader.ChangesAsync(Target, CancellationToken.None);

        DiffFile file = await _reader.FileAsync(changes, DiffSet.Committed, changes.Committed.Single(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((file.Commit, file.ContentHash, file.NotExpanded), Is.EqualTo((_git.Head(_clone), (string?)null, (string?)null)));
            Assert.That(file.Body.Hunks.Single().Lines, Is.EqualTo(new[]
            {
                new DiffLine(DiffLineKind.Context, 1, 1, "one"),
                new DiffLine(DiffLineKind.Removed, 2, null, "two"),
                new DiffLine(DiffLineKind.Added, null, 2, "two, changed"),
                new DiffLine(DiffLineKind.Context, 3, 3, "three"),
            }));
        });
    }

    [Test]
    public async Task FileAsync_OfARenamedFileShowsOnlyWhatChangedInIt()
    {
        _git.Git(_clone, "mv", "old/Name.cs", "src/Name.cs");
        File.AppendAllText(Path.Combine(_clone, "src", "Name.cs"), "line 21\n");
        _git.Git(_clone, "add", "-A");
        _git.Git(_clone, "commit", "-m", "Rename");
        DiffRepositoryChanges changes = await _reader.ChangesAsync(Target, CancellationToken.None);
        DiffFileEntry entry = changes.Committed.Single();

        DiffFile file = await _reader.FileAsync(changes, DiffSet.Committed, entry, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((entry.Path, entry.OldPath, entry.Status), Is.EqualTo(("src/Name.cs", "old/Name.cs", DiffFileStatus.Renamed)));
            Assert.That(file.Body.Hunks.SelectMany(hunk => hunk.Lines).Where(line => line.Kind != DiffLineKind.Context),
                Is.EqualTo(new[] { new DiffLine(DiffLineKind.Added, null, 21, "line 21") }));
        });
    }

    [Test]
    public async Task FileAsync_OfUncommittedChangesCarriesTheFilesContentHashAndNoCommit()
    {
        ReviewDiffRepo.Write(_clone, "src/Kept.cs", "one\ntwo\nthree\nfour\n");
        ReviewDiffRepo.Write(_clone, "src/Untracked.cs", "alpha\nbeta\n");
        DiffRepositoryChanges changes = await _reader.ChangesAsync(Target, CancellationToken.None);

        DiffFile tracked = await _reader.FileAsync(changes, DiffSet.Uncommitted, changes.Uncommitted[0], CancellationToken.None);
        DiffFile untracked = await _reader.FileAsync(changes, DiffSet.Uncommitted, changes.Uncommitted[1], CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((tracked.Commit, tracked.ContentHash?.Length), Is.EqualTo(((string?)null, (int?)64)));
            Assert.That(tracked.Body.Hunks.Single().Lines[^1], Is.EqualTo(new DiffLine(DiffLineKind.Added, null, 4, "four")));
            Assert.That(untracked.Body.Hunks.Single().Lines, Is.EqualTo(new[]
            {
                new DiffLine(DiffLineKind.Added, null, 1, "alpha"),
                new DiffLine(DiffLineKind.Added, null, 2, "beta"),
            }));
        });
    }

    [Test]
    public async Task FileAsync_ListsAFileOverTheSizeLimitWithoutReadingItsDiff()
    {
        DiffReader reader = new(_git.Runner, _data, ["main"], new DiffLimits(MaxFileBytes: 64, MaxRenderedLines: 100));
        _git.Commit(_clone, "big.txt", new string('x', 65) + "\n");
        DiffRepositoryChanges changes = await reader.ChangesAsync(Target, CancellationToken.None);

        DiffFile file = await reader.FileAsync(changes, DiffSet.Committed, changes.Committed.Single(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(file.NotExpanded, Is.EqualTo("The file is 66 bytes, over the limit of 64 bytes set as diffMaxFileBytes: its diff is not read."));
            Assert.That(file.Body.Hunks, Is.Empty);
        });
    }

    [Test]
    public async Task FileAsync_ListsABinaryFileWithoutItsContent()
    {
        File.WriteAllBytes(Path.Combine(_clone, "image.bin"), [1, 0, 2, 0, 3, 0, 255, 254]);
        _git.Git(_clone, "add", "-A");
        _git.Git(_clone, "commit", "-m", "Binary");
        DiffRepositoryChanges changes = await _reader.ChangesAsync(Target, CancellationToken.None);
        DiffFileEntry entry = changes.Committed.Single();

        DiffFile file = await _reader.FileAsync(changes, DiffSet.Committed, entry, CancellationToken.None);

        Assert.That((entry.IsBinary, entry.Added, file.NotExpanded), Is.EqualTo((true, (int?)null, "A binary file: its content is not shown.")));
    }

    [Test]
    public async Task FileAsync_CapsWhatIsKeptOfALongDiffAndSaysHowLongItIs()
    {
        DiffReader reader = new(_git.Runner, _data, ["main"], new DiffLimits(DiffLimits.DefaultMaxFileBytes, MaxRenderedLines: 50));
        _git.Commit(_clone, "long.txt", string.Concat(Enumerable.Range(1, 300).Select(number => $"line {number}\n")));
        DiffRepositoryChanges changes = await reader.ChangesAsync(Target, CancellationToken.None);

        DiffFile file = await reader.FileAsync(changes, DiffSet.Committed, changes.Committed.Single(), CancellationToken.None);

        Assert.That((file.Body.KeptLines, file.Body.TotalLines, file.Body.IsCapped), Is.EqualTo((50, 300, true)));
    }

    [Test]
    public async Task TargetAsync_OfACardWithAStreamIsItsBranchAndWorktrees()
    {
        await _data.WriteAsync("card-one", CardStream.Section, new CardStream(Branch, [new StreamRepo("sample-repo", null, _clone)]), CancellationToken.None);

        DiffTarget target = await _reader.TargetAsync(Card("card-one", _git.Root), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((target.HasStream, target.Branch, target.CanDiff), Is.EqualTo((true, Branch, true)));
            Assert.That(target.Repositories, Is.EqualTo(new[] { new DiffRepositoryTarget("sample-repo", _clone) }));
        });
    }

    [Test]
    public async Task TargetAsync_OfACardWithNoStreamIsTheRepositoryItsWorkingDirectoryIsInside()
    {
        DiffTarget target = await _reader.TargetAsync(Card("card-two", Path.Combine(_clone, "src")), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((target.HasStream, target.Branch, target.CanDiff), Is.EqualTo((false, Branch, true)));
            Assert.That(target.Repositories.Single().Name, Is.EqualTo("sample-repo"));
            Assert.That(StreamPaths.Same(target.Repositories.Single().Worktree, _clone), Is.True);
        });
    }

    [Test]
    public async Task TargetAsync_OfACardWithNoStreamOutsideAnyRepositorySaysThereIsNothingToDiff()
    {
        DiffTarget target = await _reader.TargetAsync(Card("card-three", _git.Root), CancellationToken.None);

        Assert.That((target.CanDiff, target.Nothing),
            Is.EqualTo((false, "This card has no stream, and its working directory is not inside a git repository.")));
    }

    private static Workstream Card(string key, string workingDirectory) =>
        new(key, key, "#208DD7", false, workingDirectory, [], "Carry on.", 0, "Doing", false, false, false, null, [], null, DateTimeOffset.UnixEpoch);
}
