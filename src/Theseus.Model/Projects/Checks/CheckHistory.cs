using System.Globalization;

namespace Theseus.Model.Projects;

/// <summary>A coding step's passes of review and tests, as its <c>checks.jsonl</c> and the pass under way hold them.</summary>
/// <param name="Passes">The finished passes, in order.</param>
/// <param name="Current">The pass under way, or null.</param>
public sealed record CheckHistory(IReadOnlyList<CheckPass> Passes, PassInProgress? Current = null)
{
    /// <summary>How many passes run before an unconverged loop stops and asks.</summary>
    public const int PassLimit = 5;

    /// <summary>Whether any pass has run or is running.</summary>
    public bool HasAny => Passes.Count > 0 || Current is not null;

    /// <summary>Whether a pass is under way.</summary>
    public bool IsUnderway => Current is not null;

    /// <summary>Why the pass under way could not start a card of it, so it waits to be started again; null when it is not stalled.</summary>
    public string? StalledBecause => Current?.Stalled;

    /// <summary>Whether the last pass found nothing to fix and every test passed.</summary>
    public bool IsConverged => Passes.Count > 0 && Passes[^1].IsClean && Current is null;

    /// <summary>Whether the loop has run its five passes without converging, so it stops and asks.</summary>
    public bool HasGivenUp => Passes.Count >= PassLimit && !IsConverged && Current is null;

    /// <summary>The number the next pass takes.</summary>
    public int NextPass => (Current?.Pass ?? Passes.Count) + 1;

    /// <summary>Every finding of every pass, with the pass that raised it.</summary>
    public IReadOnlyList<(int Pass, CheckFinding Finding)> Findings =>
        [.. Passes.SelectMany(pass => pass.Review.Findings.Select(finding => (pass.Pass, finding)))];

    /// <summary>The findings not yet fixed.</summary>
    public IReadOnlyList<CheckFinding> Open => [.. Findings.Where(each => !IsFixed(each.Pass, each.Finding)).Select(each => each.Finding)];

    /// <summary>
    /// Whether a finding is fixed: a later reviewer said so, or a later pass found nothing at all to fix in the whole change.
    /// </summary>
    public bool IsFixed(int pass, CheckFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);

        return Passes.Where(later => later.Pass > pass)
            .Any(later => later.Review.Findings.Count == 0 || later.Review.Fixed.Contains(finding.Id, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>What the last pass could not get past: its first finding, else its first failure; null when it passed.</summary>
    public string? Sticking
    {
        get
        {
            if (Passes.Count == 0 || Passes[^1].IsClean)
            {
                return null;
            }

            CheckPass last = Passes[^1];

            if (last.Review.Findings.Count > 0)
            {
                return last.Review.Findings[0].Text;
            }

            if (last.Tests.Scenarios.FirstOrDefault(scenario => !scenario.Passed) is { } scenario)
            {
                return $"the hidden scenario {scenario.Name} fails: {scenario.Reason}";
            }

            return string.IsNullOrWhiteSpace(last.Tests.Failures)
                ? $"{Count(last.Tests.Failed, "test")} still fail"
                : $"{Count(last.Tests.Failed, "test")} still fail: {FirstLine(last.Tests.Failures)}";
        }
    }

    /// <summary>The line the step's card shows, such as "Review: 3 passes, 7 findings, all fixed · Tests: 4,612 run, 0 failed".</summary>
    public string Summary
    {
        get
        {
            if (!HasAny)
            {
                return "No review or tests yet.";
            }

            List<string> parts = [];

            if (Passes.Count > 0)
            {
                int findings = Findings.Count;
                int open = Open.Count;
                string fixedWords = findings == 0 ? string.Empty : open == 0 ? ", all fixed" : $", {open} open";
                TestsHalf tests = Passes[^1].Tests;
                parts.Add($"Review: {Count(Passes.Count, "pass")}, {Count(findings, "finding")}{fixedWords}");
                parts.Add($"Tests: {Number(tests.Run)} run, {Number(tests.Failed)} failed");
            }

            if (Current is { } current)
            {
                parts.Add($"pass {current.Pass} under way");
            }

            return string.Join(" · ", parts);
        }
    }

    private static string Count(int count, string one) =>
        $"{Number(count)} {(count == 1 ? one : one.EndsWith('s') ? one + "es" : one + "s")}";

    private static string Number(int count) => count.ToString("N0", CultureInfo.InvariantCulture);

    private static string FirstLine(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries)[0].Trim();
}
