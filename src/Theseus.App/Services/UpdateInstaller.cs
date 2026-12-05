using System.Diagnostics;
using System.IO;
using System.Text;
using Theseus.Model.Diagnostics;
using Theseus.Model.Updates;

namespace Theseus.App.Services;

/// <summary>
/// Hands a verified installer to msiexec and restarts Theseus afterwards. Theseus cannot do either
/// itself: its own files are what the MSI replaces, and msiexec has to run elevated while Theseus
/// must not - every session it launches would inherit administrator rights. So a small PowerShell
/// helper, running as the owner, waits for Theseus to exit, starts msiexec elevated (Windows asks for
/// permission), waits for it, writes the command and how it ended beside the install log in the logs folder, and starts
/// Theseus again whether or not the install went ahead. The next start reads what it wrote (<see cref="InstallResult"/>).
/// </summary>
public static class UpdateInstaller
{
    /// <summary>
    /// Starts the helper; why it could not, or null. The caller closes Theseus straight afterwards only when it started:
    /// an update that cannot hand over leaves Theseus running and says so.
    /// </summary>
    /// <param name="msiPath">The verified installer.</param>
    /// <param name="relaunchPath">What starts Theseus again afterwards.</param>
    /// <param name="theseusProcessId">This Theseus, which the helper waits to exit.</param>
    /// <param name="logsFolder">Where the install log and the result go: Theseus's logs folder.</param>
    /// <param name="start">Starts the helper's process; <see cref="Process.Start(ProcessStartInfo)"/> unless a test says otherwise.</param>
    public static string? Start(string msiPath, string relaunchPath, int theseusProcessId, string logsFolder,
        Func<ProcessStartInfo, Process?>? start = null)
    {
        string script = Script(msiPath, relaunchPath, theseusProcessId, logsFolder);
        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (string? argument in new[] { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-EncodedCommand",
                     Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using Process? helper = (start ?? Process.Start)(startInfo);
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            TheseusLog.Warning(exception, "The update helper for {Msi} could not be started", msiPath);

            return $"The update's installer could not be started: {exception.Message}";
        }

        TheseusLog.Information("Handed {Msi} to the update helper, which runs msiexec {Arguments}; Theseus restarts from {Path} afterwards",
            msiPath, Arguments(msiPath, InstallLog(msiPath, logsFolder)), relaunchPath);

        return null;
    }

    /// <summary>The helper script. Paths go in single-quoted literals, so nothing in them is expanded.</summary>
    public static string Script(string msiPath, string relaunchPath, int theseusProcessId, string logsFolder)
    {
        string log = InstallLog(msiPath, logsFolder);
        string result = Path.Combine(logsFolder, InstallResult.FileName);

        return $$"""
            Wait-Process -Id {{theseusProcessId}} -Timeout 120 -ErrorAction SilentlyContinue
            $arguments = {{Quote(Arguments(msiPath, log))}}
            $ending = 'not started'
            try {
                $installer = Start-Process -FilePath 'msiexec.exe' -ArgumentList $arguments -Verb RunAs -Wait -PassThru
                $ending = [string]$installer.ExitCode
            } catch {
                $ending = 'cancelled: ' + $_.Exception.Message
            }
            Set-Content -LiteralPath {{Quote(result)}} -Encoding UTF8 -Value @(('msiexec.exe ' + $arguments), $ending, {{Quote(log)}})
            Start-Process -FilePath {{Quote(relaunchPath)}}
            """;
    }

    private static string InstallLog(string msiPath, string logsFolder) =>
        Path.Combine(logsFolder, $"install-{Path.GetFileNameWithoutExtension(msiPath)}.log");

    private static string Arguments(string msiPath, string log) => $"/i \"{msiPath}\" /passive /norestart /l*v \"{log}\"";

    private static string Quote(string text) => "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";
}
