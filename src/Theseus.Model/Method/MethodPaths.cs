namespace Theseus.Model.Method;

/// <summary>Where the method's parts are, under its folder.</summary>
public sealed class MethodPaths
{
    /// <summary>The README: what the method is, and its rules.</summary>
    public string Readme { get; } = "method/README.md";

    /// <summary>The project format.</summary>
    public string ProjectFormat { get; } = "method/project.md";

    /// <summary>The pipelines' folder.</summary>
    public string Pipelines { get; } = "method/pipelines";

    /// <summary>The templates a new project begins with.</summary>
    public string Starter { get; } = "method/starter";

    /// <summary>The writing skills' folder.</summary>
    public string Skills { get; } = "plugin/skills";

    /// <summary>The hooks file.</summary>
    public string Hooks { get; } = "plugin/hooks/hooks.json";

    /// <summary>Whether a file is a rules file of its own, beside the README and the project format.</summary>
    public bool IsRulesFile(MethodFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        return file.Folder == "method"
               && file.Name.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
               && !string.Equals(file.Path, Readme, StringComparison.OrdinalIgnoreCase)
               && !string.Equals(file.Path, ProjectFormat, StringComparison.OrdinalIgnoreCase);
    }
}
