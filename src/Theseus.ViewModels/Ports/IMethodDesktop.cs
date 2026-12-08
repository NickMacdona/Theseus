namespace Theseus.ViewModels.Ports;

/// <summary>What the Method window asks of the desktop: to open a file or folder, and to choose a folder.</summary>
public interface IMethodDesktop
{
    /// <summary>Opens a file in its editor, or a folder in Explorer.</summary>
    void Open(string path);

    /// <summary>Asks the user for a folder, starting at <paramref name="current"/>; null when they cancel.</summary>
    string? ChooseFolder(string title, string current);
}
