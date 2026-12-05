using System.Globalization;
using Theseus.Model.Domain;
using Theseus.Model.Links;

namespace Theseus.Model.Projects.UseCases;

/// <summary>
/// A coding step asked for checks: Theseus starts the next pass of review and tests itself, with the step's Review and
/// Tests cards made beneath it the first time. A pass already under way is not started twice; a half of it whose card has
/// stopped without reporting is started again.
/// </summary>
public sealed class StepCheckStart
{
    private readonly ICheckCards _cards;
    private readonly Func<string, StepCheckRecords> _records;

    /// <summary>Creates the use case.</summary>
    /// <param name="cards">The board.</param>
    /// <param name="records">A step's check records, by its folder.</param>
    public StepCheckStart(ICheckCards cards, Func<string, StepCheckRecords> records)
    {
        _cards = cards;
        _records = records;
    }

    /// <summary>Starts the step's next pass, or the missing half of the one under way; what it did, in a line.</summary>
    /// <param name="step">The step.</param>
    /// <param name="onlyIfNeverChecked">
    /// Whether to start only a step that has had no pass at all: its report arriving asks this, so a report sent after the
    /// checks converged starts nothing.
    /// </param>
    public string Run(CheckStepFacts step, bool onlyIfNeverChecked = false)
    {
        ArgumentNullException.ThrowIfNull(step);

        StepCheckRecords records = _records(step.RecordsFolder);
        CheckHistory history = records.Read();

        if (onlyIfNeverChecked && history.HasAny)
        {
            return $"{step.Title} has been checked already.";
        }

        bool resuming = history.IsUnderway;
        history = records.Begin();
        PassInProgress pass = history.Current!;
        string reviewer = _cards.CardFor(step, WorkstreamRole.Reviewer, []);
        string tester = _cards.CardFor(step, WorkstreamRole.Tester, step.HoldoutFolder.Length == 0 ? [] : [step.HoldoutFolder]);
        List<string> started = [];

        if (pass.Review is null && !(resuming && _cards.IsRunning(reviewer)))
        {
            _cards.Start(reviewer, new ReviewBrief(step.Title, step.RecordsFolder, step.BaseBranch, pass.Pass, history.Open).Text);
            started.Add("review");
        }

        if (pass.Tests is null && !(resuming && _cards.IsRunning(tester)))
        {
            _cards.Start(tester, new TestsBrief(step.Title, step.Slug, step.RecordsFolder, ResultsFile(step, pass.Pass), pass.Pass).Text);
            started.Add("tests");
        }

        return started.Count == 0
            ? $"Pass {pass.Pass} of review and tests of {step.Title} is under way."
            : $"Started {string.Join(" and ", started)} of {step.Title}, pass {pass.Pass}.";
    }

    private static string ResultsFile(CheckStepFacts step, int pass) => step.HoldoutFolder.Length == 0
        ? string.Empty
        : Path.Combine(step.HoldoutFolder, VerifierCard.ResultsFolder,
            $"{step.Slug}-pass{pass}-{step.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.md");
}
