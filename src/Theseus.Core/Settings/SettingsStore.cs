using System.Text.Json;
using Theseus.Core.Persistence;

namespace Theseus.Core.Settings;

/// <summary>
/// A settings file that can always be read. A file that is there but cannot be read leaves the defaults in force in memory
/// and is never written over, because there is no board at all until this succeeds (Nigel, 2026-12-01).
/// </summary>
public sealed class SettingsStore : ISettingsStore
{
    private readonly GuardedFile _file;

    /// <summary>Creates a store over a <c>settings.json</c> file.</summary>
    public SettingsStore(string path, StoreHealth? health = null) =>
        _file = new GuardedFile(path, "your preferences", StoreFailureMode.Defaults, health);

    /// <summary>The store's file, with the owner's ways out when it cannot be read.</summary>
    public GuardedFile File => _file;

    /// <inheritdoc />
    public TheseusSettings Read() =>
        _file.Open(text => JsonSerializer.Deserialize<TheseusSettings>(LimitUpgrade.Apply(text), TheseusJson.Readable)) is { } settings
            ? Complete(settings)
            : TheseusSettings.Default;

    /// <inheritdoc />
    public void Write(TheseusSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _file.Write(JsonSerializer.Serialize(settings, TheseusJson.Readable));
    }

    private static TheseusSettings Complete(TheseusSettings settings) => settings with
    {
        PlanDirectory = Fallback(settings.PlanDirectory, TheseusSettings.Default.PlanDirectory),
        TerminalWindowName = Fallback(settings.TerminalWindowName, TheseusSettings.Default.TerminalWindowName),
        TerminalExecutablePath = settings.TerminalExecutablePath ?? string.Empty,
        ClaudeExecutablePath = settings.ClaudeExecutablePath ?? string.Empty,
        JiraBaseUrl = settings.JiraBaseUrl ?? string.Empty,
        SessionPreamble = settings.SessionPreamble ?? string.Empty,
        ContinuePrompt = settings.ContinuePrompt ?? string.Empty,
        StopPrompt = settings.StopPrompt ?? string.Empty,
        IdentityPrompt = settings.IdentityPrompt ?? string.Empty,
        BriefFolderName = Fallback(settings.BriefFolderName, Links.BriefFolder.DefaultName),
        Lanes = Domain.BoardLanes.Sanitise(settings.Lanes),
    };

    private static string Fallback(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value;
}
