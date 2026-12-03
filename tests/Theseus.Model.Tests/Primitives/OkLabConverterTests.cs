using Theseus.Model.Board;
using Theseus.Model.Primitives;

namespace Theseus.Tests.Primitives;

[TestFixture]
public class OkLabConverterTests
{
    [Test]
    public void FromHex_Black_HasZeroLightness()
    {
        OkLabColour c = OkLabConverter.FromHex("#000000");

        Assert.That(c.L, Is.EqualTo(0d).Within(0.001));
    }

    [Test]
    public void FromHex_White_HasUnitLightness()
    {
        OkLabColour c = OkLabConverter.FromHex("#FFFFFF");

        Assert.That(c.L, Is.EqualTo(1d).Within(0.001));
    }

    [Test]
    public void FromHex_IsCaseInsensitiveAndHashOptional()
    {
        OkLabColour a = OkLabConverter.FromHex("#208DD7");
        OkLabColour b = OkLabConverter.FromHex("208dd7");

        Assert.That(b.L, Is.EqualTo(a.L).Within(1e-12));
        Assert.That(b.A, Is.EqualTo(a.A).Within(1e-12));
        Assert.That(b.B, Is.EqualTo(a.B).Within(1e-12));
    }

    [TestCase("")]
    [TestCase("#12345")]
    [TestCase("#GGGGGG")]
    [TestCase("not a colour")]
    public void FromHex_RejectsMalformedInput(string value)
    {
        Assert.That(() => OkLabConverter.FromHex(value), Throws.TypeOf<FormatException>());
    }

    [Test]
    public void EveryPaletteEntry_SitsOnTheConstantLightnessBand()
    {
        foreach (string hex in TabColourPalette.All)
        {
            OkLabColour c = OkLabConverter.FromHex(hex);

            Assert.That(c.L, Is.EqualTo(TabColourPalette.Lightness).Within(0.005),
                $"{hex} is off the band at L={c.L:F4}");
        }
    }

    [Test]
    public void Distance_FromAColourToItself_IsZero()
    {
        OkLabColour c = OkLabConverter.FromHex("#0A9C85");

        Assert.That(OkLabConverter.Distance(c, c), Is.EqualTo(0d).Within(1e-12));
    }

    [Test]
    public void Distance_IsSymmetric()
    {
        OkLabColour a = OkLabConverter.FromHex("#CF5D61");
        OkLabColour b = OkLabConverter.FromHex("#208DD7");

        Assert.That(OkLabConverter.Distance(a, b), Is.EqualTo(OkLabConverter.Distance(b, a)).Within(1e-12));
    }

    [Test]
    public void Distance_BetweenOpposingHues_ExceedsDistanceBetweenNeighbours()
    {
        OkLabColour red = OkLabConverter.FromHex(TabColourPalette.All[0]);
        OkLabColour neighbour = OkLabConverter.FromHex(TabColourPalette.All[1]);
        OkLabColour opposite = OkLabConverter.FromHex(TabColourPalette.All[8]);

        Assert.That(OkLabConverter.Distance(red, opposite),
            Is.GreaterThan(OkLabConverter.Distance(red, neighbour)));
    }
}
