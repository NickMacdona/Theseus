using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>Where the method is read from.</summary>
[TestFixture]
public class MethodFolderTests
{
    [Test]
    public void TheSetting_IsUsedWhenItIsSet()
    {
        Assert.That(new MethodFolder(() => @"C:\clone", () => @"C:\plugin").Find(), Is.EqualTo(new MethodLocation(@"C:\clone", false)));
    }

    [Test]
    public void TheInstalledPlugin_IsUsedOtherwise_AndSaidToBeACopy()
    {
        MethodLocation found = new MethodFolder(() => " ", () => @"C:\plugin").Find()!;

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.EqualTo(new MethodLocation(@"C:\plugin", true)));
            Assert.That(found.Said, Does.Contain("replaced when the plugin updates"));
        });
    }

    [Test]
    public void NeitherSays_SoThereIsNoMethod()
    {
        Assert.That(new MethodFolder(() => string.Empty, () => null).Find(), Is.Null);
    }
}
