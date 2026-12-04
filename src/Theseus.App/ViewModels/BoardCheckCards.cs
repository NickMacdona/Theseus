using System.Globalization;
using Theseus.Model.Abstractions;
using Theseus.Model.Diagnostics;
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

        if (_board.Cards.FirstOrDefault(card => card.Workstream is { IsArchived: false } candidate && candidate.Role == role
                                                && string.Equals(candidate.ChecksFor, step.Builder, StringComparison.OrdinalIgnoreCase)) is { } standing)
        {
            Aim(standing, step, reach);

            return standing.Key;
        }

        WorkstreamCardViewModel builder = _board.Card(step.Builder)
                                          ?? throw new InvalidOperationException($"{step.Builder} is not on the board.");
        string title = $"{(role == WorkstreamRole.Reviewer ? "Review" : "Tests")}: {step.Title}";
        string key = WorkstreamKey.Unique(title, [.. _plans.Keys(), .. _takenKeys()]);

        _plans.Write(key, new SessionPlan(_plans.NextOrder(), title, builder.Workstream.ColorHex, builder.Workstream.WorkingDirectory,
            Reach(builder.Workstream, step, reach), null, Written(), string.Empty));
        _refresh();
        _board.Place(key, builder.Column, builder.Workstream.Area);

        WorkstreamCardViewModel created = _board.Card(key) ?? throw new InvalidOperationException($"{title} was written but is not on the board.");
        created.Workstream = created.Workstream with { Role = role, ChecksFor = step.Builder, Project = builder.Workstream.Project, Slug = builder.Workstream.Slug };
        _board.Persist(created);
        TheseusLog.Information("Made {Card} beneath {Builder} for its review and tests", key, step.Builder);

        return key;
    }

    /// <inheritdoc />
    public bool IsRunning(string key) => _isRunning(key);

    /// <inheritdoc />
    public void Start(string key, string brief)
    {
        if (_board.Card(key) is not { } card)
        {
            return;
        }

        if (_plans.TryRead(key) is { } plan && !string.Equals(plan.Prompt, brief, StringComparison.Ordinal))
        {
            _plans.Write(key, plan with { Prompt = brief, WrittenAt = Written() });
        }

        card.Workstream = card.Workstream with { Prompt = brief };
        _start(card.Workstream);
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
    private void Aim(WorkstreamCardViewModel card, CheckStepFacts step, IReadOnlyList<string> reach)
    {
        if (_board.Card(step.Builder) is not { } builder || _plans.TryRead(card.Key) is not { } plan)
        {
            return;
        }

        IReadOnlyList<string> wanted = Reach(builder.Workstream, step, reach);

        if (!string.Equals(plan.Cwd, builder.Workstream.WorkingDirectory, StringComparison.OrdinalIgnoreCase) || !plan.AddDirs.SequenceEqual(wanted))
        {
            _plans.Write(card.Key, plan with { Cwd = builder.Workstream.WorkingDirectory, AddDirs = wanted, WrittenAt = Written() });
            card.Workstream = card.Workstream with { WorkingDirectory = builder.Workstream.WorkingDirectory, AddDirectories = wanted };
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
