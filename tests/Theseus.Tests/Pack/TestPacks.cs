namespace Theseus.Tests.Pack;

/// <summary>
/// The packs under <c>tests/packs</c>, found by walking up from the test assembly to the folder
/// holding the solution, so they are used in place rather than copied to the output.
/// </summary>
internal static class TestPacks
{
    private static readonly Lazy<string> PacksFolder = new(Locate);

    public static string Folder(string name) => Path.Combine(PacksFolder.Value, name);

    private static string Locate()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string candidate = Path.Combine(directory.FullName, "tests", "packs");
            if (File.Exists(Path.Combine(directory.FullName, "Theseus.slnx")) && Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException($"No tests/packs folder above {AppContext.BaseDirectory}.");
    }
}
