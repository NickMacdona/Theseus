using Theseus.Model.Persistence;

namespace Theseus.Model.Projects;

/// <summary>
/// A coding step's records of review and tests, in its folder of the project home: <c>checks.jsonl</c>, one line per
/// finished pass, and <c>checks-pass.json</c>, the pass under way until both its halves have reported.
/// </summary>
public sealed class StepCheckRecords
{
    /// <summary>The file of finished passes.</summary>
    public const string PassesFile = "checks.jsonl";

    /// <summary>The file of the pass under way.</summary>
    public const string CurrentFile = "checks-pass.json";

    private readonly JsonLinesLog<CheckPass> _passes;
    private readonly JsonDocumentStore<PassInProgress> _current;
    private readonly Lock _gate = new();

    /// <summary>Opens the records in a step's folder.</summary>
    /// <param name="folder">The step's folder, <c>work\&lt;slug&gt;</c> in its project home.</param>
    public StepCheckRecords(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        _passes = new JsonLinesLog<CheckPass>(Path.Combine(folder, PassesFile));
        _current = new JsonDocumentStore<PassInProgress>(Path.Combine(folder, CurrentFile), "the pass of review and tests under way",
            StoreFailureMode.Defaults);
    }

    /// <summary>The passes so far, and the one under way.</summary>
    public CheckHistory Read()
    {
        lock (_gate)
        {
            return new CheckHistory(_passes.Read(), Under());
        }
    }

    /// <summary>Starts a pass: the one after the last, unless one is already under way, which is kept and no longer stalled.</summary>
    public CheckHistory Begin()
    {
        lock (_gate)
        {
            IReadOnlyList<CheckPass> passes = _passes.Read();

            if (Under() is not { } under)
            {
                _current.Save(new PassInProgress(passes.Count + 1));
            }
            else if (under.Stalled is not null)
            {
                _current.Save(under with { Stalled = null });
            }

            return new CheckHistory(passes, Under());
        }
    }

    /// <summary>Marks the pass under way as stalled: a card of it could not be made or started, for this reason.</summary>
    public void Stall(string why)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(why);

        lock (_gate)
        {
            if (Under() is { } under)
            {
                _current.Save(under with { Stalled = why });
            }
        }
    }

    /// <summary>Drops the pass under way, with any half it has, so the step has none under way; the finished passes stay.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _current.Save(new PassInProgress(0));
        }
    }

    /// <summary>Records the reviewer's half of the pass under way; the pass, once both halves are in, else null.</summary>
    public CheckPass? Review(ReviewHalf review)
    {
        ArgumentNullException.ThrowIfNull(review);

        return Take(current => current with { Review = review });
    }

    /// <summary>Records the tester's half of the pass under way; the pass, once both halves are in, else null.</summary>
    public CheckPass? Tests(TestsHalf tests)
    {
        ArgumentNullException.ThrowIfNull(tests);

        return Take(current => current with { Tests = tests });
    }

    private CheckPass? Take(Func<PassInProgress, PassInProgress> fill)
    {
        lock (_gate)
        {
            PassInProgress current = fill(Under() ?? new PassInProgress(_passes.Read().Count + 1));

            if (current.Finished is not { } finished)
            {
                _current.Save(current);

                return null;
            }

            _passes.Append(finished);
            _current.Save(new PassInProgress(0));

            return finished;
        }
    }

    // A pass numbered 0 is the file's way of saying none is under way, since the store keeps a document rather than deleting it.
    private PassInProgress? Under() => _current.Load() is { Pass: > 0 } current ? current : null;
}
