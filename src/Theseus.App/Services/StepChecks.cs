using System.IO;
using Theseus.Model.Diagnostics;
using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;

namespace Theseus.App.Services;

/// <summary>
/// Review and tests on every coding step, run from the MCP server's threads: when a step says it is ready, the next pass
/// starts; when both halves of a pass are in, the step is told what comes next. The records and the holdout folder are
/// read here, off the window's thread; only the cards themselves are touched on it.
/// </summary>
public sealed class StepChecks
{
    private readonly Func<string, CheckStepFacts?> _stepOf;
    private readonly Func<string, bool> _mayStart;
    private readonly Func<string, string> _holdoutFolderOf;
    private readonly StepCheckRecordBook _records;
    private readonly ICheckCards _cards;

    /// <summary>Creates the checks.</summary>
    /// <param name="stepOf">A building card's coding step, by key, or null for any other card.</param>
    /// <param name="mayStart">Whether Theseus may start checks for a card now: nobody holds it or its project.</param>
    /// <param name="holdoutFolderOf">A building card's project's holdout folder, by the card's key, or empty when it has none.</param>
    /// <param name="records">Every step's check records.</param>
    /// <param name="cards">The board's Review and Tests cards.</param>
    public StepChecks(Func<string, CheckStepFacts?> stepOf, Func<string, bool> mayStart, Func<string, string> holdoutFolderOf,
        StepCheckRecordBook records, ICheckCards cards)
    {
        _stepOf = stepOf;
        _mayStart = mayStart;
        _holdoutFolderOf = holdoutFolderOf;
        _records = records;
        _cards = cards;
    }

    /// <summary>A building card said its change is ready: the next pass of its review and tests starts, in the background.</summary>
    /// <param name="builder">The building card's key.</param>
    /// <param name="onlyIfNeverChecked">Whether only a step never checked is started, as its report arriving asks.</param>
    public Task Asked(string builder, bool onlyIfNeverChecked) => Background(builder, () =>
    {
        if (_stepOf(builder) is not { } step || !_mayStart(builder))
        {
            return;
        }

        string said = new StepCheckStart(_cards, _records.Of).Run(step with { HoldoutFolder = _holdoutFolderOf(builder) }, onlyIfNeverChecked);
        TheseusLog.Information("Review and tests for {Builder}: {Said}", builder, said);
    });

    /// <summary>Both halves of a pass are in: the building card is told to finish, what to fix, or is paused, in the background.</summary>
    public Task PassFinished(string builder) => Background(builder, () =>
    {
        if (_stepOf(builder) is not { } step)
        {
            return;
        }

        CheckHistory history = new StepCheckEnd(_cards, _records.Of).Run(step);
        TheseusLog.Information("Pass {Pass} of review and tests for {Builder}: {Summary}", history.Passes.Count, builder, history.Summary);
    });

    // A session's tool call returns at once; what fails here is logged, since nobody waits for it.
    private static Task Background(string builder, Action work) => Task.Run(() =>
    {
        try
        {
            work();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            TheseusLog.Error(exception, "Review and tests for {Builder} could not go on", builder);
        }
    });
}
