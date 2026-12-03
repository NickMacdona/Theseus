using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using Theseus.App.ViewModels;
using Theseus.Model.Diagnostics;

namespace Theseus.App.Services;

/// <summary>The standup's actions on this desktop: the clipboard, Save As in the reports folder, a folder and a link.</summary>
public static class StandupDesktop
{
    /// <summary>The actions.</summary>
    public static StandupActions Actions { get; } = new(Copy, Choose, Write, Reveal, Open);

    private static void Copy(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (System.Runtime.InteropServices.ExternalException exception)
        {
            TheseusLog.Warning(exception, "The standup could not be put on the clipboard");
        }
    }

    private static string? Choose(string suggested)
    {
        Directory.CreateDirectory(DayReportFile.Folder);

        SaveFileDialog dialog = new SaveFileDialog
        {
            Title = "Export the morning standup",
            InitialDirectory = DayReportFile.Folder,
            FileName = suggested,
            DefaultExt = ".md",
            Filter = "Markdown (*.md)|*.md|Text (*.txt)|*.txt",
            AddExtension = true,
            OverwritePrompt = true,
        };

        return dialog.ShowDialog(Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive)) == true ? dialog.FileName : null;
    }

    private static void Write(string path, string text)
    {
        File.WriteAllText(path, text);
        TheseusLog.Information("Exported the standup to {Path}", path);
    }

    private static void Reveal(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or IOException)
        {
            TheseusLog.Warning(exception, "The reports folder {Folder} could not be opened", folder);
        }
    }

    private static void Open(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? link) || link.Scheme is not ("http" or "https"))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            TheseusLog.Warning(exception, "Could not open {Url}", url);
        }
    }
}
