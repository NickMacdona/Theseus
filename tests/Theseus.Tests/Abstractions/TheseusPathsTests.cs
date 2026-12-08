using Theseus.Core.Abstractions;

namespace Theseus.Tests.Abstractions;

[TestFixture]
public class TheseusPathsTests
{
    [Test]
    public void FromEnvironment_UsesTheLocalAppDataFolderWhenNoDataVariableIsSet()
    {
        TheseusPaths paths = TheseusPaths.FromEnvironment(_ => null);

        Assert.That(paths.DataDirectory, Is.EqualTo(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Theseus")));
        Assert.That(paths.DataDirectoryOrigin, Is.EqualTo(TheseusPathOrigin.Default));
    }

    [Test]
    public void FromEnvironment_UsesTheProfileClaudeFolderWhenNoClaudeHomeVariableIsSet()
    {
        TheseusPaths paths = TheseusPaths.FromEnvironment(_ => null);

        Assert.That(paths.ClaudeHome, Is.EqualTo(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude")));
        Assert.That(paths.ClaudeHomeOrigin, Is.EqualTo(TheseusPathOrigin.Default));
    }

    [Test]
    public void FromEnvironment_TreatsAnEmptyVariableAsUnset()
    {
        TheseusPaths paths = TheseusPaths.FromEnvironment(_ => string.Empty);

        Assert.That(paths.DataDirectoryOrigin, Is.EqualTo(TheseusPathOrigin.Default));
        Assert.That(paths.ClaudeHomeOrigin, Is.EqualTo(TheseusPathOrigin.Default));
    }

    [Test]
    public void FromEnvironment_TakesBothRootsFromTheirVariables()
    {
        Dictionary<string, string> variables = new()
        {
            [TheseusPaths.DataVariable] = @"D:\fixture\data",
            [TheseusPaths.ClaudeHomeVariable] = @"D:\fixture\claude",
        };

        TheseusPaths paths = TheseusPaths.FromEnvironment(name => variables.GetValueOrDefault(name));

        Assert.That(paths.DataDirectory, Is.EqualTo(@"D:\fixture\data"));
        Assert.That(paths.DataDirectoryOrigin, Is.EqualTo(TheseusPathOrigin.Environment));
        Assert.That(paths.ClaudeHome, Is.EqualTo(@"D:\fixture\claude"));
        Assert.That(paths.ClaudeHomeOrigin, Is.EqualTo(TheseusPathOrigin.Environment));
    }

    [Test]
    public void FromEnvironment_ReadsTheProcessEnvironmentWhenNoLookupIsGiven()
    {
        string? before = Environment.GetEnvironmentVariable(TheseusPaths.ClaudeHomeVariable);

        try
        {
            Environment.SetEnvironmentVariable(TheseusPaths.ClaudeHomeVariable, @"D:\fixture\claude-home");

            Assert.That(TheseusPaths.FromEnvironment().ClaudeHome, Is.EqualTo(@"D:\fixture\claude-home"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TheseusPaths.ClaudeHomeVariable, before);
        }
    }

    [TestCase(TheseusPaths.DataVariable)]
    [TestCase(TheseusPaths.ClaudeHomeVariable)]
    public void FromEnvironment_ThrowsNamingTheVariableWhenItIsNotAFullPath(string variable)
    {
        InvalidOperationException? thrown = Assert.Throws<InvalidOperationException>(
            () => TheseusPaths.FromEnvironment(name => name == variable ? @"relative\folder" : null));

        Assert.That(thrown!.Message, Does.Contain(variable));
    }

    [Test]
    public void FromEnvironment_ThrowsForADriveRelativePath()
    {
        Assert.Throws<InvalidOperationException>(
            () => TheseusPaths.FromEnvironment(name => name == TheseusPaths.DataVariable ? @"D:data" : null));
    }

    [Test]
    public void DerivedFolders_SitUnderTheirRoots()
    {
        TheseusPaths paths = new(@"D:\fixture\data", @"D:\fixture\home\.claude");

        Assert.Multiple(() =>
        {
            Assert.That(paths.SessionsDirectory, Is.EqualTo(@"D:\fixture\home\.claude\sessions"));
            Assert.That(paths.ProjectsDirectory, Is.EqualTo(@"D:\fixture\home\.claude\projects"));
            Assert.That(paths.TasksDirectory, Is.EqualTo(@"D:\fixture\home\.claude\tasks"));
            Assert.That(paths.ClaudeSettingsFile, Is.EqualTo(@"D:\fixture\home\.claude\settings.json"));
            Assert.That(paths.CredentialsFile, Is.EqualTo(@"D:\fixture\home\.claude\.credentials.json"));
            Assert.That(paths.MailboxRoot, Is.EqualTo(@"D:\fixture\data\mailbox"));
            Assert.That(paths.CardsRoot, Is.EqualTo(@"D:\fixture\data\cards"));
            Assert.That(paths.StopRequestsDirectory, Is.EqualTo(@"D:\fixture\data\stop-requests"));
            Assert.That(paths.WorkstreamsDirectory, Is.EqualTo(@"D:\fixture\data\workstreams"));
            Assert.That(paths.SettingsFile, Is.EqualTo(@"D:\fixture\data\settings.json"));
        });
    }

    [Test]
    public void ClaudeConfigFile_SitsBesideTheClaudeHomeRatherThanInsideIt()
    {
        TheseusPaths paths = new(@"D:\fixture\data", @"D:\fixture\home\.claude\");

        Assert.That(paths.ClaudeConfigFile, Is.EqualTo(@"D:\fixture\home\.claude.json"));
    }
}
