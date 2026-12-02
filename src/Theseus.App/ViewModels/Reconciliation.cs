using Theseus.Model.Diagnostics;

namespace Theseus.App.ViewModels;

/// <summary>
/// Runs the refresh's steps in order, each timed, on the thread that calls it. A pass asked for while one is running is
/// never nested inside it: the asks merge into one more pass, run as soon as the current one ends.
/// </summary>
public sealed class Reconciliation
{
    private readonly IReadOnlyList<IReconcileStep> _steps;
    private readonly Func<StepTimer> _timer;
    private bool _running;
    private bool _again;
    private bool _againProjectionOnly;

    /// <summary>Runs <paramref name="steps"/> in the order given, timed by whichever timer <paramref name="timer"/> gives at the time.</summary>
    public Reconciliation(IReadOnlyList<IReconcileStep> steps, Func<StepTimer> timer)
    {
        _steps = steps;
        _timer = timer;
    }

    /// <summary>The steps, in the order they run.</summary>
    public IReadOnlyList<IReconcileStep> Steps => _steps;

    /// <summary>Every step that is due: reads, writes and projection.</summary>
    public void Run() => Pass("Refresh", projectionOnly: false);

    /// <summary>Only the projection steps, so what is already read is drawn again without touching a file.</summary>
    public void Rebuild() => Pass("Rebuild", projectionOnly: true);

    private void Pass(string name, bool projectionOnly)
    {
        if (_running)
        {
            _againProjectionOnly = _again ? _againProjectionOnly && projectionOnly : projectionOnly;
            _again = true;

            return;
        }

        _running = true;
        bool onlyProjection = projectionOnly;
        string passName = name;

        try
        {
            do
            {
                _again = false;
                StepTimer timer = _timer();
                timer.Pass(passName, () =>
                {
                    foreach (IReconcileStep step in _steps)
                    {
                        if ((!onlyProjection || step.IsProjection) && step.IsDue)
                        {
                            timer.Time(step.Name, step.Run);
                        }
                    }
                });

                onlyProjection = _againProjectionOnly;
                passName = onlyProjection ? "Rebuild" : "Refresh";
            }
            while (_again);
        }
        finally
        {
            _running = false;
        }
    }
}
