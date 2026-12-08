namespace Theseus.Model.Updates;

/// <summary>
/// What the update helper wrote after msiexec ran: the command it ran, how msiexec ended, and its install log. Read at the
/// next start, so the owner hears of an update that did not install.
/// </summary>
/// <param name="Command">The msiexec command line.</param>
/// <param name="Ending">msiexec's exit code, or why it did not run, as the helper wrote it.</param>
/// <param name="Log">The install log's path.</param>
public sealed record InstallResult(string Command, string Ending, string Log)
{
    /// <summary>The file the helper writes, in the logs folder.</summary>
    public const string FileName = "install-result.txt";

    /// <summary>Whether the update installed: msiexec ended 0, or 3010 or 1641 when Windows needs a restart.</summary>
    public bool Installed => Ending is "0" or "3010" or "1641";

    /// <summary>What to tell the owner when the update did not install, in plain words; null when it did.</summary>
    public string? Failure => Installed
        ? null
        : $"The update did not install: {Meaning}. Theseus is still the version it was. The installer's log is {Log}.";

    private string Meaning => Ending switch
    {
        "1602" or "1223" => "the permission prompt was cancelled",
        "1618" => "another installation was already running",
        "1603" => "Windows Installer stopped with a fatal error (1603)",
        "1638" => "this version of Theseus is already installed",
        _ when Ending.StartsWith("cancelled", StringComparison.OrdinalIgnoreCase) => "the permission prompt was cancelled",
        _ when int.TryParse(Ending, out int code) => $"Windows Installer ended with code {code}",
        _ => $"the installer did not run ({Ending})",
    };
}
