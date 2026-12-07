using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>A method file's relative links, pointed at the screen.</summary>
[TestFixture]
public class MethodLinksTests
{
    private static readonly MethodLinks Links = new(
        new Dictionary<string, string> { ["method/project.md"] = "project-format" },
        ["method/project.md", "method/other.txt"]);

    [Test]
    public void ALinkToAFileWithAPage_GoesToThePage()
    {
        Assert.That(Links.Rewrite("[p](project.md)", "method/README.md"), Is.EqualTo("[p](theseus-method:project-format)"));
    }

    [Test]
    public void ALinkUpAFolder_IsResolved()
    {
        Assert.That(Links.Rewrite("[p](../project.md#shape)", "method/starter/project.md"), Is.EqualTo("[p](theseus-method:project-format)"));
    }

    [Test]
    public void ALinkToAMethodFileWithNoPage_OpensTheFile()
    {
        Assert.That(Links.Rewrite("[o](other.txt)", "method/README.md"), Is.EqualTo("[o](theseus-file:method/other.txt)"));
    }

    [Test]
    public void AWebLink_AndALinkToNoFile_AreLeftAsWritten()
    {
        Assert.That(Links.Rewrite("[w](https://example.com) [n](nowhere.md)", "method/README.md"),
            Is.EqualTo("[w](https://example.com) [n](nowhere.md)"));
    }
}
