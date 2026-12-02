using System.ComponentModel;
using System.Windows.Input;

namespace Theseus.ViewModels.Primitives;

/// <summary>
/// What every command shares: it says when its answer to <see cref="ICommand.CanExecute"/> may have changed by itself,
/// with no WPF requery, so a view model needs no window to be tested and a button is not re-asked on every key press
/// and mouse move (Nigel, 2026-12-01). It re-asks when the view model that owns it reports a change, which is when its
/// inputs can have moved, and when told to by <see cref="RaiseCanExecuteChanged"/>.
/// </summary>
public abstract class CommandBase : ICommand
{
    private readonly SynchronizationContext? _thread;

    /// <summary>
    /// Creates a command that re-asks whenever <paramref name="owner"/> reports a change. A change reported on another
    /// thread is passed to the thread that made the command, because a WPF button told on a worker thread throws.
    /// </summary>
    /// <param name="owner">The view model whose state the command reads, or null when only explicit raises apply.</param>
    protected CommandBase(INotifyPropertyChanged? owner)
    {
        _thread = SynchronizationContext.Current;

        if (owner is not null)
        {
            owner.PropertyChanged += (_, _) => RaiseCanExecuteChanged();
        }
    }

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <inheritdoc />
    public abstract bool CanExecute(object? parameter);

    /// <inheritdoc />
    public abstract void Execute(object? parameter);

    /// <summary>Tells whatever is bound to the command to ask <see cref="CanExecute"/> again.</summary>
    public void RaiseCanExecuteChanged()
    {
        if (_thread is null || SynchronizationContext.Current == _thread)
        {
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            _thread.Post(_ => CanExecuteChanged?.Invoke(this, EventArgs.Empty), null);
        }
    }
}
