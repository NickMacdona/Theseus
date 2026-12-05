using System.Windows.Input;

namespace Theseus.App.ViewModels;

/// <summary>A command this host cannot run, carrying why, so its button shows disabled with the reason.</summary>
internal sealed class UnavailableCommand : ICommand
{
    public UnavailableCommand(string reason)
    {
        Reason = reason;
    }

    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public string Reason { get; }

    public bool CanExecute(object? parameter) => false;

    public void Execute(object? parameter)
    {
    }
}
