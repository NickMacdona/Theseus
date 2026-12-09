using System.Windows.Input;

namespace Theseus.App.Features.Time;

/// <summary>A command whose work is asynchronous. The work shows its own failures; it must not throw.</summary>
internal sealed class TimeCommand(Func<object?, Task> execute, Func<object?, bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;

    public void Execute(object? parameter) => _ = ExecuteAsync(parameter);

    public Task ExecuteAsync(object? parameter) => CanExecute(parameter) ? execute(parameter) : Task.CompletedTask;
}
