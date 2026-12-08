using System.Text.Json;
using Theseus.Core.Diagnostics;
using Theseus.Core.Persistence;

namespace Theseus.Core.Settings;

/// <summary>
/// A settings file that can always be read. A corrupted or partial file falls back to the defaults
/// rather than stopping the application, because there is no board at all until this succeeds.
/// </summary>
public sealed class SettingsStore : ISettingsStore
{
    private readonly string _path;
    private readonly TheseusSettings _defaults;

    /// <summary>
    /// Creates a store over a <c>settings.json</c> file. <paramref name="defaultPlanDirectory"/> is
    /// where workstreams are kept until the user points Theseus somewhere of their own.
    /// </summary>
    public SettingsStore(string path, string defaultPlanDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultPlanDirectory);

        _path = path;
        _defaults = TheseusSettings.Default with { PlanDirectory = defaultPlanDirectory };
    }

    /// <summary>What a first run starts from, and what a missing or blank setting falls back to.</summary>
    public TheseusSettings Defaults => _defaults;

    /// <inheritdoc />
    public TheseusSettings Read()
    {
        var text = AtomicFile.TryReadAllText(_path);
        if (string.IsNullOrWhiteSpace(text))
        {
            return _defaults;
        }

        try
        {
            var settings = JsonSerializer.Deserialize<TheseusSettings>(text, TheseusJson.Readable);

            return settings is null ? _defaults : Complete(settings);
        }
        catch (JsonException exception)
        {
            TheseusLog.Error(exception, "Settings at {Path} could not be read, so the defaults are in force", _path);

            return _defaults;
        }
    }

    /// <inheritdoc />
    public void Write(TheseusSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(settings, TheseusJson.Readable));
    }

    private TheseusSettings Complete(TheseusSettings settings) => settings with
    {
        PlanDirectory = Fallback(settings.PlanDirectory, _defaults.PlanDirectory),
        TerminalWindowName = Fallback(settings.TerminalWindowName, _defaults.TerminalWindowName),
        TerminalExecutablePath = settings.TerminalExecutablePath ?? string.Empty,
        ClaudeExecutablePath = settings.ClaudeExecutablePath ?? string.Empty,
        JiraBaseUrl = settings.JiraBaseUrl ?? string.Empty,
        SessionPreamble = settings.SessionPreamble ?? string.Empty,
        ContinuePrompt = settings.ContinuePrompt ?? string.Empty,
        StopPrompt = settings.StopPrompt ?? string.Empty,
        IdentityPrompt = settings.IdentityPrompt ?? string.Empty,
        PackDirectory = settings.PackDirectory?.Trim() ?? string.Empty,
        Lanes = Domain.BoardLanes.Sanitise(settings.Lanes),
    };

    private static string Fallback(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value;
}
