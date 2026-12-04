using System.Globalization;

namespace Theseus.Model.Projects.UseCases;

/// <summary>
/// A pass of review and tests has finished: the building card is told to finish when it found nothing, or what to fix
/// when it did. After five passes without converging the step is paused, and Waits for you names what it cannot get past.
/// </summary>
public sealed class StepCheckEnd
{
    private readonly ICheckCards _cards;
    private readonly Func<string, StepCheckRecords> _records;

    /// <summary>Creates the use case.</summary>
    /// <param name="cards">The board.</param>
    /// <param name="records">A step's check records, by its folder.</param>
    public StepCheckEnd(ICheckCards cards, Func<string, StepCheckRecords> records)
    {
        _cards = cards;
        _records = records;
    }

    /// <summary>Acts on the step's latest finished pass; the step's checks as they now stand.</summary>
    public CheckHistory Run(CheckStepFacts step)
    {
        ArgumentNullException.ThrowIfNull(step);

        CheckHistory history = _records(step.RecordsFolder).Read();

        if (history.Passes.Count == 0 || history.IsUnderway)
        {
            return history;
        }

        CheckPass pass = history.Passes[^1];

        if (pass.IsClean)
        {
            _cards.Tell(step.Builder,
                $"Review and tests passed on pass {pass.Pass}: {history.Summary}. Finish the step as your brief says: merge, then "
                + "write your report and call report_back. Theseus adds the checks to your report's summary.", start: true);

            return history;
        }

        string found = Found(pass);

        if (history.HasGivenUp)
        {
            string reason = $"Review and tests did not converge after {pass.Pass} passes: {history.Sticking}";
            _cards.Tell(step.Builder, $"{found} {reason}. The user has been asked; wait for them.", start: false);
            _cards.Pause(step.Builder, reason);

            return history;
        }

        _cards.Tell(step.Builder,
            $"{found} Fix each, commit, then call now_at(\"review\", ...) for pass {pass.Pass + 1}.", start: true);

        return history;
    }

    private static string Found(CheckPass pass)
    {
        List<string> lines = [$"Pass {pass.Pass} of review and tests found work to do."];

        lines.AddRange(pass.Review.Findings.Select(finding => $"- {finding.Id} ({finding.Kind}): {finding.Text}"));

        if (pass.Tests.Failed > 0)
        {
            lines.Add($"- {pass.Tests.Failed.ToString(CultureInfo.InvariantCulture)} of {pass.Tests.Run.ToString(CultureInfo.InvariantCulture)} tests failed: {pass.Tests.Failures}");
        }

        lines.AddRange(pass.Tests.Scenarios.Where(scenario => !scenario.Passed)
            .Select(scenario => $"- hidden scenario {scenario.Name} failed: {scenario.Reason}"));

        return string.Join(Environment.NewLine, lines);
    }
}
