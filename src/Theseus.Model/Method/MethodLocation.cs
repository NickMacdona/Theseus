namespace Theseus.Model.Method;

/// <summary>Where the method is read from.</summary>
/// <param name="Folder">The folder holding <c>method/</c> and <c>plugin/</c>.</param>
/// <param name="IsInstalledCopy">Whether it is the installed plugin's copy, which the plugin's updates replace.</param>
public sealed record MethodLocation(string Folder, bool IsInstalledCopy)
{
    /// <summary>What the window's top line says of it.</summary>
    public string Said => IsInstalledCopy
        ? $"{Folder} (the installed plugin's copy: edits here are replaced when the plugin updates)"
        : Folder;
}
