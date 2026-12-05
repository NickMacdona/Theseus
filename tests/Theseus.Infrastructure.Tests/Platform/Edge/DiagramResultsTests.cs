using System.Text;
using Theseus.Infrastructure.Platform.Edge;
using Theseus.Model.Markdown;

namespace Theseus.Tests.Platform.Edge;

/// <summary>What Edge gives back is read as untrusted.</summary>
[TestFixture]
public class DiagramResultsTests
{
    [Test]
    public void APictureThatIsNotAPng_IsNotShown_ButSaidNotToDraw()
    {
        string json = """[{"png":"PHN2Zz48L3N2Zz4=","svg":"<svg/>","width":10,"height":10}]""";

        IReadOnlyList<DiagramDrawing> drawn = new DiagramResults().Read(Dump(json), 1);

        Assert.That((drawn[0].IsDrawn, drawn[0].Error), Is.EqualTo((false, "The drawing did not give a picture Theseus can show.")));
    }

    [Test]
    public void ADumpWithoutResults_SaysEdgeDidNotDraw()
    {
        DiagramDrawingUnavailableException? refused = Assert.Throws<DiagramDrawingUnavailableException>(() =>
            new DiagramResults().Read("<html><body></body></html>", 1));

        Assert.That(refused?.Message, Is.EqualTo("Edge finished without drawing the diagrams."));
    }

    [Test]
    public void FewerResultsThanDiagrams_AreRefused()
    {
        Assert.Throws<DiagramDrawingUnavailableException>(() => new DiagramResults().Read(Dump("""[{"error":"x"}]"""), 2));
    }

    private static string Dump(string json) =>
        $"<html><body><pre>THESEUS-DIAGRAMS:{Convert.ToBase64String(Encoding.UTF8.GetBytes(json))}:END</pre></body></html>";
}
