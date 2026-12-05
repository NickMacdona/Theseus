using System.ComponentModel;

namespace Theseus.ViewModels.Primitives;

/// <summary>
/// A command that says why it cannot run. Each time it is asked whether it can, the reason is worked out again and
/// <see cref="WhyNot"/> follows, so a disabled menu item or button bound to it explains itself as the state changes.
/// </summary>
public sealed class ReasonedCommand : CommandBase, INotifyPropertyChanged
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, string?> _whyNot;
    private string? _reason;

    /// <summary>Creates a command.</summary>
    /// <param name="execute">What it does.</param>
    /// <param name="whyNot">Why it cannot run just now, or null when it can.</param>
    /// <param name="owner">The view model whose changes may change the answer, or null.</param>
    public ReasonedCommand(Action<object?> execute, Func<object?, string?> whyNot, INotifyPropertyChanged? owner = null)
        : base(owner)
    {
        _execute = execute;
        _whyNot = whyNot;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Why it could not run when last asked, or null when it could.</summary>
    public string? WhyNot
    {
        get => _reason;
        private set
        {
            if (!string.Equals(_reason, value, StringComparison.Ordinal))
            {
                _reason = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(WhyNot)));
            }
        }
    }

    /// <inheritdoc />
    public override bool CanExecute(object? parameter)
    {
        WhyNot = _whyNot(parameter);

        return WhyNot is null;
    }

    /// <inheritdoc />
    public override void Execute(object? parameter) => _execute(parameter);
}
