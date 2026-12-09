using System.Windows.Input;

namespace Theseus.App.Features.Inbox;

/// <summary>A command whose work is asynchronous and whose enabled state its owner raises explicitly.</summary>
public sealed class InboxCommand : ICommand
{
    private readonly Func<object?, Task> _execute;
    private readonly Func<object?, bool> _canExecute;

    public InboxCommand(Func<object?, Task> execute, Func<object?, bool> canExecute)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute(parameter);

    public void Execute(object? parameter) => _ = ExecuteAsync(parameter);

    /// <summary>Runs the work if it may run now. Failures are the work's own to show; it must not throw.</summary>
    public Task ExecuteAsync(object? parameter) => CanExecute(parameter) ? _execute(parameter) : Task.CompletedTask;

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
