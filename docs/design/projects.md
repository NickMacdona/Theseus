[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Projects

A project is a folder with a `project.md` in it. The file holds the plan: phases, objectives, their criteria and the
workstreams that serve each one. Theseus reads the file, adds what the board knows, and shows the result as the project
view. Sessions change the file's structured lines through Theseus's project tools; the user changes them from the view.

The goal is that a plan written as text drives real work: each workstream row of the file is a piece of work done by
one card, which moves through the stages of its pipeline; the user keeps the gates that matter (accepting a spec,
accepting the finished report); Theseus keeps the rest (checks on each coding step, accepting reports between steps,
telling and starting the right card). Everything the user must decide gathers in one place, the project's Waits for
you.

## Where it sits in the layers

```mermaid
flowchart TD
    subgraph App["Theseus.App"]
        Views["ProjectView, ProjectTabStrip, KanbanView"]
        VMs["App/ViewModels<br/>ShellViewModel.Projects, ProjectViewModel,<br/>ReportDesk, OverviewDesk, SpecWindowViewModel"]
        Comp["ProjectsModule, ServerModule, LinksModule"]
        Svc["StepChecks, BoardCheckCards"]
    end
    subgraph Model["Theseus.Model/Projects"]
        File["File: ProjectFile, reader, editor, ports"]
        Agg["Project, ProjectSet"]
        Changes["Changes: ProjectDecision, ProjectRefusal,<br/>CriterionTick, ObjectiveAddition, ..."]
        Pieces["Pieces: PieceOfWork, StageNode, PieceTree"]
        Gates["Gates: SpecGates, ReportGate, stores"]
        Life["Lifecycle: overview, waits, start requests"]
        Uses["UseCases: AcceptFinishedReport,<br/>ProjectRun, StepCheckStart, StepCheckEnd"]
        Checks["Checks: CheckHistory, StepCheckRecords"]
    end
    Mcp["Model/Mcp: ProjectTools, CheckTools"]
    Kanban["Model/Kanban"]
    Infra["Theseus.Infrastructure<br/>ProjectFileRepository, ProjectFolderWatcher,<br/>OverviewRecordFiles, Edge"]
    Views --> VMs
    VMs --> Agg
    VMs --> Uses
    Svc --> Uses
    Mcp --> Agg
    Mcp --> File
    Mcp --> Checks
    Agg --> Changes
    Agg --> Pieces
    Agg --> Gates
    Agg --> Life
    Pieces --> File
    Uses --> File
    Kanban --> Pieces
    Infra -.->|implements ports of| File
    Comp --> Infra
```

The model owns the plan: reading and editing the text, working out each piece's stages and gates, and the use cases
that change several things at once. Infrastructure reads and writes the files behind two ports. The App's view models
build the view from the model and run the sequences that need the board (telling a card, starting one, asking the
user). Sessions reach the same model through the MCP tools in `Model/Mcp`, whose writes run on the UI thread.

## Scenarios

| Scenario | What it shows |
|---|---|
| [A change on disk reaches the board](#a-change-on-disk-reaches-the-board) | the folder watcher, background reads, the view rebuilt |
| [The user edits the plan from the view](#the-user-edits-the-plan-from-the-view) | one write path, refused when the file changed |
| [A session ticks a criterion](#a-session-ticks-a-criterion) | a project tool's write, run on the UI thread |
| [A session says which stage it is at](#a-session-says-which-stage-it-is-at) | `now_at`, a skip, and a refused skip |
| [A project file does not read](#a-project-file-does-not-read) | the dimmed card, and an updater card to fix it |
| [Creating a project](#creating-a-project) | the folder, the file, and a lead card started |
| [Starting and stopping a project](#starting-and-stopping-a-project) | the start plan, and the cards it skips |
| [Closing a project and reopening it](#closing-a-project-and-reopening-it) | cards stopped, duties paused, archived cards restored |
| [Accepting a spec on the board](#accepting-a-spec-on-the-board) | the owner's gate passed, the card told or started |
| [A session reports the spec accepted in its tab](#a-session-reports-the-spec-accepted-in-its-tab) | reported, then confirmed on the board |
| [Sending a spec back](#sending-a-spec-back) | the card told why |
| [Checking a coding step](#checking-a-coding-step) | review and tests cards, passes, and giving up |
| [A report between steps is accepted by Theseus](#a-report-between-steps-is-accepted-by-theseus) | after checks converge and diagrams draw |
| [Accepting the finished report](#accepting-the-finished-report) | delivered criteria ticked, the objective marked Done |
| [Sending a report back](#sending-a-report-back) | the link reopened and the card told |
| [A session asks to start a paused card](#a-session-asks-to-start-a-paused-card) | the user allows, refuses, or the request lapses |
| [A card is named by two projects](#a-card-is-named-by-two-projects) | the clash and keeping it in one |
| [Making the overview report](#making-the-overview-report) | Markdown, then a PDF printed offline |

## Code folders

| Folder | What is there |
|---|---|
| `src/Theseus.Model/Projects` | `Project` and `ProjectSet`, the aggregate and the set of every readable project |
| `src/Theseus.Model/Projects/File` | the file's model, its reader, its editor, the repository and folder-watch ports, background reads |
| `src/Theseus.Model/Projects/Pieces` | pieces of work, stage nodes, pipelines, the piece tree, rollups, the piece event log |
| `src/Theseus.Model/Projects/Gates` | spec gates, acceptances and their stores, report gates, things sent back, telling sessions |
| `src/Theseus.Model/Projects/Checks` | review and tests passes on a coding step, verifier cards |
| `src/Theseus.Model/Projects/Lifecycle` | the project overview and its waits, start requests, start, stop and close |
| `src/Theseus.Model/Projects/Changes` | the changes a project makes to itself, what it decided about each, and its typed refusals in words |
| `src/Theseus.Model/Projects/UseCases` | accepting a finished report, ticking delivered criteria, starting and stopping a project, step checks |
| `src/Theseus.Model/Projects/OverviewReports` | the overview report, in Markdown and PDF |
| `src/Theseus.Model/Projects/Holdouts` | which cards may write to a holdout folder |
| `src/Theseus.Model/Duties/UseCases/ProjectClosing.cs` | closing and reopening a project, which pauses and resumes its duties |
| `src/Theseus.Model/Kanban` | the columns and filter of the All projects view |
| `src/Theseus.Model/Mcp/ProjectTools.cs`, `CheckTools.cs` | the MCP tools sessions use to write the file's structured lines and record checks |
| `src/Theseus.Infrastructure/Persistence/Projects` | the file repository, the folder watcher, a workstream's records folder, the overview's file access |
| `src/Theseus.Infrastructure/Platform/Edge` | drawing diagrams and printing PDF with headless Edge |
| `src/Theseus.App/ViewModels` | `ShellViewModel.Projects.cs`, `Project*`, `Phase*`, `Objective*`, `Round*`, `Piece*`, `Stage*`, `Kanban*`, `ReportDesk`, `OverviewDesk`, `Spec*` and `Report*` view models |
| `src/Theseus.App/Services` | `StepChecks`, which runs the checks of a coding step off the UI thread |
| `src/Theseus.App/Views` | `ProjectView`, `ProjectTabStrip`, `KanbanView` |
| `src/Theseus.App/Composition` | `ProjectsModule`; the overview report is wired in `LinksModule`, the project tools in `ServerModule`, diagram drawing in `FrameModule` |

The view models sit in the App project's flat `App/ViewModels` folder, not in `Theseus.ViewModels`. The small stores for
spec acceptances, reported acceptances and sent-back work live in `Model/Projects/Gates` and use the guarded file in
`Model/Persistence`; the shell creates them in `App/ViewModels/ShellStores.cs`.

## The object model

### The project file

```mermaid
classDiagram
    class ProjectFileReading {
        +string Name
        +ProjectReadingStatus Status
        +ProjectFile File
        +string Folder
        +string Text
        +Artefacts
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
        +Workstreams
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
        +Pipelines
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
    }
    class PipelineKind {
        <<enumeration>>
        Feature
        Bug
        Freeform
    }
    ProjectFileReading --> ProjectReadingStatus
    ProjectFileReading --> "0..1" ProjectFile
    ProjectFile *-- "many" ProjectPhase
    ProjectFile *-- "many" ProjectRound : rounds table
    ProjectPhase *-- "many" ProjectObjective
    ProjectObjective *-- "many" ProjectCriterion
    ProjectObjective *-- "many" ProjectWorkstreamRow
    ProjectObjective --> "many" PipelineKind
```

A reading is what came out of one `project.md`: readable with a `ProjectFile`, pinned to an older method kit and not
read further, or unreadable with a reason. A file has phases, and each phase has objectives. An objective has criteria
to tick, the pipelines it uses, and a table of the workstreams that serve it. An objective is done when it has criteria
and every one is ticked; a written state such as "(Done)" on its heading takes precedence. A criterion can carry its
evidence and a note of what it waits on. A phase's exit gate is plain text, shown and not checked. Rounds come from the
file's rounds table; a file with none has one implicit first round. A reading also carries each workstream's
artefacts, the record files found in its records folder.

### Reading and writing the file

```mermaid
classDiagram
    class IProjectRepository {
        <<interface>>
        +ReadAll(projectsFolder) readings
        +Read(projectsFolder, name) ProjectFileReading
        +IsCurrent(reading) bool
        +Apply(reading, edit) string
    }
    class IProjectFolderEvents {
        <<interface>>
        +event Changed
        +Watch(folder) ProjectFolderWatch
    }
    class ProjectFileRepository
    class ProjectFolderWatcher {
        quiet 500 ms, longest 1.5 s
    }
    class BackgroundProjectReads {
        +Current readings
        +Members
        +History
        +MarkStale(change)
        +Request(folder)
        +Replace(reading)
        +event Changed
    }
    class ProjectFileReader {
        +Read(name, text) ProjectFileReading
    }
    class ProjectFileEditor {
        +SetCriterion(...) string
        +SetCriterionNote(...) string
        +AddRow(...) string
        +AddRound(...) string
    }
    class ProjectEditRefusedException
    IProjectRepository <|.. ProjectFileRepository
    IProjectFolderEvents <|.. ProjectFolderWatcher
    BackgroundProjectReads --> IProjectRepository
    BackgroundProjectReads --> IProjectFolderEvents
    ProjectFileRepository ..> ProjectFileReader
    ProjectFileRepository ..> ProjectEditRefusedException : throws when the file changed
    ProjectFileEditor ..> ProjectFileReader : edits by line
```

Every edit is a function from the file's text to new text, built by `ProjectFileEditor`. The repository applies it only
if the file on disk still has the exact text that was read, and writes atomically; otherwise it throws
`ProjectEditRefusedException`, so a session's hand edit is never overwritten. `BackgroundProjectReads` keeps the
current readings and which cards each project names, reads off the UI thread, and remembers members while a file is
broken so its cards do not fall out of their project.

### The Project aggregate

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
        +ProjectFile File
        +Pieces
        +Members
        +OpenPieces
        +WorkedPieces
        +Clashes
        +Overview(facts) ProjectOverview
        +GateOf(slug) OwnerGate
        +Owns(cardKey) bool
        +Project(name, text)
        +TickCriterion(...) ProjectDecision
        +AddObjective(...) ProjectDecision
        +SetCriteria(...) ProjectDecision
        +RecordRound(round) ProjectDecision
        +SetWaiting(...) ProjectDecision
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
        +Placed(key, workstream)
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
        +GateState Status
        +string Version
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
what sessions said about their stages. It builds its pieces of work once, on construction, so every question about the
project is answered from one consistent picture. `ProjectSet` builds every readable project and `CardPlaces`, which
knows which project each card belongs to. `Overview` gathers everything that waits for the user into `WaitItem`s, each
of one `WaitKind`: accept a spec, confirm an acceptance, answer, unblock, confirm a report, a proposal, a start request,
clear verifiers, reset a breaker, raise a budget, checks stuck, keep a card in one project, and others.

### A project's changes

```mermaid
classDiagram
    class Project {
        +TickCriterion(objective, index, shown, ticked, evidence)
        +AddObjective(phase, title, criteria, waiting, after, pipeline, state)
        +SetCriteria(objective, criteria, waiting)
        +RecordRound(round)
        +SetWaiting(objective, index, shown, WaitingRequest)
    }
    class ProjectDecision~TChange~ {
        +TChange Change
        +ProjectRefusal Refusal
        +OrRefuse() TChange
    }
    class ProjectRefusal {
        +ProjectRefusalKind Kind
        +string Objective
        +int Phase
        +int Criterion
        +string Text
        +string Answer
    }
    class ProjectRefusalKind {
        <<enumeration>>
        NoSuchPhase
        NoSuchObjective
        NotInPhase
        ChangedSince
        NeedsEvidence
        CriterionTwice
        Ticked
        NotAQuestion
        AlreadyAnswered
        ...
    }
    class ProjectRefusalWords {
        +Text string
    }
    class ProjectFileChanges {
        +Write(change)
    }
    class ProjectEditRefusedException {
        +ProjectRefusal Refusal
    }
    Project ..> ProjectDecision~TChange~ : decides
    ProjectDecision~TChange~ --> "0..1" ProjectRefusal
    ProjectRefusal --> ProjectRefusalKind
    ProjectRefusalWords ..> ProjectRefusal : words
    ProjectEditRefusedException --> "0..1" ProjectRefusal
    ProjectFileChanges ..> ProjectFileEditor : writes the change as text
```

Ticking a criterion, adding an objective, recording a round, setting criteria and setting what a criterion waits on are
methods on `Project`. Each checks its rule and returns a `ProjectDecision`: the change to make (`CriterionTick`,
`ObjectiveAddition`, `RoundRecord`, `CriteriaAddition`, `WaitingChange`), or a `ProjectRefusal`: a `ProjectRefusalKind` with the
facts it concerns, never a sentence. Nothing is half made. The rules need only the file, so `new Project(name, text)` builds one
from the text about to be edited, inside the repository's edit, and the rule is checked against exactly what is
written. `ProjectFileChanges` turns a change into text, inside the edit each caller passes to `IProjectRepository`, which saves
it with its conflict check. That is the file store's part; the callers still compose that edit, so a store that
replaces the file also replaces those few lines in each caller. `OrRefuse` carries a refusal out
of the edit in `ProjectEditRefusedException`, and `ProjectRefusalWords` words it once, so a session's tool and the
user's button say the same thing.

```mermaid
flowchart LR
    T["ProjectTools<br/>sessions"] --> P["Project<br/>rule + change"]
    B["ProjectViewFileEdits<br/>app buttons"] --> P
    U["TickDeliveredCriteria<br/>accepting a report"] --> P
    P -->|ProjectRefusal| T
    P -->|ProjectRefusal| B
    T --> W["ProjectFileChanges"]
    B --> W
    U --> W
    W --> R["IProjectRepository<br/>save + conflict check"]
    R --> F[("project.md")]
```

### Pieces of work and stage nodes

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
        +SessionLifecycle Lifecycle
        +WorkstreamRole Role
        +bool IsBlocked
    }
    class StageNode {
        <<abstract>>
        +PipelineStage Stage
        +StageNodeState State
        +string Reason
        +string RecordFile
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
        +For(piece) PieceStatus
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
    StageNode <|-- WorkStageNode
    WorkStageNode <|-- FreeformStageNode
    StageNode <|-- SpecStageNode
    StageNode <|-- VerifyStageNode
    StageNode <|-- RecordStageNode
    PieceOfWork *-- "many" StageNode : in pipeline order
    PieceOfWork --> "0..1" PieceCard
    PieceOfWork ..> PieceStatus
    PieceTree *-- "many" PieceNode
    PieceNode --> PieceOfWork
```

A piece of work is one workstream row of the file: one card working one objective. Its stages are stage nodes, one per
stage of its pipeline, and the kind of node says what decides its state: the spec stage waits on the user's acceptance,
the verify stage on review and tests, the implement stage is the work itself, and the rest are stages with a record
file. `PieceStatus` sums a piece up in one state and says who acts next. `PieceTree` arranges pieces as the view shows
them: a piece handed on to another card sits beneath it, and pieces are grouped by round.

### Pipelines and stage reports

```mermaid
classDiagram
    class StageCalculator {
        +StagesOf(pipeline) stages
        +RecordFileOf(pipeline, stage) string
        +PipelineFor(pipelines, files) PipelineKind
        +Calculate(pipelines, artefacts, acceptance) WorkstreamStage
    }
    class PipelineStage {
        <<enumeration>>
        Research
        Spec
        Plan
        Implement
        Verify
        Review
        Compound
    }
    class StageReportBook {
        +Report(cardKey, SessionStageReport)
        +Skip(project, piece, stage, reason, at)
        +Forget(cardKey)
        +NowAtOf(cardKey) SessionStageReport
        +SkipsOf(project, piece)
        +event Changed
    }
    class SessionStageReport {
        PipelineStage Stage
        string Doing
        At
    }
    class PieceEvents {
        +Stage(...)
        +Criterion(...)
        +SpecAccepted(project, slug)
        +ReportConfirmed(link, from)
    }
    class JsonLinesLog~PieceEvent~
    StageCalculator --> PipelineStage
    StageReportBook o-- SessionStageReport
    PieceEvents --> JsonLinesLog~PieceEvent~ : piece-events.jsonl
```

`StageCalculator` knows each pipeline's stages and the record file each stage writes in the piece's records folder,
`work/<slug>`: a feature passes through seven stages; a bug skips the plan, and its spec is a rule in `fix.md`; a
freeform piece has one stage, Work. A stage counts as reached when its record file is there. What a session says with
`now_at` is held in memory by `StageReportBook` until the card next launches; a skip is kept on disk, with its reason.
`PieceEvents` appends what happened to each piece to a line log, which the overview and the time reports read.

### Gates and their stores

```mermaid
classDiagram
    class SpecGates {
        +SpecOf(reading, slug) SpecAtGate
        +State(spec, accepted, reported) OwnerGate
        +WhoMayReport(...) string
        +Report(spec, version, card, title, words, now)
    }
    class SpecAtGate {
        Project
        Slug
        ContentHash
        bool IsRule
        Text
    }
    class SpecAcceptanceStore {
        +Latest(project, slug) SpecAcceptance
        +WhyNotAccept(spec) string
        +AcceptIfConfirmed(spec, confirm, now, question, by, how) bool
    }
    class ReportedAcceptanceStore {
        +For(project, slug) ReportedAcceptance
        +Report(report)
        +Remove(project, slug)
    }
    class ReportGate {
        +Of(link, objective, links, isCodingStep, checksConverged) ReportGateKind
        +IsFinished(link, objective, links) bool
    }
    class ReportGateKind {
        <<enumeration>>
        Owner
        Theseus
        AfterChecks
    }
    class SentBackBook {
        +Of(cardKey) SentBack
        +Add(sent)
        +Answered(cardKey) bool
    }
    class SessionTells {
        +Tell(...) bool
        +Queue(...) bool
    }
    SpecGates ..> SpecAtGate
    SpecGates ..> SpecAcceptanceStore
    SpecGates ..> ReportedAcceptanceStore
    ReportGate --> ReportGateKind
```

There are two gates. The spec gate is the user's: an acceptance records the project, the piece, a hash of the spec
text and who accepted it and how, and the gate has passed only while the spec on disk still has that hash. The report
gate decides who accepts a report: Theseus for a report between two steps of one objective (for a coding step, only
after its checks converge), and the user for the objective's finished report. Work sent back is kept in `SentBackBook`
until the card answers, and the card is told through `SessionTells`, on its next turn or in its next opening.

### Running a project

```mermaid
classDiagram
    class ProjectRun {
        +Start(project)
        +StartSelected(cards, projects)
        +Stop(project)
        +StopSelected(cards, projects) keys
        +Remember(projects)
    }
    class ProjectOnBoard {
        Name
        Title
        bool IsStopped
        ProjectStart StartPlan
        ProjectStop StopPlan
        MemberKeys
    }
    class ProjectStart {
        +bool MakesLead
        +Keys
        +Skipped
        +bool CanStart
        +For(title, pieces, runState) ProjectStart
    }
    class ProjectStop {
        +Keys
        +bool CanStop
        +For(title, pieces) ProjectStop
    }
    class ProjectClosing {
        +Plan(project, kind) ProjectClose
        +Close(project, kind) bool
        +Reopen(name, title) bool
    }
    class ProjectClosures {
        +Holds(settings, workstream) bool
        +Close(settings, project, closure)
        +Reopen(settings, project)
    }
    class StartRequestBook {
        +Pending
        +Ask(card, requester, instruction, reason)
        +Decide(id, status, note)
        +event Changed
    }
    class StartRequestStatus {
        <<enumeration>>
        Pending
        Allowed
        Refused
        Lapsed
    }
    ProjectRun ..> ProjectOnBoard
    ProjectOnBoard --> ProjectStart
    ProjectOnBoard --> ProjectStop
    ProjectClosing ..> ProjectClosures
    ProjectClosing ..> ProjectRun : stops through it
    StartRequestBook --> StartRequestStatus
```

`ProjectRun` turns Start and Stop on a project into the set of cards to start or stop. `ProjectStart` decides from the
pieces which cards start, which are skipped and why, and whether the project needs a lead card first; on a project
stopped earlier, it starts the cards that were running when it stopped. `ProjectClosing` lives in the Duties feature,
because closing a project also pauses its duties: it stops the project, records the closure in settings, and archives
its cards when asked to. A closed project starts nothing, whoever asks, until it is reopened. `StartRequestBook` holds
a session's request to start a card the user paused.

### Checks on a coding step

```mermaid
classDiagram
    class StepChecks {
        +Asked(builder, onlyIfNeverChecked) Task
        +PassFinished(builder) Task
        +RemoveEndedScratch(worktrees) Task
    }
    class StepCheckStart {
        +Run(step, onlyIfNeverChecked) string
    }
    class StepCheckEnd {
        +Run(step) CheckHistory
    }
    class ICheckCards {
        <<interface>>
        CardFor(step, role, reach, brief) string
        IsRunning(key) bool
        Start(key, brief) string?
        Tell(builder, text, start)
        Pause(builder, reason)
    }
    class BoardCheckCards
    class StepCheckRecords {
        +Read() CheckHistory
        +Begin() CheckHistory
        +Stall(why)
        +Clear()
        +Review(half) CheckPass
        +Tests(half) CheckPass
    }
    class CheckHistory {
        PassLimit 5
        +bool IsConverged
        +bool HasGivenUp
        +Open findings
    }
    class CheckTools {
        record_review
        record_tests
        +Call(name, session, arguments)
    }
    StepChecks ..> StepCheckStart
    StepChecks ..> StepCheckEnd
    StepCheckStart --> ICheckCards
    StepCheckEnd --> ICheckCards
    ICheckCards <|.. BoardCheckCards
    StepCheckStart --> StepCheckRecords
    StepCheckEnd --> StepCheckRecords
    StepChecks --> RefreshBatch
    StepChecks ..> ChecksHold
    StalledChecks ..> ChecksHold
    StepCheckRecords ..> CheckHistory
    CheckTools --> StepCheckRecords
```

A coding step is checked by two other cards, a reviewer and a tester, each in its own scratch worktree. A pass has two
halves, recorded by the two cards through `record_review` and `record_tests`; when both are in, the pass is complete.
`StepCheckEnd` then tells the builder to finish if the pass is clean, to fix the findings and go round again if not, or,
after five passes that never converge, pauses the builder and asks the user. The use cases reach the board only through
`ICheckCards`, implemented over the shell by `BoardCheckCards`.

A check card's plan is written once and whole: its brief as the prompt and the step's own worktree as its folder,
falling back to the building card's folder only when the step has none. The plan store ignores a plan with no prompt,
so a card planned first and briefed later disappears from the board at the next refresh. A plan left unreadable under a
check card's own key is planned again under that key. When a card cannot be made or started, `StepCheckStart` marks the
pass stalled in `checks-pass.json` with the reason and throws, and `StepChecks` logs every failure. A pass under way is
also stalled when a half that has not reported has no card, or a card neither running nor starting
(`PieceOfWork.ChecksStalledBecause`). A stalled pass is a "checks stalled" wait with Start again, which asks for the pass
again and keeps its number, and Clear the pass, which drops it; `StalledChecks` runs both, and gives the step's box
their buttons and Independent check….

What keeps Theseus from starting a step's checks is a `ChecksHold`, read by `CheckHolds` from the board, the settings and
the launcher: its `Reason` names the card or its project in plain words and, where the owner can lift it (the card
archived, blocked, paused or stopped by him, or its project stopped), says how. `StepChecks` logs the reason when it
starts nothing. Start again never overrides the owner: while a hold stands its button is off, on the Waits line and the
step's box, with the reason in its place. Only the owner's own hold (`OwnerHold`) reaches the piece, as
`PieceCard.ChecksHeld`: a pass with nothing running under it waits on him and is not stalled
(`PieceOfWork.ChecksHeldBecause`), so it is in no Waits line and its box offers Clear the pass; when he lifts the hold, a
pass nothing starts is stalled again. A pass under way on a finished step, its report accepted, its objective done or its
card moved on to another piece, is a leftover (`PieceOfWork.HasLeftoverChecks`): not stalled, not under way, and shown
nowhere. Starting a pass makes and starts up to two cards, each asking for a refresh; `RefreshBatch` holds them back and
reads the board once at the end.

### The project view

```mermaid
classDiagram
    class ProjectViewModel {
        +ProjectOverview Overview
        +Waits
        +Tabs
        +Phases
        +Rounds
        +Filter
        +bool IsGroupedByObjectives
        +Build(reading, pieces, links, tabs, ...)$ ProjectViewModel
    }
    class ProjectViewBuilder {
        +Fill(source) bool
    }
    class ProjectViewSource
    class ProjectTabViewModel
    class PhaseHeadingViewModel {
        +Rollup Rollup
        +string ExitGate
    }
    class ObjectiveHeadingViewModel {
        +Rollup Rollup
        +Criteria
    }
    class RoundViewModel
    class RoundWorkGroupViewModel
    class PieceNodeViewModel {
        +PieceStatus Status
        +Actions
    }
    class StageNodeViewModel {
        +MenuItems
    }
    class CriterionViewModel
    class IProjectCommands {
        <<interface>>
    }
    ProjectViewModel ..> ProjectViewBuilder : fills through
    ProjectViewBuilder --> ProjectViewSource
    ProjectViewBuilder --> IProjectCommands
    ProjectViewModel *-- "many" ProjectTabViewModel
    ProjectViewModel *-- "many" PhaseHeadingViewModel : by objectives
    ProjectViewModel *-- "many" RoundViewModel : by flow
    PhaseHeadingViewModel *-- "many" ObjectiveHeadingViewModel
    ObjectiveHeadingViewModel *-- "many" CriterionViewModel
    ObjectiveHeadingViewModel *-- "many" PieceNodeViewModel
    RoundViewModel *-- "many" RoundWorkGroupViewModel
    RoundWorkGroupViewModel *-- "many" PieceNodeViewModel
    PieceNodeViewModel *-- "many" StageNodeViewModel
```

The view shows one project at a time, chosen from a strip of tabs. Its top shows the overview sentence, the phase strip,
counts by state and what waits for the user. The body is grouped by objectives (phases, objectives with their criteria,
and the pieces serving each) or by flow (rounds, and in each round the pieces grouped by objective). Each piece is a row
of stage boxes, and each box offers the actions that fit its state. `ProjectViewBuilder` keeps the existing view models
when it rebuilds, so folds and selection survive a refresh. The actions are delegates gathered in one `IProjectCommands`
built by the shell, so a stage box can accept a spec or start a card without knowing the shell.

### The All projects view

```mermaid
classDiagram
    class KanbanViewModel {
        +KindFilters
        +Columns
        +Rows
    }
    class KanbanColumnViewModel
    class KanbanRowViewModel {
        +KanbanProjectSource Source
        +Cells
    }
    class KanbanProjectSource {
        +ProjectViewModel View
    }
    class KanbanCellViewModel {
        +Cards
    }
    class KanbanCardViewModel {
        +PieceNodeViewModel Box
        +KanbanColumn Column
        +SessionCard
        +Size
    }
    class ObjectiveTally {
        +States
        +WaitingOnOwner
        +UnderWay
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
    KanbanProjectSource --> ObjectiveTally
    KanbanRowViewModel *-- "many" KanbanCellViewModel
    KanbanCellViewModel *-- "many" KanbanCardViewModel
    KanbanCardViewModel --> PieceNodeViewModel
    KanbanPlacement ..> KanbanColumn
```

The All projects view is a kanban: one row per project, one column per stage. Each card is a piece of work, and it
reuses the piece's view model from that project's view, so its actions are the same. `KanbanPlacement` in the model
puts a piece in the column of its current stage; the implement stage shows as Build and the compound stage as Lessons.
A row's header adds `ObjectiveTally`, where its objectives stand as project.md writes them. A card names the session
doing its stage, `PieceOfWork.StageSession`, offers Focus for it, and is Collapsed, Expanded or All details
(`KanbanCardSize`), the last showing its objective, stages, what its session is doing and who acts next; each card's
size is kept in `KanbanLayout` per project. A collapsed column is a strip with its icon, name and count, and
**Reset columns** returns every column to the default layout.

### The overview report

```mermaid
classDiagram
    class OverviewDesk {
        +OpenAsync(request)
        +BriefFor(request) string
    }
    class OverviewReport {
        +Make(request) OverviewMade
        +NotesBrief(request) string
    }
    class IOverviewRecords {
        <<interface>>
    }
    class OverviewRecordFiles
    class OverviewPdf {
        +SaveAsync(made, title, cancellation) path
    }
    class IDiagramDrawing {
        <<interface>>
    }
    class IPdfPrinting {
        <<interface>>
    }
    class KeptDiagramDrawing
    class EdgePdfPrinting
    class DiagramCollection
    class OverviewNotes
    OverviewDesk --> OverviewReport
    OverviewDesk --> OverviewPdf
    OverviewReport --> IOverviewRecords
    IOverviewRecords <|.. OverviewRecordFiles
    OverviewReport ..> DiagramCollection
    OverviewReport ..> OverviewNotes
    OverviewPdf --> IDiagramDrawing
    OverviewPdf --> IPdfPrinting
    IDiagramDrawing <|.. KeptDiagramDrawing
    IPdfPrinting <|.. EdgePdfPrinting
```

The overview report is for a reader new to the project, made fresh each time from the file, the board and the
project's records. It quotes the file's own sections, lays out phases and objectives with their criteria, ticks and
reports, and collects every diagram in the project's documents once. Prose that code cannot write comes from
`overview/notes.md`, written by a session from `NotesBrief`. The PDF is printed offline by headless Edge, behind two
ports, so the report itself is tested without a browser.

## States

### Reading a project file

```mermaid
stateDiagram-v2
    [*] --> Readable: parses, method kit current
    [*] --> Pinned: Kit names an older method
    [*] --> Unreadable: missing parts, cannot parse
    Readable --> Unreadable: an edit by hand breaks it
    Unreadable --> Readable: fixed by hand or by its updater card
    Pinned --> Readable: Kit line updated
    Readable --> Readable: written through the repository
```

Only a readable project has pieces, gates and a view. A pinned or unreadable one shows as a dimmed card with its
problem; its members are remembered, so its cards stay in it while it is broken.

### The spec gate

```mermaid
stateDiagram-v2
    [*] --> NotReached: no spec written
    NotReached --> Waiting: spec.md or fix.md written
    Waiting --> ReportedWaitingForConfirmation: session reports the user accepted it in the terminal
    ReportedWaitingForConfirmation --> Passed: the user confirms on the board
    Waiting --> Passed: the user accepts this version
    Passed --> ChangedSinceAccepted: the spec text changes
    ChangedSinceAccepted --> Passed: the user accepts the new version
    ChangedSinceAccepted --> ReportedWaitingForConfirmation: session reports the new version accepted
```

The gate belongs to the user. A session can only report that the user accepted in its terminal; the board then asks
the user to confirm. Any edit to the spec reopens the gate, because the acceptance names the hash of the text accepted.
`GateState` also has NoEvidence and Skipped, used by the verify stage's evidence gate.

### One stage of a piece

```mermaid
stateDiagram-v2
    [*] --> ToDo: no record file
    [*] --> Done: record file written
    ToDo --> Busy: the card's session said now_at this stage
    ToDo --> WaitingOnYou: next stage to do, session needs an answer
    ToDo --> Stuck: next stage to do, card blocked
    ToDo --> WaitingOnYou: spec gate waiting or changed
    ToDo --> Checking: verify, checks under way
    Checking --> Done: checks converged and evidence passes
    Checking --> Stuck: checks gave up, or evidence failed
    WaitingOnYou --> Done: gate passed
    Busy --> Done: record file written
    ToDo --> HandedOn: the piece moved to another card
    ToDo --> NotNeeded: skipped with a reason
```

A stage's state is worked out on each read, never stored. It starts from the records on disk; the spec stage takes its
state from the spec gate, and the verify stage from the checks and the evidence block. The card's live session is laid
over the piece it works: Busy only on the stage it named with `now_at`, and a session that needs the user, or a blocked
card, marks the next stage still to do. Other states (done with no record, records elsewhere, not in the project) come
from where the records are.

### A start request

```mermaid
stateDiagram-v2
    [*] --> Pending: a session starts a card the user paused
    Pending --> Pending: asked again, updated
    Pending --> Allowed: the user allows, and the card launched
    Pending --> Refused: the user refuses
    Pending --> Lapsed: the card or the requester changed
    Allowed --> [*]
    Refused --> [*]
    Lapsed --> [*]
```

The user's pause is theirs to lift. A session in the project may ask, and the answer goes back to it through its
events; an allowed request is marked Allowed only once the card has launched, otherwise the pause is put back.

### A project's run state

```mermaid
stateDiagram-v2
    [*] --> Idle: no card running
    Idle --> Running: Start, cards launched
    Running --> Stopped: Stop, running cards remembered
    Stopped --> Running: Start brings the remembered cards back
    Running --> Closed: Close, cards stopped, duties paused
    Stopped --> Closed: Close
    Closed --> Archived: Archive, cards archived
    Running --> Archived: Archive
    Closed --> Idle: Reopen, duties resumed
    Archived --> Idle: Reopen, cards restored
```

Stopped is remembered in settings as the cards that were running, so Start resumes the same work. Closed and Archived
are held in settings by `ProjectClosures`, which every start checks, so no duty, check or session can start a card of
a closed project.

## The scenarios step by step

### A change on disk reaches the board

```mermaid
sequenceDiagram
    participant Disk as project folder
    participant Watch as ProjectFolderWatcher
    participant Reads as BackgroundProjectReads
    participant Repo as ProjectFileRepository
    participant Reader as ProjectFileReader
    participant Shell as ShellViewModel
    participant Set as ProjectSet
    Disk->>Watch: a file changes
    Watch->>Reads: Changed(change), after half a second of quiet
    Reads->>Reads: MarkStale(change), Request(folder)
    Reads->>Repo: ReadAll(folder), on a worker thread
    Repo->>Reader: Read(name, text)
    Reader-->>Repo: ProjectFileReading
    Repo-->>Reads: readings, with each workstream's records
    Reads->>Shell: Changed, posted to the UI thread
    Shell->>Shell: RefreshInBackground, projects step
    Shell->>Set: new ProjectSet(readings, members, board facts)
    Shell->>Shell: build each view, kanban, waits
```

The watcher waits for half a second of quiet, and at most one and a half seconds, so a burst of writes is one read.
Reads run off the UI thread; only the projects step of the refresh, on the UI thread, joins them to the board.

### The user edits the plan from the view

```mermaid
sequenceDiagram
    actor User
    participant View as ProjectViewModel
    participant Shell as ShellViewModel
    participant Editor as ProjectFileEditor
    participant Repo as ProjectFileRepository
    participant Reads as BackgroundProjectReads
    User->>View: tick a criterion, add an objective or a row
    View->>Shell: EditProject(project, edit, done)
    Shell->>Repo: Apply(reading, edit)
    Repo->>Repo: re-read the file, compare with the text read
    alt unchanged since read
        Repo->>Editor: edit(text)
        Repo->>Repo: compare again, write atomically
        Repo-->>Shell: text written
        Shell->>Reads: MarkStale, Replace(reading of the written text)
        Shell->>User: Notice(done)
    else changed since read
        Repo-->>Shell: ProjectEditRefusedException
        Shell->>User: Warn(project, why)
    end
```

Every write, from the user or from a session, goes through one path on the UI thread. After a write the shell replaces
the reading at once, so the view does not wait for the watcher, and a second edit is checked against the file as just
written.

### A session ticks a criterion

```mermaid
sequenceDiagram
    participant CC as Claude Code session
    participant Handler as McpHandler
    participant Tools as ProjectTools
    participant Disp as Dispatcher
    participant Shell as ShellViewModel
    participant Repo as ProjectFileRepository
    participant Proj as Project
    participant Events as PieceEvents
    CC->>Handler: tick_criterion(objective, criterion, text, evidence)
    Handler->>Tools: Call(name, session, arguments)
    Tools->>Tools: MemberOf(card), ProjectReadingOf(project)
    alt not a member of a readable project
        Tools-->>CC: refused, nothing to record against
    else
        Tools->>Disp: Invoke(WriteProjectFile(project, edit))
        Disp->>Shell: WriteProjectFile
        Shell->>Repo: Apply(reading, edit)
        Repo->>Proj: new Project(project, text).TickCriterion(...)
        alt refused: no evidence, or the criterion no longer reads as shown
            Proj-->>Tools: ProjectRefusal
            Tools-->>CC: refused, in ProjectRefusalWords
        else file changed or not writable
            Repo-->>Tools: refused, and why
            Tools-->>CC: refused, and why
        else written by ProjectFileChanges
            Tools->>Events: Criterion(project, objective, index, ticked, card)
            Tools-->>CC: ticked
        end
    end
```

Sessions never write the structured lines by hand: they call a tool, and the tool writes through the same path as the
user, on the UI thread. A criterion's text must match the file's, so a session cannot tick the wrong line after the
file has moved.

### A session says which stage it is at

```mermaid
sequenceDiagram
    participant CC as Claude Code session
    participant Tools as ProjectTools
    participant Calc as StageCalculator
    participant Book as StageReportBook
    participant Checks as StepChecks
    CC->>Tools: now_at(stage, doing)
    Tools->>Calc: PipelineFor(objective pipelines, record files)
    Tools->>Calc: StagesOf(pipeline)
    alt not a stage of this piece
        Tools-->>CC: refused, names its stages
    else doing starts with skipped
        alt Spec or Verify
            Tools-->>CC: refused, only the owner or the checks pass these
        else
            Tools->>Book: Skip(project, piece, stage, reason, now)
            Tools-->>CC: recorded as skipped
        end
    else
        Tools->>Book: Report(card, SessionStageReport)
        opt Verify or Review
            Tools->>Checks: ChecksAsked(card)
        end
        Tools-->>CC: recorded
    end
    Book-->>Tools: Changed, the board refreshes
```

`now_at` is how a card's stage box shows Busy, and what the standup and time reports name. Saying Verify or Review is
also what starts the checks of a coding step.

### A project file does not read

```mermaid
sequenceDiagram
    actor User
    participant Reads as BackgroundProjectReads
    participant Shell as ShellViewModel
    participant Update as ProjectUpdate
    participant Plans as PlanStore
    Reads-->>Shell: reading Unreadable, with the problem
    Shell->>Shell: dimmed project card, members kept
    User->>Shell: Update the project file
    Shell->>Update: Refusal(project, cards, updater running)
    alt a card of the project is running, or the updater is
        Update-->>Shell: why not
        Shell->>User: Warn
    else
        Shell->>Plans: Write(updater card for the folder and problem)
        Shell->>Shell: StartForSession(updater card)
        Note over Shell: the card shows Updating until the file reads
    end
```

A broken file is never guessed at. Theseus offers an updater card, a session briefed with the file's problem that
works in the project's folder, and refuses while any card of the project is running, so nothing works from a half
fixed plan.

### Creating a project

```mermaid
sequenceDiagram
    actor User
    participant Shell as ShellViewModel
    participant Starter as ProjectStarter
    participant Plans as PlanStore
    participant Row as ProjectFirstRow
    User->>Shell: New project
    Shell->>User: AskNewProject()
    User-->>Shell: NewProjectDetails
    Shell->>Starter: Refusal(projects folder, name)
    alt no projects folder, or the name is taken
        Shell->>User: Warn(why)
    else
        Shell->>Starter: Start(folder, details)
        Starter-->>Shell: the project's home, with project.md
        Shell->>Shell: GrantAtStart, branch rules
        Shell->>Plans: Write(lead card)
        Shell->>Row: Add(home, project, lead, repos)
        Shell->>Shell: StartMany(lead)
    end
```

Theseus starts what it makes: a new project gets a lead card, already in the file's workstreams table and started, so
the project has a session to shape its plan from the first minute.

### Starting and stopping a project

```mermaid
sequenceDiagram
    actor User
    participant Shell as ShellViewModel
    participant Run as ProjectRun
    participant Start as ProjectStart
    participant Stop as ProjectStop
    User->>Shell: Start on a project
    Shell->>Run: Start(ProjectOnBoard)
    alt no card to start and no lead
        Run->>Shell: notice, the start plan's tooltip
    else needs a lead
        Run->>Shell: makeLead(project)
    else
        Run->>Start: Keys, Skipped
        Run->>Shell: start(cards)
        Shell->>Shell: StartMany(cards, trigger StartProject)
        Run->>Shell: notice, not started and why
    end
    User->>Shell: Stop on a project
    Shell->>Run: Stop(ProjectOnBoard)
    Run->>Run: Remember, the running cards
    Run->>Stop: Keys
    Run->>Shell: stop(keys), each card's stop request
```

The start plan comes from the pieces: which card works the current piece of each open objective, which are finished,
blocked or waiting, and why each skipped one is skipped. Stopping remembers what was running, so the next Start resumes
the same work instead of starting every card.

### Closing a project and reopening it

```mermaid
sequenceDiagram
    actor User
    participant Shell as ShellViewModel
    participant Closing as ProjectClosing
    participant Run as ProjectRun
    participant Duties as DutyBook
    participant Settings as SettingsStore
    User->>Shell: Close or Archive
    Shell->>Closing: Close(project, kind)
    Closing->>Closing: Plan, what runs and what stops
    Closing->>User: confirm(caption, question, action)
    alt Cancel
        Closing-->>Shell: false, nothing closed
    else
        Closing->>Run: stop the project
        Closing->>Shell: StopCards(members running outside its plan)
        Closing->>Duties: Pause(each of its duties)
        Closing->>Settings: Write(ProjectClosures.Close)
        Closing->>Shell: archive due cards, when archiving
    end
    User->>Shell: Reopen from Archived
    Shell->>Closing: Reopen(name, title)
    Closing->>Settings: Write(ProjectClosures.Reopen)
    Closing->>Duties: Resume(the duties it paused)
    Closing->>Shell: restore(archived cards)
```

Closing asks once, naming what runs and what stops. It pauses only the duties it can resume, and remembers which, so
reopening puts back exactly what closing took away and nothing the user paused by hand.

### Accepting a spec on the board

```mermaid
sequenceDiagram
    actor User
    participant Spec as SpecWindowViewModel
    participant Shell as ShellViewModel
    participant Store as SpecAcceptanceStore
    participant Reported as ReportedAcceptanceStore
    participant Desk as ReportDesk
    participant Events as PieceEvents
    participant Tells as SessionTells
    User->>Spec: Accept spec
    Spec->>Shell: AcceptSpecConfirmed(spec)
    Shell->>Store: AcceptIfConfirmed(spec, ConfirmAcceptSpec, now, question, by, how)
    Store->>User: confirm, naming the card it reaches
    alt Cancel
        Store-->>Shell: false
    else accepted
        Store-->>Shell: true, SpecAcceptance stored
        Shell->>Reported: Remove(project, slug)
        Shell->>Desk: SpecAccepted(card)
        Shell->>Events: SpecAccepted(project, slug)
        Shell->>Tells: Tell(card, carry on to the plan)
        alt the card's session is running
            Tells-->>Shell: told with its next turn
        else not running
            Shell->>Shell: StartMany(card with the instruction)
        end
    end
```

The acceptance names the version accepted, and the card is told at once: with its next turn if its session is
running, or by starting it with the instruction to carry on to its plan.

### A session reports the spec accepted in its tab

```mermaid
sequenceDiagram
    actor User
    participant CC as Claude Code session
    participant Gates as DiagramCheckedSpecGates
    participant Shell as ShellViewModel
    participant SG as SpecGates
    participant Reported as ReportedAcceptanceStore
    CC->>Gates: gates()
    Gates->>Shell: GatesFor(card), on the UI thread
    Gates->>Gates: FaultsIn(spec text)
    Gates-->>CC: the gate's state, and any diagram that does not draw
    User->>CC: accepted, in the tab
    CC->>Gates: accept_spec(slug, version, the user's words)
    Gates->>Shell: ReportAcceptance(card, slug, version, words), on the UI thread
    Shell->>SG: WhoMayReport(project, own slug, role, slug)
    alt another card's spec, or already accepted
        SG-->>CC: refused, and why
    else version does not match the spec on disk
        SG-->>CC: refused
    else
        Shell->>Reported: Report(ReportedAcceptance)
        Shell->>User: confirm it on the board
        Note over User,Shell: the wait shows, and confirming it accepts the spec quoting the words
    end
```

A session can never pass the user's gate. It can report what the user said, for the exact version on disk, and the
board turns that into a wait the user confirms with one press. `gates` also tells the session when a diagram in its
spec does not draw, so it can fix the spec before asking; the user can still accept it.

### Sending a spec back

```mermaid
sequenceDiagram
    actor User
    participant Spec as SpecWindowViewModel
    participant Shell as ShellViewModel
    participant Desk as ReportDesk
    participant Sent as SentBackBook
    User->>Spec: Send back, with a reason
    Spec->>Shell: RejectSpec(spec, reason)
    Shell->>Desk: SendBackSpec(spec, reason)
    Desk->>Sent: Add(SentBack)
    Desk->>Shell: Deliver(card, instruction)
    Shell-->>User: Notice, what the card was told
```

The card that wrote the spec is told the reason, with its next turn or in its next opening, and the card shows that it
has work sent back until it answers.

### Checking a coding step

```mermaid
sequenceDiagram
    participant Builder as builder session
    participant Tools as ProjectTools
    participant Checks as StepChecks
    participant Start as StepCheckStart
    participant Cards as BoardCheckCards
    participant Rev as reviewer and tester sessions
    participant CT as CheckTools
    participant Ending as StepCheckEnd
    Builder->>Tools: now_at(verify)
    Tools->>Checks: Asked(builder)
    Checks->>Start: Run(step), on the UI thread
    Start->>Cards: CardFor(reviewer, brief), CardFor(tester, brief)
    Start->>Cards: Start(each, its brief for pass n)
    alt a card cannot be made or started
        Start->>Start: Stall(why), throw
        Checks->>Checks: log the failure
    end
    Rev->>CT: record_review, record_tests
    CT->>CT: the second half completes the pass
    CT->>Checks: PassFinished(builder)
    Checks->>Ending: Run(step)
    alt clean
        Ending->>Cards: Tell(builder, finish, merge, report back)
    else findings, under five passes
        Ending->>Cards: Tell(builder, fix these, then now_at review)
    else five passes, not converged
        Ending->>Cards: Tell(builder, wait for the user)
        Ending->>Cards: Pause(builder, reason)
    end
```

The builder never checks its own work. Its reviewer and tester are separate cards, started with their briefs in
scratch worktrees, and each records its half with a commit, so a pass is tied to exactly what was checked. Five passes
without converging stop the loop and put the question to the user as a "checks stuck" wait.

### A report between steps is accepted by Theseus

```mermaid
sequenceDiagram
    participant CC as builder session
    participant Handler as McpHandler
    participant Desk as ReportDesk
    participant Gate as ReportGate
    participant Draw as DiagramCheck
    participant Shell as ShellViewModel
    CC->>Handler: report_back(document, summary)
    Handler->>Desk: Reported(card), on the UI thread
    Desk->>Desk: ChecksPassed(card), each pending link
    Desk->>Gate: Of(link, objective, links, coding step, converged)
    alt Owner, or AfterChecks not converged
        Gate-->>Desk: left for later
    else Theseus
        Desk->>Draw: FaultsIn(report text)
        alt a diagram does not draw
            Desk->>Shell: Notice(not accepted between steps, why)
        else all draw
            Desk->>Shell: AcceptBetweenSteps(link)
            Shell->>Shell: link satisfied, the next card told or started
        end
    end
```

Theseus accepts a report on the user's behalf only between two steps of one objective, only after a coding step's
checks have converged, and never with a diagram that does not draw. When the checks converge later, `ChecksPassed`
runs the same path.

### Accepting the finished report

```mermaid
sequenceDiagram
    actor User
    participant Window as ReportWindowViewModel
    participant Desk as ReportDesk
    participant Shell as ShellViewModel
    participant Accept as AcceptFinishedReport
    participant Ticks as TickDeliveredCriteria
    participant Repo as ProjectFileRepository
    User->>Window: Accept
    Window->>Shell: Confirm(link)
    Shell->>Desk: Confirmed(link)
    Desk->>Desk: ReportGate.IsFinished(link, objective)
    Desk->>Accept: Accepted(project, objective, report, text, day)
    Accept->>Ticks: tick what the Delivers line names
    Ticks->>Shell: WriteProjectFile, tick each, the report as evidence
    Accept->>Shell: WriteProjectFile, mark Done if all are ticked
    Shell->>Repo: Apply each edit
    Accept-->>Desk: FinishedReportOutcome
    alt Done
        Desk->>User: Notice, objective Done, criteria ticked
    else some not ticked
        Desk->>User: Notice, how many still open
    else the file refused
        Desk->>User: Notice, accepted but not marked Done
    end
```

The finished report's first line names what it delivered, as `Delivers:` followed by criteria numbers. Accepting it
ticks exactly those, each with the report as its evidence. A criterion already ticked keeps its own evidence, a number
the file does not have is reported, never guessed, and the objective is marked Done only when every criterion is ticked.

### Sending a report back

```mermaid
sequenceDiagram
    actor User
    participant Window as ReportWindowViewModel
    participant Desk as ReportDesk
    participant Shell as ShellViewModel
    participant Sent as SentBackBook
    User->>Window: Send back, with a reason
    Window->>Desk: SendBack(link, reason)
    Desk->>Shell: Reject(link, reason)
    alt the link cannot be rejected
        Shell-->>Desk: why not
    else
        Desk->>Sent: Add(SentBack)
        Desk->>Shell: LogFor(the card it was for, notice)
        Desk->>Shell: Deliver(card, instruction)
    end
    Desk-->>Window: SendBackOutcome
```

The report's author is told what to change, and the card the report was for is told it was sent back, so neither waits
on a report that is not coming.

### A session asks to start a paused card

```mermaid
sequenceDiagram
    actor User
    participant CC as lead session
    participant Handler as McpHandler
    participant Book as StartRequestBook
    participant Shell as ShellViewModel
    CC->>Handler: start_workstream(card, instruction, reason)
    Handler->>Handler: the card is the project's, paused by the user
    Handler->>Book: Ask(card, requester, instruction, reason)
    Handler-->>CC: waits in Waits for you, events will say
    Book-->>Shell: Changed, a StartRequest wait
    alt the user allows
        User->>Shell: AnswerStartRequest(id, allow)
        Shell->>Shell: Resume the card, StartForSession(instruction)
        alt launched
            Shell->>Book: Decide(Allowed)
            Shell->>Shell: TellKey(requester, allowed)
        else not launched
            Shell->>Shell: pause put back, request still waits
        end
    else the user refuses
        User->>Shell: AnswerStartRequest(id, refuse)
        Shell->>Book: Decide(Refused, note)
        Shell->>Shell: TellKey(requester, refused)
    else the card or requester changes first
        Shell->>Book: Decide(Lapsed, why), in the sweeps step
        Shell->>Shell: TellKey(requester, lapsed)
    end
```

Sessions in a project may start each other's cards, but not one the user paused: that becomes a request the user
answers, and the requester learns the answer from its events.

### A card is named by two projects

```mermaid
sequenceDiagram
    actor User
    participant Set as ProjectSet
    participant Project
    participant Shell as ShellViewModel
    Set->>Set: CardPlaces, a card in two files
    Set->>Project: Clashes
    Project->>Project: Overview, a KeepInOneProject wait
    User->>Shell: keep it in one project
    Shell->>Shell: KeepInProject(card, keep)
    loop each other project naming it
        Shell->>Shell: EditProject, remove its row
    end
```

A card belongs to one project. When two files both name it, each project shows the clash as a wait, and keeping it in
one removes its row from the others through the normal write path.

### Making the overview report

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
    Pdf->>Draw: draw each diagram as a vector
    alt a diagram does not draw
        Draw-->>Pdf: the fault
        Pdf->>Pdf: show its code and why
    end
    Pdf->>Print: PrintAsync(html, OVERVIEW.pdf)
```

The report matches the file, the board and the records at the moment it is made. A project home with no git remote is
marked confidential. Drawn diagrams are kept by `KeptDiagramDrawing`, so a second report with the same diagrams does not
start the browser again.
