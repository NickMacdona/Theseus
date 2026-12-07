using Theseus.Infrastructure.Persistence.Method;

namespace Theseus.Tests.Method;

/// <summary>An edit to a method file is seen at once, and a change elsewhere in the folder is not.</summary>
[TestFixture]
public class MethodFolderWatcherTests
{
    private string _folder = null!;
    private MethodFolderWatcher _watcher = null!;
    private SemaphoreSlim _calls = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "theseus-method-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_folder, "method"));
        Directory.CreateDirectory(Path.Combine(_folder, "src"));
        _calls = new SemaphoreSlim(0);
        _watcher = new MethodFolderWatcher(TimeSpan.FromMilliseconds(150));
        _watcher.Changed += (_, _) => _calls.Release();
    }

    [TearDown]
    public void TearDown()
    {
        _watcher.Dispose();
        _calls.Dispose();
        Directory.Delete(_folder, true);
    }

    [Test]
    public void ASavedMethodFile_IsSaidOnce_AfterItsWritesGoQuiet()
    {
        _watcher.Watch(_folder);

        for (int write = 0; write < 3; write++)
        {
            File.WriteAllText(Path.Combine(_folder, "method", "README.md"), "# Kit " + write);
        }

        Assert.Multiple(() =>
        {
            Assert.That(_calls.Wait(TimeSpan.FromSeconds(5)), Is.True);
            Assert.That(_calls.Wait(TimeSpan.FromMilliseconds(600)), Is.False);
        });
    }

    [Test]
    public void AChangeOutsideTheMethod_IsNotSaid()
    {
        _watcher.Watch(_folder);

        File.WriteAllText(Path.Combine(_folder, "src", "Program.cs"), "class");

        Assert.That(_calls.Wait(TimeSpan.FromMilliseconds(800)), Is.False);
    }
}
