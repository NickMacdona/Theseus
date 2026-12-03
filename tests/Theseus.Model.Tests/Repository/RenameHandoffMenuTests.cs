using System.Xml.Linq;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Repository;

/// <summary>A card's menu offers to rename its handover file, shown only when the card offers it (handoff-names AC 5).</summary>
[TestFixture]
public class RenameHandoffMenuTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    [Test]
    public void TheCardsMenu_OffersRenameHandover_OnlyWhenOffered()
    {
        XDocument window = XDocument.Load(Path.Combine(new SourceTree().App, "MainWindow.xaml"));
        XElement cardMenu = window.Descendants(Presentation + "ContextMenu")
            .Single(menu => menu.Descendants(Presentation + "MenuItem")
                .Any(item => (string?)item.Attribute("Command") == "{Binding SpawnFollowOnCommand}"));

        XElement? rename = cardMenu.Descendants(Presentation + "MenuItem")
            .SingleOrDefault(item => (string?)item.Attribute("Command") == "{Binding RenameHandoffCommand}");

        Assert.That(rename, Is.Not.Null);
        Assert.That((string?)rename!.Attribute("Visibility"), Does.Contain("HandoffRenameTo"));
    }
}
