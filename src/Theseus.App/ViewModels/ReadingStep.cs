namespace Theseus.App.ViewModels;

/// <summary>A step that reads off the window's thread and applies on it; run whole and in place when nothing can wait for it.</summary>
public sealed class ReadingStep : IReadingStep
{
    private readonly Func<Func<Action>> _prepare;
    private readonly Func<bool> _isDue;

    /// <summary>A step that runs on every pass, or only when <paramref name="isDue"/> says so.</summary>
    public ReadingStep(string name, string feature, Func<Func<Action>> prepare, Func<bool>? isDue = null)
    {
        Name = name;
        Feature = feature;
        _prepare = prepare;
        _isDue = isDue ?? (() => true);
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public string Feature { get; }

    /// <inheritdoc />
    public bool IsProjection => false;

    /// <inheritdoc />
    public bool IsDue => _isDue();

    /// <inheritdoc />
    public Func<Action> Prepare() => _prepare();

    /// <inheritdoc />
    public void Run() => _prepare()()();
}
