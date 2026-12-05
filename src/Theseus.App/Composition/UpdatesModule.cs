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
        string logs = Path.Combine(startup.DataDirectory, "logs");
        SayLastInstall(shell, logs);

        UpdateViewModel? updates = null;
        updates = new UpdateViewModel(startup.Releases, AppVersion.Current, Path.Combine(startup.DataDirectory, "updates"), msi =>
        {
            if (UpdateInstaller.Start(msi, Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Theseus.exe"),
                    Environment.ProcessId, logs) is { } notStarted)
            {
                updates!.InstallFailed(notStarted);

                return;
            }

            startup.MainWindow?.Close();
        }, prepare: () => Task.Run(() => startup.Snapshots?.TakeInTime("update")));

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

    // What the update helper wrote after the last install, read once: said on the board when the update did not install.
    private void SayLastInstall(ShellViewModel shell, string logs)
    {
        string path = Path.Combine(logs, InstallResult.FileName);

        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            string[] lines = File.ReadAllLines(path);
            File.Delete(path);

            if (lines.Length < 3)
            {
                return;
            }

            InstallResult result = new InstallResult(lines[0].Trim(), lines[1].Trim(), lines[2].Trim());

            startup.Information("The last update ran {Command} and it ended {Ending}; the install log is {Log}", result.Command, result.Ending,
                result.Log);

            if (result.Failure is { } failure)
            {
                shell.Warn(failure);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            startup.Warning(exception, "Could not read what the last update left in {Path}", path);
        }
    }
}
