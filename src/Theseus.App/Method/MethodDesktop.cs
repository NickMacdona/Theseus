using System.IO;
using System.Windows;
using Microsoft.Win32;
using Theseus.ViewModels.Ports;

namespace Theseus.App.Method;

/// <summary>The Method window's desktop: files and folders open the way the board opens them.</summary>
/// <param name="open">Opens a file in its editor, or a folder in Explorer.</param>
/// <param name="owner">The window a folder chooser belongs to.</param>
public sealed class MethodDesktop(Action<string> open, Func<Window?> owner) : IMethodDesktop
{
    /// <inheritdoc />
    public void Open(string path) => open(path);

    /// <inheritdoc />
    public string? ChooseFolder(string title, string current)
    {
        OpenFolderDialog dialog = new OpenFolderDialog
        {
            Title = title,
            InitialDirectory = !string.IsNullOrWhiteSpace(current) && Directory.Exists(current)
                ? current
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };

        return owner() is { } window ? (dialog.ShowDialog(window) == true ? dialog.FolderName : null)
            : (dialog.ShowDialog() == true ? dialog.FolderName : null);
    }
}
