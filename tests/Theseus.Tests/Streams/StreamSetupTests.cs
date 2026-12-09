using System.Text.Json.Nodes;
using Theseus.Core.Cards;
using Theseus.Core.Features;
using Theseus.Core.Streams;

namespace Theseus.Tests.Streams;

[TestFixture]
public class StreamSetupTests
{
    private const string SettingsPath = @"C:\sample\data\features\stream.json";

    private static readonly string Existing = Path.Combine(Path.GetTempPath(), "sample-existing");
    private static readonly string Missing = Path.Combine(Path.GetTempPath(), "sample-missing");

    [Test]
    public void Decide_IsInertAndQuietWhenTheFoldersAreNotSetAndSaysWhichFileToCreate()
    {
        StreamSetup setup = StreamSetup.Decide(new StreamSettings(), SettingsPath, _ => true, "git.exe");

        Assert.That(setup, Is.InstanceOf<StreamSetup.Inert>());
        Assert.That(((StreamSetup.Inert)setup).TellOwner, Is.False);
        Assert.That(((StreamSetup.Inert)setup).Reason, Does.Contain(SettingsPath));
    }

    [Test]
    public void Decide_IsInertWhenOnlyOneFolderIsSet()
    {
        StreamSetup setup = StreamSetup.Decide(new StreamSettings { WorktreesDirectory = Existing }, SettingsPath, _ => true, "git.exe");

        Assert.That(setup, Is.InstanceOf<StreamSetup.Inert>());
    }

    [Test]
    public void Decide_IsAnErrorNamingTheFolderWhenASetFolderDoesNotExist()
    {
        StreamSetup setup = StreamSetup.Decide(
            new StreamSettings { WorktreesDirectory = Existing, ClonesDirectory = Missing }, SettingsPath, path => path == Existing, "git.exe");

        Assert.That(setup, Is.InstanceOf<StreamSetup.Invalid>());
        Assert.That(((StreamSetup.Invalid)setup).Problem, Does.Contain(Missing).And.Contain("clonesDirectory").And.Contain(SettingsPath));
    }

    [Test]
    public void Decide_IsAnErrorWhenAFolderIsNotAFullPath()
    {
        StreamSetup setup = StreamSetup.Decide(
            new StreamSettings { WorktreesDirectory = "relative", ClonesDirectory = Existing }, SettingsPath, _ => true, "git.exe");

        Assert.That(setup, Is.InstanceOf<StreamSetup.Invalid>());
    }

    [Test]
    public void Decide_IsInertButTellsTheOwnerWhenGitIsMissing()
    {
        StreamSetup setup = StreamSetup.Decide(
            new StreamSettings { WorktreesDirectory = Existing, ClonesDirectory = Existing }, SettingsPath, _ => true, null);

        Assert.That(setup, Is.InstanceOf<StreamSetup.Inert>());
        Assert.That(((StreamSetup.Inert)setup).TellOwner, Is.True);
        Assert.That(((StreamSetup.Inert)setup).Reason, Does.Contain("git was not found"));
    }

    [Test]
    public void Decide_IsReadyWithTheDefaultTrunksWhenBothFoldersExist()
    {
        StreamSetup setup = StreamSetup.Decide(
            new StreamSettings { WorktreesDirectory = Existing, ClonesDirectory = Missing, BranchPrefix = "sample/" }, SettingsPath, _ => true, "git.exe");

        Assert.That(setup, Is.InstanceOf<StreamSetup.Ready>());
        StreamSetup.Ready ready = (StreamSetup.Ready)setup;
        Assert.That(ready.TrunkNames, Is.EqualTo(new[] { "main", "master", "trunk" }));
        Assert.That(ready.BranchPrefix, Is.EqualTo("sample/"));
    }

    [Test]
    public void FeatureSettings_ReadsTheStreamFileByItsCamelCaseNames()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"theseus-stream-settings-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        try
        {
            FeatureSettings settings = new(directory);
            File.WriteAllText(settings.PathFor(StreamSettings.FeatureName), """
                {"worktreesDirectory":"C:\\work","clonesDirectory":"C:\\src","branchPrefix":"sample/","trunkNames":["develop"]}
                """);

            StreamSettings read = settings.Read<StreamSettings>(StreamSettings.FeatureName);

            Assert.That((read.WorktreesDirectory, read.ClonesDirectory, read.BranchPrefix), Is.EqualTo((@"C:\work", @"C:\src", "sample/")));
            Assert.That(read.TrunkNames, Is.EqualTo(new[] { "develop" }));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

[TestFixture]
public class CardStreamTests
{
    private string _root = string.Empty;

    [SetUp]
    public void SetUp() => _root = Path.Combine(Path.GetTempPath(), $"theseus-stream-shape-{Guid.NewGuid():N}");

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public async Task Section_IsStoredInTheShapeAnotherFeatureReads()
    {
        CardDataStore store = new(_root);
        CardStream stream = new("sample/card", [
            new StreamRepo("sample-repo", "https://example.invalid/sample-repo.git", @"C:\work\sample-card\sample-repo"),
            new StreamRepo("local-repo", null, @"C:\work\sample-card\local-repo"),
        ]);

        await store.WriteAsync("sample-card", "stream", stream, CancellationToken.None);

        JsonObject value = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(_root, "sample-card", "stream.json")))!["value"]!.AsObject();
        JsonArray repos = value["repos"]!.AsArray();

        Assert.Multiple(() =>
        {
            Assert.That(CardStream.Section, Is.EqualTo("stream"));
            Assert.That((string?)value["branch"], Is.EqualTo("sample/card"));
            Assert.That(value.Select(property => property.Key), Is.SupersetOf(new[] { "branch", "repos" }));
            Assert.That(repos[0]!.AsObject().Select(property => property.Key), Is.EqualTo(new[] { "name", "remoteUrl", "worktree" }));
            Assert.That((string?)repos[0]!["name"], Is.EqualTo("sample-repo"));
            Assert.That((string?)repos[0]!["remoteUrl"], Is.EqualTo("https://example.invalid/sample-repo.git"));
            Assert.That((string?)repos[0]!["worktree"], Is.EqualTo(@"C:\work\sample-card\sample-repo"));
            Assert.That(repos[1]!.AsObject().ContainsKey("remoteUrl"), Is.True, "a clone with no origin says null, not nothing");
            Assert.That(repos[1]!["remoteUrl"], Is.Null);
        });
    }

    [Test]
    public async Task Section_IsReadFromTheAgreedShapeWrittenByHand()
    {
        Directory.CreateDirectory(Path.Combine(_root, "sample-card"));
        await File.WriteAllTextAsync(Path.Combine(_root, "sample-card", "stream.json"), """
            {"schemaVersion":1,"value":{"branch":"sample/card","repos":[{"name":"sample-repo","remoteUrl":null,"worktree":"C:\\work\\sample-card\\sample-repo"}]}}
            """);

        CardStream? read = await new CardDataStore(_root).ReadAsync<CardStream>("sample-card", "stream", CancellationToken.None);

        Assert.That(read!.Branch, Is.EqualTo("sample/card"));
        Assert.That(read.Repos, Is.EqualTo(new[] { new StreamRepo("sample-repo", null, @"C:\work\sample-card\sample-repo") }));
        Assert.That(read.WorkingDirectory, Is.Null);
    }
}
