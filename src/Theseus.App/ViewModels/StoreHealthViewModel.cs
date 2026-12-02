using System.Windows.Input;
using Theseus.Model.Persistence;
using Theseus.ViewModels.Primitives;

namespace Theseus.App.ViewModels;

/// <summary>
/// The board's notice for a store whose file could not be read or saved, with the owner's ways out: read it again,
/// restore the last good version, or start it empty keeping the bad file. Each takes effect when Theseus restarts, before
/// any store opens (Nigel, 2026-12-01). A lock state that could not be read is cleared from Locks instead.
/// </summary>
public sealed class StoreHealthViewModel : ObservableObject
{
    private readonly StoreHealth _health;
    private readonly Func<string, string, string, bool> _confirm;
    private readonly Action _restart;
    private readonly Action<string> _say;
    private IReadOnlyList<StoreProblem> _problems = [];

    /// <param name="health">The problems the stores report.</param>
    /// <param name="dispatch">Runs an update on the UI thread; a store reports from whichever thread saved it.</param>
    /// <param name="confirm">Asks the owner a question with a title, the question and the action's label.</param>
    /// <param name="restart">Closes Theseus and starts it again.</param>
    /// <param name="say">Tells the owner why a way out could not be taken; Theseus then does not restart.</param>
    public StoreHealthViewModel(StoreHealth health, Action<Action> dispatch, Func<string, string, string, bool> confirm, Action restart,
        Action<string> say)
    {
        _say = say;
        _health = health;
        _confirm = confirm;
        _restart = restart;
        RestartCommand = new Command(_ => _restart(), _ => Recoverable.Count > 0, this);
        RestoreCommand = new Command(_ => Restore(), _ => Recoverable.Any(problem => problem.File.HasUsableBackup), this);
        StartEmptyCommand = new Command(_ => StartEmpty(), _ => Recoverable.Count > 0, this);
        health.Changed += (_, _) => dispatch(Update);
        Update();
    }

    /// <summary>Whether the notice shows.</summary>
    public bool IsShown => _problems.Count > 0;

    /// <summary>What is wrong, one line per store.</summary>
    public string Summary => string.Join(Environment.NewLine, _problems.Select(problem => problem.Detail));

    /// <summary>Whether any store can be read again, restored or started empty.</summary>
    public bool HasRecoverable => Recoverable.Count > 0;

    /// <summary>Restarts Theseus, which reads every store again.</summary>
    public ICommand RestartCommand { get; }

    /// <summary>Puts each unreadable file's last good version back, then restarts.</summary>
    public ICommand RestoreCommand { get; }

    /// <summary>After asking, moves each unreadable file aside so its store starts empty, then restarts.</summary>
    public ICommand StartEmptyCommand { get; }

    private IReadOnlyList<StoreProblem> Recoverable =>
        [.. _problems.Where(problem => problem.Kind == StoreProblemKind.Unreadable && problem.File.Mode != StoreFailureMode.FailClosed)];

    private void Update()
    {
        _problems = _health.Problems;
        Raise(nameof(IsShown));
        Raise(nameof(Summary));
        Raise(nameof(HasRecoverable));
    }

    private void Restore()
    {
        IReadOnlyList<StoreProblem> restorable = [.. Recoverable.Where(problem => problem.File.HasUsableBackup)];
        string names = string.Join(", ", restorable.Select(problem => problem.File.What));

        if (!_confirm("Restore the last good versions?",
                $"Theseus puts back the version saved before the last one for {names}, keeps the unreadable files aside, and restarts.",
                "_Restore and restart"))
        {
            return;
        }

        Finish([.. restorable.Select(problem => problem.File.RestoreBackup())]);
    }

    private void Finish(IReadOnlyList<string?> outcomes)
    {
        IReadOnlyList<string> failures = [.. outcomes.OfType<string>()];

        if (failures.Count > 0)
        {
            _say(string.Join(" ", failures));

            return;
        }

        _restart();
    }

    private void StartEmpty()
    {
        IReadOnlyList<StoreProblem> recoverable = Recoverable;
        string names = string.Join(", ", recoverable.Select(problem => problem.File.What));

        if (!_confirm("Start them empty?",
                $"Theseus starts {names} with nothing in them. The unreadable files are kept beside them, renamed, and nothing is deleted. Theseus then restarts.",
                "_Start empty and restart"))
        {
            return;
        }

        Finish([.. recoverable.Select(problem => problem.File.StartEmpty())]);
    }
}
