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

        Assert.That(commands, Has.Count.GreaterThanOrEqualTo(15), "every member was invoked");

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

            object[] arguments = [.. method.GetParameters().Select(parameter => (object)(parameter.Name == "path" ? SamplePath : "sample-name"))];
            commands.Add((IReadOnlyList<string>)method.Invoke(null, arguments)!);
        }

        return commands;
    }
}
