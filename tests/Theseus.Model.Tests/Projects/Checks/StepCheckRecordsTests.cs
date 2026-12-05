using Theseus.Model.Projects;
using static Theseus.Tests.Projects.Checks.CheckPasses;

namespace Theseus.Tests.Projects.Checks;

/// <summary>A step's checks.jsonl gets one line per pass, written only once both the review and the tests are in.</summary>
[TestFixture]
public class StepCheckRecordsTests
{
    private string _folder = null!;

    [SetUp]
    public void SetUp() => _folder = Directory.CreateTempSubdirectory("theseus-step-checks-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void APass_IsWrittenOnceBothHalvesAreIn_WhicheverComesFirst()
    {
        StepCheckRecords records = new StepCheckRecords(_folder);
        records.Begin();

        Assert.That(records.Tests(TestRun()), Is.Null);
        Assert.That(File.Exists(Path.Combine(_folder, StepCheckRecords.PassesFile)), Is.False);

        CheckPass? pass = records.Review(Review([Finding("1.1")]));

        Assert.That(pass?.Pass, Is.EqualTo(1));
        Assert.That(File.ReadAllLines(Path.Combine(_folder, StepCheckRecords.PassesFile)), Has.Length.EqualTo(1));
        Assert.That(new StepCheckRecords(_folder).Read().Passes.Single().Review.Findings.Single().Kind, Is.EqualTo(FindingKind.Naming));
    }

    [Test]
    public void Begin_KeepsThePassUnderWay_AndNumbersTheNextAfterTheLast()
    {
        StepCheckRecords records = new StepCheckRecords(_folder);

        Assert.That(records.Begin().Current?.Pass, Is.EqualTo(1));
        Assert.That(records.Begin().Current?.Pass, Is.EqualTo(1));

        records.Review(Review());
        records.Tests(TestRun());

        Assert.That(records.Read().IsUnderway, Is.False);
        Assert.That(records.Begin().Current?.Pass, Is.EqualTo(2));
    }
}
