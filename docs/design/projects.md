[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Projects

A project is a folder with a `project.md` in it. The file holds the plan: phases, objectives, their criteria and the
workstreams that serve each one. Theseus reads the file, adds what the board knows, and shows the result as the project
view. Sessions change the file's structured lines through Theseus's project tools; the user changes them from the view.

## Code folders

The Projects feature is spread over more folders than the feature list suggests. This page covers all of them.

| Folder | What is there |
|---|---|
| `src/Theseus.Model/Projects` | `Project` and `ProjectSet`, the aggregate and the set of every readable project |
| `src/Theseus.Model/Projects/File` | the file's model, its reader, its editor, the repository and folder-watch interfaces, background reads |
| `src/Theseus.Model/Projects/Pieces` | pieces of work, stage nodes, pipelines, the piece tree, rollups, the piece event log |
| `src/Theseus.Model/Projects/Gates` | spec gates, acceptances and their stores, report gates, things sent back, telling sessions |
| `src/Theseus.Model/Projects/Checks` | review and tests passes on a coding step, verifier cards |
| `src/Theseus.Model/Projects/Lifecycle` | the project overview and its waits, start requests, start, stop and close, membership |
| `src/Theseus.Model/Projects/UseCases` | accepting a finished report, ticking delivered criteria, starting and stopping a project, step checks |
| `src/Theseus.Model/Projects/OverviewReports` | the overview report, in Markdown and PDF |
| `src/Theseus.Model/Projects/Holdouts` | which cards may write to a holdout folder |
| `src/Theseus.Model/Kanban` | the columns and filter of the All projects view |
| `src/Theseus.Model/Mcp/ProjectTools.cs` | the MCP tools sessions use to write the file's structured lines |
| `src/Theseus.Infrastructure/Persistence/Projects` | the file repository, the folder watcher, a workstream's records folder, the overview's file access |
| `src/Theseus.Infrastructure/Platform/Edge` | drawing diagrams and printing PDF with headless Edge |
| `src/Theseus.App/ViewModels` | `ShellViewModel.Projects.cs`, `Project*`, `Phase*`, `Objective*`, `Round*`, `Piece*`, `Stage*`, `Kanban*`, `ReportDesk`, `OverviewDesk`, `Spec*` and `Report*` view models |
| `src/Theseus.App/Views` | `ProjectView`, `ProjectTabStrip`, `KanbanView` |
| `src/Theseus.App/Composition` | `ProjectsModule`; the overview report is wired in `LinksModule`, the project tools in `ServerModule`, diagram drawing in `FrameModule` |

The view models still sit in the App project, in one flat `App/ViewModels` folder, not in `Theseus.ViewModels`. The
small stores for spec acceptances, reported acceptances and stage reports live in `Model/Projects` and use the JSON
document store in `Model/Persistence`; the shell creates them in `App/ViewModels/ShellStores.cs`.

## The project file

```mermaid
classDiagram
    class ProjectFileReading {
        +string Name
        +ProjectReadingStatus Status
        +ProjectFile File
        +string Folder
        +string Text
        +bool IsReadable
    }
    class ProjectReadingStatus {
        <<enumeration>>
        Readable
        Pinned
        Unreadable
    }
    class ProjectFile {
        +string Name
        +string Title
        +string Kit
        +string PrimaryBranch
        +Rounds
        +Objectives
        +CurrentPhase
    }
    class ProjectPhase {
        +int Number
        +string Name
        +string ExitGate
        +PlanState State
    }
    class ProjectObjective {
        +string Number
        +string Title
        +int Round
        +PlanState State
        +bool IsDone
    }
    class ProjectCriterion {
        +string Text
        +bool IsTicked
        +string Evidence
        +CriterionWaiting Waiting
    }
    class ProjectWorkstreamRow {
        +string Workstream
        +string Slug
        +string Branch
        +string Repos
        +string What
    }
    class ProjectRound {
        +int Number
        +string Name
        +DateOnly Began
        +string Why
        +string By
    }
    class PipelineKind {
        <<enumeration>>
        Feature
        Bug
        Freeform
    }
    class PlanState {
        Done
        Under way
        Next
        Later
    }
    ProjectFileReading --> ProjectReadingStatus
    ProjectFileReading --> "0..1" ProjectFile
    ProjectFile *-- "many" ProjectPhase
    ProjectFile *-- "many" ProjectRound : rounds table
    ProjectPhase *-- "many" ProjectObjective
    ProjectObjective *-- "many" ProjectCriterion
    ProjectObjective *-- "many" ProjectWorkstreamRow
    ProjectObjective --> "many" PipelineKind
    ProjectPhase --> PlanState
    ProjectObjective --> PlanState
```

A reading is what came out of one `project.md`: readable with a `ProjectFile`, or unreadable with a reason. A file has
phases, and each phase has objectives. An objective has criteria to tick, the pipelines it uses, and a table of the
workstreams that serve it. An objective is done when it has criteria and every one is ticked; a written state such as
"(Done)" on its heading takes precedence. A criterion can carry its evidence and a note of what it waits on. A phase's exit
gate is plain text: Theseus shows it on the phase heading and in the overview, and checks nothing against it. Rounds
come from the file's rounds table; a file with none has one implicit first round.

## Reading and writing the file

```mermaid
sequenceDiagram
    participant Disk as project folder
    participant Watch as ProjectFolderWatcher
    participant Reads as BackgroundProjectReads
    participant Repo as ProjectFileRepository
    participant Reader as ProjectFileReader
    participant Shell as ShellViewModel
    participant Tools as ProjectTools
    Disk->>Watch: a file changes
    Watch->>Reads: Changed(projects), after a quiet spell
    Reads->>Reads: MarkStale(change), Request(folder)
    Reads->>Repo: ReadAll(folder), on a worker thread
    Repo->>Reader: Read(name, text)
    Reader-->>Repo: ProjectFileReading
    Repo-->>Reads: readings, with each workstream's records
    Reads->>Shell: Changed, posted to the UI thread
    Note over Tools,Shell: a session calls tick_criterion or another project tool
    Tools->>Shell: WriteProjectFile(project, edit), through the dispatcher
    Shell->>Repo: Apply(reading, edit)
    Repo->>Disk: re-read, compare with the text read, write atomically
    Repo-->>Shell: text written, or ProjectEditRefusedException
    Shell->>Reads: Replace(reading of the written text)
```

The folder watcher waits for half a second of quiet, and at most one and a half seconds, before it says which projects
changed. Reads then run off the UI thread and land on it. Every write, from the user or from a session, goes through one
path on the UI thread: the shell's `WriteProjectFile`. The edit itself is a text function from `ProjectFileEditor`, such
as `SetCriterion`, `AddRow` or `AddRound`. The repository refuses the write when the file changed since it was read, so
a session's hand edit is never overwritten. After a write the shell replaces the reading at once, so it does not wait
for the watcher.

## The Project aggregate

```mermaid
classDiagram
    class ProjectSet {
        +All
        +Places
        +Clashes
        +Named(name) Project
    }
    class Project {
        +ProjectFileReading Reading
        +string Name
        +ProjectFile File
        +Pieces
        +Members
        +OpenPieces
        +WorkedPieces
        +Others
        +Clashes
        +Overview(facts) ProjectOverview
        +GateOf(slug) OwnerGate
        +Owns(cardKey) bool
    }
    class ProjectBoardFacts {
        +Acceptances
        +Reported
        +Cards
        +Links
        +StageReports Reports
    }
    class CardPlaces {
        +ProjectMembers Members
        +ProjectOf(card) string
    }
    class ProjectClash {
        +string CardKey
        +Projects
    }
    class ProjectOverview {
        +string Sentence
        +Phases
        +Waits
        +Held
        +Underway
    }
    class WaitItem {
        +WaitKind Kind
        +string Text
        +string CardKey
    }
    class OwnerGate {
        +string Gate
        +string Version
        +GateState Status
        +bool IsPassed
    }
    class PieceOfWork
    ProjectSet *-- "many" Project
    ProjectSet *-- CardPlaces
    Project --> ProjectBoardFacts : reads once
    Project --> CardPlaces
    Project *-- "many" PieceOfWork
    Project --> "many" ProjectClash
    Project ..> ProjectOverview : builds
    Project ..> OwnerGate : works out
    ProjectOverview *-- "many" WaitItem
```

`Project` joins one readable file with what the board knows: cards, links, spec acceptances, reported acceptances and
what sessions said about their stages. It builds its pieces of work once, on construction. `ProjectSet` builds every
readable project and `CardPlaces`, which knows which project each card belongs to. A card that two projects both name is
a clash, and it becomes a wait asking the user to keep it in one. `Overview` gathers everything that waits for the user
into `WaitItem`s, each of one `WaitKind`, such as accepting a spec or confirming a report.

## Pieces of work and stage nodes

```mermaid
classDiagram
    class PieceOfWork {
        +string Name
        +string CardKey
        +string ObjectiveNumber
        +PipelineKind Pipeline
        +PieceKind Kind
        +int Round
        +bool IsCurrentPiece
        +PieceStatus Status
    }
    class PieceCard {
        +string Key
        +string Title
        +SessionLifecycle Lifecycle
        +WorkstreamRole Role
        +bool IsBlocked
    }
    class StageNode {
        <<abstract>>
        +PipelineStage Stage
        +string Name
        +StageNodeState State
        +string Reason
        +string RecordFile
        +bool IsSessionState
    }
    class WorkStageNode
    class FreeformStageNode
    class SpecStageNode {
        +bool AwaitsAcceptance
        +bool IsChangedSinceAccepted
    }
    class VerifyStageNode {
        +Verifiers
    }
    class RecordStageNode
    class PieceStatus {
        +StageNodeState State
        +string Text
        +string WhoActs
        +bool WaitsForYou
    }
    class PieceTree {
        +Roots
        +Rounds
        +ThenWorkedOn
    }
    class PieceNode {
        +PieceOfWork Piece
        +Children
    }
    class PieceRound {
        +ProjectRound Round
        +Roots
    }
    StageNode <|-- WorkStageNode
    WorkStageNode <|-- FreeformStageNode
    StageNode <|-- SpecStageNode
    StageNode <|-- VerifyStageNode
    StageNode <|-- RecordStageNode
    PieceOfWork *-- "many" StageNode : in pipeline order
    PieceOfWork --> "0..1" PieceCard
    PieceOfWork ..> PieceStatus
    PieceTree *-- "many" PieceNode
    PieceTree *-- "many" PieceRound
    PieceNode --> PieceOfWork
    PieceNode --> "many" PieceNode : children
```

A piece of work is one workstream row of the file: one card working one objective. Its stages are stage nodes, one per
stage of its pipeline. The kind of node says what the stage does: the spec stage waits on the user's acceptance, the
verify stage on review and tests, the implement stage is the work itself, and the rest are stages with a record file.
`PieceStatus` sums a piece up in one state and says who acts next. `PieceTree` arranges pieces as the view shows them:
a piece handed on to another card sits beneath it, and pieces are grouped by round.

## Pipelines, and how a stage's state is worked out

An objective names its pipelines. A feature passes through seven stages; a bug skips the plan, and its spec is a rule
written in `fix.md`. A freeform piece has one stage, Work. `StageCalculator` knows each pipeline's stages and the record
file each stage writes in the piece's records folder, `work/<slug>`. A stage counts as reached when its record file is
there. A session may say a stage was skipped; that is kept in the stage report book, with its reason.

```mermaid
flowchart TD
    A[Stage of a piece] --> B{Record file written?}
    B -- no --> T[To do]
    B -- yes --> D[Done]
    A --> S{Spec stage?}
    S -- gate waiting or changed --> WY[Waiting on you]
    S -- gate passed --> D
    A --> V{Verify stage?}
    V -- gate passed --> D
    V -- checks gave up --> ST[Stuck]
    V -- checks under way --> CH[Checking]
    V -- evidence failed --> ST
    D --> L{Card working this piece now?}
    T --> L
    L -- session said now_at this stage --> BU[Busy]
    L -- session needs an answer --> WY2[Waiting on you, on the next stage to do]
    L -- card blocked --> ST2[Stuck, on the next stage to do]
```

Each stage starts from the records on disk. The spec stage takes its state from the spec gate, and the verify stage from
the review and tests passes and the evidence block. Then the card's live session is laid over the piece it works now. A
working session is shown Busy only on the stage it named with `now_at`; with no such report the records stand. A
session that needs the user, or a blocked card, marks the next stage still to do. Other states come from elsewhere:
handed on, not needed, done with no record, records elsewhere, and not in the project.

## The spec gate

```mermaid
stateDiagram-v2
    [*] --> NotReached : no spec written
    NotReached --> Waiting : spec.md or fix.md written
    Waiting --> ReportedWaitingForConfirmation : session reports the user accepted it in the terminal
    ReportedWaitingForConfirmation --> Passed : the user confirms on the board
    Waiting --> Passed : the user accepts this version
    Passed --> ChangedSinceAccepted : the spec text changes
    ChangedSinceAccepted --> Passed : the user accepts the new version
    ChangedSinceAccepted --> ReportedWaitingForConfirmation : session reports the new version accepted
```

The gate belongs to the user. An acceptance records the project, the piece, a hash of the spec text and when. The gate
has passed only while the spec on disk still has the hash that was accepted, so any edit reopens it. A session can only
report that the user accepted in its terminal; the board then asks the user to confirm. On acceptance the shell stores
the `SpecAcceptance`, removes the reported one, logs a piece event, and tells the card to carry on to its plan: with its
next turn if its session is running, or by starting it. The user can also send a spec back with a reason, which the card
is told.

## Reports and acceptance

```mermaid
sequenceDiagram
    participant Session
    participant Links as Links feature
    participant Desk as ReportDesk
    participant Gate as ReportGate
    participant User
    participant Accept as AcceptFinishedReport
    participant Ticks as TickDeliveredCriteria
    participant Shell as ShellViewModel
    Session->>Links: report_back(document, summary)
    Links->>Desk: the link shows Reported
    Desk->>Gate: Of(link, objective, links, isCodingStep, checksConverged)
    alt between two steps of an objective
        Gate-->>Desk: Theseus, or AfterChecks
        Desk->>Links: accept when its diagrams draw and, for a coding step, its checks agree
    else the objective's finished report
        Gate-->>Desk: Owner
        User->>Desk: Accept, in the Report window
        Desk->>Links: Confirm(link)
    end
    Links->>Desk: Confirmed(link)
    Desk->>Accept: Accepted(project, objective, report, text, day)
    Accept->>Ticks: tick what the Delivers line names
    Ticks->>Shell: WriteProjectFile: tick each criterion, report as evidence
    Accept->>Shell: WriteProjectFile: mark the objective Done if all are ticked
    Accept-->>Desk: FinishedReportOutcome
```

A session files its report through a report-back link. `ReportGate` decides who accepts it. A report between two steps
of one objective is accepted by Theseus; for a coding step, only once its review and tests have converged. The
objective's last report is the user's to accept. Its first line names what it delivered, as `Delivers:` followed by
criteria numbers. Accepting it ticks exactly those criteria, each with the report as its evidence. A criterion already
ticked keeps its own evidence, and a number the file does not have is reported, never guessed. The objective is marked
Done only when every criterion is ticked.

## The project view

```mermaid
classDiagram
    class ProjectViewModel {
        +ProjectOverview Overview
        +Waits
        +Counts
        +Tabs
        +Phases
        +Rounds
        +Filter
        +bool IsGroupedByObjectives
        +bool IsGroupedByFlow
    }
    class ProjectViewBuilder
    class ProjectViewSource {
        +ProjectFileReading Reading
        +Pieces
        +ProjectOverview Overview
    }
    class ProjectTabViewModel {
        +string Name
        +string Title
        +bool IsOpen
    }
    class PhaseHeadingViewModel {
        +PhaseGroup Group
        +Rollup Rollup
        +string ExitGate
    }
    class ObjectiveHeadingViewModel {
        +ProjectObjective Objective
        +Rollup Rollup
        +Criteria
    }
    class RoundViewModel {
        +ProjectRound Round
        +StageNodeState State
    }
    class RoundWorkGroupViewModel
    class PieceNodeViewModel {
        +PieceNode Node
        +PieceStatus Status
        +Actions
    }
    class StageNodeViewModel {
        +StageNode Node
        +MenuItems
    }
    class CriterionViewModel {
        +string Text
        +bool IsTicked
    }
    ProjectViewBuilder ..> ProjectViewModel : fills and keeps
    ProjectViewBuilder --> ProjectViewSource
    ProjectViewModel *-- "many" ProjectTabViewModel
    ProjectViewModel *-- "many" PhaseHeadingViewModel : grouped by objectives
    ProjectViewModel *-- "many" RoundViewModel : grouped by flow
    PhaseHeadingViewModel *-- "many" ObjectiveHeadingViewModel
    ObjectiveHeadingViewModel *-- "many" CriterionViewModel
    ObjectiveHeadingViewModel *-- "many" PieceNodeViewModel
    RoundViewModel *-- "many" RoundWorkGroupViewModel
    RoundWorkGroupViewModel *-- "many" PieceNodeViewModel
    PieceNodeViewModel *-- "many" StageNodeViewModel
    PieceNodeViewModel *-- "many" PieceNodeViewModel : children
```

The view shows one project at a time, chosen from a strip of tabs. Its top shows the overview sentence, the phase strip,
counts by state and what waits for the user. The body is grouped one of two ways. By objectives, it nests phases,
objectives with their criteria, and the pieces serving each. By flow, it shows rounds, and in each round the pieces
grouped by objective. Each piece is a row of stage boxes, and each box offers the actions that fit its state, such as
accepting a spec. `ProjectViewBuilder` keeps the existing view models when it rebuilds, so folds and selection survive a
refresh. Phase and objective headings carry a `Rollup` from the model: the written state, whether anything waits for
the user, and who is working.

## The All projects view

```mermaid
classDiagram
    class KanbanViewModel {
        +KindFilters
        +Columns
        +Rows
    }
    class KanbanColumnViewModel {
        +KanbanColumn Column
    }
    class KanbanRowViewModel {
        +KanbanProjectSource Source
        +Cells
    }
    class KanbanProjectSource {
        +string Name
        +string Title
        +ProjectViewModel View
    }
    class KanbanCellViewModel {
        +KanbanColumnViewModel Column
        +Cards
    }
    class KanbanCardViewModel {
        +PieceNodeViewModel Box
        +KanbanColumn Column
    }
    class KanbanColumn {
        <<enumeration>>
        Research
        Spec
        Plan
        Build
        Verify
        Review
        Lessons
        Done
    }
    class KanbanPlacement {
        +ColumnOf(piece) KanbanColumn
    }
    class KanbanFilter {
        +bool RunningOnly
        +Kinds
    }
    KanbanViewModel *-- "many" KanbanColumnViewModel
    KanbanViewModel *-- "many" KanbanRowViewModel : one per project
    KanbanViewModel --> KanbanFilter
    KanbanRowViewModel --> KanbanProjectSource
    KanbanRowViewModel *-- "many" KanbanCellViewModel
    KanbanCellViewModel *-- "many" KanbanCardViewModel
    KanbanCardViewModel --> PieceNodeViewModel
    KanbanColumnViewModel --> KanbanColumn
    KanbanPlacement ..> KanbanColumn
```

The All projects view is a kanban: one row per project, one column per stage. Each card is a piece of work, and it
reuses the piece's view model from that project's view, so its actions are the same. `KanbanPlacement` in the model
puts a piece in the column of its current stage; the implement stage shows as Build and the compound stage as Lessons.
The filter can show only running pieces, or only some kinds. The model part sits in `Model/Kanban`, apart from
`Model/Projects`.

## The overview report

```mermaid
sequenceDiagram
    actor User
    participant Desk as OverviewDesk
    participant Report as OverviewReport
    participant Records as OverviewRecordFiles
    participant Window as ReportWindowViewModel
    participant Pdf as OverviewPdf
    participant Draw as KeptDiagramDrawing
    participant Print as EdgePdfPrinting
    User->>Desk: Overview report, on a project
    Desk->>Report: Make(request), off the UI thread
    Report->>Records: read project.md, notes, specs, reports, plans
    Report->>Report: plan sections, record sections, diagrams collected
    Report->>Records: write overview/OVERVIEW.md
    Report-->>Desk: OverviewMade(path, markdown)
    Desk->>Window: show it, with nothing to accept
    User->>Window: Save as PDF
    Window->>Pdf: SaveAsync(made, title)
    Pdf->>Draw: draw each Mermaid diagram as a vector
    Pdf->>Print: PrintAsync(html, OVERVIEW.pdf)
```

The overview report is for a reader new to the project. It is made fresh each time from the file, the board and the
project's records, so it matches them at that moment. It quotes the file's own sections, lays out phases and objectives
with their criteria, ticks and reports, and collects every diagram in the project's documents, each once and never
shortened. Prose that code cannot write, such as how the project fits in, comes from `overview/notes.md`, which a
session writes from a brief; the notes keep a snapshot so the report can say what has moved since. A project home with
no git remote is marked confidential. The PDF is printed offline by headless Edge; a diagram that does not draw shows
its code and why.
