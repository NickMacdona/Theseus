using System.Globalization;
using Theseus.Model.Abstractions;
using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// A coding step's Review and Tests cards on the board: each made once, beneath its step, and started afresh with the
/// brief of each pass; and the building card, told what a pass found and paused when the loop does not converge.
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
    /// <param name="tell">Tells a card something, and whether to start it with it when it is stopped.</param>
    /// <param name="pause">Pauses a card, saying why, stopping its session if it runs.</param>
    /// <param name="clock">The time now.</param>
    public BoardCheckCards(BoardViewModel board, ISessionPlanFiles plans, Func<IReadOnlyList<string>> takenKeys, Action refresh,
        Func<string, bool> isRunning, Action<Workstream> start, Action<WorkstreamCardViewModel, string, bool> tell,
        Action<WorkstreamCardViewModel, string> pause, Func<DateTimeOffset> clock)
    {
        _board = board;
        _plans = plans;
        _takenKeys = takenKeys;
        _refresh = refresh;
        _isRunning = isRunning;
        _start = start;
        _tell = tell;
        _pause = pause;
        _clock = clock;
    }

    /// <inheritdoc />
    public string CardFor(CheckStepFacts step, WorkstreamRole role, IReadOnlyList<string> reach)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(reach);

        // Every workstream the board has read, not only the cards it shows: under the archived view, or while a refresh is
        // deferred behind another, a card just written is not on screen.
        Workstream? builder = _board.Stored(step.Builder);

        if (_board.Everything.FirstOrDefault(candidate => candidate is { IsArchived: false } && candidate.Role == role
                                                          && string.Equals(candidate.ChecksFor, step.Builder, StringComparison.OrdinalIgnoreCase)) is { } standing)
        {
            if (builder is not null)
            {
                Aim(standing.Key, builder, step, reach);
            }

            return standing.Key;
        }

        if (builder is null)
        {
            throw new InvalidOperationException($"{step.Builder} is not on the board.");
        }

        string title = $"{(role == WorkstreamRole.Reviewer ? "Review" : "Tests")}: {step.Title}";
        string key = WorkstreamKey.Unique(title, [.. _plans.Keys(), .. _takenKeys()]);
        SessionPlan plan = new SessionPlan(_plans.NextOrder(), title, builder.ColorHex, builder.WorkingDirectory,
            Reach(builder, step, reach), null, Written(), string.Empty);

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

        return key;
    }

    /// <inheritdoc />
    public bool IsRunning(string key) => _isRunning(key);

    /// <inheritdoc />
    public void Start(string key, string brief)
    {
        if (_board.Stored(key) is not { } stored)
        {
            return;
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

    // The step's folders and its records, rewritten when the step's own have changed since the card was made.
    private void Aim(string key, Workstream builder, CheckStepFacts step, IReadOnlyList<string> reach)
    {
        if (_plans.TryRead(key) is not { } plan)
        {
            return;
        }

        IReadOnlyList<string> wanted = Reach(builder, step, reach);

        if (!string.Equals(plan.Cwd, builder.WorkingDirectory, StringComparison.OrdinalIgnoreCase) || !plan.AddDirs.SequenceEqual(wanted))
        {
            _plans.Write(key, plan with { Cwd = builder.WorkingDirectory, AddDirs = wanted, WrittenAt = Written() });

            if (_board.Card(key) is { } card)
            {
                card.Workstream = card.Workstream with { WorkingDirectory = builder.WorkingDirectory, AddDirectories = wanted };
            }
        }
    }

    private static IReadOnlyList<string> Reach(Workstream builder, CheckStepFacts step, IReadOnlyList<string> reach) =>
    [
        .. reach.Concat(builder.AddDirectories).Append(step.RecordsFolder)
            .Where(folder => !string.IsNullOrWhiteSpace(folder) && !string.Equals(folder, builder.WorkingDirectory, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    private string Written() => _clock().ToLocalTime().ToString("s", CultureInfo.InvariantCulture);
}
