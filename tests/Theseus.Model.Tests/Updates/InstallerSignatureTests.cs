using System.Security.Cryptography;
using System.Text;
using Theseus.Model.Updates;

namespace Theseus.Tests.Updates;

/// <summary>
/// The installer runs elevated, so a matching hash is not enough: the hash comes from the same release that could have
/// been substituted. Its Authenticode signature and publisher are checked before anything hands it to msiexec.
/// </summary>
[TestFixture]
public class InstallerSignatureTests
{
    // dotnet.exe's signing certificate's common name.
    private const string DotnetSigner = ".NET";

    private static readonly Uri Msi = new("https://example.com/v2026.12.01.100/Theseus.msi");
    private static readonly Uri Sums = new("https://example.com/v2026.12.01.100/SHA256SUMS.txt");

    private string _directory = string.Empty;

    [SetUp]
    public void SetUp() => _directory = Path.Combine(Path.GetTempPath(), $"theseus-signature-{Guid.NewGuid():N}");

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Test]
    public void AValidlyHashedButUnsignedInstaller_IsRefused_AndNotLeftToRun()
    {
        byte[] installer = Encoding.ASCII.GetBytes("an installer with a published hash and no signature");
        Feed feed = new(installer, $"{Convert.ToHexStringLower(SHA256.HashData(installer))}  Theseus.msi");

        InvalidDataException refusal = Assert.ThrowsAsync<InvalidDataException>(() => UpdateDownloader.FetchAsync(
            feed, Release(), _directory, new AuthenticodeSignature(AuthenticodeSignature.TheseusPublisher), CancellationToken.None))!;

        Assert.That(refusal.Message, Does.Contain("not signed"));
        Assert.That(Directory.Exists(_directory) ? Directory.GetFiles(_directory) : [], Is.Empty, "the refused installer is not left behind");
    }

    [Test]
    public void AFileSignedByAnotherPublisher_IsRefused_NamingWhoSignedIt()
    {
        string signed = MicrosoftSignedFile();

        string? refusal = new AuthenticodeSignature(AuthenticodeSignature.TheseusPublisher).Refusal(signed);

        Assert.That(refusal, Does.Contain($"signed by {DotnetSigner}, not {AuthenticodeSignature.TheseusPublisher}"));
    }

    [Test]
    public void AFileSignedByTheExpectedPublisher_IsAccepted()
    {
        string signed = MicrosoftSignedFile();

        Assert.That(new AuthenticodeSignature(DotnetSigner).Refusal(signed), Is.Null);
    }

    private static string MicrosoftSignedFile()
    {
        string dotnet = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");

        if (!File.Exists(dotnet))
        {
            Assert.Ignore("No Microsoft-signed dotnet.exe here to check a real signature against.");
        }

        return dotnet;
    }

    private static AvailableRelease Release() =>
        new("2026.12.01.100", Msi, Sums, new Uri("https://example.com/release"));

    private sealed class Feed(byte[] installer, string sums) : IReleaseFeed
    {
        public Task<AvailableRelease?> LatestAsync(CancellationToken cancellationToken) =>
            Task.FromResult<AvailableRelease?>(Release());

        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken cancellationToken) =>
            Task.FromResult(uri == Msi ? installer : Encoding.ASCII.GetBytes(sums));
    }
}
