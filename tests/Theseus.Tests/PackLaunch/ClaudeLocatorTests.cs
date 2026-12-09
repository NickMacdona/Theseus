using Theseus.Core.Launching;

namespace Theseus.Tests.PackLaunch;

[TestFixture]
public class ClaudeLocatorTests
{
    private const string Profile = @"C:\Users\someone";
    private const string Tools = @"C:\tools";
    private const string Npm = @"C:\Users\someone\AppData\Roaming\npm";

    private static readonly string NpmTarget = Path.Combine([Npm, .. ClaudeLocator.ShimTarget]);
    private static readonly string Fixed = ClaudeLocator.DefaultPathUnder(Profile);

    [Test]
    public void Find_TakesTheConfiguredPathOverEverythingElse()
    {
        ClaudeLocation found = Locator(@"D:\apps\claude.exe", $"{Tools};{Npm}",
            @"D:\apps\claude.exe", Path.Combine(Tools, "claude.exe"), Fixed).Find();

        Assert.That((found.Path, found.Rule), Is.EqualTo((@"D:\apps\claude.exe", (ClaudeLocatorRule?)ClaudeLocatorRule.Configured)));
    }

    [Test]
    public void Find_DoesNotSearchElsewhereWhenTheConfiguredPathIsMissing()
    {
        ClaudeLocation found = Locator(@"D:\apps\claude.exe", Tools, Path.Combine(Tools, "claude.exe")).Find();

        Assert.Multiple(() =>
        {
            Assert.That(found.Path, Is.Null);
            Assert.That(found.Failure, Does.Contain(@"D:\apps\claude.exe").And.Contain("does not exist"));
        });
    }

    [TestCase(@"C:\Users\someone\AppData\Roaming\npm\claude.cmd")]
    [TestCase(@"C:\Users\someone\AppData\Roaming\npm\claude.ps1")]
    [TestCase(@"C:\scripts\claude.bat")]
    public void Find_RefusesAConfiguredScriptAsTheExecutable(string script)
    {
        ClaudeLocation found = Locator(script, string.Empty, script).Find();

        Assert.Multiple(() =>
        {
            Assert.That(found.Path, Is.Null);
            Assert.That(found.Failure, Does.Contain(script).And.Contain("not an executable"));
        });
    }

    [Test]
    public void Find_TakesAnExecutableOnPathBeforeAShim()
    {
        ClaudeLocation found = Locator(null, $"{Npm};{Tools}",
            Path.Combine(Npm, "claude.cmd"), NpmTarget, Path.Combine(Tools, "claude.exe")).Find();

        Assert.That((found.Path, found.Rule), Is.EqualTo((Path.Combine(Tools, "claude.exe"), (ClaudeLocatorRule?)ClaudeLocatorRule.OnPath)));
    }

    [Test]
    public void Find_FollowsAShimOnPathToTheExecutableBesideIt()
    {
        ClaudeLocation found = Locator(null, $"{Tools};{Npm}", Path.Combine(Npm, "claude.cmd"), NpmTarget, Fixed).Find();

        Assert.That((found.Path, found.Rule), Is.EqualTo((NpmTarget, (ClaudeLocatorRule?)ClaudeLocatorRule.BesideShim)));
    }

    [Test]
    public void Find_IgnoresAShimWithNoExecutableBesideIt()
    {
        ClaudeLocation found = Locator(null, Npm, Path.Combine(Npm, "claude.cmd"), Fixed).Find();

        Assert.That((found.Path, found.Rule), Is.EqualTo((Fixed, (ClaudeLocatorRule?)ClaudeLocatorRule.FixedLocation)));
    }

    [Test]
    public void Find_FallsToTheFixedLocationWhenPathHasNothing()
    {
        ClaudeLocation found = Locator(null, Tools, Fixed).Find();

        Assert.That((found.Path, found.Rule), Is.EqualTo((Fixed, (ClaudeLocatorRule?)ClaudeLocatorRule.FixedLocation)));
    }

    [Test]
    public void Find_NamesEveryPlaceTriedWhenNothingIsFound()
    {
        ClaudeLocation found = Locator(null, $"{Tools};relative\\dir;{Npm}", Path.Combine(Npm, "claude.cmd")).Find();

        Assert.Multiple(() =>
        {
            Assert.That(found.Path, Is.Null);
            Assert.That(found.Tried, Is.EqualTo(new[]
            {
                Path.Combine(Tools, "claude.exe"),
                Path.Combine(Npm, "claude.exe"),
                $"{Path.Combine(Tools, "claude.cmd")} (no shim)",
                NpmTarget,
                Fixed,
            }));
            Assert.That(found.Failure, Does.Contain(string.Join("; ", found.Tried)));
        });
    }

    [Test]
    public void Locate_ReturnsWhatFindFound()
    {
        Assert.That(Locator(null, Npm, Path.Combine(Npm, "claude.cmd"), NpmTarget).Locate(), Is.EqualTo(NpmTarget));
    }

    private static ClaudeLocator Locator(string? configured, string path, params string[] files)
    {
        HashSet<string> existing = new(files, StringComparer.OrdinalIgnoreCase);

        return new ClaudeLocator(configured, new ClaudeLocatorEnvironment(() => path, Profile, existing.Contains));
    }
}
