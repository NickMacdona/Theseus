namespace Theseus.Model.Projects;

/// <summary>A burst of changes under the projects folder.</summary>
/// <param name="Projects">The home folders' names the changes were in; null when they cannot be told apart.</param>
public sealed record ProjectFolderChange(IReadOnlySet<string>? Projects)
{
    /// <summary>A change anywhere: the whole folder is read again.</summary>
    public static ProjectFolderChange Anywhere { get; } = new((IReadOnlySet<string>?)null);
}
