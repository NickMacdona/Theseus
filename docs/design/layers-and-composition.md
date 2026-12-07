[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Layers and composition

This page shows how Theseus is put together: its projects and what each may reference, where the code sits, how the
app builds and wires its objects at start-up, which threads do what, how state is kept on disk, and the two small
programs that run beside the app. The rules for where new code goes are on [Architecture](../architecture.md); this
page draws the code as it is.

Theseus exists to run many Claude Code sessions from one board. Three things make that work, and this page is about
all three: one object graph built once at start-up and owned by the UI thread; a refresh that reads the world (files,
processes, Claude Code's own records) off that thread and applies what it read on it; and a local server that lets
sessions read the board and ask it to act, without ever touching its state from another thread.

## Scenarios

Each scenario is one sequence diagram, naming the real classes and calls.

| Scenario | What it shows |
|---|---|
| [Cold start](#cold-start) | the order the app builds, migrates, draws and serves |
| [A second copy starts](#a-second-copy-starts) | a copy that gives way, and one that only brings a tab forward |
| [A snapshot is restored at start](#a-snapshot-is-restored-at-start) | the restore asked for in Options, applied before any store opens |
| [The data folder is migrated](#the-data-folder-is-migrated) | numbered migrations, and a data folder newer than the build |
| [A refresh pass](#a-refresh-pass) | reading steps off the UI thread, and asks merged into one more pass |
| [A session reads the board](#a-session-reads-the-board) | a tool call answered from the published snapshot |
| [A session asks the board to act](#a-session-asks-the-board-to-act) | a command run on the UI thread, and the board too busy to answer |
| [A durable save fails](#a-durable-save-fails) | a write refused by the disk, shown in the store-health bar |
| [A layout change is saved later](#a-layout-change-is-saved-later) | a deferred write, coalesced and flushed on close |
| [A data file does not read at start](#a-data-file-does-not-read-at-start) | an unreadable file kept safe, and the user's three ways out |
| [The tool server cannot listen](#the-tool-server-cannot-listen) | the port is taken, and sessions start without the tools |
| [A session works while Theseus is down](#a-session-works-while-theseus-is-down) | the hook answers for the absent app |
| [Shutting down](#shutting-down) | what closes, in which order |

## Code folders

- `src/Theseus.App/App.xaml.cs`, `src/Theseus.App/Composition` (the composition root and one module per feature),
  `src/Theseus.App/Platform`, `src/Theseus.App/Services` (the parts that host things)
- `src/Theseus.ViewModels` (command types and the UI dispatcher port)
- `src/Theseus.Model/Persistence`, `src/Theseus.Model/Abstractions`, `src/Theseus.Model/Diagnostics`,
  `src/Theseus.Model/Domain/BoardSnapshotSource.cs`, `src/Theseus.Model/Mcp`
- `src/Theseus.Infrastructure`, `src/Theseus.Server`, `src/Theseus.Contracts`
- `src/Theseus.Hook`, `src/Theseus.Launcher`
- `tests/Theseus.Architecture.Tests/Architecture` (the lists that pin the exceptions to the rules)

## The projects and what each may reference

```mermaid
flowchart TD
    App["Theseus.App<br/>WPF windows, the view models,<br/>composition root"]
    VM["Theseus.ViewModels<br/>command types, UI dispatcher port"]
    Model["Theseus.Model<br/>the object model, and most of the I/O"]
    Infra["Theseus.Infrastructure<br/>adapters: project files, Edge, git"]
    Server["Theseus.Server<br/>no code"]
    Contracts["Theseus.Contracts<br/>exchange files between processes"]
    Hook["Theseus.Hook.exe"]
    Launcher["Theseus.Launcher.exe"]

    App --> VM
    App --> Model
    App --> Contracts
    App -->|"only in App/Composition"| Infra
    App -->|"only in App/Composition"| Server
    App -.->|"build order only: copies the exe"| Hook
    App -.->|"build order only: copies the exe"| Launcher
    VM --> Model
    VM --> Contracts
    Infra --> Model
    Infra --> Contracts
    Server --> Model
    Server --> Contracts
    Model --> Contracts
    Hook --> Model
    Hook --> Contracts
    Launcher --> Model
    Launcher --> Contracts
```

Arrows are project references, and they are the compile-time wall between the layers. Contracts references nothing.
Model references only Contracts, plus three packages (ClosedXML, Serilog and its file sink). The App is the only
project that may see Infrastructure and Server, and only from `App/Composition`; the Architecture tests check this.
The App references the Hook and the Launcher so they build first and their programs are copied beside it; it uses
none of their types. Model and ViewModels have a list of banned calls (files, processes, the clock and so on). Model
has 87 files allowed to make such calls, listed in `src/Theseus.Model/BannedApiSuppressions.editorconfig`, and the list
may only shrink; ViewModels has none.

## Where the code sits

Much of the code is not in the project the layer table names. The view models live in `App/ViewModels`
(namespace `Theseus.App.ViewModels`), not in the ViewModels project, which holds only the command types and the
UI dispatcher port. The MCP tools and the lock routes live in `Model/Mcp` and `Model/Locks`, served by
`App/Services/McpHttpServer.cs`; the Server project has no code. Infrastructure holds the project-file adapters, the
board migrations, headless Edge and one git adapter. `tests/Theseus.Architecture.Tests/Architecture/LegacyFolders.txt`
lists every top-level folder that is neither a feature nor a structural folder; a new one fails the tests. The map below
shows which feature each of those Model folders mostly serves.

```mermaid
flowchart LR
    Domain["Model/Domain"] --> Workstreams
    Domain --> Board
    Domain --> Sessions
    Domain --> Runs
    Launching["Model/Launching"] --> Sessions
    Terminal["Model/Terminal"] --> Sessions
    Stopping["Model/Stopping"] --> Sessions
    Status["Model/Status"] --> Sessions
    Messaging["Model/Messaging"] --> Sessions
    Layout["Model/Layout"] --> Sessions
    Running["Model/Running"] --> Runs
    Budgets["Model/Budgets"] --> Runs
    Breakers["Model/Breakers"] --> Runs
    Worktrees["Model/Worktrees"] --> Repos
    CiStatus["Model/CiStatus"] --> Repos
    Usage["Model/Usage"] --> ClaudeCode
    Trust["Model/Trust"] --> ClaudeCode
    Instructions["Model/Instructions"] --> ClaudeCode
    Resources["Model/Resources"] --> Machine
    Attention["Model/Attention"] --> Time
    Reporting["Model/Reporting"] --> Time
    Kanban["Model/Kanban"] --> Projects
```

Several features are split between their own folder and one or more of these. Sessions has `Model/Sessions` but also
`Launching`, `Terminal`, `Stopping`, `Status`, `Messaging` and `Layout`. Runs has only its identifier in `Model/Runs`;
the headless runner, budgets and breakers sit in `Running`, `Budgets` and `Breakers`. ClaudeCode, Machine, Time and
Frame have no Model folder of their own. The rest hold structural pieces: `Abstractions` (interfaces the model needs),
`Persistence` (stores), `Diagnostics` (step timing and the log), `Markdown` (the Markdown document and diagram
drawing), `Setup` (first run) and `Mcp` (the MCP tools). This map is drawn from what the types in each folder are
about; the code does not record it.

## The order features depend in

```mermaid
flowchart TD
    Settings --> Workstreams
    Workstreams --> Repos
    Workstreams --> ClaudeCode
    Workstreams --> Machine
    Repos --> Sessions
    ClaudeCode --> Sessions
    Machine --> Sessions
    Sessions --> Runs
    Runs --> Links
    Runs --> Questions
    Runs --> Waits
    Links --> Proposals
    Questions --> Proposals
    Waits --> Proposals
    Proposals --> Locks
    Locks --> Projects
    Projects --> Duties
    Duties --> Guards
    Guards --> Time
    Time --> Board
    Board --> Updates
    Updates --> Frame

    Links -.->|"uses"| Board
    Settings -.->|"uses"| Links
```

Solid arrows show the order, lowest at the top: a feature may use only features above it. Links, Questions and Waits
are at one level, as are Repos, ClaudeCode and Machine. A lower feature hears of a higher one only through events. The
dashed arrows are the two references in Model that go the wrong way. They are listed in
`tests/Theseus.Architecture.Tests/Architecture/FeatureEdges.txt`, and a new one fails the tests.

## The model's namespaces

No namespace in `Theseus.Model` is in a dependency cycle: following the references from any namespace never leads back
to it. Each package below is a namespace of `Theseus.Model`, and each dashed arrow says the one at its tail uses the one
at its head. An arrow that a longer path already implies is left out, so the picture shows 64 of the 154 references.

```mermaid
flowchart TD
    Duties_UseCases["Duties.UseCases"]
    Projects_UseCases["Projects.UseCases"]
    Reporting_Time["Reporting.Time"]
    Abstractions -.-> Domain
    Attention -.-> Locks
    Board -.-> Primitives
    CiStatus -.-> Diagnostics
    Duties -.-> Settings
    Duties_UseCases -.-> Duties
    Duties_UseCases -.-> Projects_UseCases
    Guards -.-> Primitives
    Instructions -.-> Diagnostics
    Kanban -.-> Projects
    Launching -.-> Terminal
    Launching -.-> Trust
    Links -.-> Board
    Links -.-> Stopping
    Locks -.-> Persistence
    Locks -.-> Sessions
    Mcp -.-> Duties
    Mcp -.-> Projects
    Messaging -.-> Launching
    Method -.-> Guards
    Method -.-> Projects
    Persistence -.-> Abstractions
    Persistence -.-> Diagnostics
    Projects -.-> Attention
    Projects -.-> Markdown
    Projects -.-> Proposals
    Projects -.-> Questions
    Projects -.-> Settings
    Projects -.-> Waits
    Projects -.-> Worktrees
    Projects_UseCases -.-> Projects
    Proposals -.-> Links
    Questions -.-> Stopping
    Reporting -.-> Projects
    Reporting_Time -.-> Reporting
    Reporting_Time -.-> Running
    Repos -.-> Diagnostics
    Repos -.-> Domain
    Resources -.-> Settings
    Running -.-> Launching
    Running -.-> Projects
    Runs -.-> Primitives
    Sessions -.-> Abstractions
    Sessions -.-> Diagnostics
    Sessions -.-> Primitives
    Settings -.-> Breakers
    Settings -.-> Budgets
    Settings -.-> Layout
    Settings -.-> Links
    Setup -.-> Guards
    Setup -.-> Launching
    Setup -.-> Repos
    Status -.-> Mcp
    Stopping -.-> Persistence
    Stopping -.-> Sessions
    Terminal -.-> Abstractions
    Terminal -.-> Diagnostics
    Trust -.-> Settings
    Updates -.-> Diagnostics
    Usage -.-> Abstractions
    Usage -.-> Diagnostics
    Waits -.-> Persistence
    Workstreams -.-> Primitives
    Worktrees -.-> Repos
```

`NamespaceEdgesTests` holds this. The references allowed today are listed in
`tests/Theseus.Architecture.Tests/Architecture/NamespaceEdges.txt`. A new reference that closes a cycle fails, and so
does any new reference from `Domain`. The ratchet "Theseus.Model namespaces in a cycle" stands at 0.

When a new reference would close a cycle, one of three cuts opens it again. Move the type to the namespace that uses
it or owns it. Put an interface in the lower namespace and implement it in the higher one. Or split a namespace whose
two halves point opposite ways. A record that `TheseusSettings` stores sits in `Settings` or below it, because every
feature reads the settings.

Before these cuts, 23 namespaces referred to one another in a single cycle. Drawn as one package, with the arrows
that a longer path implies left out, the model looked like this:

```mermaid
flowchart TD
    Tangle["Abstractions, Attention, Breakers, Budgets, Duties, Guards, Launching, Links, Locks, Mcp, Messaging,
    Persistence, Projects, Proposals, Questions, Running, Sessions, Settings, Stopping, Terminal, Trust, Waits,
    Worktrees: 23 namespaces in one cycle"]
    Duties_UseCases["Duties.UseCases"]
    Projects_UseCases["Projects.UseCases"]
    Reporting_Time["Reporting.Time"]
    Duties_UseCases -.-> Projects_UseCases
    Projects_UseCases -.-> Tangle
    Kanban -.-> Tangle
    Method -.-> Tangle
    Reporting -.-> Tangle
    Reporting_Time -.-> Reporting
    Resources -.-> Tangle
    Setup -.-> Tangle
    Status -.-> Tangle
    Usage -.-> Tangle
    Tangle -.-> Board
    Tangle -.-> Layout
    Tangle -.-> Markdown
    Tangle -.-> Repos
    Board -.-> Primitives
    Runs -.-> Primitives
    Workstreams -.-> Primitives
    CiStatus -.-> Diagnostics
    Instructions -.-> Diagnostics
    Updates -.-> Diagnostics
    Repos -.-> Diagnostics
    Repos -.-> Domain
```

## The object model

### The composition root

```mermaid
classDiagram
    class App {
        OnStartup(e)
        OnExit(e)
    }
    class StartupState {
        DataFiles Files
        ShellFolders Folders
        Dispatcher Dispatcher
        StepTimer Steps
        StartupProgress Progress
        LaunchCoordinator Launcher
        McpHttpServer Mcp
        SessionRegistryWatcher Watcher
        List~Action~ WhenInteractive
        Begin(e)
        ShowSplash()
        Doing(what)
        Confirm(title, question, action) bool
        Stop()
    }
    class TheseusComposition {
        Services() IServiceCollection
        Start()
    }
    class FeatureModule {
        <<one per feature>>
        Register(services)
        Wire(provider)
    }
    class ServiceProvider {
        <<dependency injection container>>
        GetRequiredService()
    }
    class ShellViewModel
    class MainWindow
    App --> StartupState : creates, then Begin
    App --> TheseusComposition : creates and starts
    TheseusComposition *-- "16" FeatureModule
    TheseusComposition --> ServiceProvider : builds, validated on build
    FeatureModule --> StartupState : reads and fills
    FeatureModule --> ServiceProvider : registers singletons, then reads them
    ServiceProvider --> ShellViewModel : builds
    FeatureModule ..> MainWindow : FrameModule shows it
```

`App/Composition` is the only place objects are built and joined. `App.OnStartup` creates a `StartupState`, which
claims the single instance and starts the log, and then a `TheseusComposition`, which holds one module per feature:
Frame, Board, Sessions, Links, Workstreams, Proposals, Guards, Settings, Machine, Locks, Projects, Duties, Time, Server,
Runs and Updates. `TimeModule` is given the Projects module, and `ServerModule` the Time module, because each reads
what the other registers. `StartupState` carries what every module shares: the data folder and its files, the UI
dispatcher, the step timer and the splash screen's progress, and the long-lived pieces that `Stop` closes, in order,
when the app exits.

### What each module registers

```mermaid
classDiagram
    class FrameModule {
        StoreHealth
        IDiagramDrawing as KeptDiagramDrawing
        DiagramPictures, DiagramCheck
        SettingsDocument, SettingsStore
        ShellViewModel
        StoreHealthViewModel
    }
    class BoardModule {
        PlanStore
        BoardStore
        BoardViewModel
        BoardSnapshotSource
        Migrate()
    }
    class SessionsModule {
        SessionsViewModel
        RunLog
        BoardLaunchEventSink
        LaunchCoordinator
        WatchRegistry()
    }
    class ProjectsModule {
        IProjectRepository as ProjectFileRepository
        IProjectFolderEvents as ProjectFolderWatcher
        StageReportBook
        PieceEvents
    }
    class ServerModule {
        McpHandler
        McpHttpServer
        WireHandler()
        Serve()
    }
    class RunsModule {
        Wire() builds HeadlessRunner
    }
    class WiringOnlyModules {
        <<Settings, Guards, Updates>>
        Wire methods only
    }
    ServerModule --> FrameModule : reads ShellViewModel
    ServerModule --> BoardModule : reads BoardSnapshotSource
    ServerModule --> SessionsModule : reads RunLog
    ServerModule --> ProjectsModule : reads StageReportBook, PieceEvents
    RunsModule --> SessionsModule : sets LaunchCoordinator.Headless
```

Each module's `Register` adds singletons to one service collection; nothing is built until the provider is asked for
it. The provider is built with validation on, so a missing registration fails at start, not at first use. Modules then
wire what was built: they set the view model's callbacks to real windows, hook events to a refresh, and start timers
and servers. Settings, Guards and Updates only wire; the Runs module builds its `HeadlessRunner` by hand in `Wire`,
because the runner needs the launcher that `FrameModule.BuildShell` has resolved by then. The arrows are the
modules reading each other's registrations through the provider, not references between module objects.

### The shell and its parts

```mermaid
classDiagram
    class ShellViewModel {
        BoardViewModel Board
        SessionsViewModel Sessions
        SettingsViewModel Settings
        ChainsViewModel Chains
        DetailDrawerViewModel Drawer
        Reconciliation Reconcile
        Refresh()
        RefreshInBackground()
        WriteProjectFile(project, edit) string
    }
    class ShellStores {
        IProjectRepository Projects
        StopRequestStore StopRequests
        StopRequestStore Tells
        OwnerQuestionStore Questions
        SpecAcceptanceStore Acceptances
        StartRequestBook StartRequests
        CardEventLog CardEvents
    }
    class BoardViewModel
    class SessionsViewModel
    class LaunchCoordinator
    class PlanStore
    class RunLog
    class SettingsStore
    class IUiDispatcher {
        <<interface>>
    }
    class WpfUiDispatcher
    ShellViewModel *-- ShellStores
    ShellViewModel --> BoardViewModel
    ShellViewModel --> SessionsViewModel
    ShellViewModel --> LaunchCoordinator
    ShellViewModel --> PlanStore
    ShellViewModel --> RunLog
    ShellViewModel --> SettingsStore
    ShellViewModel --> IUiDispatcher
    IUiDispatcher <|.. WpfUiDispatcher
```

`ShellViewModel` is the board's application layer: it is split into one partial file per feature
(`ShellViewModel.Sessions.cs`, `ShellViewModel.Projects.cs` and so on) and is where commands, refresh steps and
cross-feature sequences meet. Its constructor takes the long-lived objects the modules registered. The small stores it
needs and that have no interface of their own come in one `ShellStores`, built from the data folder's claimed files.
`IUiDispatcher` is the one ViewModels port; its adapter, `WpfUiDispatcher`, is in `App/Platform/Dispatching`.

### How a view model asks the user

```mermaid
classDiagram
    class ShellViewModel {
        Func ConfirmFlaggedStart
        Func ConfirmAcceptSpec
        Func AskStartRequest
        Func AskAnswer
        Func AskText
        Action ShowSpec
        Action ShowRecordsWindow
        Action ExplainRefusal
    }
    class FrameModule {
        ShowWindow(services)
    }
    class SessionsModule {
        WireLaunches(services)
    }
    class QuestionWindow {
        Ask() bool
    }
    class SpecWindow
    class AnswerQuestionWindow
    class RecordsWindow
    class ChecklistWindow
    FrameModule ..> ShellViewModel : sets each callback
    SessionsModule ..> ShellViewModel : sets AskChecklist
    FrameModule ..> QuestionWindow : creates on call
    FrameModule ..> SpecWindow : one per spec, reused
    FrameModule ..> AnswerQuestionWindow
    FrameModule ..> RecordsWindow
    SessionsModule ..> ChecklistWindow
```

A view model never creates a window. It declares what it needs to ask as a delegate property, and the composition root
sets each one to a window owned by the active window. A view model with no window set, as in a test, gets a safe
answer (no, or nothing chosen). This keeps every WPF type out of the view models while letting a command ask a
question in the middle of its work.

### The refresh

```mermaid
classDiagram
    class Reconciliation {
        Steps
        bool IsReadingInBackground
        Run()
        RunInBackground() Task
        Rebuild()
    }
    class IReconcileStep {
        <<interface>>
        string Name
        Run()
    }
    class IReadingStep {
        <<interface>>
        Prepare() Func~Action~
    }
    class ReconcileStep {
        bool IsProjection
    }
    class ReadingStep
    class StepTimer
    class UiLagHeartbeat {
        Tick()
        Resume()
    }
    class BoardSnapshotSource {
        BoardSnapshot Current
        Publish(snapshot)
    }
    class BoardSnapshot {
        Cards
        Card(key)
    }
    IReconcileStep <|-- IReadingStep
    IReconcileStep <|.. ReconcileStep
    IReadingStep <|.. ReadingStep
    Reconciliation o-- "15" IReconcileStep : in order
    Reconciliation --> StepTimer : times each step
    UiLagHeartbeat --> StepTimer : names the step that held the thread
    ReadingStep ..> BoardSnapshotSource : the snapshot step publishes
    BoardSnapshotSource --> BoardSnapshot
```

A refresh is a fixed list of named steps, built once in `ShellViewModel.Frame.cs`: board, lanes, sessions, lifecycles,
projects, snapshot, regroup, pull requests, adoption, stops, account, sweeps, drawer, duties and waiting. A reading step
takes its inputs on the UI thread in `Prepare`, reads on the thread pool, and returns the action that applies the
result on the UI thread. A projection step reads no file and only redraws. Every step is timed, and the heartbeat,
ticking on the UI thread once the board is interactive, logs which step held the thread when a tick comes late. The
snapshot step publishes one immutable `BoardSnapshot` by a single reference swap, which is what the tool server
reads.

### Persistence

```mermaid
classDiagram
    class DataFiles {
        string Directory
        Claim(name) string
        Defer(IDeferredWrite)
        FlushDeferred()
    }
    class JsonDocumentStore~T~ {
        Load() T
        Save(T) bool
        Flush()
        Durability Durability
        bool IsUnreadable
    }
    class JsonLinesLog~T~ {
        Append(records) bool
        Read() records
    }
    class GuardedFile {
        Open(parse) T
        Write(contents) bool
        RestoreBackup()
        StartEmpty()
        bool RefusesWrites
    }
    class StoreHealth {
        Problems
        Report(problem)
        event Changed
    }
    class DataSnapshots {
        TakeInTime(why)
        RequestRestore(snapshot)
        ApplyPendingRestore() string
    }
    class MigrationRunner {
        Run(applying) int
        int Latest
    }
    class Durability {
        <<enumeration>>
        Durable
        Deferred
    }
    class StoreFailureMode {
        <<enumeration>>
        ReadOnly
        Defaults
        FailClosed
    }
    DataFiles ..> JsonDocumentStore~T~ : one claim per file
    DataFiles ..> JsonLinesLog~T~ : one claim per file
    JsonDocumentStore~T~ *-- GuardedFile
    JsonDocumentStore~T~ --> Durability
    GuardedFile --> StoreFailureMode
    GuardedFile --> StoreHealth : reports problems
    MigrationRunner --> JsonDocumentStore~T~ : the data version
```

Every file in the data folder is claimed by exactly one store through `DataFiles.Claim`. A second claim throws, so two
stores can never hold two copies of one file. `JsonDocumentStore<T>` reads its file once and keeps the text, so memory
is the truth for a file only Theseus writes. `GuardedFile` never reads an unreadable file as empty: its failure mode
says whether the store refuses writes, uses defaults, or opens in its safest state, and the problem shows in the
store-health bar. `JsonLinesLog<T>` appends to a line log such as the run log or the piece event log, and re-reads only
when the file's stamp changes. `DataSnapshots` copies the data folder and restores a copy at the next start;
`MigrationRunner` brings the folder up to the build's data version.

### Adapters in Infrastructure

```mermaid
classDiagram
    namespace Model {
        class IProjectRepository {
            <<interface>>
        }
        class IProjectFolderEvents {
            <<interface>>
        }
        class IDiagramDrawing {
            <<interface>>
        }
        class IPdfPrinting {
            <<interface>>
        }
        class IOverviewRecords {
            <<interface>>
        }
        class IScratchWorktrees {
            <<interface>>
        }
    }
    namespace Infrastructure {
        class ProjectFileRepository
        class ProjectFolderWatcher
        class EdgeDiagramDrawing
        class KeptDiagramDrawing
        class EdgePdfPrinting
        class OverviewRecordFiles
        class ScratchWorktree
        class BoardMigrations
    }
    IProjectRepository <|.. ProjectFileRepository
    IProjectFolderEvents <|.. ProjectFolderWatcher
    IDiagramDrawing <|.. EdgeDiagramDrawing
    IDiagramDrawing <|.. KeptDiagramDrawing
    KeptDiagramDrawing --> IDiagramDrawing : wraps, keeps each picture
    IPdfPrinting <|.. EdgePdfPrinting
    IOverviewRecords <|.. OverviewRecordFiles
    IScratchWorktrees <|.. ScratchWorktree
```

These are the adapters that have moved behind a port. The interfaces sit in the Model feature that needs them; the
adapters sit in `Infrastructure/Persistence/Projects`, `Infrastructure/Platform/Edge` and
`Infrastructure/Platform/Git`, and `BoardMigrations` in `Infrastructure/Persistence/Migrations`. Only the composition
root builds them, so the model is tested against fakes of each interface and never touches Edge, git or the projects
folder.

### Adapters still inside Model and App

```mermaid
classDiagram
    namespace Model_ports {
        class IBoardRepository {
            <<interface>>
        }
        class IRunLog {
            <<interface>>
        }
        class IClock {
            <<interface>>
        }
        class IProcessRunner {
            <<interface>>
        }
        class IStopRequestStore {
            <<interface>>
        }
        class IClaudeSessionRegistry {
            <<interface>>
        }
    }
    namespace Model_adapters {
        class BoardStore
        class RunLog
        class SystemClock
        class ProcessLauncher
        class StopRequestStore
        class SessionRegistryReader
    }
    IBoardRepository <|.. BoardStore
    IRunLog <|.. RunLog
    IClock <|.. SystemClock
    IProcessRunner <|.. ProcessLauncher
    IStopRequestStore <|.. StopRequestStore
    IClaudeSessionRegistry <|.. SessionRegistryReader
```

Many ports still have their adapter in the model itself, in `Model/Persistence`, `Model/Abstractions`,
`Model/Stopping` and `Model/Sessions`: these are among the files on the banned-call list. The code that uses them
already depends on the interface, so moving an adapter to Infrastructure changes only where it lives and who builds
it. Some stores have no interface at all, and the shell reaches them through `ShellStores`.

### The tool server

```mermaid
classDiagram
    class McpHttpServer {
        int Port
        Start() bool
        DisposeAsync()
    }
    class LocalRequestGate {
        For(origin) GateRefusal
    }
    class McpHandler {
        Handle(sessionId, body, version) McpResponse
        Func IsUnattended
    }
    class LockHttpApi {
        Handle(method, path, body)
    }
    class ProjectTools
    class CheckTools
    class AskOwnerTool
    class DutyTools
    class IWorkstreamControl {
        <<interface>>
    }
    class DispatchedWorkstreamControl {
        Wait 30 s
    }
    class ISpecGates {
        <<interface>>
    }
    class DiagramCheckedSpecGates
    class BoardSnapshotSource
    McpHttpServer --> LocalRequestGate
    McpHttpServer --> McpHandler : /mcp/ session id
    McpHttpServer --> LockHttpApi : /locks/
    McpHandler --> ProjectTools
    McpHandler --> CheckTools
    McpHandler --> AskOwnerTool
    McpHandler --> DutyTools
    McpHandler --> IWorkstreamControl
    McpHandler --> ISpecGates
    McpHandler --> BoardSnapshotSource : reads Current
    IWorkstreamControl <|.. DispatchedWorkstreamControl
    ISpecGates <|.. DiagramCheckedSpecGates
```

The server listens on localhost port 47813. `LocalRequestGate` refuses a request from a browser page by its origin.
`/mcp/<session id>` is the MCP endpoint, one URL per session, so a tool knows which card is calling from the run log.
`/locks/` is the lock endpoint, described on [Locks, guards and the tool server](locks-guards-and-tool-server.md).
`McpHandler` answers reads from the published snapshot. Anything that changes the board goes through a dispatched
wrapper (`DispatchedWorkstreamControl`, `DispatchedSpecGates`) or a delegate that invokes on the dispatcher, so the
change runs on the UI thread like a click.

### Threads

```mermaid
flowchart LR
    subgraph UI["UI thread"]
        Shell["ShellViewModel<br/>and its child view models"]
        Recon["Reconciliation<br/>refresh steps"]
    end
    subgraph Pool["thread pool"]
        Reads["reading steps<br/>files, processes, git"]
        Http["McpHttpServer<br/>one task per request"]
        Pipe["LaunchPipeServer<br/>one task per launcher"]
    end
    subgraph Other["watcher, timer and caller threads"]
        Reg["SessionRegistryWatcher"]
        Books["books raising Changed<br/>LinkBook, LockBook, DutyBook,<br/>ProposalBook, StartRequestBook,<br/>StageReportBook, SettingsDocument"]
        Timers["timers<br/>lock sweep, stale starts, updates"]
    end
    Snap["BoardSnapshotSource<br/>one whole snapshot"]

    Recon -->|"Prepare, then read off thread"| Reads
    Reads -->|"apply on UI thread"| Recon
    Recon --> Shell
    Recon -->|"Publish"| Snap
    Http -->|"reads any time"| Snap
    Http -->|"commands via the dispatcher"| UI
    Pipe -->|"BoardLaunchEventSink posts"| UI
    Reg -->|"BeginInvoke RefreshInBackground"| UI
    Books -->|"BeginInvoke RefreshInBackground"| UI
    Timers --> UI
```

All view model state belongs to the UI thread. Other threads reach it in two ways only: they post work to the
dispatcher, or they read the board snapshot. The model's events are plain .NET `Changed` events on the books that hold
shared state, raised on whichever thread changed them; a module hooks each one to `RefreshInBackground`, so a change
anywhere ends in one refresh on the UI thread.

## States

### One start of the app

```mermaid
stateDiagram-v2
    [*] --> Beginning: OnStartup
    Beginning --> ServedFocus: asked only to bring a tab forward
    Beginning --> GaveWay: another copy holds the single instance
    Beginning --> Building: Running
    ServedFocus --> [*]
    GaveWay --> [*]
    Building --> Wired: modules registered, provider built, migrated
    Wired --> Drawn: FirstDraw refreshes the board
    Drawn --> Serving: registry watched, server listening
    Serving --> Visible: ShowWindow, splash closed on first render
    Visible --> Interactive: idle priority reached
    Interactive --> Stopping: main window closed or Windows ends the session
    Stopping --> [*]: StartupState.Stop, then the log ends
```

`StartupState.Begin` decides the first branch: a copy started from the taskbar's jump list only focuses a session's
tab and exits, and a copy that cannot claim the single-instance mutex exits at once. Once interactive, the work queued
on `WhenInteractive` runs: the heartbeat, the start-up snapshot and the scratch clear-up.

### A guarded data file

```mermaid
stateDiagram-v2
    [*] --> Missing
    [*] --> Read
    [*] --> Unreadable: cannot open, empty, or does not parse
    Missing --> Read: first save
    Read --> Read: save written atomically
    Read --> WriteFailed: the disk refuses a save
    WriteFailed --> Read: a later save works
    Unreadable --> RefusingWrites: ReadOnly or Defaults mode
    Unreadable --> SafestState: FailClosed mode
    RefusingWrites --> Read: Restore backup or Start empty
    SafestState --> Read: Restore backup or Start empty
    RefusingWrites --> [*]: Restart reads it again
```

`GuardedFile` holds this state for each store. An unreadable file is never treated as empty and never overwritten
silently: in ReadOnly and Defaults modes it refuses every save, so the file is left for the user to inspect. A
FailClosed store opens in its safest state, such as no locks held. Every problem is reported to `StoreHealth`, and the
store-health bar offers the ways out.

### A refresh pass

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Passing: RunInBackground
    Passing --> Passing: next step, read off thread, applied on it
    Passing --> PassAsked: another RunInBackground during the pass
    PassAsked --> PassAsked: more asks merge
    PassAsked --> Passing: the pass ends, one more pass starts
    Passing --> Idle: the last step applied
    Idle --> Idle: Refresh runs a whole pass in place
```

However many changes arrive during a pass, they cost one more pass, not one each. `Refresh` runs a pass in place on
the UI thread, for a command that reads the board straight after.

## The scenarios step by step

### Cold start

```mermaid
sequenceDiagram
    participant App
    participant State as StartupState
    participant Root as TheseusComposition
    participant Frame as FrameModule
    participant Board as BoardModule
    participant Mods as other modules
    participant DI as ServiceProvider
    participant Shell as ShellViewModel

    App->>State: new, then Begin(e)
    State->>State: start the log, claim the single instance
    App->>State: ShowSplash()
    App->>Root: Start()
    Root->>Frame: RestoreAndSnapshot()
    Root->>Mods: Sessions.ClearUpLauncher()
    Root->>DI: Services().BuildServiceProvider(validate on build)
    Root->>Board: Migrate(services)
    Root->>Frame: BuildShell(services)
    Frame->>DI: board, sessions, run log, sink, launcher, shell
    Root->>Mods: wire links, workstreams, proposals, launches, guards, settings, first run
    Root->>Frame: FirstDraw(services)
    Frame->>Shell: Refresh()
    Root->>Mods: WatchRegistry, machine, locks, projects, duties, standup
    Root->>Mods: Server.WireHandler, Runs.Wire, time recording
    Root->>Mods: Server.Serve()
    Root->>Mods: jump list, updates, CI status
    Root->>Frame: ShowWindow(services)
    Frame->>App: MainWindow shown
    Note over Frame,App: first render closes the splash, idle runs WhenInteractive
```

The order is fixed in `TheseusComposition.Start` and each step is there for a reason. A snapshot restore happens before
any store opens. The launcher is copied into the data folder before anything can start a tab. The board's migration runs
before the board is built, because it may rewrite what the board reads. The first refresh runs before the window
shows, so the board is drawn with real cards. The server starts after the shell is wired, so the first tool call finds
a board to answer from. Each step is marked on the start-up timer and named on the splash screen.

### A second copy starts

```mermaid
sequenceDiagram
    actor User
    participant App as second App
    participant State as StartupState
    participant Focus as FocusRequest
    participant Reg as SessionRegistryReader
    participant Term as TerminalFocus
    participant Single as SingleInstance

    User->>App: start Theseus again, or pick a session on the jump list
    App->>State: Begin(e)
    State->>Focus: SessionIdIn(args)
    alt the jump list asked for a session
        State->>Reg: Read().WithSessionId(id)
        alt the session is running
            State->>Term: FocusSession(pid, console title)
        else it has ended
            State->>State: log that it is no longer running
        end
        State->>App: Shutdown()
    else a plain start
        State->>Single: Claim()
        Single-->>State: false, another copy holds it
        State->>App: Shutdown()
    end
    Note over App: Running stays false, so no composition is built
```

Bringing a tab forward is a window-manager operation, so the second copy does it alone instead of finding the running
board and asking it. A plain second start gives way, so only one board ever owns the data folder and the tool server
port.

### A snapshot is restored at start

```mermaid
sequenceDiagram
    actor User
    participant Options as Options window
    participant Snaps as DataSnapshots
    participant Frame as FrameModule
    participant State as StartupState

    User->>Options: Restore a snapshot
    Options->>Snaps: RequestRestore(snapshot)
    Note over Snaps: writes the pending-restore file, then Theseus restarts
    Frame->>Snaps: HasPendingRestore
    Frame->>State: Doing("Restoring a snapshot")
    Frame->>Snaps: ApplyPendingRestore()
    alt the pending file cannot be removed
        Snaps-->>Frame: why not, nothing restored
    else the snapshot has gone
        Snaps-->>Frame: why not, nothing restored
    else restored
        Snaps->>Snaps: Take("restore") of the folder as it is
        Snaps->>Snaps: extract to staging, replace the state files
        Snaps-->>Frame: what was restored
    end
    Frame->>State: Restored = the outcome
    Frame->>State: WhenInteractive += TakeInTime("start-up")
```

A restore is never applied to a running board: it is asked for, and applied by the next start before any store has
read a file. The pending-restore file is removed first, so a restore that fails is not tried again at every start.
The folder as it was is kept as a snapshot of its own, so a restore can itself be undone.

### The data folder is migrated

```mermaid
sequenceDiagram
    participant Board as BoardModule
    participant Settings as SettingsStore
    participant Runner as MigrationRunner
    participant Version as JsonDocumentStore of DataVersion
    participant Mig as BoardMigrations
    participant State as StartupState

    Board->>Settings: Read()
    Board->>State: Current = settings
    Board->>Runner: Run(log each)
    Runner->>Version: Load()
    alt the folder is newer than this build
        Runner-->>Board: reached, above Latest
        Board->>State: Warning, not migrated
    else migrations are due
        loop each migration above the folder's version
            Runner->>Mig: Split(), Tidy() or OrderOutOfPlans()
            Runner->>Version: Save(new version)
        end
        Runner-->>Board: reached
    end
```

The data version is its own guarded file, opened ReadOnly, so an unreadable version file stops every migration rather
than running them all again. The version is saved after each migration, so a start that dies part way resumes at the
next one. A data folder written by a newer build is left alone and the start goes on.

### A refresh pass

```mermaid
sequenceDiagram
    participant Trigger as event, timer or command
    participant Recon as Reconciliation
    participant Step as ReadingStep
    participant Pool as thread pool
    participant VM as view models
    participant Snap as BoardSnapshotSource

    Trigger->>Recon: RunInBackground()
    alt a pass is already running
        Recon-->>Trigger: merged into one more pass
    else no pass running
        loop each step in order
            Recon->>Step: Prepare() on the UI thread
            Step-->>Recon: the reading
            Recon->>Pool: run the reading
            Pool-->>Recon: the apply action
            Recon->>VM: apply on the UI thread
        end
        Recon->>Snap: Publish(snapshot), in the snapshot step
    end
```

The UI thread only gathers inputs and applies results; files, processes and git are read on the pool. The snapshot
step runs only when a step has marked the board for publishing, so a pass that changed nothing visible publishes
nothing.

### A session reads the board

```mermaid
sequenceDiagram
    participant CC as Claude Code session
    participant Http as McpHttpServer
    participant Gate as LocalRequestGate
    participant Handler as McpHandler
    participant Runs as RunLog
    participant Snap as BoardSnapshotSource

    CC->>Http: POST /mcp/session-id, tools/call workstreams
    Http->>Gate: For(origin)
    Gate-->>Http: allowed
    Http->>Handler: Handle(sessionId, body, version)
    Handler->>Runs: the latest run of this session
    Runs-->>Handler: McpSession with its card
    Handler->>Snap: Current
    Snap-->>Handler: the whole board as last published
    Handler-->>Http: McpResponse
    Http-->>CC: the cards it may act on
```

A read never waits for the UI thread: it uses the snapshot the last refresh published, so a session is answered even
while the board is busy with a dialog. The card that is calling is found from the session id in the URL, through the
run log Theseus wrote when it launched that session.

### A session asks the board to act

```mermaid
sequenceDiagram
    participant CC as Claude Code session
    participant Handler as McpHandler
    participant Control as DispatchedWorkstreamControl
    participant Disp as Dispatcher
    participant Shell as ShellViewModel

    CC->>Handler: tools/call start_workstream
    Handler->>Control: Start(key, instruction, caller)
    Control->>Disp: InvokeAsync(inner Start)
    alt the board answers within 30 seconds
        Disp->>Shell: WorkstreamControl.Start on the UI thread
        Shell-->>Disp: null, or why not
        Disp-->>Control: completed
        Control-->>Handler: the result
    else a modal dialog holds the board
        Control->>Disp: Abort()
        Control-->>Handler: the board did not answer in time
    end
    Handler-->>CC: the answer, or call workstreams before asking again
```

A change runs on the UI thread, in the same code a click runs, so a session's command and the user's never race. A
session is never held for longer than half a minute: if the board is blocked, the call is withdrawn and the session
is told to check whether it went ahead.

### A durable save fails

```mermaid
sequenceDiagram
    participant VM as a view model
    participant Store as JsonDocumentStore
    participant File as GuardedFile
    participant Health as StoreHealth
    participant Bar as StoreHealthViewModel

    VM->>Store: Save(document)
    Store->>File: Write(text)
    alt written atomically
        File->>Health: Clear(WriteFailed)
        File-->>Store: true
    else the disk refuses
        File->>Health: Report(WriteFailed, what and why)
        File-->>Store: false
        Health-->>Bar: Changed
        Bar->>Bar: show the problem
    end
    Store-->>VM: whether it was written
```

A durable write is made before the save returns. When it fails, the change stays in memory and on screen, the bar
says the file could not be saved, and the next save that works clears the problem.

### A layout change is saved later

```mermaid
sequenceDiagram
    participant VM as BoardViewModel
    participant Store as JsonDocumentStore
    participant Timer
    participant File as GuardedFile
    participant Files as DataFiles
    participant Win as MainWindow

    VM->>Store: Save(layout)
    Store->>Timer: start or restart, 500 ms
    VM->>Store: Save(layout again)
    Store->>Timer: restart, 500 ms
    Timer->>Store: Flush()
    Store->>File: Write(latest text)
    Note over VM,Win: on close, or when Windows ends the session
    Win->>Files: FlushDeferred()
    Files->>Store: Flush() any pending text
```

Only layout (lanes, folds, window positions) is deferred. Dragging a card or a splitter would otherwise write the file
dozens of times a second; instead only the last state in each half second is written, on a pool thread. Closing the
window flushes what is pending, so nothing is lost on exit.

### A data file does not read at start

```mermaid
sequenceDiagram
    actor User
    participant Store as JsonDocumentStore
    participant File as GuardedFile
    participant Health as StoreHealth
    participant Bar as StoreHealthViewModel
    participant State as StartupState

    Store->>File: Open(parse)
    File->>File: Read(), parse fails
    File->>Health: Report(Unreadable)
    File-->>Store: null, nothing parsed
    Store-->>Store: defaults in memory, writes refused
    Health-->>Bar: Changed, bar shown
    alt Restore backup
        User->>Bar: RestoreCommand
        Bar->>File: RestoreBackup()
    else Start empty
        User->>Bar: StartEmptyCommand
        Bar->>File: StartEmpty(), the bad file kept aside
    else Restart
        User->>Bar: RestartCommand
    end
    alt the choice worked
        Bar->>State: Restart(shell), so every store reads again
    else restoring or emptying failed
        Bar->>Bar: say why, nothing restarts
    end
```

Nothing ever writes over a file Theseus could not read. The user chooses: the backup from the last good save, an empty
file with the bad one kept aside, or a restart once the file has been fixed by hand. A choice that works restarts
Theseus, so no store keeps an in-memory copy of the bad state; one that fails says why and changes nothing.

### The tool server cannot listen

```mermaid
sequenceDiagram
    participant Server as ServerModule
    participant Http as McpHttpServer
    participant LC as LaunchCoordinator
    participant Status as TheseusStatusFile

    Server->>Http: Start()
    alt listening on 47813
        Http-->>Server: true
        Server->>LC: McpConfigFor = config for this port
        Server->>LC: SessionSettings = hook settings
        Server->>Status: Write(pid, started, version)
    else the port is taken
        Http-->>Server: false, warning logged
        Note over Server,LC: McpConfigFor stays unset
    end
```

When the port is taken, Theseus still starts and still launches sessions, but they get no Theseus tools and no hook
settings, and the status file is not written. The board works; what sessions can tell it does not.

### A session works while Theseus is down

```mermaid
sequenceDiagram
    participant CC as Claude Code session
    participant Hook as Theseus.Hook
    participant Status as TheseusStatusFile
    participant Seen as StatusSeenStore

    CC->>Hook: PreToolUse on a Theseus tool
    Hook->>Status: Read(), is its process running
    alt Theseus is not running
        Hook-->>CC: the tool is unavailable, Theseus stopped at a time
    else running
        Hook-->>CC: nothing, the call goes ahead
    end
    CC->>Hook: UserPromptSubmit
    Hook->>Seen: has this session been told
    alt Theseus stopped or restarted since it last looked
        Hook->>Seen: remember it was told
        Hook-->>CC: one notice that Theseus stopped or restarted
    end
```

Once the app has gone it can tell sessions nothing, so the hook answers for it from the status file the app writes at
start and at exit. A session learns, once, why its tools stopped answering, instead of failing to connect with nothing
said.

### Shutting down

```mermaid
sequenceDiagram
    participant Win as MainWindow
    participant App
    participant State as StartupState
    participant Files as DataFiles
    participant Status as TheseusStatusFile
    participant Long as long-lived services

    Win->>Files: FlushDeferred() on Closing
    App->>State: CloseSplash(), Stop()
    State->>Files: FlushDeferred()
    State->>State: stop the heartbeat, log the longest stall
    State->>Status: Write(stopped at)
    State->>Long: dispose usage, resources, time sampler, update timer, releases, CI status
    State->>Long: dispose locks view
    State->>Long: DisposeAsync off thread: stale starts, lock sweep, McpHttpServer
    State->>Long: dispose the registry watcher
    State->>Long: DisposeAsync off thread: LaunchCoordinator and its pipe
    Note over State,Long: each asynchronous disposal is given five seconds
    App->>State: EndLog()
```

`Stop` returns only when everything is closed, so the process cannot end with the pipe or the server still open. The
status file records the stop time, which is how the hook tells sessions that Theseus has gone. The log closes last, so
every step of the shutdown is in it.

## Other processes, and what they exchange

```mermaid
flowchart LR
    subgraph Desk["the user's desktop"]
        App["Theseus.exe<br/>the board"]
        subgraph Tab["Windows Terminal tab"]
            Launcher["Theseus.Launcher.exe"]
            Claude["claude"]
        end
        Hook["Theseus.Hook.exe<br/>one run per hook event"]
    end
    Files[("exchange folders<br/>stop requests, tells,<br/>owner questions, permission prompts,<br/>status file, status-seen")]

    App <-->|"named pipe Theseus.Launch<br/>ticket, spec, started, exited"| Launcher
    Launcher -->|"starts and waits for"| Claude
    Claude <-->|"HTTP localhost:47813 /mcp/"| App
    Claude -->|"runs on Stop, Notification,<br/>PreToolUse, UserPromptSubmit"| Hook
    Hook <--> Files
    App <--> Files
```

Theseus is three programs. The board app starts each session in a terminal tab through the launcher, which redeems a
ticket over a named pipe, starts `claude` and reports its start and exit back. Each session calls the board's MCP tools
over HTTP on localhost. Claude Code runs the hook on its events. The hook has no channel to the app: it reads and writes
small files, so it works whether or not the app is running. The Hook and the Launcher each build their own objects by
hand in `Program.cs`, with no container. [Sessions and runs](sessions-and-runs.md) follows these flows in detail.

Contracts holds two types. `ExchangeFolder` is a folder of files that several processes write at once: each file is
written whole under a name no other writer can choose, and files sort in the order they were made. `ExchangeFormat`
is the version every exchange file carries. The files' own shapes (stop requests, owner questions, permission prompts,
the status file) are Model types in `Model/Stopping`, `Model/Questions` and `Model/Status`, which is why the Hook and
the Launcher reference Model.
