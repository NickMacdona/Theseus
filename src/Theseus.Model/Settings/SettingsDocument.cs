using System.Text.Json;
using Theseus.Model.Persistence;

namespace Theseus.Model.Settings;

/// <summary>
/// The one settings document: <c>settings.json</c>, parsed once per process and authoritative in memory from then on.
/// Every change goes through <see cref="Update"/> under one lock, so two changes made at once both land. A file that is
/// there but cannot be read leaves the defaults in force in memory and is never written over.
/// </summary>
public sealed class SettingsDocument
{
    private readonly JsonDocumentStore<TheseusSettings> _store;
    private readonly Lock _gate = new();
    private TheseusSettings? _current;
    private int _parses;

    /// <summary>Creates the document over a <c>settings.json</c> file, read when first asked.</summary>
    public SettingsDocument(string path, StoreHealth? health = null) =>
        _store = new JsonDocumentStore<TheseusSettings>(path, "your preferences", StoreFailureMode.Defaults, health, parse: Parse);

    /// <summary>Raised after a change, on the thread that made it.</summary>
    public event EventHandler? Changed;

    /// <summary>How many times the file's text has been parsed, which is once in a process.</summary>
    public int Parses => _parses;

    /// <summary>The settings as they are now.</summary>
    public TheseusSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current ??= _store.Load() is { } read ? Complete(read) : TheseusSettings.Default;
            }
        }
    }

    /// <summary>
    /// Changes the settings: <paramref name="change"/> is given them as they are now, under the one lock, and what it
    /// returns is kept and saved. Whether it was saved; a change that could not be saved is kept in memory, as the board's
    /// notice says.
    /// </summary>
    public bool Update(Func<TheseusSettings, TheseusSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        bool saved;

        lock (_gate)
        {
            TheseusSettings changed = change(Current);

            ArgumentNullException.ThrowIfNull(changed);
            _current = Complete(changed);
            saved = _store.Save(changed);
        }

        Changed?.Invoke(this, EventArgs.Empty);

        return saved;
    }

    private TheseusSettings? Parse(string text)
    {
        Interlocked.Increment(ref _parses);

        return JsonSerializer.Deserialize<TheseusSettings>(LimitUpgrade.Apply(text), TheseusJson.Readable);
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
        Lanes = Domain.BoardAxis.Stages.Sanitise(settings.Lanes),
    };

    private static string Fallback(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value;
}
