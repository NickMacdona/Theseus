using System.Globalization;
using System.Windows.Media;
using System.Xml.Linq;
using Theseus.Model.Colour;

namespace Theseus.Tests.Theming;

/// <summary>
/// The project tabs' colours (Nigel, 2026-11-28: "something similar to the tab window in the terminal, with different
/// colours for each project"): for every colour a project can have, and the All projects tab's neutral one, the words on
/// the open tab, on a closed tab's tint and on a closed tab under the pointer reach 4.5:1 in light and dark (W48), and the
/// open tab, a closed tab and the tab row's band are three different colours.
/// </summary>
[TestFixture]
public class ProjectTabColourContrastTests
{
    private const double Required = 4.5;

    private static readonly string[] Themes = ["StateColours.Light.xaml", "StateColours.Dark.xaml"];

    private static IEnumerable<TestCaseData> Fills()
    {
        foreach (string file in Themes)
        {
            foreach (string colour in ProjectColourPalette.All)
            {
                yield return new TestCaseData(file, colour).SetName($"{file}, {colour}");
            }

            string neutral = ThemeFiles.Colours(file)["ProjectTabNeutralBrush"].ToString(CultureInfo.InvariantCulture);
            yield return new TestCaseData(file, neutral).SetName($"{file}, All projects");
        }
    }

    [TestCaseSource(nameof(Fills))]
    public void TheOpenTabsWords_ReachAA_OnItsSolidColour(string file, string colour)
    {
        Dictionary<string, Color> colours = ThemeFiles.Colours(file);

        Assert.That(ThemeFiles.Contrast(colours["ProjectTabOpenTextBrush"], ThemeFiles.Parse(colour)), Is.GreaterThanOrEqualTo(Required));
    }

    [TestCaseSource(nameof(Fills))]
    public void AClosedTabsWords_ReachAA_OnItsTint_AndUnderThePointer(string file, string colour)
    {
        Dictionary<string, Color> colours = ThemeFiles.Colours(file);
        Color text = colours["ProjectTabTextBrush"];

        Assert.Multiple(() =>
        {
            Assert.That(ThemeFiles.Contrast(text, Tint(file, colour, "ProjectTabTintOpacity")), Is.GreaterThanOrEqualTo(Required), "closed");
            Assert.That(ThemeFiles.Contrast(text, Tint(file, colour, "ProjectTabHoverOpacity")), Is.GreaterThanOrEqualTo(Required), "pointer");
        });
    }

    [TestCaseSource(nameof(Fills))]
    public void TheOpenTab_AClosedTab_AndTheBand_AreThreeColours(string file, string colour)
    {
        Color band = ThemeFiles.Colours(file)["ProjectTabRowBrush"];
        Color open = ThemeFiles.Parse(colour);
        Color closed = Tint(file, colour, "ProjectTabTintOpacity");
        Color hover = Tint(file, colour, "ProjectTabHoverOpacity");

        Assert.That(new[] { band, open, closed, hover }.Distinct().Count(), Is.EqualTo(4), "band, open, closed and pointer differ");
    }

    [Test]
    public void TheTints_FollowTerminal_ThirtyPercentClosed_DeeperUnderThePointer_SolidOpen()
    {
        foreach (string file in Themes)
        {
            Assert.That((Number(file, "ProjectTabTintOpacity"), Number(file, "ProjectTabHoverOpacity"), Number(file, "ProjectTabOpenOpacity")),
                Is.EqualTo((0.3, 0.45, 1.0)), file);
        }
    }

    [Test]
    public void UnderAContrastTheme_NoProjectColourIsDrawn_AndTheOpenTabTakesTheHighlightPair()
    {
        const string file = "StateColours.HighContrast.xaml";
        Dictionary<string, XElement> entries = ThemeFiles.Entries(file);

        Assert.Multiple(() =>
        {
            foreach (string? key in new[] { "ProjectTabTintOpacity", "ProjectTabHoverOpacity", "ProjectTabOpenOpacity" })
            {
                Assert.That(Number(file, key), Is.Zero, key);
            }

            Assert.That((string?)entries["ProjectTabOpenBackdropBrush"].Attribute("Color"), Is.EqualTo("{x:Static SystemColors.HighlightColor}"));
            Assert.That((string?)entries["ProjectTabOpenTextBrush"].Attribute("Color"), Is.EqualTo("{x:Static SystemColors.HighlightTextColor}"));
            Assert.That((string?)entries["ProjectTabTextBrush"].Attribute("Color"), Is.EqualTo("{x:Static SystemColors.WindowTextColor}"));
            Assert.That((string?)entries["ProjectTabRowBrush"].Attribute("Color"), Is.EqualTo("{x:Static SystemColors.WindowColor}"));
            Assert.That((string?)entries["ProjectTabStrokeBrush"].Attribute("Color"), Is.EqualTo("{x:Static SystemColors.WindowTextColor}"),
                "a closed tab keeps its shape as an outline, since no fill shows");
        });
    }

    [Test]
    public void EveryTheme_DefinesTheSameTabKeys()
    {
        static string[] TabKeys(string file) =>
            [.. ThemeFiles.Entries(file).Keys.Where(key => key.StartsWith("ProjectTab", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

        Assert.That(TabKeys("StateColours.Dark.xaml"), Is.EqualTo(TabKeys("StateColours.Light.xaml")));
        Assert.That(TabKeys("StateColours.HighContrast.xaml"), Is.EqualTo(TabKeys("StateColours.Light.xaml")));
    }

    // A tab's fill as drawn: its colour at the theme's opacity, over the tab row's band.
    private static Color Tint(string file, string colour, string opacityKey)
    {
        Color solid = ThemeFiles.Parse(colour);
        byte alpha = (byte)Math.Round(Number(file, opacityKey) * 255);

        return ThemeFiles.Over(Color.FromArgb(alpha, solid.R, solid.G, solid.B), ThemeFiles.Colours(file)["ProjectTabRowBrush"]);
    }

    private static double Number(string file, string key) =>
        double.Parse(ThemeFiles.Entries(file)[key].Value, CultureInfo.InvariantCulture);
}
