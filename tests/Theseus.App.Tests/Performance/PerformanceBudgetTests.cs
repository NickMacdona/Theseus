namespace Theseus.Tests.Performance;

/// <summary>
/// The speed budgets: each measure on the synthetic fixture fails when it is
/// more than 20% over the checked-in baseline, in calibration units or in bytes allocated, so no change makes Theseus
/// slower unnoticed. Time is compared as a ratio to a calibration run beside it, so a slower or busier machine, such as a
/// CI runner, is held to the same budget. The ratio still depends on the processor, the disk and the virus scanner, so
/// time is compared only on the machine that recorded the baseline; bytes allocated are the same anywhere for the same
/// code and data, and are compared everywhere, CI included. To record a new baseline after a change meant to move one, run these with
/// <c>THESEUS_BUDGETS_RECORD=1</c> as part of the whole suite, as CI runs them, and commit budgets.json: run alone, the
/// board refresh measured half what it does after the suite's window tests.
/// </summary>
[TestFixture]
[NonParallelizable]
public class PerformanceBudgetTests
{
    private const int Runs = 9;

    private static readonly bool Recording = Environment.GetEnvironmentVariable("THESEUS_BUDGETS_RECORD") == "1";

    private SyntheticDataFolder _fixture = null!;
    private PerformanceMeasures _measures = null!;
    private BudgetFile? _baseline;
    private readonly Dictionary<string, BudgetEntry> _measured = [];

    public static IEnumerable<string> Names() =>
    [
        "board refresh", "card change", "project catalog", "project views", "runs read", "ledger read",
        $"settings read x{PerformanceMeasures.SettingsReadsPerPass}", "handoff search", "mcp tool", $"lock check x{PerformanceMeasures.LockChecksPerRun}", "projects step",
        "start-up snapshot", "report with three diagrams", "overview of a Theseus-sized project", "method screen open",
    ];

    [OneTimeSetUp]
    public void Build()
    {
        _fixture = SyntheticDataFolder.Create();
        _measures = new PerformanceMeasures(_fixture.Paths);
        _baseline = BudgetFile.Read();
    }

    [OneTimeTearDown]
    public void Finish()
    {
        if (Recording && _measured.Count > 0)
        {
            // A recording of some measures keeps the others' baselines rather than dropping them.
            Dictionary<string, BudgetEntry> budgets = new(_baseline?.Budgets ?? []);

            foreach ((string name, BudgetEntry entry) in _measured)
            {
                budgets[name] = entry;
            }

            new BudgetFile(DateTimeOffset.UtcNow.ToString("yyyy-MM-dd"), BudgetFile.ThisMachine(),
                Math.Round(Timing.Of(PerformanceMeasures.Calibration(), Runs).Fastest, 3), budgets).Write();
        }

        _measures.Dispose();
        _fixture.Dispose();
    }

    [Test]
    public void EveryMeasure_HasABudget_AndEveryBudgetAMeasure()
    {
        Assert.That(_measures.All().Select(measure => measure.Name), Is.EquivalentTo(Names()));

        if (!Recording)
        {
            Assert.That(_baseline?.Budgets.Keys, Is.EquivalentTo(Names()), "budgets.json is missing or out of date");
        }
    }

    [TestCaseSource(nameof(Names))]
    public void AMeasure_OnTheSyntheticFixture_IsNoMoreThanTwentyPercentOverItsBaseline(string name)
    {
        Measure measure = _measures.All().Single(each => each.Name == name);
        Timing timing = Timing.Against(measure, PerformanceMeasures.Calibration(), Recording ? Runs * 3 : Runs);

        _measured[name] = new BudgetEntry(Math.Round(timing.Fastest, 3), Math.Round(timing.Units, 4), timing.AllocatedBytes / 1024);
        TestContext.Out.WriteLine($"{name}: {timing.Fastest:0.00} ms, {timing.Units:0.000} units, {timing.AllocatedBytes / 1024} KB");

        if (Recording)
        {
            return;
        }

        BudgetEntry budget = _baseline?.Budgets.GetValueOrDefault(name)
            ?? throw new AssertionException($"budgets.json has no baseline for {name}.");
        double units = timing.Units;
        bool timed = _baseline!.IsThisMachine;

        // A busy machine disturbs one burst of runs, not two: only a measure over budget twice running fails.
        if (timed && units > budget.AllowedUnits)
        {
            double again = Timing.Against(measure, PerformanceMeasures.Calibration(), Runs * 2).Units;

            TestContext.Out.WriteLine($"{name} was {units:0.000} units, over budget; measured again: {again:0.000}");
            units = Math.Min(units, again);
        }

        Assert.Multiple(() =>
        {
            if (timed)
            {
                Assert.That(units, Is.LessThanOrEqualTo(budget.AllowedUnits),
                    $"{name} took {units:0.000} calibration units, {units / budget.Units - 1:P0} over its baseline of "
                    + $"{budget.Units:0.000} ({budget.Milliseconds:0.00} ms when recorded); the budget allows 20%.");
            }
            else
            {
                TestContext.Out.WriteLine($"{name}: time not compared; budgets.json was recorded on another machine.");
            }

            Assert.That(timing.AllocatedBytes / 1024, Is.LessThanOrEqualTo(budget.AllowedKilobytes),
                $"{name} allocated {timing.AllocatedBytes / 1024} KB against a baseline of {budget.AllocatedKilobytes} KB; "
                + "the budget allows 20%.");
        });
    }
}
