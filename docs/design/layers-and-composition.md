[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Layers and composition

This page shows how Theseus is put together: its projects and what each may reference, where the code really sits
today, how the app is wired at start-up, which threads do what, how state is kept on disk, and the two small programs
that run beside the app. The rules for where new code goes are on [Architecture](../architecture.md); this page draws
the code as it is.

It covers these folders:

- `src/Theseus.App/Composition`, `src/Theseus.App/App.xaml.cs`, `src/Theseus.App/Platform`, `src/Theseus.App/Services`
  (the parts that wire or host things)
- `src/Theseus.ViewModels`
- `src/Theseus.Model/Persistence`, `src/Theseus.Model/Abstractions`, `src/Theseus.Model/Diagnostics`,
  `src/Theseus.Model/Domain/BoardSnapshotSource.cs`
- `src/Theseus.Infrastructure`
- `src/Theseus.Server`
- `src/Theseus.Contracts`
- `src/Theseus.Hook`, `src/Theseus.Launcher`
- `tests/Theseus.Architecture.Tests/Architecture` (the lists that pin today's exceptions)

## The projects and what each may reference

```mermaid
flowchart TD
    App["Theseus.App<br/>WPF windows, view models today,<br/>composition root"]
    VM["Theseus.ViewModels<br/>command types, UI dispatcher port"]
    Model["Theseus.Model<br/>the object model, and most I/O today"]
    Infra["Theseus.Infrastructure<br/>adapters: project files, Edge, git"]
    Server["Theseus.Server<br/>empty project"]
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

Arrows are project references. Contracts references nothing. Model references only Contracts, plus three packages
(ClosedXML, Serilog and its file sink). The App is the only project that may see Infrastructure and Server, and only
from `App/Composition`; the Architecture tests check this. The App references the Hook and the Launcher so they build
first and their programs are copied beside it; it uses none of their types. Model and ViewModels have a list of banned
calls (files, processes, the clock and so on). Model still has 87 files allowed to make such calls, listed in
`src/Theseus.Model/BannedApiSuppressions.editorconfig`; ViewModels has none.

## Where the code sits today

Much of the code is not in the project the layer table names. The view models live in `App/ViewModels`
(namespace `Theseus.App.ViewModels`), not in the ViewModels project, which holds only the command types and the
UI dispatcher port. The MCP tools and the lock HTTP routes live in `Model/Mcp`, `Model/Locks/LockHttpApi.cs` and
`App/Services/McpHttpServer.cs`; the Server project has no code. Infrastructure holds only the project-file adapters,
the board migrations, headless Edge and one git adapter. `tests/Theseus.Architecture.Tests/Architecture/LegacyFolders.txt`
lists every top-level folder that is neither a feature nor a structural folder; a new one fails the tests. The map below
shows which feature each older Model folder mostly serves.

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

Several features are split between their own folder and one or more older folders. Sessions, for example, has
`Model/Sessions` but also `Launching`, `Terminal`, `Stopping`, `Status`, `Messaging` and `Layout`. Runs has only two
files in `Model/Runs`; the headless runner, budgets and breakers sit in `Running`, `Budgets` and `Breakers`. ClaudeCode,
Machine, Time and Frame have no Model folder of their own. The rest of the older folders hold structural pieces:
`Abstractions` (interfaces the model needs), `Persistence` (stores), `Diagnostics` (step timing and the log),
`Markdown` (the Markdown document and diagram drawing), `Setup` (first run) and `Mcp` (the MCP tools). This map is
drawn from what the types in each folder are about; the code does not record it.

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
    Links -.->|"uses"| Guards
    Links -.->|"uses"| Projects
    Proposals -.->|"uses"| Projects
    Questions -.->|"uses"| Projects
    Waits -.->|"uses"| Projects
    Settings -.->|"uses"| Links
    Settings -.->|"uses"| Projects
```

Solid arrows show the order, lowest at the top: a feature may use only features above it. Links, Questions and Waits
are at one level, as are Repos, ClaudeCode and Machine. A lower feature hears of a higher one only through events. The
dashed arrows are the eight references in Model that still go the wrong way. They are listed in
`tests/Theseus.Architecture.Tests/Architecture/FeatureEdges.txt`, and a new one fails the tests.

## The composition root

```mermaid
classDiagram
    class App {
        OnStartup()
    }
    class StartupState {
        DataFiles Files
        ShellFolders Folders
        Dispatcher Dispatcher
        StepTimer Steps
        LaunchCoordinator Launcher
        McpHttpServer Mcp
        SessionRegistryWatcher Watcher
        List~Action~ WhenInteractive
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
        <<Microsoft.Extensions.DependencyInjection>>
        GetRequiredService()
    }
    class ShellViewModel
    App --> StartupState : creates
    App --> TheseusComposition : creates and starts
    TheseusComposition o-- "16" FeatureModule
    TheseusComposition --> ServiceProvider : builds, validated on build
    FeatureModule --> StartupState : reads and fills
    FeatureModule --> ServiceProvider : registers singletons, then reads them
    ServiceProvider --> ShellViewModel : builds
```

`App/Composition` is the only place objects are built and joined. `TheseusComposition` holds one module per feature:
Frame, Board, Sessions, Links, Workstreams, Proposals, Guards, Settings, Machine, Locks, Projects, Duties, Time, Server,
Runs and Updates (Time and Server are given the modules they need). Each module registers its singletons in one
service collection, then wires them once the provider is built: it sets the view model's callbacks to real windows,
hooks events to a refresh, and starts timers and servers. `StartupState` carries what every module shares: the data
folder and its files, the UI dispatcher, the step timer, and the long-lived pieces that `Stop` closes in order when the
app exits.

## Start-up

```mermaid
sequenceDiagram
    participant App
    participant Root as TheseusComposition
    participant Frame as FrameModule
    participant Mods as other modules
    participant DI as ServiceProvider
    participant Shell as ShellViewModel

    App->>Root: Start()
    Root->>Frame: RestoreAndSnapshot()
    Note over Frame: apply a pending snapshot restore
    Root->>Mods: Sessions.ClearUpLauncher()
    Root->>DI: build every registered singleton
    Root->>Mods: Board.Migrate()
    Root->>Frame: BuildShell()
    Frame->>DI: board, sessions, run log, launcher, shell
    Root->>Mods: wire links, workstreams, proposals, launches, guards, settings
    Root->>Frame: FirstDraw()
    Frame->>Shell: Refresh()
    Root->>Mods: watch the session registry, wire machine, locks, projects, duties, time
    Root->>Mods: Server.Serve()
    Note over Mods: MCP and lock endpoint on localhost:47813
    Root->>Mods: runs, updates, CI status
    Root->>Frame: ShowWindow()
    Frame->>App: main window shown
    Note over App: once interactive: heartbeat, start-up snapshot, scratch clear-up
```

The order matters and is fixed in `TheseusComposition.Start`. A snapshot restore happens before any store opens. The
board's migration runs before the board is built, because it may rewrite what the board reads. The first refresh runs
before the window shows, so the board is drawn with real cards. Work that can wait, such as taking the start-up
snapshot, goes on `WhenInteractive` and runs once the window answers input.

## Threads, state and events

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
    subgraph Watch["watcher and timer threads"]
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
    Http -->|"commands via DispatchedWorkstreamControl"| UI
    Pipe -->|"BoardLaunchEventSink"| UI
    Reg -->|"Dispatcher.BeginInvoke RefreshInBackground"| UI
    Books -->|"Dispatcher.BeginInvoke RefreshInBackground"| UI
    Timers --> UI
```

All view model state belongs to the UI thread. Other threads reach it in two ways only: they post work to the
dispatcher, or they read the board snapshot. A refresh publishes the board as one immutable `BoardSnapshot` in
`BoardSnapshotSource`, by a single reference swap, so the MCP server's threads always see a whole board. A tool call
that changes something runs on the UI thread through `DispatchedWorkstreamControl`, and answers "busy" after half a
minute rather than holding the session. The model's events are plain .NET `Changed` events on the books that hold
shared state. A module hooks each one to `RefreshInBackground`, so a change anywhere ends in one refresh.

```mermaid
sequenceDiagram
    participant Trigger as event or command
    participant Recon as Reconciliation
    participant Step as IReadingStep
    participant Pool as thread pool
    participant VM as view models

    Trigger->>Recon: RunInBackground()
    alt a pass is already running
        Recon-->>Trigger: merged into one more pass
    else no pass running
        loop each step in order
            Recon->>Step: Prepare() on the UI thread
            Step-->>Recon: the reading
            Recon->>Pool: run the reading
            Pool-->>Recon: the apply
            Recon->>VM: apply on the UI thread
        end
        Note over Recon,VM: projection steps only redraw what is read
    end
```

A refresh is a fixed list of named steps, each owned by one feature: board, lanes, sessions, lifecycles, projects,
snapshot, regroup, pull requests, adoption, stops, account, sweeps, drawer, duties and waiting. A reading step takes its
inputs on the UI thread, does its reading on the pool, and applies the result back on the UI thread. A projection step
reads no file. `Refresh` runs a whole pass in place, for a command that reads the board straight after.
`RunInBackground` reads off the UI thread, and asks made during a pass merge into one more pass. Every step is timed,
and a heartbeat on the UI thread logs which step held it.

## Persistence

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
        Durability Durability
        bool IsUnreadable
    }
    class JsonLinesLog~T~ {
        Append(records) bool
    }
    class GuardedFile {
        Open(parse) T
        bool IsUnreadable
    }
    class StoreHealth {
        event Changed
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
    class FileReadOutcome {
        <<enumeration>>
        Missing
        Read
        Unreadable
    }
    DataFiles ..> JsonDocumentStore~T~ : one claim per file
    DataFiles ..> JsonLinesLog~T~ : one claim per file
    JsonDocumentStore~T~ --> GuardedFile
    JsonDocumentStore~T~ --> Durability
    GuardedFile --> StoreFailureMode
    GuardedFile --> FileReadOutcome
    GuardedFile --> StoreHealth : reports problems
```

Every file in the data folder is claimed by exactly one store through `DataFiles.Claim`. A second claim throws, so two
stores can never hold two copies of one file. `JsonDocumentStore<T>` reads its file once and keeps the text, so memory
is the truth for a file only Theseus writes. A durable change is written before the save returns. A deferred change
(layout only) waits up to half a second and is flushed when the window closes. `GuardedFile` never reads an unreadable
file as empty: its failure mode says whether the store refuses writes, uses defaults, or opens in its safest state, and
the problem shows in the store-health bar. `JsonLinesLog<T>` appends to a line log such as the run log or the piece
event log. `DataSnapshots` copies the data folder and restores a copy at the next start.

## Repositories, ports and their adapters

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
        class BoardStore
        class RunLog
        class SystemClock
        class ProcessLauncher
    }
    namespace Infrastructure {
        class ProjectFileRepository
        class ProjectFolderWatcher
        class EdgeDiagramDrawing
        class KeptDiagramDrawing
        class EdgePdfPrinting
        class OverviewRecordFiles
        class ScratchWorktree
    }
    namespace ViewModels_and_App {
        class IUiDispatcher {
            <<interface>>
        }
        class WpfUiDispatcher
    }
    IProjectRepository <|.. ProjectFileRepository
    IProjectFolderEvents <|.. ProjectFolderWatcher
    IDiagramDrawing <|.. EdgeDiagramDrawing
    IDiagramDrawing <|.. KeptDiagramDrawing
    KeptDiagramDrawing --> IDiagramDrawing : keeps what it drew
    IPdfPrinting <|.. EdgePdfPrinting
    IOverviewRecords <|.. OverviewRecordFiles
    IScratchWorktrees <|.. ScratchWorktree
    IBoardRepository <|.. BoardStore
    IRunLog <|.. RunLog
    IClock <|.. SystemClock
    IProcessRunner <|.. ProcessLauncher
    IUiDispatcher <|.. WpfUiDispatcher
```

The interfaces sit in Model, in the feature that needs them or in `Model/Abstractions`. Seven adapters already live in
Infrastructure: the project file repository and folder watcher (`Infrastructure/Persistence/Projects`), diagram drawing
and PDF printing in headless Edge (`Infrastructure/Platform/Edge`, where `KeptDiagramDrawing` wraps the Edge drawing
and keeps each picture), the overview report's files, and scratch worktrees (`Infrastructure/Platform/Git`). Only the
composition root builds them. Many other interfaces still have their adapter inside Model: the board store, the card
plan files, the run log, the clock, the process runner and the stop request store, in `Model/Persistence`,
`Model/Abstractions` and `Model/Stopping`. `IUiDispatcher` is the one ViewModels port, and its adapter lives in
`App/Platform/Dispatching`. Some stores have no interface at all: the shell reaches many of them through `ShellStores`.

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
    Claude -->|"runs on Stop, Notification,<br/>PreToolUse"| Hook
    Hook <--> Files
    App <--> Files
```

Theseus is three programs. The board app (`Theseus.exe`) starts each session in a terminal tab through the launcher.
The launcher redeems a ticket over a named pipe, starts `claude` and reports its start and exit back. Each Claude Code
session calls the board's MCP tools over HTTP on localhost. The lock endpoint, `/locks/`, is on the same port. Claude Code
runs the hook on its events. The hook has no channel to the app: it reads and writes small files, so it works whether or
not the app is running. It delivers a waiting stop request, files a question or permission prompt for the board, and
says when Theseus is down. The Hook and the Launcher each build their own objects by hand in `Program.cs`, with no
container. [Sessions and runs](sessions-and-runs.md) follows these flows in detail.

Contracts holds two types. `ExchangeFolder` is a folder of files that several processes write at once: each file is
written whole under a name no other writer can choose, and files sort in the order they were made. `ExchangeFormat`
is the version every exchange file carries. The files' own shapes (stop requests, owner questions, permission prompts,
the status file) are still Model types in `Model/Stopping`, `Model/Questions` and `Model/Status`, which is why the Hook
and the Launcher reference Model.
