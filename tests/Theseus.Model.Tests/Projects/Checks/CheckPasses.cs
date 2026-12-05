using Theseus.Model.Projects;

namespace Theseus.Tests.Projects.Checks;

/// <summary>Passes of review and tests as a step's records hold them, for the tests.</summary>
internal static class CheckPasses
{
    private static readonly DateTimeOffset At = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    public static CheckPass Pass(int number, IReadOnlyList<CheckFinding>? findings = null, IReadOnlyList<string>? fixedIds = null,
        int run = 410, int failed = 0, IReadOnlyList<ScenarioVerdict>? scenarios = null, string failures = "") =>
        new(number, Review(findings, fixedIds), new TestsHalf("tests", "abc1234", run, failed, failures, scenarios ?? [], At));

    public static ReviewHalf Review(IReadOnlyList<CheckFinding>? findings = null, IReadOnlyList<string>? fixedIds = null) =>
        new("review", "abc1234", findings ?? [], fixedIds ?? [], "Reads well.", At);

    public static TestsHalf TestRun(int run = 410, int failed = 0) => new("tests", "abc1234", run, failed, string.Empty, [], At);

    public static CheckFinding Finding(string id, FindingKind kind = FindingKind.Naming, string text = "Rename Mgr to Manager.") => new(id, kind, text);
}
