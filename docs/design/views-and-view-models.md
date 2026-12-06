[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Views and view models

This page shows how the window is built: the main window and the shell view model behind it, the board, the project
view and the All projects kanban, the other windows, the commands, how the screens learn what the model holds, and
the themes.

## The code this page covers

| Folder | What is there today |
|---|---|
| `src/Theseus.ViewModels/Ports` | `IUiDispatcher`, the one port a view model uses to reach the window's thread. |
| `src/Theseus.ViewModels/Primitives` | The command types: `CommandBase`, `Command`, `AsyncCommand`, `ReasonedCommand`, `CommandSet`. |
| `src/Theseus.App/ViewModels` | Every view model, the shell and its partial files included, in namespace `Theseus.App.ViewModels`. |
| `src/Theseus.App` (root) | `App.xaml`, `MainWindow` and each secondary `*Window.xaml`. |
| `src/Theseus.App/Views` | The user controls: `ProjectView`, `ProjectTabStrip`, `KanbanView`. |
| `src/Theseus.App/Controls`, `Converters`, `Behaviors`, `Markdown`, `Text` | General WPF pieces. |
| `src/Theseus.App/Composition` | `TheseusComposition`, `StartupState` and one module per feature. |
| `src/Theseus.App/Services` | Desktop work the window needs: terminals, the MCP HTTP server, sampling, installing updates. |
| `src/Theseus.App/Platform` | `WpfUiDispatcher`, the busy cursor and the command timing log. |
| `src/Theseus.App/Themes` | The state colours for light, dark and high contrast, and shared styles. |

The `Theseus.ViewModels` project holds only the port and the command types. The view models themselves still live in
the App project, in `src/Theseus.App/ViewModels`, and their change-notification base, `ObservableObject`, is there too.
`App/Services` and `App/ViewModels` are folders the App keeps today besides its structural ones.

## The shell and what it holds

```mermaid
classDiagram
    direction LR
    class MainWindow {
        DataContext = ShellViewModel
    }
    class ShellViewModel {
        Board
        Sessions
        Drawer
        Settings
        Time
        NewWorkstream
        Chains
        Locks
        Usage
        Updates
        ProjectView
        AllProjectsView
        DayReport
        Refreshing
        Reconcile
    }
    class ObservableObject {
        <<abstract>>
        Set()
        Raise()
    }
    MainWindow --> ShellViewModel
    ShellViewModel --|> ObservableObject
    ShellViewModel *-- BoardViewModel : Board
    ShellViewModel *-- SessionsViewModel : Sessions
    ShellViewModel *-- DetailDrawerViewModel : Drawer
    ShellViewModel *-- SettingsViewModel : Settings
    ShellViewModel *-- TimeViewModel : Time
    ShellViewModel *-- NewWorkstreamViewModel : NewWorkstream
    ShellViewModel o-- ChainsViewModel : Chains
    ShellViewModel o-- LocksViewModel : Locks
    ShellViewModel o-- UsageViewModel : Usage
    ShellViewModel o-- UpdateViewModel : Updates
    ShellViewModel o-- ProjectViewModel : ProjectView
    ShellViewModel o-- KanbanViewModel : AllProjectsView
    ShellViewModel *-- RefreshRun : Refreshing
    ShellViewModel *-- Reconciliation : Reconcile
```

The main window's data context is one `ShellViewModel`. It owns the board, the sessions list, the card drawer, the
options, the Time window's model and the New workstream form. Some children are set after it is built, by the
composition modules: the chains and waits panel, the locks panel, usage, the update offer. The open project view and
the All projects kanban are swapped in and out as the user moves between tabs.

The shell is one class split over partial files, one per concern:

| Group | Partial files |
|---|---|
| The frame | `ShellViewModel.cs`, `.Frame` (refresh steps, account, usage, theme), `.Context` (what the toolbar and menus act on), `.Attention` (what is in front, for attended time) |
| The board | `.Board` (selection, search, snapshot), `.Workstreams` (card commands, Jira and pull request links), `.Kanban` (All projects) |
| Sessions and runs | `.Sessions` (start, stop, adopt), `.Stopping`, `.Endings` (ends the user did not ask for), `.Headless` (headless runs and their counts), `.Runs`, `.Worktrees`, `.ClearUp` (clearing up verifier cards) |
| Projects | `.Projects` (tabs, the open view, edits), `.Closing` (close, archive, reopen), `.Checks` (review and tests on each step) |
| Between cards | `.Links` (reports and hand-overs), `.Proposals`, `.Answers` (questions asked with ask_owner) |
| Other features | `.Locks`, `.Duties` (duties and the overnight queue), `.Time`, `.Standup` |

## The board

```mermaid
classDiagram
    direction LR
    class BoardViewModel {
        Rows
        StageHeaders
        Search
        Tags
        Reading()
        Regroup()
    }
    class BoardRowViewModel {
        Area
        Cells
    }
    class ColumnViewModel {
        Column
        Area
        Cards
        Projects
    }
    class IBoardCard {
        <<interface>>
    }
    class WorkstreamCardViewModel {
        Workstream
        Lifecycle
        IsLive
        StopReason
    }
    class ProjectCardViewModel {
        Name
        StateColumn
        MemberKeys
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

The board is a grid. Each row is an area, each cell a stage of work within that area, and each cell holds cards. A
card is either a workstream card or a project card; both answer to `IBoardCard`, so selection, search and dragging
treat them alike. The drawer shows the details of one card. The search and the tags are their own view models, so the
toolbar can bind to them directly.

## The main area: board, project tab or All projects

```mermaid
stateDiagram-v2
    [*] --> Board
    Board --> ProjectTab : open a project
    Board --> AllProjects : open All projects
    ProjectTab --> ProjectTab : switch to another project
    ProjectTab --> AllProjects : choose the All projects tab
    AllProjects --> ProjectTab : open a project row or card
    ProjectTab --> Board : close the view
    AllProjects --> Board : close the view
    state ProjectTab {
        [*] --> Flow
        Flow --> Objectives : group by objectives
        Objectives --> Flow : group by flow
    }
```

The main area shows one of three things. `IsProjectOpen` is true while a project's tab is shown, `IsAllProjectsOpen`
while the kanban is shown, and `IsProjectViewShown` while either is. While a project view is shown, `ProjectViewHost`
makes sure no board card stays shown, selected or startable, and Esc clears the view's selection before the board's. A
project view groups its pieces of work by flow (rounds) or by phases and objectives, and remembers which per project.

## The project view

```mermaid
classDiagram
    direction TB
    class ProjectViewModel {
        Name
        Overview
        Counts
        Waits
        Rounds
        Phases
        Properties
        Selection
        Grouping
    }
    ProjectViewModel *-- "many" RoundViewModel : flow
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

```mermaid
flowchart LR
    Shell["ShellViewModel.Projects"] -->|"ProjectViewSource,<br/>IProjectCommands, edits"| View["ProjectViewModel.Update"]
    View --> Redraw["ProjectViewRedraw<br/>notes the lists shown before"]
    View --> Builder["ProjectViewBuilder<br/>fills in place"]
    View --> Filter["ProjectViewFilter<br/>states, search, highlight"]
    View --> Navigation["ProjectViewNavigation<br/>selection and history"]
    View --> Folds["ProjectViewFolds"]
    View --> Pane["ProjectViewPane<br/>Properties docked or overlay"]
    Builder --> Position["ProjectViewPosition<br/>where the user is"]
    Filter --> Position
    Navigation --> Position
    Folds --> Position
    Shell --> Commands["ProjectViewCommands<br/>Focus, Start, Stop"]
    Shell --> Edits["ProjectViewEdits and<br/>ProjectViewFileEdits"]
    Host["ProjectViewHost"] --> Board["BoardViewModel"]
```

The first diagram is the tree the view draws. Each piece of work is a box (`PieceNodeViewModel`) with a chip per stage
and a list of actions. A box sits under a round when the view is grouped by flow, and under its phase and objective
when grouped by objectives. The Properties pane describes whatever is selected.

The second shows the helpers around it. On each refresh the shell hands the view a `ProjectViewSource`, the commands
it may use and the edits it may offer. The view then has `ProjectViewBuilder` fill it in place, so a box already
shown keeps its fold, selection and focus, and `ProjectViewRedraw` tells the window only of the lists that were
replaced. Where the user is in the view is held
by `ProjectViewPosition` and survives every refresh. The view's buttons reach the shell's own card commands through
`ProjectViewCommands`, and its edits to the project file through `ProjectViewEdits`.

## The All projects kanban

```mermaid
classDiagram
    direction LR
    class KanbanViewModel {
        Columns
        Rows
        KindFilters
        ShowsClosed
        TryUpdate(next)
        FitAll()
    }
    class KanbanRowViewModel {
        Source
        Cells
        ToggleCommand
        OpenCommand
    }
    class KanbanProjectSource {
        Name
        Title
        View
    }
    class KanbanCardViewModel {
        Box
        Column
        ProjectTitle
        Links
    }
    KanbanView ..> KanbanViewModel : drawn by data template
    KanbanViewModel *-- "many" KanbanColumnViewModel
    KanbanViewModel *-- "many" KanbanRowViewModel
    KanbanViewModel *-- "many" KanbanKindFilterViewModel
    KanbanRowViewModel --> KanbanProjectSource
    KanbanProjectSource --> ProjectViewModel : the project's own view
    KanbanRowViewModel *-- "many" KanbanCellViewModel
    KanbanCellViewModel --> KanbanColumnViewModel
    KanbanCellViewModel *-- "many" KanbanCardViewModel
    KanbanCardViewModel --> PieceNodeViewModel : Box
```

The kanban has a row per project and a column per pipeline stage. It builds no second model of a project: each row
holds that project's own `ProjectViewModel`, built the way an open project's is, and each card wraps one of its boxes.
The shell builds the kanban only while its tab is open, from what each refresh read of every project. A new kanban is
offered to the old one with `TryUpdate`, so it redraws in place when the shape has not changed. `KanbanView` is chosen
by an implicit data template in `Themes/KanbanTemplates.xaml`.

## How view models learn what the model holds

```mermaid
sequenceDiagram
    participant Store as Model store or watcher
    participant Module as Composition module
    participant Disp as Window's dispatcher
    participant Shell as ShellViewModel
    participant Rec as Reconciliation
    participant Pool as Thread pool
    participant VM as Child view models
    participant Snap as BoardSnapshotSource
    Store-->>Module: Changed event, on any thread
    Module->>Disp: BeginInvoke(RefreshInBackground)
    Disp->>Shell: RefreshInBackground()
    Shell->>Rec: RunInBackground()
    loop each step that is due
        Rec->>VM: Prepare() takes inputs, on the window's thread
        Rec->>Pool: run the reading, touching no view model
        Pool-->>Rec: apply action
        Rec->>VM: apply, on the window's thread
    end
    Rec->>Snap: snapshot step publishes the board as sessions see it
```

A refresh is a fixed list of named steps, each owned by one feature: board, lanes, sessions, lifecycles, projects,
snapshot, regroup, pull requests, adoption, stops, account, sweeps, drawer, duties and waiting. A reading step
(`ReadingStep`) takes its inputs on the window's thread, reads files on the thread pool, and applies the result back
on the window's thread. A plain step (`ReconcileStep`) runs in place; one marked as a projection only redraws what is
already read. A refresh asked for while one runs is merged into one more pass, never nested.

Stores and watchers in the model raise `Changed` events on whatever thread they are on. The composition modules turn
each into a background refresh on the window's dispatcher, or into a direct call such as updating the proposals list.
View models that need the window's thread themselves are given `IUiDispatcher`, which `WpfUiDispatcher` implements.
In the other direction, the snapshot step publishes a `BoardSnapshot` to `BoardSnapshotSource` in `Model/Domain`, so
the MCP server and other features read the board without touching a view model. When a session asks the board to
start or stop a card, `DispatchedWorkstreamControl` runs the call on the window's thread, as the user's own button
would.

## Commands

```mermaid
classDiagram
    direction LR
    class ICommand {
        <<interface>>
    }
    class CommandBase {
        <<abstract>>
        CanExecuteChanged
        RaiseCanExecuteChanged()
    }
    class Command {
        Execute(parameter)
    }
    class AsyncCommand {
        IsRunning
        ExecuteAsync(parameter)
    }
    class ReasonedCommand {
        WhyNot
    }
    class CommandSet {
        Track(command)
        RaiseAll()
    }
    ICommand <|.. CommandBase
    CommandBase <|-- Command
    CommandBase <|-- AsyncCommand
    CommandBase <|-- ReasonedCommand
    CommandSet o-- "many, weakly" CommandBase
    CommandBase ..> ObservableObject : re-asks when its owner changes
```

Every command asks again whether it can run when the view model that owns it reports a change, not on every key press,
and passes that news to the thread that made it. `AsyncCommand` cannot start twice while its work runs and reports a
failure instead of losing it. `ReasonedCommand` keeps a sentence saying why it cannot run, which a disabled button or
menu item shows. A `CommandSet` holds a view model's commands weakly, so it can tell all of them to ask again when
something they read changed without a notification, such as a selection on the rows.

## Secondary windows

```mermaid
flowchart LR
    subgraph CodeBehind["Opened by MainWindow's code-behind"]
        direction TB
        W1["SettingsWindow"] --> M1["SettingsViewModel"]
        W2["TimeWindow"] --> M2["TimeViewModel"]
        W3["StandupWindow"] --> M3["StandupViewModel"]
        W4["DayReportWindow"] --> M4["DayReportViewModel"]
        W5["ArrangeWindow"] --> M5["ArrangeViewModel"]
        W6["InstructionsWindow"] --> M6["InstructionsViewModel"]
        W7["NewWorkstreamWindow,<br/>SetupWindow, AboutWindow"] --> M7["ShellViewModel"]
    end
    subgraph Modules["Opened through a delegate set by a module"]
        direction TB
        D1["AnswerQuestionWindow"] --> N1["AnswerQuestionViewModel"]
        D2["ProposalWindow"] --> N2["ProposalWindowViewModel"]
        D3["SpecWindow"] --> N3["SpecWindowViewModel"]
        D4["RecordsWindow"] --> N4["RecordsViewModel"]
        D5["ReportWindow"] --> N5["ReportWindowViewModel"]
        D6["DutiesWindow, DutyEditWindow"] --> N6["DutiesViewModel,<br/>DutyEditViewModel"]
        D7["ChecklistWindow"] --> N7["ChecklistViewModel"]
        D8["ProjectPropertiesWindow"] --> N8["ProjectPropertiesViewModel"]
        D9["FirstRunWindow"] --> N9["FirstRunViewModel"]
        D10["QuestionWindow, TextPromptWindow,<br/>NewProjectWindow, AddObjectiveWindow,<br/>AddToProjectWindow, RunOutputWindow"] --> N10["text only, no view model"]
    end
    subgraph Others["Opened elsewhere"]
        direction TB
        V1["WaitsWindow, by ProjectView"] --> O1["WaitsViewModel"]
        V2["SplashWindow, by StartupSplash<br/>on its own thread"] --> O2["StartupProgress"]
    end
```

Windows are opened three ways. The main window's code-behind opens the long-lived ones, setting the data context to a
view model the shell already holds. The shell asks for most dialogs through delegates such as `AskAnswer`,
`ShowSpec` and `ConfirmProjectClose`, which the composition modules set to open a window owned by the active window;
so the shell never sees a window type. The project view opens the waits list itself. Plain dialogs such as
`QuestionWindow` take only their text, and `SplashWindow` runs on a thread of its own so start-up progress shows while
the window's thread is busy.

## Composition and start-up

```mermaid
flowchart TB
    App["App.xaml.cs"] --> Startup["StartupState"]
    App --> Comp["TheseusComposition"]
    Comp --> Modules["One module per feature:<br/>Frame, Board, Sessions, Links, Workstreams,<br/>Proposals, Guards, Settings, Machine, Locks,<br/>Projects, Duties, Time, Server, Runs, Updates"]
    Modules -->|Register| DI["ServiceCollection"]
    DI --> Build["BuildServiceProvider"]
    Build --> Migrate["Board migrates settings"]
    Migrate --> Shell["Frame builds the shell"]
    Shell --> Wire["Features wire their events,<br/>delegates and view models"]
    Wire --> Draw["First draw of the board"]
    Draw --> Watch["Watch the session registry,<br/>locks, projects, duties, time"]
    Watch --> Serve["Server starts the MCP endpoint"]
    Serve --> Show["Frame shows MainWindow"]
    Services["App/Services: LaunchCoordinator,<br/>TerminalWindows, McpHttpServer,<br/>AttentionSampler, UpdateInstaller, ..."] -.used by.-> Wire
```

`App` creates one `StartupState` and one `TheseusComposition`. Each feature's module registers how its objects are
built, then `Start` wires them in a fixed order: a store opens only after the start-up snapshot, and the board is
built only after the migration that may rewrite its settings. The composition folder is the only place that sees
Infrastructure. `App/Services` holds the desktop pieces the modules hand to the shell: opening terminal tabs, finding
and arranging terminal windows, the MCP server over HTTP, sampling what is in front for attended time, reading
standup records, and handing an update to the installer.

## Themes

```mermaid
flowchart LR
    Choice["AppTheme<br/>System, Light, Dark"] -->|chosen in Options| SettingsVM["SettingsViewModel<br/>or ShellViewModel.Frame"]
    SettingsVM --> Applier["ThemeApplier.Apply"]
    Applier --> Mode["WPF ThemeMode on the app<br/>and every open window"]
    Applier --> States{"High contrast on?"}
    States -->|yes| HC["StateColours.HighContrast.xaml<br/>system colours"]
    States -->|no, dark| Dark["StateColours.Dark.xaml"]
    States -->|no, light| Light["StateColours.Light.xaml"]
    Windows["Windows preference or<br/>contrast change"] --> Applier
    HC --> Converters["Converters give way to<br/>system colours under contrast"]
```

The user picks System, Light or Dark in Options; the value is `AppTheme` in `Model/Settings`. `ThemeApplier` sets WPF's
theme mode on the application and every window, then merges in the matching state-colour dictionary. Under a Windows
contrast theme it always uses the high-contrast dictionary, whose brushes come from the system colours, whatever the
user chose. It listens for Windows changing its light, dark or contrast setting and swaps the dictionary again. The
brush converters and the diagram style also check for a contrast theme, so no state is shown in a colour the user's
theme does not allow.
