using Theseus.Infrastructure.Persistence.Projects;
using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// An owner's edit is written only when the file still holds the text Theseus read, so it never overwrites a session's
/// change made meanwhile, not even one made while the edit is being worked out.
/// </summary>
[TestFixture]
public class ProjectFileRepositoryEditTests
{
    private TestProjectsFolder _projects = null!;

    [SetUp]
    public void SetUp() => _projects = TestProjectsFolder.Create();

    [TearDown]
    public void TearDown() => _projects.Dispose();

    private ProjectFileReading ReadOne() => new ProjectFileRepository().ReadAll(_projects.Folder).Single();

    [Test]
    public void AnEdit_IsWritten_WhenTheFileIsAsRead()
    {
        string path = _projects.Write("a-project/project.md", TestProjectsFolder.ProjectText("A project", body: TestProjectsFolder.OneObjective()));

        new ProjectFileRepository().Apply(ReadOne(), text => ProjectFileEditor.RenameObjective(text, "0.1", "Renamed"));

        Assert.That(File.ReadAllText(path), Does.Contain("### Objective 0.1: Renamed"));
    }

    [Test]
    public void AnEdit_IsRefused_WhenASessionChangedTheFileSinceItWasRead()
    {
        string path = _projects.Write("a-project/project.md", TestProjectsFolder.ProjectText("A project", body: TestProjectsFolder.OneObjective()));
        ProjectFileReading read = ReadOne();
        File.AppendAllText(path, "A session's line.\n");

        Assert.Throws<ProjectEditRefusedException>(() => new ProjectFileRepository().Apply(read, text => ProjectFileEditor.RenameObjective(text, "0.1", "Renamed")));
        Assert.That(File.ReadAllText(path), Does.EndWith("A session's line.\n"), "the session's change is kept");
    }

    [Test]
    public void AFileWithAByteOrderMark_KeepsIt()
    {
        string path = _projects.Write("a-project/project.md", string.Empty);
        File.WriteAllText(path, TestProjectsFolder.ProjectText("A project", body: TestProjectsFolder.OneObjective()), new System.Text.UTF8Encoding(true));

        new ProjectFileRepository().Apply(ReadOne(), text => ProjectFileEditor.RenameObjective(text, "0.1", "Renamed"));

        Assert.That(File.ReadAllBytes(path).Take(3), Is.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }));
        Assert.That(File.ReadAllText(path), Does.Contain("### Objective 0.1: Renamed"));
    }

    [Test]
    public void AHandEdit_MadeWhileTheEditIsWorkedOut_IsNeverOverwritten()
    {
        string path = _projects.Write("a-project/project.md", TestProjectsFolder.ProjectText("A project", body: TestProjectsFolder.OneObjective()));
        ProjectFileReading read = ReadOne();

        Assert.Throws<ProjectEditRefusedException>(() => new ProjectFileRepository().Apply(read, text =>
        {
            File.AppendAllText(path, "The owner's hand edit.\n");

            return ProjectFileEditor.RenameObjective(text, "0.1", "Renamed");
        }));
        Assert.That(File.ReadAllText(path), Does.EndWith("The owner's hand edit.\n").And.Not.Contain("Renamed"));
    }
}
