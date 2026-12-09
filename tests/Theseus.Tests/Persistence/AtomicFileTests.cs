using System.Runtime.InteropServices;
using Theseus.Core.Persistence;

namespace Theseus.Tests.Persistence;

[TestFixture]
public class AtomicFileTests
{
    private const uint LoadAsImageResource = 0x20;

    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-atomic-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void WriteAllText_ReplacesAFileHeldInAWayNoShareModeShows()
    {
        // A mapped image holds the file as an anti-virus or endpoint filter's handle does: it opens
        // with no sharing at all, yet every replace of it is refused while it is mapped.
        string path = Path.Combine(_directory, "sample.json");
        File.Copy(typeof(AtomicFile).Assembly.Location, path);
        IntPtr image = LoadLibraryExW(path, IntPtr.Zero, LoadAsImageResource);
        Assert.That(image, Is.Not.EqualTo(IntPtr.Zero), "the file could not be mapped");

        try
        {
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
            }

            AtomicFile.WriteAllText(path, "{\"value\":2}");

            Assert.That(AtomicFile.ReadAllText(path), Is.EqualTo("{\"value\":2}"));
            Assert.That(Directory.GetFiles(_directory, "*.tmp"), Is.Empty);
        }
        finally
        {
            FreeLibrary(image);
        }
    }

    [Test]
    public void WriteAllText_ReplacesAFileReplacedOverAndOverByWritersInParallel()
    {
        string path = Path.Combine(_directory, "sample.json");

        Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 8 },
            index => AtomicFile.WriteAllText(path, $"{{\"value\":{index},\"padding\":\"{new string('x', 4000 + index)}\"}}"));

        string text = AtomicFile.ReadAllText(path);
        int value = System.Text.Json.JsonDocument.Parse(text).RootElement.GetProperty("value").GetInt32();

        Assert.That(text, Does.Contain(new string('x', 4000 + value) + "\""), "the file holds one writer's whole value");
        Assert.That(Directory.GetFiles(_directory).Select(Path.GetFileName), Is.EqualTo(new[] { "sample.json" }));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern IntPtr LoadLibraryExW(string fileName, IntPtr file, uint flags);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeLibrary(IntPtr module);
}
