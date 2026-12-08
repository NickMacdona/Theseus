namespace Theseus.Model.Method;

/// <summary>A file of the method as it was read.</summary>
/// <param name="Path">Its path under the method folder, with forward slashes, such as <c>method/pipelines/bug.yaml</c>.</param>
/// <param name="Text">Its text.</param>
public sealed record MethodFile(string Path, string Text)
{
    /// <summary>Its name without the folders.</summary>
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];

    /// <summary>The folder it is in, with forward slashes, empty at the top.</summary>
    public string Folder => Path.Contains('/', StringComparison.Ordinal) ? Path[..Path.LastIndexOf('/')] : string.Empty;
}
