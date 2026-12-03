namespace Theseus.App.ViewModels;

/// <summary>The line under the toolbar that names what the window is busy with, while it lasts.</summary>
public sealed class BusyLineViewModel : ObservableObject
{
    private string _text = string.Empty;

    /// <summary>What the window is busy with; empty when nothing.</summary>
    public string Text
    {
        get => _text;
        private set => Set(ref _text, value);
    }

    /// <summary>Shows the window as busy, such as with the wait cursor, until disposed. Set by the app; unset, only the line shows.</summary>
    public Func<IDisposable>? ShowBusy { get; set; }

    /// <summary>Names what the window is busy with until the scope is disposed.</summary>
    public BusyScope Show(string what)
    {
        Text = what;

        return new BusyScope(ShowBusy?.Invoke(), () => Text = string.Empty);
    }
}
