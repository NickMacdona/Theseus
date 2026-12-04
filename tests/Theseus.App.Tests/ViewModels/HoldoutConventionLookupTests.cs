using Theseus.App.ViewModels;
using Theseus.Model.Links;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The holdout conventions of one refresh: each project's found once from inputs taken on the window's thread, so the
/// finding can run off it and is not repeated for every question asked of the folders.
/// </summary>
[TestFixture]
public class HoldoutConventionLookupTests
{
    private const string ProjectText = "## Repos\n| Repo | Role | Autonomy |\n|---|---|---|\n| github.com/o/Repo | code | L0 |\n";
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "theseus-convention-lookup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    private HoldoutConventionLookup Lookup(string clone) =>
        new(new Dictionary<string, HoldoutConventionInput> { ["p"] = new(ProjectText, null, [clone], string.Empty, KnownClone: null) });

    [Test]
    public void AProjectsConvention_IsFoundOnce_HoweverOftenItIsAsked()
    {
        string clone = Path.Combine(_root, "src", "Repo");
        Directory.CreateDirectory(Path.Combine(clone, ".git"));
        HoldoutConventionLookup lookup = Lookup(clone);

        HoldoutConvention first = lookup.Of("p");
        Directory.Delete(clone, recursive: true);

        Assert.Multiple(() =>
        {
            Assert.That(first.HomeClone, Is.EqualTo(clone));
            Assert.That(lookup.Of("p"), Is.SameAs(first));
            Assert.That(Lookup(clone).Of("p").HomeClone, Is.Null, "a new refresh looks again");
        });
    }

    [Test]
    public void AProjectItWasGivenNoInputsFor_HasNoConvention()
    {
        HoldoutConventionLookup lookup = new(new Dictionary<string, HoldoutConventionInput>());

        Assert.That(lookup.Of("other"), Is.SameAs(HoldoutConvention.None));
    }

    [Test]
    public void AKeptCloneThatIsStillThere_IsTakenWithoutLookingAgain_AndSaysSo()
    {
        string clone = Path.Combine(_root, "src", "Repo");
        Directory.CreateDirectory(clone);
        HoldoutConventionLookup lookup = new(new Dictionary<string, HoldoutConventionInput>
        {
            ["p"] = new(ProjectText, null, [], string.Empty, KnownClone: clone),
        });

        HoldoutConvention convention = lookup.Of("p");

        Assert.Multiple(() =>
        {
            Assert.That(convention.HomeClone, Is.EqualTo(clone));
            Assert.That(lookup.Found.Single().Found.FoundBy, Is.Null);
        });
    }
}
