using Theseus.App.ViewModels;
using Theseus.Core.Cards;
using Theseus.Core.Colour;
using Theseus.Core.Domain;
using Theseus.Core.Persistence;

namespace Theseus.Tests.Cards;

[TestFixture]
public class CardMakerTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    private string _folder = null!;
    private PlanStore _plans = null!;
    private CardMaker _maker = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), $"theseus-cardmaker-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_folder);
        _plans = new PlanStore(_folder);
        _maker = new CardMaker(_plans, new FixedColour("#3A7D44"), () => Now);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void Make_WritesAPlanFileUnderAKeyTakenFromTheTitleWithEveryTextAsGiven()
    {
        string key = _maker.Make(new NewCard("Fix the null total", @"<root>\<repo>", [@"<root>\<shared>"], "  Fix it.\n"));
        SessionPlan plan = _plans.TryRead(key)!;

        Assert.Multiple(() =>
        {
            Assert.That(key, Is.EqualTo("fix-the-null-total"));
            Assert.That((plan.Order, plan.Title, plan.Color, plan.Cwd, plan.ResumeSessionId, plan.Prompt),
                Is.EqualTo((1, "Fix the null total", "#3A7D44", @"<root>\<repo>", (string?)null, "  Fix it.\n")));
            Assert.That(plan.AddDirs, Is.EqualTo(new[] { @"<root>\<shared>" }));
            Assert.That(plan.WrittenAt, Is.EqualTo(Now.ToLocalTime().ToString("s")));
            Assert.That(plan.JiraKeys, Is.Empty);
        });
    }

    [Test]
    public void Make_GivesASecondCardOfTheSameTitleAKeyAndAnOrderOfItsOwn()
    {
        _maker.Make(new NewCard("Fix the null total", @"<root>\<repo>", [], "First."));

        string second = _maker.Make(new NewCard("Fix the null total", @"<root>\<repo>", [], "Second."));

        Assert.That((second, _plans.TryRead(second)!.Order), Is.EqualTo(("fix-the-null-total-2", 2)));
    }

    [Test]
    public void Make_KeepsAColourThatWasAlreadyChosenAndPutsTheIssuesOnTheCard()
    {
        string key = _maker.Make(new NewCard("Fix the null total", @"<root>\<repo>", [], "Fix it.") { ColourHex = "#208DD7", Issues = ["ABC-123"] });
        SessionPlan plan = _plans.TryRead(key)!;

        Assert.That((plan.Color, plan.JiraKeys), Is.EqualTo(("#208DD7", new[] { "ABC-123" })));
    }

    [Test]
    public void Create_OnTheNewCardFormWritesTheSamePlanTheMakerWould()
    {
        List<NewWorkstream> created = [];
        NewWorkstreamViewModel form = new(_plans, new FixedColour("#3A7D44"), () => ["New", "Doing"], () => ["Work"], created.Add);

        form.OpenCommand.Execute(null);
        form.Title = " Contact forms ";
        form.WorkingDirectory = _folder;
        form.Prompt = " Add validation. ";
        form.Stage = "Doing";
        form.CreateCommand.Execute(null);
        SessionPlan plan = _plans.TryRead("contact-forms")!;

        Assert.Multiple(() =>
        {
            Assert.That(created.Single(), Is.EqualTo(new NewWorkstream("contact-forms", "Doing", "Work", true)));
            Assert.That((plan.Order, plan.Title, plan.Color, plan.Cwd, plan.Prompt, plan.ResumeSessionId),
                Is.EqualTo((1, "Contact forms", "#3A7D44", _folder, "Add validation.", (string?)null)));
            Assert.That(form.IsOpen, Is.False);
        });
    }

    private sealed class FixedColour(string colour) : ITabColourAllocator
    {
        public string Allocate(ColourAllocationState state) => colour;
    }
}
