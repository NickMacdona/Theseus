using System.Windows.Documents;
using System.Windows;
using Theseus.App.Method;
using Theseus.Tests.Windows;
using Theseus.ViewModels.Method;

namespace Theseus.Tests.Method;

/// <summary>The Method window over this repository's method: what it draws, and what can be copied out of it.</summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class MethodWindowTests
{
    private static string Text(MethodWindow window) =>
        new TextRange(window.PageView.Document.ContentStart, window.PageView.Document.ContentEnd).Text;

    private readonly List<Window> _opened = [];

    [TearDown]
    public void CloseWindows()
    {
        _opened.ForEach(window => window.Close());
        _opened.Clear();
    }

    private MethodWindow Opened(MethodWindowModel parts)
    {
        MethodWindow window = (MethodWindow)DialogHost.Open(new MethodWindow(parts.Model));
        _opened.Add(window);

        return window;
    }

    [Test]
    public void ItOpensOnTheOverview_DrawnAsADiagram()
    {
        MethodWindowModel parts = new MethodWindowModel();
        MethodWindow window = Opened(parts);

        Assert.Multiple(() =>
        {
            Assert.That(parts.Model.Selected?.Id, Is.EqualTo("overview"));
            Assert.That(window.PageView.Document.Blocks.OfType<BlockUIContainer>(), Is.Not.Empty);
            Assert.That(window.FromLine.Text, Is.EqualTo("From: method/README.md"));
        });
    }

    [Test]
    public void ChoosingAPart_DrawsIt_AndNamesItsFile()
    {
        MethodWindowModel parts = new MethodWindowModel();
        MethodWindow window = Opened(parts);

        parts.Model.Selected = parts.Model.Parts.Single(part => part.Id == "pipeline/feature");

        Assert.Multiple(() =>
        {
            Assert.That(Text(window), Does.Contain("Theseus runs the same stages as this file."));
            Assert.That(window.FromLine.Text, Is.EqualTo("From: method/pipelines/feature.yaml"));
        });
    }

    [Test]
    public void EveryPart_DrawsWithText_SoItsPaneCanBeCopied()
    {
        MethodWindowModel parts = new MethodWindowModel();
        MethodWindow window = Opened(parts);

        foreach (MethodPartViewModel part in parts.Model.Parts)
        {
            parts.Model.Selected = part;

            Assert.That(Text(window).Trim(), Is.Not.Empty, part.Id);
        }
    }

    [Test]
    public void ALinkToAnotherPart_ShowsThatPart()
    {
        MethodWindowModel parts = new MethodWindowModel();

        parts.Model.Follow(new Uri("theseus-method:rules"));

        Assert.That(parts.Model.Selected?.Id, Is.EqualTo("rules"));
    }
}
