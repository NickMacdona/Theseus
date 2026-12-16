using Theseus.App.Features;
using Theseus.App.Features.Board;
using Theseus.Tests.Inbox;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Attention;
using Theseus.Core.Cards;
using Theseus.Core.Colour;
using Theseus.Core.Domain;
using Theseus.Core.Features;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Core.Transcripts;
using Theseus.Core.Messaging;
using Theseus.Core.Persistence;
using Theseus.Core.Sessions;
using Theseus.Core.Settings;
using Theseus.Core.Stopping;
using Theseus.Core.Terminal;

namespace Theseus.Tests.Features;

/// <summary>
/// The whole shell over a temp folder: real stores, no terminal, no Claude Code, and a launch pipe
/// of its own name. It finds nothing to launch, so nothing in it can start a session.
/// </summary>
internal sealed class ShellFixture : IAsyncDisposable
{
    private readonly LaunchCoordinator _launcher;
    private readonly PlanStore _plans;

    /// <param name="launchable">
    /// Everything a launch needs is found, so Start gets as far as starting the terminal, which is a
    /// file that does not exist: the launch is attempted and refused, and nothing is started.
    /// </param>
    public ShellFixture(PackBinding? pack = null, bool launchable = false)
    {
        Root = Path.Combine(Path.GetTempPath(), $"theseus-shell-{Guid.NewGuid():N}");
        Paths = new TheseusPaths(Path.Combine(Root, "data"), Path.Combine(Root, "claude"));
        Directory.CreateDirectory(Paths.DataDirectory);
        Directory.CreateDirectory(Paths.ClaudeHome);

        SettingsStore settings = new(Paths.SettingsFile, Paths.WorkstreamsDirectory);
        settings.Write(settings.Read() with { Lanes = ["New", "Doing"], Areas = ["Work"] });
        Directory.CreateDirectory(settings.Read().PlanDirectory);

        _plans = new PlanStore(settings.Read().PlanDirectory);
        RunLog runs = new(Paths.RunsFile);
        FixedClock clock = new();

        MessageKinds kinds = new();
        Mailbox = new FileSessionMailbox(Paths.MailboxRoot, kinds);
        MailboxStopRequests stops = new(Mailbox, Paths, clock);

        Board = new BoardViewModel(_plans, new BoardStore(Paths.BoardFile), settings);
        SessionsViewModel sessions = new(new NoSessions(), new NoTitles());

        string launcherPath = Path.Combine(Root, launchable ? "launcher.exe" : "missing-launcher.exe");

        if (launchable)
        {
            File.WriteAllText(launcherPath, string.Empty);
        }

        _launcher = new LaunchCoordinator(
            new SilentSink(),
            launchable ? new MissingTerminal(Path.Combine(Root, "no-terminal.exe")) : new NoTerminal(),
            launchable ? new FoundClaude(launcherPath) : new NoClaude(),
            new SessionIdFactory(),
            runs,
            clock,
            $"theseus-test-{Guid.NewGuid():N}",
            launcherPath,
            Paths.ProjectsDirectory,
            settings);

        Shell = new ShellViewModel(Board, sessions, settings, _launcher, _plans, runs,
            new SessionTodoReader(Paths.TasksDirectory), new TabColourAllocator(),
            new RunEndings(DateTimeOffset.UtcNow), Paths, stops);

        Facets = new CardFacetBoard();
        Presenter = new CardFacetPresenter(Board, Facets);

        Registry = new FeatureRegistry();
        new SharedServices(Paths, clock, settings, _plans, runs, stops, Board, sessions, Shell, new NoRefreshRequests(),
            Mailbox, kinds, pack ?? PackBinding.None.Instance, new TranscriptFollower(Paths, Paths.TranscriptOffsetsFile), Desktop)
            .AddTo(Registry);
    }

    public FileSessionMailbox Mailbox { get; }

    /// <summary>Stands in for the taskbar and the notification area, which no test may touch.</summary>
    public RecordingDesktop Desktop { get; } = new();

    public LaunchCoordinator Launcher => _launcher;

    public string Root { get; }

    public TheseusPaths Paths { get; }

    public BoardViewModel Board { get; }

    public ShellViewModel Shell { get; }

    public CardFacetBoard Facets { get; }

    public CardFacetPresenter Presenter { get; }

    /// <summary>Holds every shared service, registered the way the application registers them.</summary>
    public FeatureRegistry Registry { get; }

    public ShellFixture WithCard(string key, string title)
    {
        _plans.Write(key, new SessionPlan(1, title, "#208DD7", Root, [], null,
            DateTimeOffset.UnixEpoch.ToString("O"), "Carry on."));

        return this;
    }

    /// <summary>Runs the board module and then these, and hands the shell what they registered.</summary>
    public void Run(params IFeatureModule[] modules)
    {
        Registry.Run([new BoardModule(), .. modules]);
        Shell.Regions = ShellRegions.From(Registry);
    }

    /// <summary>Runs every module the application lists, in its order.</summary>
    public void RunAll()
    {
        Registry.Run(FeatureModules.All);
        Shell.Regions = ShellRegions.From(Registry);
    }

    public async ValueTask DisposeAsync()
    {
        IReadOnlyList<string> notStopped = await ModuleStops.StopAllAsync(Registry.Contributions<ModuleStop>(), ModuleStops.DefaultLimit);

        await _launcher.DisposeAsync();

        Assert.That(notStopped, Is.Empty, "a module left something running after the fixture was disposed");

        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private sealed class FixedClock : ISystemClock
    {
        public DateTimeOffset UtcNow => new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);
    }

    private sealed class NoRefreshRequests : IRefreshRequests
    {
        public void Request(string reason)
        {
        }
    }

    private sealed class NoSessions : ISessionRegistryReader
    {
        public SessionRegistrySnapshot Read() => SessionRegistrySnapshot.Empty;
    }

    private sealed class NoTitles : IConsoleTitleReader
    {
        public string? Read(int processId) => null;
    }

    private sealed class NoTerminal : ITerminalResolver
    {
        public TerminalResolution Resolve() => new(string.Empty, TerminalSource.None, 0);
    }

    internal sealed class NoClaude : IClaudeLocator
    {
        public const string Failure = "Claude Code was not found. Tried: nowhere, this is a test.";

        public string? Locate() => null;

        public ClaudeLocation Find() => ClaudeLocation.Missing(Failure, []);
    }

    private sealed class MissingTerminal(string path) : ITerminalResolver
    {
        public TerminalResolution Resolve() => new(path, TerminalSource.RunningInstance, 1);
    }

    private sealed class FoundClaude(string path) : IClaudeLocator
    {
        public string? Locate() => path;

        public ClaudeLocation Find() => ClaudeLocation.Found(path, ClaudeLocatorRule.Configured, [path]);
    }

    private sealed class SilentSink : ILaunchEventSink
    {
        public void ShimConnected(string ticket, int shimProcessId)
        {
        }

        public void TicketRefused(string ticket, string reason)
        {
        }

        public void TicketLapsed(string ticket, string workstreamKey)
        {
        }

        public void Started(string ticket, StartedPayload payload)
        {
        }

        public void Reminted(string ticket, RemintedPayload payload)
        {
        }

        public void Exited(string ticket, ExitedPayload payload)
        {
        }

        public void Disconnected(string ticket)
        {
        }
    }
}
