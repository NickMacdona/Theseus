using System.Reflection;

namespace Theseus.Model.Projects;

/// <summary>The method's coding rules, method/coding-rules.md, as this build ships them.</summary>
public sealed class CodingRules
{
    private const string Resource = "Theseus.Model.Method.coding-rules.md";

    /// <summary>The rules' text, with this platform's line endings.</summary>
    public string Text
    {
        get
        {
            using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource)
                               ?? throw new InvalidOperationException($"The method's {Resource} is not in this build");
            using StreamReader reader = new StreamReader(stream);

            return reader.ReadToEnd().ReplaceLineEndings().Trim();
        }
    }
}
