namespace Theseus.Tests.Performance;

[TestFixture]
public class BudgetEntryTests
{
    private static readonly BudgetEntry Baseline = new(Milliseconds: 100, Units: 10, AllocatedKilobytes: 1000);

    [Test]
    public void AMeasure_TwentyOnePercentSlower_IsOverItsBudget()
    {
        double slower = 12.1;

        Assert.That(Baseline.AllowedUnits, Is.LessThan(slower));
    }

    [Test]
    public void AMeasure_NineteenPercentSlower_IsWithinItsBudget()
    {
        double slower = 11.9;

        Assert.That(Baseline.AllowedUnits, Is.GreaterThanOrEqualTo(slower));
    }

    [Test]
    public void AMeasure_AllocatingTwentyOnePercentMore_IsOverItsBudget_OnceTheSlackIsUsed()
    {
        long more = 1210 + BudgetEntry.SlackKilobytes + 1;

        Assert.That(Baseline.AllowedKilobytes, Is.LessThan(more));
    }

    [Test]
    public void AMeasure_AllocatingNineteenPercentMore_IsWithinItsBudget()
    {
        long more = 1190;

        Assert.That(Baseline.AllowedKilobytes, Is.GreaterThanOrEqualTo(more));
    }
}
