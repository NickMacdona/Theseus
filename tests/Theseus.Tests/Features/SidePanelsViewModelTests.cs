using Theseus.App.Features;
using Theseus.Core.Features;

namespace Theseus.Tests.Features;

[TestFixture]
public class SidePanelsViewModelTests
{
    private static readonly PanelRegistration Narrow = new("Sessions", 1, new object());

    private static readonly PanelRegistration Wide = new("Inbox", 2, new object()) { Wide = true };

    [Test]
    public void ShowsWide_IsFalseWhileANarrowPanelIsSelected()
    {
        SidePanelsViewModel panels = new([Narrow, Wide]);

        Assert.That(panels.ShowsWide, Is.False);
    }

    [Test]
    public void ShowsWide_FollowsTheSelectionAndSaysSo()
    {
        SidePanelsViewModel panels = new([Narrow, Wide]);
        List<string?> raised = [];
        panels.PropertyChanged += (_, change) => raised.Add(change.PropertyName);

        panels.Selected = Wide;

        Assert.Multiple(() =>
        {
            Assert.That(panels.ShowsWide, Is.True);
            Assert.That(raised, Does.Contain(nameof(SidePanelsViewModel.ShowsWide)));
        });
    }

    [Test]
    public void ShowNarrowCommand_LeavesAWidePanelForTheFirstNarrowOne()
    {
        SidePanelsViewModel panels = new([Narrow, Wide]) { Selected = Wide };

        panels.ShowNarrowCommand.Execute(null);

        Assert.That(panels.Selected, Is.SameAs(Narrow));
    }

    [Test]
    public void ShowNarrowCommand_KeepsTheSelectionWhenEveryPanelIsWide()
    {
        SidePanelsViewModel panels = new([Wide]);

        panels.ShowNarrowCommand.Execute(null);

        Assert.That(panels.Selected, Is.SameAs(Wide));
    }
}
