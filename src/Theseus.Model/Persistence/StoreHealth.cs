namespace Theseus.Model.Persistence;

/// <summary>
/// Every store whose file could not be read or saved, for the board to say so. A store reports here rather than only to
/// the log, because a failure nobody sees is how data was lost before (Nigel, 2026-12-01).
/// </summary>
public sealed class StoreHealth
{
    private readonly Lock _gate = new();
    private readonly List<StoreProblem> _problems = [];

    /// <summary>Raised after the problems change, on the thread that changed them.</summary>
    public event EventHandler? Changed;

    /// <summary>The problems in the order they were first reported.</summary>
    public IReadOnlyList<StoreProblem> Problems
    {
        get
        {
            lock (_gate)
            {
                return [.. _problems];
            }
        }
    }

    /// <summary>Records a problem, replacing an earlier one of the same kind for the same file.</summary>
    public void Report(StoreProblem problem)
    {
        ArgumentNullException.ThrowIfNull(problem);

        lock (_gate)
        {
            int index = _problems.FindIndex(existing => existing.File == problem.File && existing.Kind == problem.Kind);

            if (index >= 0)
            {
                if (_problems[index] == problem)
                {
                    return;
                }

                _problems[index] = problem;
            }
            else
            {
                _problems.Add(problem);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Forgets a problem once it is over, such as a save that has since succeeded.</summary>
    public void Clear(GuardedFile file, StoreProblemKind kind)
    {
        bool removed;

        lock (_gate)
        {
            removed = _problems.RemoveAll(problem => problem.File == file && problem.Kind == kind) > 0;
        }

        if (removed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
