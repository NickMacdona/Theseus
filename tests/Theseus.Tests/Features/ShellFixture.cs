using Theseus.App.Features;
using Theseus.App.Features.Board;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Attention;
using Theseus.Core.Cards;
using Theseus.Core.Colour;
using Theseus.Core.Domain;
using Theseus.Core.Features;
using Theseus.Core.Launching;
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

    public ShellFixture()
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

        Board = new BoardViewModel(_plans, new BoardStore(Paths.BoardFile), settings);
        SessionsViewModel sessions = new(new NoSessions(), new NoTitles());

        _launcher = new LaunchCoordinator(
            new SilentSink(),
            new NoTerminal(),
            new NoClaude(),
            new SessionIdFactory(),
            runs,
            clock,
            $"theseus-test-{Guid.NewGuid():N}",
            Path.Combine(Root, "missing-launcher.exe"),
            Paths.ProjectsDirectory,
            settings);

        Shell = new ShellViewModel(Board, sessions, settings, _launcher, _plans, runs,
            new SessionTodoReader(Paths.TasksDirectory), new TabColourAllocator(),
            new RunEndings(DateTimeOffset.UtcNow), Paths, new StopRequestStore(Paths.StopRequestsDirectory));

        Facets = new CardFacetBoard();
        Presenter = new CardFacetPresenter(Board, Facets);

        Registry = new FeatureRegistry();
        Registry.AddService(Paths);
        Registry.AddService<ISystemClock>(clock);
        Registry.AddService(Shell);
        Registry.AddService(new WorkLog(Paths.WorkFile));
        Registry.AddService(new AttentionLog(Paths.AttentionFile));
    }

    public string Root { get; }

    public TheseusPaths Paths { get; }

    public BoardViewModel Board { get; }

    public ShellViewModel Shell { get; }

    public CardFacetBoard Facets { get; }

    public CardFacetPresenter Presenter { get; }

    /// <summary>Holds what the board module needs. Add a feature's own services before running its module.</summary>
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

    public async ValueTask DisposeAsync()
    {
        await _launcher.DisposeAsync();

        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private sealed class FixedClock : ISystemClock
    {
        public DateTimeOffset UtcNow => new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);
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

    private sealed class NoClaude : IClaudeLocator
    {
        public string? Locate() => null;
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
