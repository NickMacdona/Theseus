[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Views and view models

This page shows how the window is built and how it works: the shell view model behind the main window, the board, the
project view and the All projects kanban, the other windows, the commands, the refresh that keeps every screen in step
with the model, and the themes. The object model comes first, then one event trace per scenario, named with the real
classes and calls.

## Scenarios

| Scenario | Diagram |
|---|---|
| Theseus starts: the shell is built and the board drawn | [V1](#v1-theseus-starts-and-draws-the-board) |
| The user presses Start on a board card, and the start succeeds or is refused | [V2](#v2-start-pressed-on-a-board-card) |
| The user presses Start on a box in the project view, and the card has changed since | [V3](#v3-start-pressed-on-a-box-in-the-project-view) |
| A store or watcher reports a change, and the board refreshes in the background | [V4](#v4-a-change-is-reported-and-the-board-refreshes-in-the-background) |
| A refresh is asked for while one runs, or a refresh in place overtakes a background one | [V5](#v5-a-refresh-asked-for-while-one-runs) |
| The user presses Refresh | [V6](#v6-the-user-presses-refresh) |
| The user opens a project, and a later refresh redraws it in place | [V7](#v7-a-project-is-opened-and-redrawn-in-place) |
| The All projects kanban redraws in place, or is replaced whole | [V8](#v8-the-kanban-redraws-in-place) |
| A session starts a card through the board, and the board does not answer in time | [V9](#v9-a-session-starts-a-card-through-the-board) |
| A session reads the board | [V10](#v10-a-session-reads-the-board) |
| A command's availability changes, from another thread, with a reason shown | [V11](#v11-a-commands-availability-changes) |
| An asynchronous command runs once and reports a failure | [V12](#v12-an-asynchronous-command-runs-once) |
| A modeless window opens from a view model's flag | [V13](#v13-a-modeless-window-opens-from-a-flag) |
| A modal dialog opens through a delegate a module set | [V14](#v14-a-modal-dialog-opens-through-a-delegate) |
| Escape clears the project view's selection before the board's | [V15](#v15-escape-clears-the-views-selection-first) |
| The theme changes, chosen in Options or by Windows | [V16](#v16-the-theme-changes) |

## The code this page covers

| Folder | What is there |
|---|---|
| `src/Theseus.ViewModels/Ports` | `IUiDispatcher`, the port a view model uses to reach the window's thread. |
| `src/Theseus.ViewModels/Primitives` | The command types: `CommandBase`, `Command`, `AsyncCommand`, `ReasonedCommand`, `CommandSet`. |
| `src/Theseus.App/ViewModels` | Every view model, the shell and its partial files included, `ObservableObject`, and the refresh steps, in namespace `Theseus.App.ViewModels`. |
| `src/Theseus.App` (root) | `App.xaml`, `MainWindow` and each secondary `*Window.xaml`. |
| `src/Theseus.App/Views` | The user controls: `ProjectView`, `ProjectTabStrip`, `KanbanView`. |
| `src/Theseus.App/Controls`, `Converters`, `Behaviors`, `Markdown`, `Text` | General WPF pieces. |
| `src/Theseus.App/Composition` | `TheseusComposition`, `StartupState` and one module per feature. |
| `src/Theseus.App/Services` | Desktop work the window needs: terminals, the MCP HTTP server, sampling, installing updates, `ThemeApplier`, `DispatchedWorkstreamControl`. |
| `src/Theseus.App/Platform` | `WpfUiDispatcher`, the busy cursor and the command timing log. |
| `src/Theseus.App/Themes` | The state colours for light, dark and high contrast, the kanban templates and shared styles. |

## Where the views and view models sit in the layers

```mermaid
flowchart TB
    subgraph App["Theseus.App"]
        Views["Views: MainWindow and its code-behind,<br/>secondary windows, ProjectView, KanbanView"]
        AppVM["App/ViewModels: ShellViewModel and its parts,<br/>BoardViewModel, ProjectViewModel, KanbanViewModel,<br/>window view models, Reconciliation, ObservableObject"]
        Comp["Composition: TheseusComposition, StartupState,<br/>one module per feature"]
        Svc["Services and Platform: LaunchCoordinator,<br/>DispatchedWorkstreamControl, ThemeApplier,<br/>McpHttpServer, WpfUiDispatcher"]
    end
    subgraph VMP["Theseus.ViewModels"]
        Prim["Primitives: CommandBase, Command,<br/>AsyncCommand, ReasonedCommand, CommandSet"]
        Port["Ports: IUiDispatcher"]
    end
    subgraph Model["Theseus.Model"]
        Books["Books, stores and use cases:<br/>ISettingsStore, DutyBook, ProjectRun,<br/>BackgroundProjectReads, BoardSnapshotSource"]
        Mcp["Mcp: McpHandler, IWorkstreamControl"]
    end
    Views -- "DataContext, bindings" --> AppVM
    Comp --> AppVM
    Comp --> Views
    Comp --> Svc
    AppVM --> Prim
    AppVM --> Port
    AppVM --> Books
    AppVM --> Svc
    Svc -.implements.-> Port
    Svc --> Mcp
    Mcp --> Books
```

A window binds to a view model and nothing else; the view model turns a press into a call on the model and turns the
model's state into properties the window shows. The commands and the dispatcher port are in `Theseus.ViewModels`, so a
view model never reaches for WPF's dispatcher, and a test can run what it queues. The composition modules are the only
code that builds windows for the shell: the shell asks for a dialog through a delegate and never names a window type.

How this differs from the placement rules in [Architecture](../architecture.md):

- Every view model is in `src/Theseus.App/ViewModels`, not in `Theseus.ViewModels/<Feature>`, and `ObservableObject`
  is there too rather than in `ViewModels/Primitives`.
- Some view models call App services or WPF directly: `ShellViewModel` uses `DispatcherTimer`, `LaunchCoordinator` and
  `ThemeApplier`; `SettingsViewModel` calls `ThemeApplier.Apply`; `TimeViewModel` writes the file it exports.
- The shell is one class in 23 partial files. Its parts share its fields, so a part is a file, not a boundary.

## The shell

### The shell and the child view models it holds

```mermaid
classDiagram
    direction LR
    class MainWindow {
        DataContext ShellViewModel
    }
    class ObservableObject {
        <<abstract>>
        +PropertyChanged event
        #Set(field, value) bool
        #Raise(name)
    }
    class ShellViewModel {
        +Board
        +Sessions
        +Drawer
        +Settings
        +Time
        +NewWorkstream
        +Standup
        +DayReport
        +FirstRun
        +Chains
        +Locks
        +Usage
        +Updates
        +ProjectView
        +AllProjectsView
        +Notice
    }
    MainWindow --> ShellViewModel
    ShellViewModel --|> ObservableObject
    ShellViewModel *-- BoardViewModel : built by the container
    ShellViewModel *-- SessionsViewModel : built by the container
    ShellViewModel *-- DetailDrawerViewModel : built in the constructor
    ShellViewModel *-- SettingsViewModel : built in the constructor
    ShellViewModel *-- TimeViewModel : built in the constructor
    ShellViewModel *-- NewWorkstreamViewModel : built in the constructor
    ShellViewModel *-- StandupViewModel : built in the constructor
    ShellViewModel *-- DayReportViewModel : built in the constructor
    ShellViewModel *-- FirstRunViewModel : built in the constructor
    ShellViewModel o-- ChainsViewModel : set by a module
    ShellViewModel o-- LocksViewModel : set by a module
    ShellViewModel o-- UsageViewModel : set by a module
    ShellViewModel o-- UpdateViewModel : set by a module
    ShellViewModel o-- ProjectViewModel : swapped as projects open
    ShellViewModel o-- KanbanViewModel : built while All projects is open
```

The main window's data context is one `ShellViewModel`, registered as a singleton and built by `FrameModule`. The
board and the sessions list are given to it by the container; the drawer, the options, the Time window's model, the
New workstream form, the standup, the day report and first-run setup it builds itself. Other children are set after it
is built, by the module of the feature that owns them: the chains and waits panel, the locks panel, usage, the update
offer. The open project view and the All projects kanban are swapped in and out as the user moves between tabs.
Every child view model derives from `ObservableObject`, whose `Set` raises `PropertyChanged` only when the value
changes.

### What the shell works through

```mermaid
classDiagram
    class ShellViewModel {
        -_commands CommandSet
        +Reconcile Reconciliation
        +Refreshing RefreshRun
        +WorkstreamControl IWorkstreamControl
        +Snapshots BoardSnapshotSource
        +ReadOffThread Func
        +Refresh()
        +RefreshInBackground()
        +Rebuild()
        +Warn(text)
        +Say(text)
    }
    class ShellStores {
        +Projects
        +ProjectFolder
        +CardEvents
        +OwnerEvents
        +StopRequests
        +Tells
        +Questions
        +StartRequests
        +PieceIds
    }
    class ShellFolders {
        +Data
        +ClaudeConfig
        +Install
    }
    class ISettingsStore {
        <<interface>>
    }
    class IClock {
        <<interface>>
    }
    class IUiDispatcher {
        <<interface>>
        +Post(action)
        +PostAfterLayout(action)
        +PostWhenIdle(action)
    }
    class LaunchCoordinator {
        +Launch(workstream, planPath, mode) sessionId
        +LastRefusal
        +LastBlock
    }
    class BackgroundProjectReads {
        +Current
        +Members
        +Request(folder)
        +Changed event
    }
    class ProjectRun {
        +Start(project)
        +Stop(project)
    }
    class CardRunCommands {
        +StartCard(card)
        +StopCard(card)
        +StartSelected(...)
    }
    class BoardWorkstreamControl {
        +Start(key, instruction, caller)
        +Stop(key, caller)
        +Pause(key, caller, reason)
        +Resume(key, instruction, caller)
    }
    class ProjectViewHost {
        +Opened()
        +Closed()
        +CanClearSelection(view)
    }
    class CommandSet {
        +Track(command)
        +RaiseAll()
    }
    ShellViewModel --> ShellStores
    ShellViewModel --> ShellFolders
    ShellViewModel --> ISettingsStore
    ShellViewModel --> IClock
    ShellViewModel --> IUiDispatcher
    ShellViewModel --> LaunchCoordinator : starts sessions
    ShellViewModel *-- BackgroundProjectReads : reads projects off the thread
    ShellViewModel *-- ProjectRun : a project's Start and Stop
    ShellViewModel *-- CardRunCommands : a card's Start and Stop
    ShellViewModel *-- BoardWorkstreamControl : the board for session tools
    ShellViewModel *-- ProjectViewHost
    ShellViewModel *-- CommandSet
    CardRunCommands --> ProjectRun
```

The shell does not read files itself for most of what it shows: the model's stores are handed to it in one
`ShellStores` record, the settings as `ISettingsStore`, the clock as `IClock`, and the window's thread as
`IUiDispatcher`. It builds a few collaborators of its own that decide on a press: `CardRunCommands` for a card's Start
and Stop (asking first when the card belongs to a running project), `ProjectRun` for a project's, and
`BoardWorkstreamControl` for what sessions ask of the board through the MCP tools. `BackgroundProjectReads` reads every
`project.md` off the window's thread and raises `Changed` when a read lands.

### The shell's parts

The shell is one class split over partial files, one per concern:

| Group | Partial files |
|---|---|
| The frame | `ShellViewModel.cs` (constructor, children, commands), `.Frame` (refresh steps, account, usage, theme, history), `.Context` (what the toolbar and menus act on), `.Attention` (what is in front, for attended time) |
| The board | `.Board` (selection, search, snapshot), `.Workstreams` (card commands, Jira and pull request links), `.Kanban` (All projects) |
| Sessions and runs | `.Sessions` (start, stop, adopt), `.Stopping` (a project's full stop), `.Endings` (ends the user did not ask for), `.Headless` (headless runs and their counts), `.Runs`, `.Worktrees`, `.ClearUp` (clearing up verifier cards) |
| Projects | `.Projects` (tabs, the open view, edits), `.Closing` (close, archive, reopen), `.Checks` (review and tests on each step) |
| Between cards | `.Links` (reports and hand-overs), `.Proposals`, `.Answers` (questions asked with `ask_owner`) |
| Other features | `.Locks`, `.Duties` (duties and the overnight queue), `.Time`, `.Standup` |

The duties, time and standup parts are drawn on [Duties, time, updates and settings](duties-time-updates-and-settings.md);
starting and stopping sessions on [Sessions and runs](sessions-and-runs.md).

### The main area: board, project tab or All projects

```mermaid
stateDiagram-v2
    [*] --> Board
    Board --> ProjectTab : open a project
    Board --> AllProjects : open All projects
    ProjectTab --> ProjectTab : switch to another project
    ProjectTab --> AllProjects : All projects on the toolbar
    AllProjects --> ProjectTab : open a project row or card
    ProjectTab --> Board : Board on the toolbar, or the project can no longer be read
    AllProjects --> Board : Board on the toolbar
    state ProjectTab {
        [*] --> Objectives
        Objectives --> Flow : group by flow
        Flow --> Objectives : group by objectives
    }
```

`IsProjectOpen` is true while a project's tab is shown, `IsAllProjectsOpen` while the kanban is shown, and
`IsProjectViewShown` while either is. While a project view is shown, `ProjectViewHost.Opened` empties the board's
selection order, so no board card stays selected or startable from the menus. A project view groups its pieces of work
by phases and objectives or by flow (rounds), and remembers which per project in the settings. A project that is closed
or can no longer be read takes the main area back to the board, with a warning.

The toolbar offers the views not shown: Board (`CloseProjectCommand`) while `IsProjectViewShown`, All projects
(`OpenAllProjectsCommand`) while not `IsAllProjectsOpen`. The project tabs, `ProjectTabs`, hold projects only, and the
strip shows while `IsProjectOpen`.

## The board

```mermaid
classDiagram
    direction LR
    class BoardViewModel {
        +Rows
        +StageHeaders
        +Search
        +Tags
        +Cards
        +ProjectCards
        +ColumnsBy
        +RowsBy
        +SelectionOrder
        +Reading() Func
        +Regroup()
        +ShowProjects(projects)
        +Persist(card)
    }
    class BoardRowViewModel {
        +Area
        +Cells
    }
    class ColumnViewModel {
        +Column
        +Area
        +Cards
        +Projects
    }
    class StageHeaderViewModel {
        +Weight
        +IsCollapsed
    }
    class IBoardCard {
        <<interface>>
        +IsSelected
        +IsLive
    }
    class WorkstreamCardViewModel {
        +Workstream
        +Lifecycle
        +IsLive
        +StopReason
        +DutyText
        +StartCommand
        +DutiesCommand
    }
    class ProjectCardViewModel {
        +Name
        +StateColumn
        +MemberKeys
        +OpenCommand
        +StartPlan
    }
    class DetailDrawerViewModel {
        +Card
        +Reload(card)
        +RefreshStart()
    }
    BoardViewModel *-- "many" BoardRowViewModel
    BoardViewModel *-- "many" StageHeaderViewModel
    BoardViewModel *-- BoardSearchViewModel
    BoardViewModel *-- BoardTags
    BoardRowViewModel *-- "many" ColumnViewModel : Cells
    ColumnViewModel o-- "many" WorkstreamCardViewModel
    ColumnViewModel o-- "many" ProjectCardViewModel
    WorkstreamCardViewModel ..|> IBoardCard
    ProjectCardViewModel ..|> IBoardCard
    DetailDrawerViewModel --> WorkstreamCardViewModel : shows one
```

The board is a grid: each row an area, each cell a stage (or a session state, by the user's choice), each cell holding
cards. A card is either a workstream card or a project card; both answer to `IBoardCard`, so selection, search and
dragging treat them alike. A card's commands (Start, Duties, Properties) are set on it by the shell's parts as each
refresh rebuilds the cards, so the card view model holds no reference back to the shell. The drawer shows one card's
details. The search and the tags are their own view models, so the toolbar binds to them directly.

## The project view

### The tree the view draws

```mermaid
classDiagram
    direction TB
    class ProjectViewModel {
        +Name
        +Overview
        +Waits
        +Rounds
        +Phases
        +Properties
        +Selection
        +Grouping
        +Build(reading, pieces, links, tabs, settings, actions, back, edits, previous)$
        -Update(source, actions, edits, back)
    }
    class PieceNodeViewModel {
        +Piece
        +Stages
        +Actions
        +Children
    }
    class PieceActionViewModel {
        +Label
        +Command
        +IsEnabled
    }
    ProjectViewModel *-- "many" RoundViewModel : by flow
    RoundViewModel *-- "many" RoundObjectiveViewModel
    RoundViewModel *-- "many" RoundWorkGroupViewModel
    RoundWorkGroupViewModel o-- "many" PieceNodeViewModel
    ProjectViewModel *-- "many" PhaseHeadingViewModel : by objectives
    PhaseHeadingViewModel *-- "many" ObjectiveHeadingViewModel
    ObjectiveHeadingViewModel o-- "many" PieceNodeViewModel
    PieceNodeViewModel *-- "many" StageNodeViewModel
    PieceNodeViewModel *-- "many" PieceActionViewModel
    PieceNodeViewModel o-- "many" PieceNodeViewModel : children
    ProjectViewModel *-- PropertiesViewModel
    ProjectViewModel *-- "many" WaitItemViewModel
```

Each piece of work is a box (`PieceNodeViewModel`) with a chip per stage and a list of actions. A box sits under a
round when the view is grouped by flow, and under its phase and objective when grouped by objectives. The Properties
pane describes whatever is selected. The view is built from the model's `PieceOfWork` list for the project; it holds no
rule of its own about a piece's state.

### The helpers around the view, and how its buttons reach the shell

```mermaid
classDiagram
    class ProjectViewModel
    class ProjectViewSource {
        <<record>>
        +Reading
        +Pieces
        +Links
        +Tabs
        +Overview
        +Lead
    }
    class ProjectViewBuilder {
        +Fill(source) bool changed
    }
    class ProjectViewRedraw {
        +Tell()
    }
    class ProjectViewPosition {
        +Selection
        +Filter
        +Folds
        +HighlightedObjective
        +SearchHits
    }
    class ProjectViewFilter
    class ProjectViewNavigation {
        +Select(item, reveal)
        +Escape()
        +GoTo(lens, selection)
    }
    class ProjectViewFolds
    class ProjectViewPane
    class IProjectCommands {
        <<interface>>
        +Start(card)
        +Stop(card)
        +Focus(card)
        +OpenSpec(spec)
        +AnswerQuestion(card, answer)
        +WhyNot(command)
    }
    class ProjectCommands {
        <<record>>
    }
    class ProjectViewCommands {
        <<static>>
        +For(cardOf, focus, start, stop, ...)$ ProjectCommands
    }
    class ProjectViewEdits {
        <<record>>
        +EditFile
        +AskText
    }
    class ProjectViewFileEdits {
        <<static>>
        +For(project, editProject, ...)$
    }
    ProjectViewModel ..> ProjectViewSource : given on each refresh
    ProjectViewModel ..> ProjectViewBuilder : fills in place
    ProjectViewModel ..> ProjectViewRedraw : tells the window what was replaced
    ProjectViewModel *-- ProjectViewPosition : survives every refresh
    ProjectViewModel *-- ProjectViewFilter
    ProjectViewModel *-- ProjectViewNavigation
    ProjectViewModel *-- ProjectViewFolds
    ProjectViewModel *-- ProjectViewPane
    ProjectViewModel --> IProjectCommands : every button
    ProjectViewModel --> ProjectViewEdits : edits to project.md
    IProjectCommands <|.. ProjectCommands
    ProjectViewCommands ..> ProjectCommands : builds over the shell's commands
    ProjectViewFileEdits ..> ProjectViewEdits : builds over the shell's file edit
```

On each refresh the shell hands the view a `ProjectViewSource`, the `IProjectCommands` it may use and the
`ProjectViewEdits` it may offer. The view has `ProjectViewBuilder` fill it in place, so a box already shown keeps its
fold, selection and focus, and `ProjectViewRedraw` tells the window only of the lists that were replaced. Where the user
is in the view is held by `ProjectViewPosition`, which outlives every refresh. The view's buttons never call the shell:
they call `IProjectCommands`, whose `ProjectCommands` record `ProjectViewCommands.For` builds over the shell's own card
commands, so a box's Start runs exactly what a board card's Start runs.

## The All projects kanban

```mermaid
classDiagram
    direction LR
    class KanbanViewModel {
        +Columns
        +Rows
        +KindFilters
        +ShowsClosed
        +Build(sources, settings, ..., focusCard)$
        +TryUpdate(next) bool
        +FitAll(widestOf)
        +ResetColumnsCommand
        +CollapseAllCardsCommand
        +ExpandAllCardsCommand
        +ShowAllDetailsCommand
    }
    class KanbanRowViewModel {
        +Source
        +Cells
        +ToggleCommand
        +OpenCommand
    }
    class KanbanProjectSource {
        +Name
        +Title
        +View
        +Objectives
    }
    class KanbanCardViewModel {
        +Box
        +Column
        +ProjectTitle
        +Links
        +SessionCard
        +FocusCommand
        +Size
        +NextSizeCommand
    }
    class ObjectiveTally {
        +States
        +WaitingOnOwner
        +UnderWay
        +ObjectiveTally(file, waits)
    }
    KanbanView ..> KanbanViewModel : implicit data template
    KanbanViewModel *-- "many" KanbanColumnViewModel
    KanbanViewModel *-- "many" KanbanRowViewModel
    KanbanViewModel *-- "many" KanbanKindFilterViewModel
    KanbanRowViewModel --> KanbanProjectSource
    KanbanProjectSource --> ProjectViewModel : the project's own view
    KanbanProjectSource --> ObjectiveTally : where its objectives stand
    KanbanRowViewModel *-- "many" KanbanCellViewModel
    KanbanCellViewModel --> KanbanColumnViewModel
    KanbanCellViewModel *-- "many" KanbanCardViewModel
    KanbanCardViewModel --> PieceNodeViewModel : Box
```

The kanban has a row per project and a column per pipeline stage. It builds no second model of a project: each row
holds that project's own `ProjectViewModel`, built the way an open project's is, and each card wraps one of its boxes.
The shell builds the kanban only while its tab is open. `KanbanView` is chosen by an implicit data template in
`Themes/KanbanTemplates.xaml`.

The column headers are a strip apart from the scrolling body, moved sideways by a transform that follows the body's
horizontal offset. The strip sits on a `Canvas`, so it is laid out at its full width and clipped only by the border
around it: laid out at the window's width, it would be clipped before the transform moved it, and every header past
the window's right edge would never be drawn.

A row's objectives come from `ObjectiveTally` in `Model/Kanban`, made by the shell from the project file and its waits:
each objective's written state in plan order, how many wait on the owner, and the ones under way. A card's session is
`PieceOfWork.StageSession`: in Verify and Review a running Review or Tests card, otherwise the piece's own card. Its
Focus runs the shell's `FocusCardCommand` for that card's key, the delegate `Build` is given.

A card's `Size` is a `KanbanCardSize`: Collapsed, Expanded or AllDetails. Its three switch buttons bind `IsCollapsed`,
`IsExpanded` and `IsAllDetails`, which set it; a change reports to the kanban, which keeps it in `KanbanLayout.CardSizes`
by project and piece and saves it. The Cards buttons and the View menu call `SizeEveryCard`, which sets every card with
`Take`, so the layout is saved once, not once per card.

```mermaid
sequenceDiagram
    actor Owner
    participant Card as KanbanCardViewModel
    participant Piece as PieceOfWork
    participant Shell as ShellViewModel
    participant Tab as Terminal tab
    Owner->>Card: Focus
    Card->>Piece: StageSession(inChecks)
    Piece-->>Card: the running card
    Card->>Shell: focusCard(key)
    Shell->>Tab: FocusCardCommand brings it forward
```

## How view models learn what the model holds

### The refresh and its steps

```mermaid
classDiagram
    class Reconciliation {
        +Steps
        +IsReadingInBackground
        +Run()
        +Rebuild()
        +RunInBackground() Task
    }
    class IReconcileStep {
        <<interface>>
        +Name
        +Feature
        +IsProjection
        +IsDue
        +Run()
    }
    class IReadingStep {
        <<interface>>
        +Prepare() Func~Action~
    }
    class ReadingStep {
        +ReadingStep(name, feature, prepare, isDue)
    }
    class ReconcileStep {
        +ReconcileStep(name, feature, run, isProjection, isDue)
    }
    class StepTimer {
        +Pass(name, action)
        +Time(name, action)
        +Report(name, total, times)
    }
    class RefreshRun {
        +Command
        +IsBusy
        +RunAsync()
    }
    class ShellViewModel {
        +Reconcile
        +Refreshing
        +ReadOffThread
    }
    IReconcileStep <|-- IReadingStep
    IReadingStep <|.. ReadingStep
    IReconcileStep <|.. ReconcileStep
    Reconciliation o-- "15" IReconcileStep : in a fixed order
    Reconciliation --> StepTimer
    ShellViewModel *-- Reconciliation
    ShellViewModel *-- RefreshRun
    RefreshRun ..> ShellViewModel : Refresh
```

A refresh is a fixed list of named steps, each owned by one feature: board, lanes, sessions, lifecycles, projects,
snapshot, regroup, pull requests, adoption, stops, account, sweeps, drawer, duties and waiting. A reading step
(`ReadingStep`) is given as a function that, on the window's thread, captures its inputs and returns a reading; the
reading runs on the thread pool, touching no view model, and returns the action that applies it, which runs back on the
window's thread. A plain step (`ReconcileStep`) runs in place; one marked as a projection only redraws what is already
read, and `Rebuild` runs those alone. Every step is timed by `StepTimer`, which also tells the UI-lag heartbeat which
step held the window.

### A refresh pass's states

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> InPlace : Run or Rebuild
    Idle --> Background : RunInBackground
    InPlace --> InPlace : asked again while running, one more pass after
    InPlace --> Idle : pass done, nothing asked meanwhile
    Background --> Background : asked again, one more background pass after
    Background --> Abandoned : a Run in place moved the generation on
    Abandoned --> Idle : the older reading is thrown away
    Background --> Idle : pass done
```

A refresh asked for while one runs is never nested inside it: the asks merge into one more pass. A refresh in place
started while a background pass is reading moves a generation counter on, and the background pass stops at its next
step, because what it read is older than what the window now shows.

### V1. Theseus starts and draws the board

```mermaid
sequenceDiagram
    participant App as App
    participant Comp as TheseusComposition
    participant Modules as feature modules
    participant DI as ServiceProvider
    participant Frame as FrameModule
    participant Shell as ShellViewModel
    participant Main as MainWindow
    App->>Comp: Start()
    Comp->>Frame: RestoreAndSnapshot()
    Comp->>Modules: Register(services), one per feature
    Comp->>DI: BuildServiceProvider(ValidateOnBuild)
    Comp->>Modules: Board Migrate(services), may rewrite settings
    Comp->>Frame: BuildShell(services)
    Frame->>DI: ShellViewModel singleton, with BoardViewModel and SessionsViewModel
    Comp->>Modules: Links, Workstreams, Proposals, Sessions, Guards, Settings Wire
    Comp->>Frame: FirstDraw(services)
    Frame->>Shell: ReadOffThread = Task.Run
    Frame->>Shell: Refresh(), every step in place
    Frame->>Shell: ApplyTheme()
    Comp->>Modules: WatchRegistry, Machine, Locks, Projects, Duties, Time, Server, Updates
    Comp->>Frame: ShowWindow(services)
    Frame->>Main: new MainWindow with DataContext Shell
    Frame->>Shell: dialog delegates such as ConfirmFlaggedStart, AskAnswer
    Frame->>Main: Show()
```

`TheseusComposition.Start` wires the features in a fixed order. A store opens only after the start-up snapshot, the
board is built only after the migration that may rewrite its settings, and the first draw happens before any watcher
starts, so the first refresh is never raced by a change event. The splash shows each `Doing` line while this runs.

### V2. Start pressed on a board card

```mermaid
sequenceDiagram
    actor User
    participant Card as card's Start button
    participant Cmd as StartCardCommand
    participant Shell as ShellViewModel
    participant Run as CardRunCommands
    participant Launcher as LaunchCoordinator
    participant Stops as StopRequestStore
    participant Main as MainWindow
    User->>Card: click
    Card->>Cmd: CanExecute(card), then Execute(card)
    Cmd->>Shell: StartCard(card)
    Shell->>Run: StartCard(card)
    alt the card's project stopped it
        Run->>Run: ProjectRun.Start(project), the whole project
    else in a running project
        Run->>Shell: ConfirmProjectCard, a dialog
    else
        Run->>Shell: StartMany([workstream], StartCard)
    end
    Shell->>Shell: closed project, paused or blocked, waiting on inputs checked
    Shell->>Launcher: Launch(workstream, plan path, mode)
    alt refused by a limit or a breaker
        Launcher-->>Shell: null, LastRefusal, LastBlock
        Shell->>Shell: SetNotice(Warning, refusal)
        Shell->>Main: AskRefusedStart, reset and start again or not
    else launched
        Launcher-->>Shell: session id
        Shell->>Stops: Cancel and Retire any stop for that session
        Shell->>Shell: SetNotice(Information, Started ...)
    end
    Shell->>Shell: Refresh()
    Shell-->>Main: PropertyChanged on Notice and the card's Lifecycle
    Main-->>User: the status bar and the card redrawn
```

The whole path runs on the window's thread. The button never decides anything: `StartCardCommand`'s `CanExecute`
decides whether it is enabled, `CardRunCommands` decides what Start means for this card, and `StartMany` carries it out,
then refreshes so the card shows its new state. The screen changes only through property notifications.

### V3. Start pressed on a box in the project view

```mermaid
sequenceDiagram
    actor User
    participant Action as PieceActionViewModel
    participant Cmds as ProjectCommands
    participant Shell as ShellViewModel
    participant Cmd as StartCardCommand
    User->>Action: Start on a box
    Action->>Cmds: IProjectCommands.Start(card key)
    Cmds->>Shell: Board.Card(key)
    alt the card is no longer on the board
        Cmds->>Shell: ExplainRefusal, cannot find it
    else
        Cmds->>Cmd: CanExecute(card)
        alt cannot run now, the view is older than the card
            Cmds->>Shell: WhyNot(card, Start), then ExplainRefusal in a dialog
        else
            Cmds->>Cmd: Execute(card), as in V2
        end
    end
```

The view is drawn from the last refresh, so a box can offer Start for a card that has started since. The press asks
the shell's own command again and says why it cannot run, in a dialog, rather than doing nothing.

### V4. A change is reported and the board refreshes in the background

```mermaid
sequenceDiagram
    participant Watch as SessionRegistryWatcher
    participant Module as SessionsModule
    participant Disp as window's Dispatcher
    participant Shell as ShellViewModel
    participant Rec as Reconciliation
    participant Step as a ReadingStep
    participant Pool as thread pool
    participant VM as child view models
    participant Snap as BoardSnapshotSource
    Watch-->>Module: Changed event, on the watcher's thread
    Module->>Disp: BeginInvoke(RefreshInBackground)
    Disp->>Shell: RefreshInBackground()
    Shell->>Rec: RunInBackground()
    loop each step that is due, in order
        alt a reading step
            Rec->>Step: Prepare(), on the window's thread
            Step-->>Rec: reading
            Rec->>Pool: run the reading
            Pool-->>Rec: apply action
            Rec->>VM: apply, on the window's thread
        else a plain step
            Rec->>VM: Run(), on the window's thread
        end
    end
    Rec->>Snap: the snapshot step publishes the board as sessions see it
    VM-->>VM: PropertyChanged, bindings redraw
```

Stores and watchers in the model raise `Changed` on whatever thread they are on. The composition modules turn each
into a background refresh on the window's dispatcher: the session registry, links, stage reports, start requests, runs
that end and questions asked. Others call a narrower update, such as `ShowDuties` when the duty book changes. View
models that need the window's thread themselves are given `IUiDispatcher`, which `WpfUiDispatcher` implements.

### V5. A refresh asked for while one runs

```mermaid
sequenceDiagram
    participant A as first caller
    participant B as second caller
    participant Rec as Reconciliation
    participant Steps as steps
    A->>Rec: RunInBackground()
    Rec->>Steps: background pass, reading step 1
    B->>Rec: RunInBackground()
    Rec-->>B: returns, one more background pass noted
    Rec->>Steps: remaining steps
    Rec->>Steps: one more background pass
    A->>Rec: Run(), a command that reads the board next
    alt a background pass is reading
        Rec->>Rec: generation moved on
        Rec->>Steps: every step in place, now
        Note over Rec: the background pass stops at its next step, its reading discarded
    else a pass in place is running
        Rec-->>A: one more pass noted, run when this one ends
    end
```

`Run` is for a command that reads the board straight after, such as Start; `RunInBackground` for a trigger that does
not, such as a watcher. Neither nests in the other.

### V6. The user presses Refresh

```mermaid
sequenceDiagram
    actor User
    participant Run as RefreshRun
    participant Shell as ShellViewModel
    participant Updates as UpdateViewModel
    participant Ci as CiStatus
    User->>Run: F5, the toolbar or View, Refresh
    alt a refresh is already running
        Run-->>User: Command disabled, nothing happens
    else
        Run->>Run: IsBusy = true, busy cursor
        Run->>Shell: say Refreshing
        Run->>Run: Dispatcher.Yield, the window draws the notice
        Run->>Shell: Refresh(), every step in place
        Run->>Ci: PollAsync(refresh)
        Run->>Updates: CheckForRefreshAsync()
        Updates-->>Run: up to date, available, or could not check
        Run->>Shell: say Refreshed, with any warning the refresh gave first
        Run->>Run: IsBusy = false
    end
```

### V7. A project is opened and redrawn in place

```mermaid
sequenceDiagram
    actor User
    participant Card as ProjectCardViewModel
    participant Shell as ShellViewModel
    participant Reads as BackgroundProjectReads
    participant View as ProjectViewModel
    participant Builder as ProjectViewBuilder
    participant Redraw as ProjectViewRedraw
    participant Host as ProjectViewHost
    participant PV as ProjectView control
    User->>Card: OpenCommand
    Card->>Shell: open the project tab
    Shell->>Host: Opened()
    Shell->>Shell: BuildView(reading, pieces, tabs, overview, lead, previous)
    Shell->>View: ProjectViewModel.Build(..., previous)
    alt the same project as the previous view
        View->>View: the previous view is kept
    else
        View->>View: a new view, its position read from the settings
    end
    View->>View: Update(source, actions, edits, back)
    View->>Builder: Fill(source)
    Builder-->>View: changed or not, boxes kept where they still exist
    View->>View: filter, highlight, select again if needed
    View->>Redraw: Tell(), only the replaced lists raised
    Shell->>Shell: ProjectView = view, if it is a new one
    Shell-->>PV: DataContext changes, or only the replaced lists redraw
    Note over Reads,Shell: a file changes later, Reads lands, the projects step runs Build again with previous = this view
```

Because the view is updated in place, a refresh never loses the user's fold, selection or scroll position, and the
window redraws only the lists that changed. The same `Build` makes each row's view for the kanban.

### V8. The kanban redraws in place

```mermaid
sequenceDiagram
    participant Shell as ShellViewModel
    participant Next as KanbanViewModel next
    participant Shown as KanbanViewModel shown
    participant Main as KanbanView
    Shell->>Shell: RefreshKanban(reads), only while All projects is open
    Shell->>Shell: one ProjectViewModel.Build per project, as KanbanProjectSource
    Shell->>Next: KanbanViewModel.Build(sources, settings, ...)
    alt forced, nothing shown, the tab is not open, or no rows
        Shell->>Shell: AllProjectsView = Next
        Shell-->>Main: drawn whole
    else
        Shell->>Shown: TryUpdate(Next)
        alt same rows and columns
            Shown->>Shown: cells take the new cards, rows kept
            Shown-->>Shell: true, Next discarded
        else the shape changed
            Shown-->>Shell: false
            Shell->>Shell: AllProjectsView = Next
            Shell-->>Main: drawn whole
        end
    end
```

### V9. A session starts a card through the board

```mermaid
sequenceDiagram
    participant Session as Card session
    participant Http as McpHttpServer
    participant Handler as McpHandler
    participant Disp as DispatchedWorkstreamControl
    participant Ctl as BoardWorkstreamControl
    participant Shell as ShellViewModel
    Session->>Http: tools/call start_workstream(key, instruction)
    Http->>Handler: Handle(sessionId, body), on a server thread
    Handler->>Disp: Start(key, instruction, caller)
    Disp->>Disp: Dispatcher.InvokeAsync, wait up to 30 s
    alt the window answers
        Disp->>Ctl: Start(key, instruction, caller), on the window's thread
        alt refused: not on the board, another project's card, project closed
            Ctl-->>Disp: refusal text
        else the card is live
            Ctl->>Shell: HandInForSession(card, instruction)
        else
            Ctl->>Shell: StartForSession(workstreams, StartedBySession)
            Shell->>Shell: StartMany(..., explain false), no dialog
            Shell-->>Ctl: null when a run was recorded, else did not start, why
        end
        Ctl-->>Disp: result
    else a modal dialog holds the window for 30 s
        Disp->>Disp: Abort the queued call
        Disp-->>Handler: the board did not answer in time, check workstreams before asking again
    end
    Handler-->>Session: tool result
```

A session's start runs on the window's thread, exactly as the user's button would, and never opens a dialog, which
would hold every MCP call behind the user. The thirty-second wait means a dialog left open cannot hang a session; the
answer tells the session to look before trying again, since the queued call may still have gone ahead.

### V10. A session reads the board

```mermaid
sequenceDiagram
    participant Rec as Reconciliation
    participant Shell as ShellViewModel
    participant Reading as BoardSnapshotReading
    participant Pool as thread pool
    participant Snap as BoardSnapshotSource
    participant Handler as McpHandler
    participant Session as Card session
    Rec->>Shell: snapshot step, ReadSnapshot()
    Shell->>Reading: new BoardSnapshotReading(published cards, all workstreams, now)
    Rec->>Pool: Reading.Read()
    Pool-->>Rec: BoardSnapshot
    Rec->>Snap: Publish(snapshot), on the window's thread
    Session->>Handler: workstreams, or any tool that needs the board
    Handler->>Snap: Current, a volatile read on the server thread
    Handler-->>Session: answer from the snapshot
```

The MCP server reads the board without touching a view model or the window's thread: the snapshot step publishes an
immutable `BoardSnapshot` in `Model/Domain`, and readers take whichever was published last.

### V11. A command's availability changes

```mermaid
sequenceDiagram
    participant Owner as owning view model
    participant Cmd as ReasonedCommand
    participant Base as CommandBase
    participant Ctx as SynchronizationContext of the window
    participant Button as bound Button or MenuItem
    Owner-->>Base: PropertyChanged, held through a weak listener
    Base->>Base: RaiseCanExecuteChanged()
    alt raised on the window's thread
        Base-->>Button: CanExecuteChanged
    else raised on another thread
        Base->>Ctx: Post, at most one pending
        Ctx-->>Button: CanExecuteChanged, on the window's thread
    end
    Button->>Cmd: CanExecute(parameter)
    Cmd->>Cmd: WhyNot = whyNot(parameter)
    Cmd-->>Button: false when there is a reason
    Button-->>Button: disabled, its tooltip shows WhyNot
    Note over Owner,Button: a change WPF cannot see, such as a tick on a card, calls CommandSet.RaiseAll
```

Every command asks again whether it can run when the view model that owns it reports a change, not on every key press.
The owner holds its commands only weakly, so commands rebuilt on each refresh do not pile up.

### Commands: the types

```mermaid
classDiagram
    direction LR
    class ICommand {
        <<interface>>
    }
    class CommandBase {
        <<abstract>>
        +CanExecuteChanged event
        +RaiseCanExecuteChanged()
        #CommandBase(owner)
    }
    class Command {
        +Command(execute, canExecute, owner)
    }
    class AsyncCommand {
        +AsyncCommand(execute, failed, canExecute, owner)
        +IsRunning
        +ExecuteAsync(parameter) Task
    }
    class ReasonedCommand {
        +WhyNot
        +PropertyChanged event
    }
    class CommandSet {
        +Count
        +Track(command)
        +RaiseAll()
    }
    class UnavailableCommand {
        +reason
    }
    ICommand <|.. CommandBase
    CommandBase <|-- Command
    CommandBase <|-- AsyncCommand
    CommandBase <|-- ReasonedCommand
    ICommand <|.. UnavailableCommand
    CommandSet o-- "many, weakly" CommandBase
    CommandBase ..> ObservableObject : listens to its owner
```

`Command` covers most buttons. `ReasonedCommand` keeps a sentence saying why it cannot run, which a disabled button or
menu item shows. `AsyncCommand` cannot start twice while its work runs, and passes any exception its work throws to the `failed`
delegate it was given. `UnavailableCommand`, in the App, is a command
that is never enabled and carries its reason, used by the project view for an action the shell does not offer there.
A `CommandSet` holds a view model's commands weakly so it can tell all of them to ask again.

### V12. An asynchronous command runs once

```mermaid
sequenceDiagram
    actor User
    participant Button as Button
    participant Cmd as AsyncCommand
    participant Work as the command's work
    User->>Button: click
    Button->>Cmd: Execute(parameter)
    Cmd->>Cmd: ExecuteAsync, IsRunning = true
    Cmd-->>Button: CanExecuteChanged, disabled
    User->>Button: click again
    Button-->>User: nothing, disabled
    Cmd->>Work: await
    alt the work throws
        Work-->>Cmd: exception
        Cmd->>Cmd: failed(exception), the delegate it was given, so the failure is not lost
    end
    Cmd->>Cmd: IsRunning = false
    Cmd-->>Button: CanExecuteChanged, enabled
```

## Windows

### Windows opened by the main window

```mermaid
classDiagram
    direction LR
    class MainWindow {
        -WatchSettings()
        -WatchTime()
        -WatchStandup()
        -WatchDayReport()
        -WatchArrange()
        -WatchInstructions()
        -WatchSetup()
        -WatchComposer()
    }
    MainWindow ..> SettingsWindow : SettingsViewModel.IsOpen
    MainWindow ..> TimeWindow : TimeViewModel.IsOpen
    MainWindow ..> StandupWindow : StandupViewModel.IsOpen
    MainWindow ..> DayReportWindow : DayReportViewModel.IsOpen
    MainWindow ..> ArrangeWindow : ArrangeViewModel.IsOpen
    MainWindow ..> InstructionsWindow : InstructionsViewModel.IsOpen
    MainWindow ..> SetupWindow : the shell
    MainWindow ..> NewWorkstreamWindow : NewWorkstreamViewModel.IsOpen
    MainWindow ..> AboutWindow : the shell
```

The long-lived windows each show a view model the shell already holds. The view model says it wants to be shown by
setting `IsOpen`; the main window's code-behind watches that property, creates the window once with the view model as
its data context, brings it forward if it is already open, and sets `IsOpen` back to false when the user closes it.

### Dialogs opened through delegates

```mermaid
classDiagram
    direction LR
    class ShellViewModel {
        +AskAnswer Func
        +ShowDutiesWindow Action
        +AskDuty Func
        +ShowRecordsWindow Action
        +ShowProposalWindow Action
        +ShowSpec Action
        +AskChecklist Func
        +AskProjectProperties Func
        +ConfirmFlaggedStart Func
        +AskText Func
        +ExplainRefusal Action
    }
    class FrameModule
    class DutiesModule
    class SessionsModule
    class LinksModule
    class ProjectView {
        +opens WaitsWindow itself
    }
    FrameModule ..> ShellViewModel : AskAnswer, ShowRecordsWindow, ShowProposalWindow, ShowSpec, AskProjectProperties, ConfirmFlaggedStart
    DutiesModule ..> ShellViewModel : ShowDutiesWindow, AskDuty, ConfirmDutyDelete
    SessionsModule ..> ShellViewModel : AskChecklist
    LinksModule ..> ReportWindow : the reports' Show
    FrameModule ..> AnswerQuestionWindow
    FrameModule ..> SpecWindow
    DutiesModule ..> DutiesWindow
    DutiesModule ..> DutyEditWindow
    SessionsModule ..> ChecklistWindow
    ProjectView ..> WaitsWindow
```

Most dialogs are asked for through a delegate property on the shell or on a child view model, which a composition
module sets to open a window owned by whichever window is active. The shell never sees a window type, and a test can
set the delegate to answer for the user. Plain dialogs such as `QuestionWindow` and `TextPromptWindow` take only their
text. The project view's own control opens the full list of waits. `SplashWindow` runs on a thread of its own so
start-up progress shows while the window's thread is busy.

### V13. A modeless window opens from a flag

```mermaid
sequenceDiagram
    actor User
    participant Shell as ShellViewModel
    participant VM as TimeViewModel
    participant Main as MainWindow code-behind
    participant Win as TimeWindow
    User->>VM: OpenCommand, Ctrl+J
    VM->>VM: Refresh(), IsOpen = true
    VM-->>Main: PropertyChanged(IsOpen)
    alt the window is already open
        Main->>Win: Activate()
    else
        Main->>Win: new TimeWindow, Owner main, DataContext VM
        Win->>VM: sets AskSavePath and SetClipboard
        Main->>Win: Show()
    end
    User->>Win: close
    Win-->>Main: Closed
    Main->>VM: IsOpen = false
```

### V14. A modal dialog opens through a delegate

```mermaid
sequenceDiagram
    actor User
    participant Shell as ShellViewModel
    participant Module as DutiesModule delegate
    participant Win as DutiesWindow
    participant VM as DutiesViewModel
    User->>Shell: OpenDutiesCommand
    Shell->>VM: new DutiesViewModel(actions, scope, shows, card)
    Shell->>Module: ShowDutiesWindow(VM)
    alt no module set the delegate
        Shell-->>User: nothing opens, as in a test
    else
        Module->>Win: new DutiesWindow(VM), Owner the active window
        Module->>Win: ShowDialog()
        User->>Win: works in the window, then closes it
        Win-->>Module: returns
    end
```

### V15. Escape clears the view's selection first

```mermaid
sequenceDiagram
    actor User
    participant Main as MainWindow
    participant Cmd as ClearSelectionCommand
    participant Shell as ShellViewModel
    participant Host as ProjectViewHost
    participant View as ProjectViewModel
    participant Board as BoardViewModel
    User->>Main: Escape
    Main->>Cmd: KeyBinding Escape, Execute
    Cmd->>Shell: clear selection
    Shell->>Host: ClearViewSelection(ProjectView)
    alt the project view has a selection
        Host->>View: ClearSelectionCommand, ProjectViewNavigation.Escape()
        Host-->>Shell: true, the board left alone
    else
        Host-->>Shell: false
        Shell->>Board: ClearSelection()
    end
```

## Themes

### V16. The theme changes

```mermaid
sequenceDiagram
    actor User
    participant Settings as SettingsViewModel
    participant Store as ISettingsStore
    participant Theme as ThemeApplier
    participant App as Application resources
    participant Win as Windows
    User->>Settings: Theme = System, Light or Dark
    Settings->>Store: Write, Theme saved
    Settings->>Theme: Apply(theme)
    Theme->>App: ThemeMode on the application and every open window
    Theme->>App: ApplyStateColours(resources, dark)
    alt Windows high contrast is on
        Theme->>App: StateColours.HighContrast.xaml, system colours
    else dark
        Theme->>App: StateColours.Dark.xaml
    else light
        Theme->>App: StateColours.Light.xaml
    end
    Win-->>Theme: UserPreferenceChanged, light, dark or contrast changed
    Theme->>App: the state-colour dictionary swapped again
```

The user's choice is `AppTheme` in `Model/Settings`; `ThemeApplier` in `App/Services` is the only code that touches
WPF's theme. Under a Windows contrast theme it always uses the high-contrast dictionary, whatever the user chose, and
the brush converters and the diagram style also give way to system colours, so no state is shown in a colour the
user's theme does not allow.
