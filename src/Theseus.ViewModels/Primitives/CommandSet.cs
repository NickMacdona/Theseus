namespace Theseus.ViewModels.Primitives;

/// <summary>
/// The commands one view model made, so it can tell them all to ask again when something they read changes without
/// the view model reporting it, such as a selection held on its rows. Held weakly: a command made for a row goes when
/// the row does.
/// </summary>
public sealed class CommandSet
{
    private readonly List<WeakReference<CommandBase>> _commands = [];

    /// <summary>How many commands are kept and still alive when last raised.</summary>
    public int Count => _commands.Count;

    /// <summary>Keeps <paramref name="command"/> and hands it back.</summary>
    public T Track<T>(T command)
        where T : CommandBase
    {
        _commands.Add(new WeakReference<CommandBase>(command));

        return command;
    }

    /// <summary>Tells every command kept to ask again whether it can run, and lets go of those gone.</summary>
    public void RaiseAll()
    {
        _commands.RemoveAll(reference => !reference.TryGetTarget(out _));

        foreach (WeakReference<CommandBase> reference in _commands.ToArray())
        {
            if (reference.TryGetTarget(out CommandBase? command))
            {
                command.RaiseCanExecuteChanged();
            }
        }
    }
}
