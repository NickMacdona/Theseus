using System.IO;
using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;
using Theseus.Model.Worktrees;

namespace Theseus.App.Services;

/// <summary>
/// Review and tests on every coding step, run from the MCP server's threads: when a step says it is ready, the next pass
/// starts; when both halves of a pass are in, the step is told what comes next. Git runs here, off the window's thread;
/// the cards and their records are touched on it, queued there so that no thread ever waits for the window.
/// </summary>
public sealed class StepChecks
{
    private readonly Func<string, CheckStepFacts?> _stepOf;
    private readonly Func<string, string?> _holdOf;
    private readonly Func<string, string> _holdoutFolderOf;
    private readonly StepCheckRecordBook _records;
    private readonly ICheckCards _cards;
    private readonly Func<string, string?> _codeOf;
    private readonly IScratchWorktrees _scratch;
    private readonly ICheckLog _log;
    private readonly IWindowThread _window;
    private readonly RefreshBatch _refreshes;

    /// <summary>Creates the checks.</summary>
    /// <param name="stepOf">A building card's coding step, by key, or null for any other card. Called off the window's thread.</param>
    /// <param name="holdOf">What holds a card's checks now, in words naming the card or its project, or null when nothing does. On the window's thread.</param>
    /// <param name="holdoutFolderOf">A building card's project's holdout folder, by the card's key, or empty when it has none.</param>
    /// <param name="records">Every step's check records.</param>
    /// <param name="cards">The board's Review and Tests cards. On the window's thread.</param>
    /// <param name="codeOf">A building card's own git worktree, by key, or null when it has none.</param>
    /// <param name="scratch">The steps' scratch worktrees, made for each pass's Tests card and removed when the pass is in.</param>
    /// <param name="log">Where what the checks did is said.</param>
    /// <param name="window">The window's thread.</param>
    /// <param name="refreshes">The board's refresh, run once for a whole pass's start.</param>
    public StepChecks(Func<string, CheckStepFacts?> stepOf, Func<string, string?> holdOf, Func<string, string> holdoutFolderOf,
        StepCheckRecordBook records, ICheckCards cards, Func<string, string?> codeOf, IScratchWorktrees scratch, ICheckLog log,
        IWindowThread window, RefreshBatch refreshes)
    {
        _log = log;
        _codeOf = codeOf;
        _scratch = scratch;
        _stepOf = stepOf;
        _holdOf = holdOf;
        _holdoutFolderOf = holdoutFolderOf;
        _records = records;
        _cards = cards;
        _window = window;
        _refreshes = refreshes;
    }

    /// <summary>A building card said its change is ready: the next pass of its review and tests starts, in the background.</summary>
    /// <param name="builder">The building card's key.</param>
    /// <param name="onlyIfNeverChecked">Whether only a step never checked is started, as its report arriving asks.</param>
    public Task Asked(string builder, bool onlyIfNeverChecked) => Background(builder, async () =>
    {
        if (_stepOf(builder) is not { } step)
        {
            return;
        }

        if (await _window.Run(() => _holdOf(builder)) is { } hold)
        {
            _log.Did(builder, $"not started: {hold}");

            return;
        }

        CheckHistory before = _records.Of(step.RecordsFolder).Read();
        bool newPass = !before.IsUnderway && !(onlyIfNeverChecked && before.HasAny);

        if (newPass || (before.IsUnderway && !_scratch.Exists(builder)))
        {
            MakeScratch(builder);
        }

        CheckStepFacts facts = step with { HoldoutFolder = _holdoutFolderOf(builder), Worktree = _codeOf(builder) ?? string.Empty };
        string said = await _window.Run(() => _refreshes.Once(() => new StepCheckStart(_cards, _records.Of).Run(facts, onlyIfNeverChecked)));
        _log.Did(builder, said);
    }, removeScratchOnFailure: true);

    /// <summary>Both halves of a pass are in: the building card is told to finish, what to fix, or is paused, in the background.</summary>
    public Task PassFinished(string builder) => Background(builder, async () =>
    {
        _scratch.Remove(builder);

        if (_stepOf(builder) is not { } step)
        {
            return;
        }

        CheckHistory history = await _window.Run(() => new StepCheckEnd(_cards, _records.Of).Run(step));
        _log.Did(builder, $"pass {history.Passes.Count} is in: {history.Summary}");
    }, removeScratchOnFailure: false);

    /// <summary>
    /// Removes, in the background, every scratch worktree whose step has no pass under way, and every one in
    /// <paramref name="retired"/>, a folder no session is given any more.
    /// </summary>
    public Task RemoveEndedScratch(IScratchWorktrees retired) => Task.Run(() =>
    {
        try
        {
            retired.RemoveAllBut(_ => false);
            _scratch.RemoveAllBut(builder => _stepOf(builder) is { } step && _records.Of(step.RecordsFolder).Read().IsUnderway);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Failed("scratch worktrees", exception);
        }
    });

    private void MakeScratch(string builder)
    {
        string? why = _codeOf(builder) is { } code ? _scratch.Make(builder, code) : "the step has no git worktree of its own to copy";

        if (why is not null)
        {
            _log.Did(builder, $"its Tests card has no scratch worktree: {why}");
        }
    }

    // A session's tool call returns at once and nobody awaits this task, so whatever fails here is logged, or it is lost.
    private Task Background(string builder, Func<Task> work, bool removeScratchOnFailure) => Task.Run(async () =>
    {
        try
        {
            await work();
        }
        catch (Exception exception)
        {
            _log.Failed(builder, exception);

            if (removeScratchOnFailure)
            {
                RemoveScratchQuietly(builder);
            }
        }
    });

    private void RemoveScratchQuietly(string builder)
    {
        try
        {
            _scratch.Remove(builder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Failed(builder, exception);
        }
    }
}
