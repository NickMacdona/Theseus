namespace Theseus.App.ViewModels;

/// <summary>A reconcile step whose work is the shell method it names, until its feature moves it into the model.</summary>
public sealed class ReconcileStep : IReconcileStep
{
    private readonly Action _run;
    private readonly Func<bool> _isDue;

    /// <summary>A step that runs on every pass, or only when <paramref name="isDue"/> says so.</summary>
    public ReconcileStep(string name, string feature, Action run, bool isProjection = false, Func<bool>? isDue = null)
    {
        Name = name;
        Feature = feature;
        IsProjection = isProjection;
        _run = run;
        _isDue = isDue ?? (() => true);
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public string Feature { get; }

    /// <inheritdoc />
    public bool IsProjection { get; }

    /// <inheritdoc />
    public bool IsDue => _isDue();

    /// <inheritdoc />
    public void Run() => _run();
}
