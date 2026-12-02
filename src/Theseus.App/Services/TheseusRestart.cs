using System.Diagnostics;
using System.Text;
using Theseus.Model.Diagnostics;

namespace Theseus.App.Services;

/// <summary>
/// Starts Theseus again once this one has exited. Two cannot run at once, so a small PowerShell helper waits for this
/// process to exit and then starts the new one, as the update helper does.
/// </summary>
public sealed class TheseusRestart
{
    private readonly Func<ProcessStartInfo, Process?> _start;

    /// <param name="start">Starts the helper's process; <see cref="Process.Start(ProcessStartInfo)"/> unless a test says otherwise.</param>
    public TheseusRestart(Func<ProcessStartInfo, Process?>? start = null) => _start = start ?? Process.Start;

    /// <summary>Starts the helper; why it could not, or null. The caller closes Theseus straight afterwards only when it started.</summary>
    public string? Start(string relaunchPath, int theseusProcessId)
    {
        ProcessStartInfo startInfo = new()
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-EncodedCommand",
                     Convert.ToBase64String(Encoding.Unicode.GetBytes(Script(relaunchPath, theseusProcessId))) })
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using Process? helper = _start(startInfo);
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            TheseusLog.Warning(exception, "The restart helper could not be started");

            return $"Theseus could not restart itself ({exception.Message}). Close it and open it again.";
        }

        TheseusLog.Information("Restarting Theseus from {Path}", relaunchPath);

        return null;
    }

    /// <summary>The helper script. The path goes in a single-quoted literal, so nothing in it is expanded.</summary>
    public string Script(string relaunchPath, int theseusProcessId) =>
        $"""
        Wait-Process -Id {theseusProcessId} -Timeout 120 -ErrorAction SilentlyContinue
        Start-Process -FilePath '{relaunchPath.Replace("'", "''", StringComparison.Ordinal)}'
        """;
}
