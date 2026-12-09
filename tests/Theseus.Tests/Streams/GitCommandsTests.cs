using System.Reflection;
using Theseus.Core.Streams;

namespace Theseus.Tests.Streams;

[TestFixture]
public class GitCommandsTests
{
    private static readonly string SamplePath = Path.Combine(Path.GetTempPath(), "sample-worktrees", "sample-card", "sample-repo");

    [Test]
    public void EveryCommand_CarriesNoDestructiveArgument()
    {
        IReadOnlyList<IReadOnlyList<string>> commands = AllCommands();

        Assert.That(commands, Has.Count.GreaterThanOrEqualTo(29), "every member was invoked");

        foreach (IReadOnlyList<string> arguments in commands)
        {
            string line = string.Join(' ', arguments);

            Assert.That(arguments, Has.None.EqualTo("--force").And.None.EqualTo("-f").And.None.EqualTo("-D")
                .And.None.EqualTo("-B").And.None.EqualTo("reset").And.None.EqualTo("push").And.None.EqualTo("clean")
                .And.None.EqualTo("--hard").And.None.EqualTo("--delete").And.None.EqualTo("-d"), line);
            Assert.That(line, Does.Not.Contain("branch -d").And.Not.Contain("branch -D").And.Not.Contain("prune"), line);
        }
    }

    [Test]
    public void EveryCommand_ThatReadsACardsChangesStartsWithAVerbThatOnlyReads()
    {
        string[] readers =
        [
            nameof(GitCommands.WorkTreeRoot), nameof(GitCommands.HeadCommit), nameof(GitCommands.RemoteBranchCommit),
            nameof(GitCommands.MergeBase), nameof(GitCommands.CommitDate), nameof(GitCommands.ChangedFiles),
            nameof(GitCommands.ChangedLineCounts), nameof(GitCommands.UncommittedFiles), nameof(GitCommands.UncommittedLineCounts),
            nameof(GitCommands.UntrackedFiles), nameof(GitCommands.FileDiff), nameof(GitCommands.UncommittedFileDiff),
            nameof(GitCommands.FileSize), nameof(GitCommands.FileContent),
        ];

        foreach (string reader in readers)
        {
            IReadOnlyList<string> arguments = Invoke(typeof(GitCommands).GetMethod(reader)!);

            Assert.That(arguments[0], Is.AnyOf("rev-parse", "merge-base", "log", "diff", "ls-files", "cat-file"), reader);
            Assert.That(arguments, Has.None.StartsWith("--output").And.None.EqualTo("-o").And.None.EqualTo("--ext-diff")
                .And.None.EqualTo("--textconv").And.None.EqualTo("-w").And.None.EqualTo("--batch"), reader);

            if (arguments[0] == "diff")
            {
                Assert.That(arguments, Does.Contain("--no-ext-diff").And.Contain("--no-textconv"),
                    $"{reader} must start no program the repository names");
            }
        }
    }

    [Test]
    public void FileDiff_NamesBothPathsOfARenameAfterTheSeparator()
    {
        Assert.That(GitCommands.FileDiff("1111111", "2222222", "new/Name.cs", "old/Name.cs"), Is.EqualTo(new[]
        {
            "diff", "--no-ext-diff", "--no-textconv", "--no-color", "-M", "-U3", "1111111", "2222222", "--", "new/Name.cs", "old/Name.cs",
        }));
    }

    [Test]
    public void FileDiff_RefusesACommitThatGitWouldReadAsAnOption()
    {
        Assert.Throws<ArgumentException>(() => GitCommands.FileDiff("--output=sample", "2222222", "File.cs", null));
    }

    [Test]
    public void FileContent_ReadsOneBlobOfOneCommit()
    {
        Assert.That(GitCommands.FileContent("2222222", "src/File.cs"), Is.EqualTo(new[] { "cat-file", "blob", "2222222:src/File.cs" }));
    }

    [Test]
    public void EveryCommand_IsOneTheRunnerPrefixesWithItsRepository()
    {
        Assert.That(AllCommands(), Has.None.Matches<IReadOnlyList<string>>(arguments => arguments.Contains("-C")),
            "the runner adds -C <repository> itself; a command naming another repository could act outside it");
    }

    [Test]
    public void AddWorktreeOnBranch_RefusesABranchThatGitWouldReadAsAnOption()
    {
        Assert.Throws<ArgumentException>(() => GitCommands.AddWorktreeOnBranch(SamplePath, "--force"));
    }

    [Test]
    public void RemoveWorktree_RefusesAPathThatIsNotFull()
    {
        Assert.Throws<ArgumentException>(() => GitCommands.RemoveWorktree("-f"));
    }

    [Test]
    public void RemoveWorktree_IsThePlainRemove()
    {
        Assert.That(GitCommands.RemoveWorktree(SamplePath), Is.EqualTo(new[] { "worktree", "remove", "--", SamplePath }));
    }

    [Test]
    public void FetchBranch_FetchesOneBranchOfOrigin()
    {
        Assert.That(GitCommands.FetchBranch("main"), Is.EqualTo(new[] { "fetch", "--no-tags", "origin", "main" }));
    }

    [Test]
    public void ParseWorktrees_ReadsEachEntrysPathAndBranch()
    {
        string main = Path.Combine(Path.GetTempPath(), "sample-clone");
        string porcelain = $"worktree {main.Replace('\\', '/')}\nHEAD 1111\nbranch refs/heads/main\n\n"
                           + $"worktree {SamplePath.Replace('\\', '/')}\nHEAD 2222\nbranch refs/heads/sample/branch\n\n"
                           + $"worktree {SamplePath.Replace('\\', '/')}-detached\nHEAD 3333\ndetached\n\n";

        IReadOnlyList<WorktreeEntry> entries = GitRunner.ParseWorktrees(porcelain);

        Assert.That(entries, Is.EqualTo(new[]
        {
            new WorktreeEntry(Path.GetFullPath(main), "main", false) { IsMain = true },
            new WorktreeEntry(SamplePath, "sample/branch", false),
            new WorktreeEntry(SamplePath + "-detached", null, false),
        }));
    }

    private static IReadOnlyList<IReadOnlyList<string>> AllCommands()
    {
        List<IReadOnlyList<string>> commands = [];

        foreach (MethodInfo method in typeof(GitCommands).GetMethods(BindingFlags.Public | BindingFlags.Static))
        {
            Assert.That(method.ReturnType, Is.EqualTo(typeof(IReadOnlyList<string>)), $"{method.Name} builds an argument list");

            commands.Add(Invoke(method));
        }

        return commands;
    }

    private static IReadOnlyList<string> Invoke(MethodInfo method)
    {
        object[] arguments = [.. method.GetParameters().Select(parameter => (object)(parameter.Name == "path" ? SamplePath : "sample-name"))];

        return (IReadOnlyList<string>)method.Invoke(null, arguments)!;
    }
}
