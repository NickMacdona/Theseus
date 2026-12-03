using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Settings;
using Theseus.Model.Updates;

namespace Theseus.App.Composition;

/// <summary>Updates: checking the public releases and installing one.</summary>
public sealed class UpdatesModule(StartupState startup)
{
    /// <summary>
    /// Checks the public releases a minute after starting, so the board is up first, and every six
    /// hours after that. GitHub allows sixty unauthenticated calls an hour; this makes four a day.
    /// </summary>
    public void Wire(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();
        SettingsStore settings = services.GetRequiredService<SettingsStore>();

        startup.Releases = new GitHubReleaseFeed(AppVersion.Current, () => settings.Read().IncludePreReleases);

        UpdateViewModel? updates = null;
        updates = new UpdateViewModel(startup.Releases, AppVersion.Current, Path.Combine(startup.DataDirectory, "updates"), msi =>
        {
            startup.Snapshots?.Take("update");

            if (UpdateInstaller.Start(msi, Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Theseus.exe"),
                    Environment.ProcessId) is { } notStarted)
            {
                updates!.InstallFailed(notStarted);

                return;
            }

            startup.MainWindow?.Close();
        });

        updates.Said = shell.Say;
        shell.Updates = updates;

        System.Windows.Threading.DispatcherTimer timer = new() { Interval = TimeSpan.FromMinutes(1) };
        startup.UpdateTimer = timer;
        timer.Tick += async (_, _) =>
        {
            timer.Interval = TimeSpan.FromHours(6);
            await updates.CheckQuietlyAsync();
        };
        timer.Start();
    }
}
