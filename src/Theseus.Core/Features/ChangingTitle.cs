using System.ComponentModel;

namespace Theseus.Core.Features;

/// <summary>
/// A panel's or drawer section's title when it changes while the board runs (a count, the name of
/// what is on show). Give it to the registration in place of fixed text and set <see cref="Text"/>
/// on the UI thread; the tab or heading follows.
/// </summary>
public sealed class ChangingTitle : INotifyPropertyChanged
{
    private string _text;

    public ChangingTitle(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        _text = text;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <exception cref="ArgumentException">Set to nothing: a tab with no title cannot be picked.</exception>
    public string Text
    {
        get => _text;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);

            if (_text == value)
            {
                return;
            }

            _text = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
        }
    }
}
