using Theseus.Model.Method;
using Theseus.ViewModels.Method;
using Theseus.ViewModels.Ports;

namespace Theseus.Tests.Method;

/// <summary>A Method window's model over chosen files, with the desktop, the thread and the watcher faked.</summary>
internal sealed class MethodWindowFakes : IMethodFiles, IMethodFolderEvents, IUiDispatcher, IMethodDesktop
{
    private readonly List<Action> _queued = [];
    private readonly List<Action> _offThread = [];

    public MethodWindowFakes(string folder = @"C:\clone")
    {
        Folder = folder;
        Model = new MethodViewModel(new MethodFolder(() => Folder, () => null), new MethodReading(this), this, this, this,
            work =>
            {
                _offThread.Add(work);

                return Task.CompletedTask;
            },
            chosen => Folder = chosen);
    }

    public event EventHandler? Changed;

    public MethodViewModel Model { get; }

    public string Folder { get; set; }

    public List<MethodFile> Files { get; } =
    [
        new("method/README.md", "# Kit\n\n**Version:** `method-v9`\n\n## Rules that hold everywhere\n\n- **Be plain.** It is read.\n"),
        new("method/pipelines/feature.yaml", "name: feature\nstages:\n  - id: spec\n    gate: {kind: human, who: owner}\n"),
    ];

    public List<string> Opened { get; } = [];

    public string? Chosen { get; set; }

    public string? Watched { get; private set; }

    public int Reads { get; private set; }

    public Exception? Failure { get; set; }

    public IReadOnlyList<MethodFile> Read(string folder)
    {
        Reads++;

        if (Failure is not null)
        {
            throw Failure;
        }

        return [.. Files];
    }

    public void Watch(string? folder) => Watched = folder;

    public void Post(Action action) => _queued.Add(action);

    public void PostAfterLayout(Action action) => _queued.Add(action);

    public void PostWhenIdle(Action action) => _queued.Add(action);

    public void Open(string path) => Opened.Add(path);

    public string? ChooseFolder(string title, string current) => Chosen;

    public void Change() => Changed?.Invoke(this, EventArgs.Empty);

    public bool RunOffThread()
    {
        List<Action> work = [.. _offThread];
        _offThread.Clear();
        work.ForEach(each => each());

        return work.Count > 0;
    }

    public void RunQueued()
    {
        while (_queued.Count > 0)
        {
            List<Action> work = [.. _queued];
            _queued.Clear();
            work.ForEach(each => each());
        }
    }

    public void OpenAndRead()
    {
        Model.OpenCommand.Execute(null);
        RunOffThread();
        RunQueued();
    }
}
