using System.Globalization;
using Theseus.Model.Abstractions;
using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// A coding step's Review and Tests cards on the board: each made once, beneath its step, in the step's worktree, its plan
/// written whole with the brief of each pass, since the plan store ignores a plan with no prompt and the card would vanish
/// from the board; and the building card, told what a pass found and paused when the loop does not converge.
/// </summary>
public sealed class BoardCheckCards : ICheckCards
{
    /// <summary>Who a step paused by its review and tests is paused by, as its card shows it.</summary>
    public const string Pauser = "review and tests";

    private readonly BoardViewModel _board;
    private readonly ISessionPlanFiles _plans;
    private readonly Func<IReadOnlyList<string>> _takenKeys;
    private readonly Action _refresh;
    private readonly Func<string, bool> _isRunning;
    private readonly Action<Workstream> _start;
    private readonly Func<string?> _whyNotStarted;
    private readonly Action<WorkstreamCardViewModel, string, bool> _tell;
    private readonly Action<WorkstreamCardViewModel, string> _pause;
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>Creates the cards' board.</summary>
    /// <param name="board">The board.</param>
    /// <param name="plans">The cards' plan files.</param>
    /// <param name="takenKeys">Keys taken besides the plans', such as archived cards' in the links.</param>
    /// <param name="refresh">Reads the plans into the board again.</param>
    /// <param name="isRunning">Whether a card's session is running, starting or queued.</param>
    /// <param name="start">Starts a card afresh, quietly.</param>
    /// <param name="whyNotStarted">Why the last start was refused, when the launcher says.</param>
    /// <param name="tell">Tells a card something, and whether to start it with it when it is stopped.</param>
    /// <param name="pause">Pauses a card, saying why, stopping its session if it runs.</param>
    /// <param name="clock">The time now.</param>
    public BoardCheckCards(BoardViewModel board, ISessionPlanFiles plans, Func<IReadOnlyList<string>> takenKeys, Action refresh,
        Func<string, bool> isRunning, Action<Workstream> start, Func<string?> whyNotStarted,
        Action<WorkstreamCardViewModel, string, bool> tell, Action<WorkstreamCardViewModel, string> pause, Func<DateTimeOffset> clock)
    {
        _board = board;
        _plans = plans;
        _takenKeys = takenKeys;
        _refresh = refresh;
        _isRunning = isRunning;
        _start = start;
        _whyNotStarted = whyNotStarted;
        _tell = tell;
        _pause = pause;
        _clock = clock;
    }

    /// <inheritdoc />
    public string CardFor(CheckStepFacts step, WorkstreamRole role, IReadOnlyList<string> reach, string brief)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(reach);
        ArgumentException.ThrowIfNullOrWhiteSpace(brief);

        // Every workstream the board has read, not only the cards it shows: under the archived view, or while a refresh is
        // deferred behind another, a card just written is not on screen.
        Workstream? builder = _board.Stored(step.Builder);

        if (_board.Everything.FirstOrDefault(candidate => candidate is { IsArchived: false } && candidate.Role == role
                                                          && string.Equals(candidate.ChecksFor, step.Builder, StringComparison.OrdinalIgnoreCase)) is { } standing)
        {
            if (builder is not null)
            {
                Aim(standing.Key, builder, step, reach, brief);
            }

            return standing.Key;
        }

        if (builder is null)
        {
            throw new InvalidOperationException($"{step.Builder} is not on the board.");
        }

        string title = $"{(role == WorkstreamRole.Reviewer ? "Review" : "Tests")}: {step.Title}";
        string key = UnreadablePlanOf(title) ?? WorkstreamKey.Unique(title, [.. _plans.Keys(), .. _takenKeys()]);
        string folder = FolderOf(builder, step);
        SessionPlan plan = new SessionPlan(_plans.NextOrder(), title, builder.ColorHex, folder,
            Reach(builder, step, reach, folder), null, Written(), brief);

        _plans.Write(key, plan);
        _board.Save(WorkstreamAssembler.Assemble(new Dictionary<string, SessionPlan> { [key] = plan }, []).Single() with
        {
            Column = builder.Column,
            Area = builder.Area,
            Role = role,
            ChecksFor = step.Builder,
            Project = builder.Project,
            Slug = builder.Slug,
        });
        _refresh();

        if (_plans.TryRead(key) is null)
        {
            throw new InvalidOperationException($"{title} was planned in {_plans.PathFor(key)}, but the board does not read it.");
        }

        return key;
    }

    /// <inheritdoc />
    public bool IsRunning(string key) => _isRunning(key);

    /// <inheritdoc />
    public string? Start(string key, string brief)
    {
        if (_board.Stored(key) is not { } stored)
        {
            return $"{key} is not on the board";
        }

        if (_plans.TryRead(key) is { } plan && !string.Equals(plan.Prompt, brief, StringComparison.Ordinal))
        {
            _plans.Write(key, plan with { Prompt = brief, WrittenAt = Written() });
        }

        Workstream briefed = (_board.Card(key)?.Workstream ?? stored) with { Prompt = brief };

        if (_board.Card(key) is { } card)
        {
            card.Workstream = briefed;
        }

        _start(briefed);

        return _isRunning(key) ? null : _whyNotStarted() ?? "it could not be started";
    }

    /// <inheritdoc />
    public void Tell(string builder, string text, bool start)
    {
        if (_board.Card(builder) is { } card)
        {
            _tell(card, text, start);
        }
    }

    /// <inheritdoc />
    public void Pause(string builder, string reason)
    {
        if (_board.Card(builder) is { } card)
        {
            _pause(card, reason);
        }
    }

    // The step's folders, its records and this pass's brief, written in one go when any has changed since the card was made.
    private void Aim(string key, Workstream builder, CheckStepFacts step, IReadOnlyList<string> reach, string brief)
    {
        if (_plans.TryRead(key) is not { } plan)
        {
            return;
        }

        string folder = FolderOf(builder, step);
        IReadOnlyList<string> wanted = Reach(builder, step, reach, folder);

        if (!string.Equals(plan.Cwd, folder, StringComparison.OrdinalIgnoreCase) || !plan.AddDirs.SequenceEqual(wanted)
            || !string.Equals(plan.Prompt, brief, StringComparison.Ordinal))
        {
            _plans.Write(key, plan with { Cwd = folder, AddDirs = wanted, Prompt = brief, WrittenAt = Written() });

            if (_board.Card(key) is { } card)
            {
                card.Workstream = card.Workstream with { WorkingDirectory = folder, AddDirectories = wanted, Prompt = brief };
            }
        }
    }

    // A check card's plan left unreadable, as one written without its prompt was, is planned again under its own key.
    private string? UnreadablePlanOf(string title)
    {
        string key = WorkstreamKey.FromTitle(title);

        return _plans.Keys().Contains(key, StringComparer.OrdinalIgnoreCase) && _plans.TryRead(key) is null ? key : null;
    }

    // Where the step's branch is checked out; the building card's own folder only when the step has no worktree of its own.
    private static string FolderOf(Workstream builder, CheckStepFacts step) =>
        step.Worktree.Length > 0 ? step.Worktree : builder.WorkingDirectory;

    private static IReadOnlyList<string> Reach(Workstream builder, CheckStepFacts step, IReadOnlyList<string> reach, string folder) =>
    [
        .. reach.Concat(builder.AddDirectories).Append(builder.WorkingDirectory).Append(step.RecordsFolder)
            .Where(each => !string.IsNullOrWhiteSpace(each) && !string.Equals(each, folder, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    private string Written() => _clock().ToLocalTime().ToString("s", CultureInfo.InvariantCulture);
}
