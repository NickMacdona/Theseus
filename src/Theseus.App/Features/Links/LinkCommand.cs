using System.Windows.Input;

namespace Theseus.App.Features.Links;

/// <summary>A command whose work is asynchronous and whose enabled state its owner raises explicitly.</summary>
public sealed class LinkCommand(Func<object?, Task> execute, Func<object?, bool> canExecute) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => canExecute(parameter);

    public void Execute(object? parameter) => _ = ExecuteAsync(parameter);

    /// <summary>Runs the work if it may run now. The work shows its own failures and must not throw.</summary>
    public Task ExecuteAsync(object? parameter) => CanExecute(parameter) ? execute(parameter) : Task.CompletedTask;

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
