using Theseus.Model.Updates;

namespace Theseus.Tests.Updates;

[TestFixture]
public class InstallResultTests
{
    private const string Log = @"C:\data\logs\install-Theseus-2026.12.05.100.log";

    [TestCase("0")]
    [TestCase("3010")]
    public void AnInstallThatWentAhead_SaysNothingToTheOwner(string ending)
    {
        Assert.That(Result(ending).Failure, Is.Null);
    }

    [Test]
    public void AnInstallRefused_SaysSoInPlainWords_WithTheLogsPath()
    {
        Assert.That(Result("1603").Failure, Is.EqualTo("The update did not install: Windows Installer stopped with a fatal error (1603). "
                                                      + $"Theseus is still the version it was. The installer's log is {Log}."));
    }

    [Test]
    public void APermissionPromptCancelled_IsSaidAsThat()
    {
        Assert.That(Result("cancelled: The operation was canceled by the user.").Failure, Does.Contain("the permission prompt was cancelled"));
    }

    private static InstallResult Result(string ending) => new("msiexec.exe /i \"x.msi\"", ending, Log);
}
