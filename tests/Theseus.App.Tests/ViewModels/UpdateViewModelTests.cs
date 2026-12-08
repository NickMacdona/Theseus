using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Updates;

namespace Theseus.Tests.ViewModels;

[TestFixture]
public class UpdateViewModelTests
{
    private const string Running = "2026.10.28.20000";

    [Test]
    public async Task CheckAsync_OffersANewerRelease()
    {
        UpdateViewModel updates = Updates(Release("2026.10.29.100"));

        await updates.CheckAsync();

        Assert.That(updates.IsOffered, Is.True);
        Assert.That(updates.OfferText, Is.EqualTo("Theseus 2026.10.29.100 is available (you have 2026.10.28.20000)."));
    }

    [Test]
    public async Task CheckAsync_OffersNothingWhenThisIsTheNewest()
    {
        UpdateViewModel updates = Updates(Release(Running));

        await updates.CheckAsync();

        Assert.That(updates.IsOffered, Is.False);
    }

    [Test]
    public async Task Later_PutsThatVersionAsideButNotANewerOne()
    {
        Feed feed = new Feed(Release("2026.10.29.100"));
        UpdateViewModel updates = new UpdateViewModel(feed, Running, Path.GetTempPath(), _ => { });
        await updates.CheckAsync();

        updates.LaterCommand.Execute(null);
        await updates.CheckAsync();

        Assert.That(updates.IsOffered, Is.False);

        feed.Latest = Release("2026.10.30.100");
        await updates.CheckAsync();

        Assert.That(updates.Offer!.Version, Is.EqualTo("2026.10.30.100"));
    }

    [Test]
    public async Task CheckNowAsync_SaysUpToDate()
    {
        List<string> said = new List<string>();
        UpdateViewModel updates = Updates(Release(Running));
        updates.Said = said.Add;

        await updates.CheckNowAsync();

        Assert.That(said, Is.EqualTo(new[] { $"Theseus {Running} is up to date." }));
        Assert.That(updates.IsOffered, Is.False);
    }

    [Test]
    public async Task CheckNowAsync_OffersAVersionPutAsideWithLater()
    {
        UpdateViewModel updates = Updates(Release("2026.10.29.100"));
        await updates.CheckAsync();
        updates.LaterCommand.Execute(null);

        string answer = await updates.CheckNowAsync();

        Assert.That(answer, Is.EqualTo("Theseus 2026.10.29.100 is available."));
        Assert.That(updates.IsOffered, Is.True, "asking by hand is changing your mind about Later");
    }

    [Test]
    public async Task CheckNowAsync_SaysWhenTheCheckFailedRatherThanUpToDate()
    {
        UpdateViewModel updates = new UpdateViewModel(new Feed(null!) { Failure = new HttpRequestException("No such host is known.") },
            Running, Path.GetTempPath(), _ => { });

        string answer = await updates.CheckNowAsync();

        Assert.That(answer, Is.EqualTo("Could not check for updates: No such host is known."));
    }

    [Test]
    public void AnInstallerThatCannotBeStarted_IsSaid_NotThrown_SoTheseusKeepsRunning()
    {
        string? why = UpdateInstaller.Start(@"C:\updates\Theseus.msi", @"C:\Program Files\Theseus\Theseus.exe", 4242, @"C:\logs",
            _ => throw new System.ComponentModel.Win32Exception("The request is not supported."));

        Assert.That(why, Is.EqualTo("The update's installer could not be started: The request is not supported."));
    }

    [Test]
    public void AFailedInstall_IsShownAsAnError_AndTheUpdateCanBeTriedAgain()
    {
        UpdateViewModel updates = Updates(Release("2026.10.29.100"));

        updates.InstallFailed("The update's installer could not be started: The request is not supported.");

        Assert.That((updates.Severity, updates.Status), Is.EqualTo((NoticeSeverity.Error,
            "The update's installer could not be started: The request is not supported. Nothing was installed, and Theseus keeps running.")));
    }

    [Test]
    public void Script_QuotesPathsSoNothingInThemIsExpanded()
    {
        string script = UpdateInstaller.Script(@"C:\Users\o'brien\$updates\Theseus.msi", @"C:\Program Files\Theseus\Theseus.exe", 4242,
            @"C:\logs");

        Assert.That(script, Does.Contain(@"C:\Users\o''brien\$updates\Theseus.msi"));
        Assert.That(script, Does.Contain(@"Start-Process -FilePath 'C:\Program Files\Theseus\Theseus.exe'"));
        Assert.That(script, Does.Contain("Wait-Process -Id 4242"));
        Assert.That(script, Does.Contain("-Verb RunAs -Wait"));
    }

    [Test]
    public void Script_KeepsAnInstallLogInTheLogsFolder_AndWritesTheCommandAndHowItEnded()
    {
        string script = UpdateInstaller.Script(@"C:\data\updates\Theseus-2026.12.05.100.msi", @"C:\Program Files\Theseus\Theseus.exe", 4242,
            @"C:\data\logs");

        Assert.Multiple(() =>
        {
            Assert.That(script, Does.Contain(@"/l*v ""C:\data\logs\install-Theseus-2026.12.05.100.log"""));
            Assert.That(script, Does.Contain("$ending = [string]$installer.ExitCode"));
            Assert.That(script, Does.Contain(@"Set-Content -LiteralPath 'C:\data\logs\install-result.txt'"));
        });
    }

    [Test]
    public async Task AnUpdate_IsPreparedOffTheWindowBeforeItsInstallerRuns_AndSaysSo()
    {
        byte[] installer = Encoding.ASCII.GetBytes("an installer no one has signed");
        List<string> said = [];
        TaskCompletionSource installed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string folder = Path.Combine(Path.GetTempPath(), $"theseus-update-{Guid.NewGuid():N}");
        UpdateViewModel? updates = null;
        updates = new UpdateViewModel(new InstallerFeed(Release("2026.10.29.100"), installer, Hash(installer)), Running, folder,
            _ =>
            {
                said.Add(updates!.Status);
                installed.SetResult();
            },
            prepare: () =>
            {
                said.Add(updates!.Status);

                return Task.CompletedTask;
            });

        try
        {
            await updates.CheckAsync();
            updates.UpdateCommand.Execute(null);
            await installed.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.That(said, Is.EqualTo(new[]
            {
                "Preparing the update: keeping a copy of your data first…",
                "Installing: Windows will ask for permission, then Theseus restarts.",
            }));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Test]
    public async Task CheckAsync_WithdrawsAnOfferWhenTheFeedNoLongerAnswersWithANewerRelease()
    {
        Feed feed = new Feed(Release("2026.10.29.100"));
        UpdateViewModel updates = new UpdateViewModel(feed, Running, Path.GetTempPath(), _ => { });
        await updates.CheckAsync();

        feed.Latest = Release(Running);
        await updates.CheckAsync();

        Assert.That(updates.IsOffered, Is.False);
    }

    [Test]
    public async Task CheckAsync_KeepsAnOfferWhenTheCheckFails()
    {
        Feed feed = new Feed(Release("2026.10.29.100"));
        UpdateViewModel updates = new UpdateViewModel(feed, Running, Path.GetTempPath(), _ => { });
        await updates.CheckAsync();

        feed.Latest = null;
        await updates.CheckAsync();

        Assert.That(updates.IsOffered, Is.True);
    }

    [Test]
    public async Task CheckNowAsync_SayingUpToDateWithdrawsAnEarlierOffer()
    {
        Feed feed = new Feed(Release("2026.10.29.100"));
        UpdateViewModel updates = new UpdateViewModel(feed, Running, Path.GetTempPath(), _ => { });
        await updates.CheckAsync();

        feed.Latest = Release(Running);
        string answer = await updates.CheckNowAsync();

        Assert.That(answer, Is.EqualTo($"Theseus {Running} is up to date."));
        Assert.That(updates.IsOffered, Is.False);
    }

    [Test]
    public async Task TheQuietCheck_OffersANewerRelease_AndAFailureSaysNothing()
    {
        Feed feed = new Feed(Release("2026.10.29.100"));
        List<string> said = new List<string>();
        UpdateViewModel updates = new UpdateViewModel(feed, Running, Path.GetTempPath(), _ => { }) { Said = said.Add };

        await updates.CheckQuietlyAsync();

        Assert.That(updates.Offer!.Version, Is.EqualTo("2026.10.29.100"));

        feed.Failure = new HttpRequestException("offline");

        Assert.DoesNotThrowAsync(updates.CheckQuietlyAsync);
        Assert.That((updates.IsOffered, said.Count), Is.EqualTo((true, 0)));
    }

    [Test]
    public async Task TheRefreshCheck_SaysANewerReleaseIsOffered()
    {
        UpdateViewModel updates = Updates(Release("2026.10.29.100"));

        string found = await updates.CheckForRefreshAsync();

        Assert.That((found, updates.IsOffered), Is.EqualTo(("Theseus 2026.10.29.100 is available (you have 2026.10.28.20000).", true)));
    }

    [Test]
    public async Task TheRefreshCheck_SaysUpToDate()
    {
        string found = await Updates(Release(Running)).CheckForRefreshAsync();

        Assert.That(found, Is.EqualTo($"Theseus {Running} is up to date."));
    }

    [Test]
    public async Task TheRefreshCheck_SaysAVersionPutAsideIsStillThere_RatherThanUpToDate()
    {
        UpdateViewModel updates = Updates(Release("2026.10.29.100"));
        await updates.CheckAsync();
        updates.LaterCommand.Execute(null);

        string found = await updates.CheckForRefreshAsync();

        Assert.That((found, updates.IsOffered), Is.EqualTo(("Theseus 2026.10.29.100 is available; you chose Later for it.", false)));
    }

    [Test]
    public async Task TheRefreshCheck_SaysAFailedCheckFailed_RatherThanUpToDate()
    {
        Feed feed = new Feed(Release(Running)) { Failure = new HttpRequestException("offline") };
        UpdateViewModel updates = new UpdateViewModel(feed, Running, Path.GetTempPath(), _ => { });

        string found = await updates.CheckForRefreshAsync();

        Assert.That(found, Is.EqualTo("Could not check for a new version: offline"));
    }

    [Test]
    public async Task TheRefreshCheck_WithNoRelease_SaysSo()
    {
        Feed feed = new Feed(Release(Running)) { Latest = null };

        string found = await new UpdateViewModel(feed, Running, Path.GetTempPath(), _ => { }).CheckForRefreshAsync();

        Assert.That(found, Is.EqualTo("No published release of Theseus was found."));
    }

    [Test]
    public async Task AnUnsignedInstaller_ThatMatchesItsChecksum_IsInstalled()
    {
        byte[] installer = Encoding.ASCII.GetBytes("an installer no one has signed");
        TaskCompletionSource<string> installed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string folder = Path.Combine(Path.GetTempPath(), $"theseus-update-{Guid.NewGuid():N}");
        UpdateViewModel updates = new(new InstallerFeed(Release("2026.10.29.100"), installer, Hash(installer)), Running, folder,
            installed.SetResult);

        try
        {
            await updates.CheckAsync();
            updates.UpdateCommand.Execute(null);

            string path = await installed.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.That(await File.ReadAllBytesAsync(path), Is.EqualTo(installer));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Test]
    public async Task AnInstaller_ThatDoesNotMatchItsChecksum_IsRefused_AndNothingIsInstalled()
    {
        byte[] installer = Encoding.ASCII.GetBytes("an installer changed on the way");
        bool installed = false;
        string folder = Path.Combine(Path.GetTempPath(), $"theseus-update-{Guid.NewGuid():N}");
        UpdateViewModel updates = new(new InstallerFeed(Release("2026.10.29.100"), installer, new string('0', 64)), Running,
            folder, _ => installed = true);
        TaskCompletionSource refused = new(TaskCreationOptions.RunContinuationsAsynchronously);
        updates.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(UpdateViewModel.Status) && updates.Status.Contains("SHA-256", StringComparison.Ordinal))
            {
                refused.TrySetResult();
            }
        };

        await updates.CheckAsync();
        updates.UpdateCommand.Execute(null);
        await refused.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.That(installed, Is.False);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static UpdateViewModel Updates(AvailableRelease latest) =>
        new(new Feed(latest), Running, Path.GetTempPath(), _ => { });

    private static AvailableRelease Release(string version) =>
        new(version, new Uri($"https://example.com/v{version}/Theseus.msi"), new Uri($"https://example.com/v{version}/SHA256SUMS.txt"),
            new Uri($"https://example.com/v{version}"));

    private sealed class Feed(AvailableRelease latest) : IReleaseFeed
    {
        public AvailableRelease? Latest { get; set; } = latest;

        public Exception? Failure { get; set; }

        public Task<AvailableRelease?> LatestAsync(CancellationToken cancellationToken) =>
            Failure is null ? Task.FromResult(Latest) : Task.FromException<AvailableRelease?>(Failure);

        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken cancellationToken) => Task.FromResult(Array.Empty<byte>());
    }

    private sealed class InstallerFeed(AvailableRelease latest, byte[] installer, string hash) : IReleaseFeed
    {
        public Task<AvailableRelease?> LatestAsync(CancellationToken cancellationToken) => Task.FromResult<AvailableRelease?>(latest);

        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken cancellationToken) =>
            Task.FromResult(uri == latest.Installer ? installer : Encoding.ASCII.GetBytes($"{hash}  Theseus.msi\n"));
    }
}
