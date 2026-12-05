using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Model.Markdown;

namespace Theseus.Infrastructure.Platform.Edge;

/// <summary>
/// The page Edge draws a batch of diagrams in: Theseus's own copy of Mermaid and its drawing script, beside a page that
/// carries the diagrams' text as data and allows no script but those two files and no network at all.
/// </summary>
public sealed class DiagramPage
{
    /// <summary>The Mermaid release Theseus ships.</summary>
    public const string MermaidVersion = "12.4.1";

    private const string Resources = "Theseus.Infrastructure.Diagrams.";
    private static readonly string[] Scripts = ["mermaid.min.js", "draw.js"];
    private readonly string _folder;

    /// <summary>Creates the page's maker over the folder its files are written in.</summary>
    public DiagramPage(string folder) => _folder = folder ?? throw new ArgumentNullException(nameof(folder));

    /// <summary>Writes a page for one batch and returns its path; the scripts are written beside it when missing or changed.</summary>
    public string Write(IReadOnlyList<string> diagrams, DiagramStyle style)
    {
        ArgumentNullException.ThrowIfNull(diagrams);
        ArgumentNullException.ThrowIfNull(style);

        Directory.CreateDirectory(_folder);

        foreach (string script in Scripts)
        {
            WriteScript(script);
        }

        // The default encoder escapes '<', so the diagrams' text can never close the data block it sits in.
        string request = Request(diagrams, style).ToJsonString(new JsonSerializerOptions { WriteIndented = false });
        string page = Resource("page.html").Replace("{{REQUEST}}", request, StringComparison.Ordinal);
        string path = Path.Combine(_folder, $"batch-{Guid.NewGuid():N}.html");
        File.WriteAllText(path, page);

        return path;
    }

    private static JsonObject Request(IReadOnlyList<string> diagrams, DiagramStyle style)
    {
        JsonObject variables = new() { ["fontFamily"] = "Segoe UI, sans-serif" };

        if (style.Theme == DiagramTheme.HighContrast)
        {
            foreach (string name in new[] { "background", "mainBkg", "primaryColor", "secondaryColor", "tertiaryColor", "clusterBkg",
                         "edgeLabelBackground", "actorBkg", "noteBkgColor", "labelBoxBkgColor", "activationBkgColor", "sequenceNumberColor" })
            {
                variables[name] = style.Background;
            }

            foreach (string name in new[] { "primaryTextColor", "secondaryTextColor", "tertiaryTextColor", "textColor", "lineColor",
                         "primaryBorderColor", "secondaryBorderColor", "tertiaryBorderColor", "nodeBorder", "clusterBorder", "actorBorder",
                         "actorTextColor", "actorLineColor", "signalColor", "signalTextColor", "noteTextColor", "noteBorderColor",
                         "labelBoxBorderColor", "labelTextColor", "loopTextColor", "activationBorderColor", "titleColor",
                         "transitionColor", "stateLabelColor" })
            {
                variables[name] = style.Foreground;
            }

            variables["attributeBackgroundColorOdd"] = style.Background;
            variables["attributeBackgroundColorEven"] = style.Background;
            variables["specialStateColor"] = style.Accent;
            variables["darkMode"] = IsDark(style.Background);
        }

        return new JsonObject
        {
            ["theme"] = style.Theme switch
            {
                DiagramTheme.Dark => "dark",
                DiagramTheme.HighContrast => "base",
                _ => "default",
            },
            ["themeVariables"] = variables,
            ["scale"] = Math.Clamp(style.Scale, 0.5, 4),
            ["diagrams"] = new JsonArray([.. diagrams.Select(text => (JsonNode?)JsonValue.Create(text))]),
        };
    }

    private static bool IsDark(string colour) =>
        colour.Length == 7 && int.TryParse(colour.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out int rgb)
        && 0.2126 * (rgb >> 16 & 0xff) + 0.7152 * (rgb >> 8 & 0xff) + 0.0722 * (rgb & 0xff) < 128;

    private void WriteScript(string name)
    {
        using Stream source = Stream(name);
        string path = Path.Combine(_folder, name);

        if (File.Exists(path) && new FileInfo(path).Length == source.Length)
        {
            return;
        }

        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";

        using (FileStream target = File.Create(temporary))
        {
            source.CopyTo(target);
        }

        File.Move(temporary, path, overwrite: true);
    }

    private static string Resource(string name)
    {
        using StreamReader reader = new(Stream(name));

        return reader.ReadToEnd();
    }

    private static Stream Stream(string name) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(Resources + name)
        ?? throw new DiagramDrawingUnavailableException($"Theseus's copy of {name} is missing from this build.");
}
