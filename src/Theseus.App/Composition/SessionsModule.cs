using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Diagnostics;
using Theseus.Model.Launching;
using Theseus.Model.Links;
using Theseus.Model.Messaging;
using Theseus.Model.Persistence;
using Theseus.Model.Sessions;
using Theseus.Model.Settings;
using Theseus.Model.Terminal;

namespace Theseus.App.Composition;

/// <summary>Sessions: the registry, the run log, the launcher that starts tabs, and the taskbar's session list.</summary>
public sealed class SessionsModule(StartupState startup)
{
    /// <summary>Registers the sessions' objects.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton(_ => new SessionsViewModel(
            new SessionRegistryReader(SessionRegistryReader.DefaultDirectory, new ProcessProbe()),
            new ConsoleTitleReader()));
        services.AddSingleton(provider => new RunLog(startup.Files.Claim("runs.jsonl")));
        services.AddSingleton(provider => new BoardLaunchEventSink(provider.GetRequiredService<BoardViewModel>(),
            startup.Dispatcher, provider.GetRequiredService<RunLog>()));
        services.AddSingleton(provider =>
        {
            BoardLaunchEventSink sink = provider.GetRequiredService<BoardLaunchEventSink>();

            return new LaunchCoordinator(
                sink,
                new CachedTerminalResolver(new TerminalResolver(startup.Current.TerminalExecutablePath), new SystemClock()),
                new ClaudeLocator(startup.Current.ClaudeExecutablePath),
                new SessionIdFactory(),
                provider.GetRequiredService<RunLog>(),
                new SystemClock(),
                ShimProtocol.DefaultPipeName,
                startup.LauncherPath,
                provider.GetRequiredService<SettingsStore>(),
                new ProcessLauncher(),
                sink.Expect);
        });
    }

    /// <summary>Copies the launcher into the data folder and clears away copies no tab still runs.</summary>
    public void ClearUpLauncher()
    {
        startup.LauncherPath = LauncherKit.Prepare(
            Path.Combine(AppContext.BaseDirectory, "Theseus.Launcher.exe"),
            Path.Combine(startup.DataDirectory, "launcher"));
        LauncherClearUp.Run(Path.Combine(startup.DataDirectory, "launcher"), startup.LauncherPath, DateTimeOffset.UtcNow);
        startup.Steps.Mark("launcher clear-up", StartupState.StartUp);
    }

    /// <summary>What the launcher and its events need from the shell, the links and the chains.</summary>
    public void WireLaunches(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();
        BoardLaunchEventSink sink = services.GetRequiredService<BoardLaunchEventSink>();
        LinkBook links = services.GetRequiredService<LinkBook>();
        ChainsViewModel chains = services.GetRequiredService<ChainsViewModel>();
        LaunchCoordinator launcher = services.GetRequiredService<LaunchCoordinator>();

        sink.StartLost = shell.StartLost;
        shell.RunsChecksItself = true;
        shell.AskChecklist = model =>
            new ChecklistWindow(model) { Owner = startup.ActiveWindow }
                .ShowDialog() == true ? model.Ticked : null;
        sink.InFlight = launcher.InFlight;
        links.Changed += (_, _) =>
        {
            if (!startup.Dispatcher.CheckAccess())
            {
                startup.Dispatcher.BeginInvoke(shell.RefreshInBackground);
            }
        };
        launcher.RelatedFor = chains.RelatedParagraph;
        launcher.RelatedSince = chains.RelatedSince;
        launcher.TrustFolders = folders => shell.Settings.FolderTrust?.KeepLaunch(folders);
    }

    /// <summary>Says so when Theseus itself was started from inside a Claude Code session.</summary>
    public void WarnOfChildSession(IServiceProvider services)
    {
        if (ChildSessionCheck.Warning() is { } warning)
        {
            startup.Warning("{Warning}", warning);
            services.GetRequiredService<ShellViewModel>().Warn(warning);
        }
    }

    /// <summary>Reads the board again whenever Claude Code's session registry changes.</summary>
    public void WatchRegistry(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();

        startup.Watcher = new SessionRegistryWatcher(
            SessionRegistryReader.DefaultDirectory,
            new SessionRegistryReader(SessionRegistryReader.DefaultDirectory, new ProcessProbe()));

        startup.Watcher.Changed += (_, _) => startup.Dispatcher.BeginInvoke(shell.RefreshInBackground);
    }

    /// <summary>The taskbar's list of running sessions, kept current.</summary>
    public void ShowJumpList(IServiceProvider services)
    {
        Application app = startup.App!;
        SessionsViewModel sessions = services.GetRequiredService<SessionsViewModel>();

        SessionJumpList.Show(app, sessions.Snapshot.Live);
        sessions.Refreshed += (_, _) => SessionJumpList.Show(app, sessions.Snapshot.Live);
    }
}
