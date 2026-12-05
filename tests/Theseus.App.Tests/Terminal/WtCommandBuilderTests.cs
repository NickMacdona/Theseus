using Theseus.Model.Terminal;

namespace Theseus.Tests.Terminal;

[TestFixture]
public class WtCommandBuilderTests
{
    private static TerminalTabRequest Request(string title = "Contact form validation",
        string workingDirectory = @"C:\work\repo") =>
        new("theseus", title, "#208DD7", workingDirectory,
            @"C:\dev\git\Theseus\Theseus.Launcher.exe",
            ["--pipe", "Theseus.Launch", "--ticket", "a1b2c3"]);

    [Test]
    public void Build_TargetsTheNamedWindowBeforeTheSubcommand()
    {
        List<string> argv = WtCommandBuilder.Build(Request()).ToList();

        Assert.That(argv[0], Is.EqualTo("-w"));
        Assert.That(argv[1], Is.EqualTo("theseus"));
        Assert.That(argv[2], Is.EqualTo("new-tab"));
    }

    [Test]
    public void Build_CarriesTitleColourAndDirectory()
    {
        List<string> argv = WtCommandBuilder.Build(Request()).ToList();

        Assert.That(argv, Does.Contain("--title"));
        Assert.That(argv[argv.IndexOf("--title") + 1], Is.EqualTo("Contact form validation"));
        Assert.That(argv[argv.IndexOf("--tabColor") + 1], Is.EqualTo("#208DD7"));
        Assert.That(argv[argv.IndexOf("-d") + 1], Is.EqualTo(@"C:\work\repo"));
    }

    [Test]
    public void Build_PutsTheTargetAfterASeparator()
    {
        List<string> argv = WtCommandBuilder.Build(Request()).ToList();
        int separator = argv.IndexOf("--");

        Assert.That(separator, Is.GreaterThan(0));
        Assert.That(argv[separator + 1], Is.EqualTo(@"C:\dev\git\Theseus\Theseus.Launcher.exe"));
        Assert.That(argv[separator + 2], Is.EqualTo("--pipe"));
        Assert.That(argv.Count, Is.EqualTo(separator + 6));
    }

    [Test]
    public void Build_EscapesSemicolonsInATitleSoTheyDoNotStartANewTab()
    {
        List<string> argv = WtCommandBuilder.Build(Request(title: "A;B")).ToList();

        Assert.That(argv[argv.IndexOf("--title") + 1], Is.EqualTo(@"A\;B"));
    }

    [Test]
    public void Build_EscapesSemicolonsInAWorkingDirectory()
    {
        List<string> argv = WtCommandBuilder.Build(Request(workingDirectory: @"C:\odd;path")).ToList();

        Assert.That(argv[argv.IndexOf("-d") + 1], Is.EqualTo(@"C:\odd\;path"));
    }

    [Test]
    public void Build_LeavesOrdinaryTextUntouched()
    {
        List<string> argv = WtCommandBuilder.Build(Request(title: "Job queue migration")).ToList();

        Assert.That(argv[argv.IndexOf("--title") + 1], Is.EqualTo("Job queue migration"));
    }

    [Test]
    public void Escape_HandlesSeveralSemicolons()
    {
        Assert.That(WtArgumentEscaper.Escape("a;b;c"), Is.EqualTo(@"a\;b\;c"));
    }

    [Test]
    public void Escape_ReturnsEmptyForEmpty()
    {
        Assert.That(WtArgumentEscaper.Escape(string.Empty), Is.EqualTo(string.Empty));
    }
    [Test]
    public void Build_KeepsTheTitleTheApplicationWasGivenSoTheTabCanBeFoundAgain()
    {
        List<string> argv = WtCommandBuilder.Build(Request()).ToList();

        Assert.That(argv, Does.Contain("--suppressApplicationTitle"));
        Assert.That(argv.IndexOf("--suppressApplicationTitle"), Is.LessThan(argv.IndexOf("--")));
    }
}
