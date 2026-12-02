using System.ComponentModel;

namespace Theseus.ViewModels.Primitives;

/// <summary>
/// A command whose work is asynchronous. It cannot run again while it runs, so a second press does not start the work
/// twice, and a failure goes to the error report it was given rather than being lost in an unobserved task.
/// </summary>
public sealed class AsyncCommand : CommandBase
{
    private readonly Func<object?, Task> _execute;
    private readonly Func<object?, bool>? _canExecute;
    private readonly Action<Exception> _failed;

    /// <summary>Creates a command.</summary>
    /// <param name="execute">The work.</param>
    /// <param name="failed">Told of any exception the work throws.</param>
    /// <param name="canExecute">Whether it can run just now, besides not running already; null when it always can.</param>
    /// <param name="owner">The view model whose changes may change the answer, or null.</param>
    public AsyncCommand(
        Func<object?, Task> execute,
        Action<Exception> failed,
        Func<object?, bool>? canExecute = null,
        INotifyPropertyChanged? owner = null)
        : base(owner)
    {
        _execute = execute;
        _failed = failed;
        _canExecute = canExecute;
    }

    /// <summary>True while the work runs.</summary>
    public bool IsRunning { get; private set; }

    /// <inheritdoc />
    public override bool CanExecute(object? parameter) => !IsRunning && (_canExecute?.Invoke(parameter) ?? true);

    /// <inheritdoc />
    public override async void Execute(object? parameter) => await ExecuteAsync(parameter);

    /// <summary>Runs the work unless it cannot run, and finishes when the work has; never throws the work's failure.</summary>
    public async Task ExecuteAsync(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        IsRunning = true;
        RaiseCanExecuteChanged();

        try
        {
            await _execute(parameter);
        }
        catch (Exception failure)
        {
            _failed(failure);
        }
        finally
        {
            IsRunning = false;
            RaiseCanExecuteChanged();
        }
    }
}
