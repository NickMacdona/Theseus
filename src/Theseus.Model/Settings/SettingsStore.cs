namespace Theseus.Model.Settings;

/// <summary>
/// The whole-record way into the settings, a facade over the one <see cref="SettingsDocument"/>: new code reads and
/// changes its own <see cref="SettingsSlice{T}"/> instead.
/// </summary>
public sealed class SettingsStore : ISettingsStore
{
    /// <summary>Over the one settings document.</summary>
    public SettingsStore(SettingsDocument document) => Document = document;

    /// <summary>Creates a document of its own over a <c>settings.json</c> file, for a caller that holds no other.</summary>
    public SettingsStore(string path, Persistence.StoreHealth? health = null)
        : this(new SettingsDocument(path, health))
    {
    }

    /// <summary>The document under it.</summary>
    public SettingsDocument Document { get; }

    /// <inheritdoc />
    public TheseusSettings Read() => Document.Current;

    /// <inheritdoc />
    public void Write(TheseusSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Document.Update(_ => settings);
    }

    /// <summary>Changes the settings from what they are now, under the one lock, so no other change is lost.</summary>
    public bool Update(Func<TheseusSettings, TheseusSettings> change) => Document.Update(change);
}
