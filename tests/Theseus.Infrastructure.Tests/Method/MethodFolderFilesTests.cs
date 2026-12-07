using Theseus.Infrastructure.Persistence.Method;
using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>A method folder's files, as the screen reads them.</summary>
[TestFixture]
public class MethodFolderFilesTests
{
    private string _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "theseus-method-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    [Test]
    public void TheMethodsFiles_AreRead_WithPathsUnderTheFolder_AndNothingElse()
    {
        Write("method/README.md", "# Kit");
        Write("method/pipelines/feature.yaml", "name: feature");
        Write("method/notes.txt", "not the method");
        Write("plugin/skills/spec/SKILL.md", "---\nname: spec\n---");
        Write("plugin/hooks/hooks.json", "{}");
        Write("plugin/scripts/check.js", "//");
        Write("src/Program.cs", "class");

        IReadOnlyList<MethodFile> files = new MethodFolderFiles().Read(_folder);

        Assert.That(files.Select(file => file.Path), Is.EqualTo(new[]
        {
            "method/pipelines/feature.yaml", "method/README.md", "plugin/hooks/hooks.json", "plugin/skills/spec/SKILL.md",
        }));
    }

    [Test]
    public void AFolderThatIsNotThere_HasNoFiles()
    {
        Assert.That(new MethodFolderFiles().Read(Path.Combine(_folder, "gone")), Is.Empty);
    }

    private void Write(string path, string text)
    {
        string full = Path.Combine(_folder, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
}
