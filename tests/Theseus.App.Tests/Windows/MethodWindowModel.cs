using Theseus.Infrastructure.Persistence.Method;
using Theseus.Model.Method;
using Theseus.Tests.Architecture;
using Theseus.ViewModels.Method;
using Theseus.ViewModels.Ports;

namespace Theseus.Tests.Windows;

/// <summary>The Method window's model over this repository's own method, read at once, with nothing opened.</summary>
public sealed class MethodWindowModel : IMethodFolderEvents, IUiDispatcher, IMethodDesktop
{
    /// <summary>Reads this repository's method into a model.</summary>
    public MethodWindowModel()
    {
        Model = new MethodViewModel(new MethodFolder(() => new SourceTree().Root, () => null), new MethodReading(new MethodFolderFiles()),
            this, this, this, work => Task.Run(work), _ => { });
        Model.ReadNow();
        Model.IsOpen = true;
    }

    /// <inheritdoc />
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    /// <summary>The model, read.</summary>
    public MethodViewModel Model { get; }

    /// <summary>What the window asked to open.</summary>
    public List<string> Opened { get; } = [];

    /// <inheritdoc />
    public void Watch(string? folder)
    {
    }

    /// <inheritdoc />
    public void Post(Action action) => action();

    /// <inheritdoc />
    public void PostAfterLayout(Action action) => action();

    /// <inheritdoc />
    public void PostWhenIdle(Action action) => action();

    /// <inheritdoc />
    public void Open(string path) => Opened.Add(path);

    /// <inheritdoc />
    public string? ChooseFolder(string title, string current) => null;
}
