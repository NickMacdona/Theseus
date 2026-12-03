using Theseus.Infrastructure.Persistence.Migrations;
using Theseus.Model.Domain;
using Theseus.Model.Persistence;
using Theseus.Tests.ViewModels;

namespace Theseus.Tests.Persistence;

[TestFixture]
public class BoardOrderMigrationTests
{
    private static readonly DateTimeOffset Nine = new(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);

    private string _folder = string.Empty;
    private PlanStore _plans = null!;
    private BoardStore _board = null!;
    private BoardMigrations _migrations = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), $"theseus-order-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_folder, "plans"));
        _plans = new PlanStore(Path.Combine(_folder, "plans"));
        _board = new BoardStore(Path.Combine(_folder, "board.json"));
        _migrations = new BoardMigrations(new MemorySettingsStore(), _board, _plans);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void OrderOutOfPlans_CopiesEachPlansOrder_IntoItsCardsBoardEntry()
    {
        Plan("first", 3);
        Plan("second", 1);
        _board.Write([Entry("first"), Entry("second")]);

        bool ran = _migrations.OrderOutOfPlans();

        Assert.Multiple(() =>
        {
            Assert.That(ran, Is.True);
            Assert.That(_board.Read().Select(entry => (entry.Key, entry.Order)),
                Is.EqualTo(new[] { ("first", (int?)3), ("second", (int?)1) }));
        });
    }

    [Test]
    public void OrderOutOfPlans_LeavesAnOrderTheBoardAlreadyKeeps_AndSaysThereWasNothingToDo()
    {
        Plan("first", 3);
        _board.Write([Entry("first") with { Order = 5 }]);

        Assert.Multiple(() =>
        {
            Assert.That(_migrations.OrderOutOfPlans(), Is.False);
            Assert.That(_board.Read().Single().Order, Is.EqualTo(5));
        });
    }

    [Test]
    public void OrderOutOfPlans_WritesNoEntryForACardTheBoardHasNeverSaved()
    {
        Plan("unsaved", 2);

        Assert.Multiple(() =>
        {
            Assert.That(_migrations.OrderOutOfPlans(), Is.False);
            Assert.That(_board.Read(), Is.Empty);
        });
    }

    private void Plan(string key, int order) =>
        _plans.Write(key, new SessionPlan(order, key, "#208DD7", @"C:\work", [], null, "2026-10-30T09:00:00", "Carry on."));

    private static WorkstreamSidecar Entry(string key) =>
        new(key, "Today", false, false, false, true, [], null, null, Nine, Nine);
}
