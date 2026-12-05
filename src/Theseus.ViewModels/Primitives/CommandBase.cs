using System.ComponentModel;
using System.Windows.Input;

namespace Theseus.ViewModels.Primitives;

/// <summary>
/// What every command shares: it says when its answer to <see cref="ICommand.CanExecute"/> may have changed by itself,
/// with no WPF requery, so a view model needs no window to be tested and a button is not re-asked on every key press
/// and mouse move. It re-asks when the view model that owns it reports a change, which is when its
/// inputs can have moved, and when told to by <see cref="RaiseCanExecuteChanged"/>.
/// </summary>
public abstract class CommandBase : ICommand
{
    private readonly SynchronizationContext? _thread;
    private int _postPending;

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
            owner.PropertyChanged += new OwnerListener(owner, this).OnChanged;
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
        else if (CanExecuteChanged is not null && Interlocked.Exchange(ref _postPending, 1) == 0)
        {
            _thread.Post(_ =>
            {
                Volatile.Write(ref _postPending, 0);
                CanExecuteChanged?.Invoke(this, EventArgs.Empty);
            }, null);
        }
    }

    // Holds its command weakly: a view model outlives the commands made for it on every refresh, and a strong handler
    // kept each one, with everything its delegates captured, for the life of the view model.
    private sealed class OwnerListener
    {
        private readonly WeakReference<CommandBase> _command;
        private readonly INotifyPropertyChanged _owner;

        public OwnerListener(INotifyPropertyChanged owner, CommandBase command)
        {
            _owner = owner;
            _command = new WeakReference<CommandBase>(command);
        }

        public void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_command.TryGetTarget(out CommandBase? command))
            {
                command.RaiseCanExecuteChanged();
            }
            else
            {
                _owner.PropertyChanged -= OnChanged;
            }
        }
    }
}
