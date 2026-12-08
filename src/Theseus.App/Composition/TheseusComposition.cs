using Microsoft.Extensions.DependencyInjection;

namespace Theseus.App.Composition;

/// <summary>
/// The composition root: each feature's module says how its objects are built, and <see cref="Start"/> wires them in
/// the order Theseus has always started, since a store opens only after the start-up snapshot and the board is built
/// only after the migration that may rewrite the settings it reads.
/// </summary>
public sealed class TheseusComposition
{
    private readonly StartupState _startup;
    private readonly FrameModule _frame;
    private readonly BoardModule _board;
    private readonly SessionsModule _sessions;
    private readonly LinksModule _links;
    private readonly WorkstreamsModule _workstreams;
    private readonly ProposalsModule _proposals;
    private readonly GuardsModule _guards;
    private readonly SettingsModule _settings;
    private readonly MachineModule _machine;
    private readonly LocksModule _locks;
    private readonly ProjectsModule _projects;
    private readonly DutiesModule _duties;
    private readonly TimeModule _time;
    private readonly MethodModule _method;
    private readonly ServerModule _server;
    private readonly RunsModule _runs;
    private readonly UpdatesModule _updates;

    /// <summary>Creates the modules of one start.</summary>
    public TheseusComposition(StartupState startup)
    {
        _startup = startup;
        _frame = new FrameModule(startup);
        _board = new BoardModule(startup);
        _sessions = new SessionsModule(startup);
        _links = new LinksModule(startup);
        _workstreams = new WorkstreamsModule(startup);
        _proposals = new ProposalsModule(startup);
        _guards = new GuardsModule(startup);
        _settings = new SettingsModule(startup);
        _machine = new MachineModule(startup);
        _locks = new LocksModule(startup);
        _projects = new ProjectsModule(startup);
        _duties = new DutiesModule(startup);
        _time = new TimeModule(startup, _projects);
        _method = new MethodModule(startup);
        _server = new ServerModule(startup, _time);
        _runs = new RunsModule(startup);
        _updates = new UpdatesModule(startup);
    }

    /// <summary>Every object a start builds, as each feature's module registers it.</summary>
    public IServiceCollection Services()
    {
        ServiceCollection services = new();
        services.AddSingleton(_startup);
        _frame.Register(services);
        _board.Register(services);
        _sessions.Register(services);
        _links.Register(services);
        _workstreams.Register(services);
        _proposals.Register(services);
        _machine.Register(services);
        _locks.Register(services);
        _projects.Register(services);
        _duties.Register(services);
        _time.Register(services);
        _server.Register(services);

        return services;
    }

    /// <summary>Builds and wires everything, then shows the main window.</summary>
    public void Start()
    {
        _frame.RestoreAndSnapshot();
        _startup.Doing("Preparing the session launcher…");
        _sessions.ClearUpLauncher();

        // Not disposed: what it built runs until exit, and StartupState.Stop stops it in its own order.
        _startup.Doing("Reading your settings…");
        ServiceProvider services = Services().BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
        _board.Migrate(services);
        _startup.Doing("Building the board…");
        _frame.BuildShell(services);
        _links.Wire(services);
        _workstreams.Wire(services);
        _proposals.Wire(services);
        _sessions.WireLaunches(services);
        _sessions.WarnOfChildSession(services);
        _guards.WireConfirms(services);
        _settings.WireAutoMode(services);
        _frame.WireFirstRun(services);
        _settings.WireFolderTrust(services);
        _guards.SayNotice(services);
        _startup.Steps.Mark("services wired", StartupState.StartUp);
        _startup.Doing("Reading your cards and projects…");
        _frame.FirstDraw(services);
        _startup.Doing("Finding the sessions that are running…");
        _sessions.WatchRegistry(services);
        _machine.Wire(services);
        _locks.Wire(services);
        _projects.Wire(services);
        _duties.Wire(services);
        _time.WireStandup(services);
        _startup.Doing("Starting the server sessions talk to…");
        _server.WireHandler(services);
        _runs.Wire(services);
        _time.WireRecording(services);
        _time.WireTimeWindow(services);
        _server.Serve(services);
        _sessions.ShowJumpList(services);
        _updates.Wire(services);
        _workstreams.WireCiStatus(services);
        _method.Wire(services);
        _startup.Doing("Opening the board…");
        _frame.ShowWindow(services);
    }
}
