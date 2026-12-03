namespace Theseus.Model.Settings;

/// <summary>
/// One feature's part of the settings, as a view over the one <see cref="SettingsDocument"/>: reading it parses
/// nothing, and changing it changes only its part, under the document's lock, so a feature never writes back another's
/// fields as it read them. The file keeps its shape: each slice is a view in code, not a section on disk.
/// </summary>
/// <typeparam name="T">What the feature keeps.</typeparam>
public sealed class SettingsSlice<T>
{
    private readonly SettingsDocument _document;
    private readonly Func<TheseusSettings, T> _view;
    private readonly Func<TheseusSettings, T, TheseusSettings> _with;

    /// <summary>A slice of the document.</summary>
    /// <param name="document">The one settings document.</param>
    /// <param name="view">Reads the slice from the settings.</param>
    /// <param name="with">Puts a changed slice back into the settings.</param>
    public SettingsSlice(SettingsDocument document, Func<TheseusSettings, T> view, Func<TheseusSettings, T, TheseusSettings> with)
    {
        _document = document;
        _view = view;
        _with = with;
    }

    /// <summary>The slice as it is now.</summary>
    public T Value => _view(_document.Current);

    /// <summary>Changes the slice and nothing else; whether it was saved.</summary>
    public bool Update(Func<T, T> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return _document.Update(settings => _with(settings, change(_view(settings))));
    }
}
