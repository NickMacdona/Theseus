using System.Text.Json;

namespace Theseus.Core.Pack;

/// <summary>
/// Reads and validates the pack at a configured directory. Never throws for a bad pack: every
/// problem found is returned together in <see cref="PackBinding.Invalid"/>.
/// </summary>
public static class PackLoader
{
    public const string ManifestFileName = "pack.json";

    public static PackBinding Load(string? packDirectory)
    {
        if (string.IsNullOrWhiteSpace(packDirectory))
        {
            return PackBinding.None.Instance;
        }

        if (!Path.IsPathFullyQualified(packDirectory))
        {
            return Invalid(packDirectory, $"The pack directory '{packDirectory}' must be an absolute path.");
        }

        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(packDirectory));
        if (!Directory.Exists(root))
        {
            return Invalid(packDirectory, $"The pack directory '{root}' does not exist.");
        }

        string manifestPath = Path.Combine(root, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            return Invalid(packDirectory, $"The pack directory '{root}' has no {ManifestFileName}.");
        }

        string text = File.ReadAllText(manifestPath);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException exception)
        {
            return Invalid(packDirectory, $"{ManifestFileName} is not valid JSON: {exception.Message}");
        }

        using (document)
        {
            PackManifestReader reader = new(root);
            PackManifest? manifest = reader.Read(document.RootElement);

            return manifest is null
                ? new PackBinding.Invalid(packDirectory, reader.Errors)
                : new PackBinding.Loaded(manifest);
        }
    }

    private static PackBinding.Invalid Invalid(string directory, string message) =>
        new(directory, [new PackError("$", message)]);
}
