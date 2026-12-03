using System.Windows.Input;

namespace Theseus.App.ViewModels;

/// <summary>A command that runs another, which a refresh can replace while the button showing it stays on screen.</summary>
internal sealed class ForwardCommand : ICommand
{
    private EventHandler? _listeners;

    public ForwardCommand(ICommand inner)
    {
        Inner = inner;
    }

    public event EventHandler? CanExecuteChanged
    {
        add
        {
            _listeners += value;
            Inner.CanExecuteChanged += value;
        }
        remove
        {
            _listeners -= value;
            Inner.CanExecuteChanged -= value;
        }
    }

    public ICommand Inner { get; private set; }

    public bool CanExecute(object? parameter) => Inner.CanExecute(parameter);

    public void Execute(object? parameter) => Inner.Execute(parameter);

    public void TakeInnerOf(ForwardCommand fresh)
    {
        Inner.CanExecuteChanged -= _listeners;
        Inner = fresh.Inner;
        Inner.CanExecuteChanged += _listeners;
        _listeners?.Invoke(this, EventArgs.Empty);
    }
}
