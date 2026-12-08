[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Duties, time, updates and settings

This page covers the parts of Theseus that run in the background or report on what happened: duties and the overnight
queue, time measurement and the Time window, updates, settings, and the morning standup and day report. Each part is
drawn as its object model first, then as one event trace per scenario, named with the real classes and calls.

## Scenarios

| Area | Scenario | Diagram |
|---|---|---|
| Duties | A session sets a duty with `set_duty`, or is refused | [S1](#s1-a-session-sets-a-duty-with-set_duty) |
| Duties | The user adds or changes a duty in the Duties window | [S2](#s2-the-user-adds-or-changes-a-duty) |
| Duties | A due duty is handed to an open, idle session | [S3](#s3-a-due-duty-is-handed-to-an-open-session) |
| Duties | A due duty starts a card that has no session | [S4](#s4-a-due-duty-starts-a-card-with-no-session) |
| Duties | A due duty is held back or skipped | [S5](#s5-a-due-duty-is-held-back-or-skipped) |
| Duties | A run is followed to its outcome: finished, not taken up, or session lost | [S6](#s6-a-run-is-followed-to-its-outcome) |
| Duties | The user presses Run now | [S7](#s7-the-user-presses-run-now) |
| Duties | A duty ends on its own: card archived, end date, criterion ticked | [S8](#s8-a-duty-ends-on-its-own) |
| Duties | The overnight queue wakes an idle card, or passes it over | [S9](#s9-the-overnight-queue-wakes-an-idle-card) |
| Duties | Stopping a project pauses its duties, and Start resumes them | [S10](#s10-stopping-a-project-pauses-its-duties) |
| Duties | Theseus restarts with duties due | [S11](#s11-theseus-restarts-with-duties-due) |
| Time | Attended and machine time are sampled | [S12](#s12-attended-and-machine-time-are-sampled) |
| Time | Time is attributed to a piece and its stage | [S13](#s13-time-is-attributed-to-a-piece-and-its-stage) |
| Time | Theseus stops or crashes while time is open | [S14](#s14-theseus-stops-or-crashes-while-time-is-open) |
| Time | A session marks the issue it works on, and a forgotten start is stopped | [S15](#s15-a-session-marks-its-issue-and-a-forgotten-start-is-stopped) |
| Time | A session asks `time_for` for a worklog | [S16](#s16-a-session-asks-time_for-for-a-worklog) |
| Time | The Time window is refreshed and exported | [S17](#s17-the-time-window-is-refreshed-and-exported) |
| Updates | The timed check finds a new version, or fails quietly | [S18](#s18-the-timed-check-for-a-new-version) |
| Updates | The user asks Check for updates | [S19](#s19-the-user-asks-check-for-updates) |
| Updates | The user presses Update and the install succeeds | [S20](#s20-an-update-is-downloaded-verified-and-installed) |
| Updates | The download is refused or cancelled | [S21](#s21-the-download-is-refused-or-cancelled) |
| Updates | The install does not happen: helper not started, or Windows' prompt declined | [S22](#s22-the-install-does-not-happen) |
| Settings | The user changes an option | [S23](#s23-the-user-changes-an-option) |
| Settings | The settings file cannot be read at start | [S24](#s24-the-settings-file-cannot-be-read) |
| Reporting | The morning standup is built for a day | [S25](#s25-the-morning-standup-is-built) |
| Reporting | The standup is copied or exported | [S26](#s26-the-standup-is-copied-or-exported) |
| Reporting | The day report is built | [S27](#s27-the-day-report-is-built) |

## Code this page covers

| Part | Folders and files |
|---|---|
| Duties | `src/Theseus.Model/Duties`, `src/Theseus.Model/Duties/UseCases`, `src/Theseus.Model/Settings/DutySettings.cs`, `src/Theseus.Model/Mcp/DutyTools.cs`, `src/Theseus.App/ViewModels/ShellViewModel.Duties.cs`, `Duties*.cs` and `Duty*.cs` in `src/Theseus.App/ViewModels`, `src/Theseus.App/Composition/DutiesModule.cs` |
| Time | `src/Theseus.Model/Attention`, `src/Theseus.Model/Reporting/Time`, `src/Theseus.Model/Running/RunLedger.cs`, `src/Theseus.App/Services/AttentionSampler.cs`, `src/Theseus.App/ViewModels/TimeViewModel.cs` and `ShellViewModel.Time.cs`, `src/Theseus.App/TimeWindow.xaml`, `src/Theseus.App/Composition/TimeModule.cs` |
| Updates | `src/Theseus.Model/Updates`, `src/Theseus.App/Services/UpdateInstaller.cs`, `src/Theseus.App/ViewModels/UpdateViewModel.cs`, `src/Theseus.App/Composition/UpdatesModule.cs` |
| Settings | `src/Theseus.Model/Settings`, `src/Theseus.App/ViewModels/SettingsViewModel.cs` and its option view models, `src/Theseus.App/SettingsWindow.xaml`, `src/Theseus.App/Composition/FrameModule.cs` and `SettingsModule.cs` |
| Reporting | `src/Theseus.Model/Reporting`, `src/Theseus.App/Services/Standup*.cs` and `DayReportFile.cs`, `src/Theseus.App/ViewModels/Standup*.cs`, `ShellViewModel.Standup.cs` and `DayReportViewModel.cs` |

## Where this area sits in the layers

```mermaid
flowchart TB
    subgraph App["Theseus.App"]
        Comp["Composition: DutiesModule, TimeModule,<br/>UpdatesModule, SettingsModule, ServerModule"]
        Svc["Services: AttentionSampler, UpdateInstaller,<br/>StandupRecordsReader, StandupDesktop, DayReportFile"]
        VMs["ViewModels: ShellViewModel duties, time and standup parts,<br/>DutiesViewModel, TimeViewModel, UpdateViewModel,<br/>SettingsViewModel, StandupViewModel, DayReportViewModel"]
        Win["Windows: DutiesWindow, DutyEditWindow, TimeWindow,<br/>SettingsWindow, StandupWindow, DayReportWindow"]
    end
    subgraph VMP["Theseus.ViewModels"]
        Prim["Command, ReasonedCommand, IUiDispatcher"]
    end
    subgraph Model["Theseus.Model"]
        Duties["Duties: DutyBook, DutyScheduler,<br/>OvernightQueue, DutyStore"]
        Att["Attention: AttentionRecorder, AttentionLog,<br/>WorkLog, StaleStarts"]
        Rep["Reporting: StandupBuilder, DayReport,<br/>Time: TimeQuery, TimeFactBuilder,<br/>MachineTime, exports"]
        Upd["Updates: GitHubReleaseFeed,<br/>UpdateDownloader, UpdatePolicy"]
        Set["Settings: SettingsDocument,<br/>SettingsStore, TheseusSettings"]
        Mcp["Mcp: McpHandler, DutyTools, ProjectTools"]
    end
    Win --> VMs
    Comp --> VMs
    Comp --> Svc
    Comp --> Model
    VMs --> Prim
    VMs --> Model
    Svc --> Model
    Mcp --> Duties
    Mcp --> Att
```

Every rule in this area lives in Model: when a duty runs, what attended time is, what the standup says, whether a
release is newer. The App holds three kinds of code around it: the composition modules that build the objects and set
the timers, a few services that need the desktop (the foreground window, the clipboard, `msiexec`), and the view models
that put it on screen. The MCP tools sessions call (`set_duty`, `start_work`, `time_for`, `now_at`) are in `Model/Mcp`
and reach the same books the windows use, so a duty set from a session and one set in the Duties window are the same
record.

How this differs from the placement rules in [Architecture](../architecture.md):

- The view models are in `src/Theseus.App/ViewModels`, and `ObservableObject` with them, not in `Theseus.ViewModels`.
- Time has no `Model/Time` folder: recording is in `Model/Attention`, the Time window's model in `Model/Reporting/Time`.
- The duty timer, delivery and the mirror into `project.md` are in `ShellViewModel.Duties.cs`, not in a Model use case.
- The MCP tools are in `Model/Mcp`; `Theseus.Server` holds no code.
- Stores (`DutyStore`, `SettingsDocument`, `AttentionLog`, `WorkLog`) are in Model and write files themselves;
  `GitHubReleaseFeed` and `UpdateDownloader` make web calls and write the installer from Model.
- `TimeViewModel` and `UpdateViewModel` write files themselves rather than through the `IExportTarget` port, which does
  not exist in the code.
- No feature uses `SettingsSlice<T>`; each reads the whole `TheseusSettings` through `ISettingsStore`.

## Duties

A duty is an instruction Theseus gives one card again and again, on a cadence. The book keeps the duties; a pure
scheduler decides each half minute what each duty should do; the shell's duties part carries the decision out against
the board and records it in the card's History.

### Duties: what is kept

```mermaid
classDiagram
    class DutyBook {
        +EndedKeptFor$ 30 days
        +Changed event
        +All IReadOnlyList~Duty~
        +Live IReadOnlyList~Duty~
        +For(card)
        +Get(id)
        +Find(card, name)
        +Set(card, name, instruction, cadence, end, setBy, cap, quiet) tuple
        +Pause(id, by, reason)
        +Resume(id)
        +End(id, reason)
        +Delete(id)
        +RunNow(id)
        +Ran(id)
        +Skipped(id, reason)
        +Waiting(id, reason)
        +SeenWorking(id)
        +Outcome(id, outcome, detail, failureLimit) tuple
        +QueueRecordFor(card)
        +QueueResumed(card, status)
    }
    class DutyStore {
        +FilePath
        +Load() DutyFile
        +Save(DutyFile) bool
    }
    class DutyFile {
        <<record>>
        +Duties
        +Queue
    }
    class Duty {
        <<record>>
        +Id
        +Card
        +Name
        +Instruction
        +SetBy
        +SetUtc
        +DailyRunCap
        +ThroughQuietHours
        +PausedBy owner, theseus or a card
        +EndedUtc
        +IsPaused
        +IsEnded
    }
    class DutyCadence {
        <<record>>
        +Kind
        +Interval
        +Times
        +Days
        +Every(interval)$
        +At(times, days)$
        +NextAfter(anchor, after, zone)
        +CountBetween(anchor, from, to, zone)
    }
    class DutyCadenceKind {
        <<enumeration>>
        Every
        At
    }
    class DutyEnd {
        <<record>>
        +Kind
        +Date
        +Criterion
    }
    class DutyEndKind {
        <<enumeration>>
        Never
        OnDate
        OnCriterion
    }
    class DutyRunState {
        <<record>>
        +NextDueUtc
        +LastRunUtc
        +LastOutcome
        +RunCount
        +RunsThatDay
        +FailuresInRow
        +DeliveredUtc
        +SeenWorking
        +Waiting
        +RunNowRequested
    }
    class DutyOutcome {
        <<enumeration>>
        Finished
        Crashed
        NotDelivered
    }
    class QueueRecord {
        <<record>>
        +Card
        +LastResumedUtc
        +StatusAtResume
        +ResumesThatDay
    }
    class IClock {
        <<interface>>
        +UtcNow
    }
    DutyBook "1" *-- "*" Duty : keeps in memory
    DutyBook "1" *-- "*" QueueRecord : keeps in memory
    DutyBook --> DutyStore : saves the whole file on every change
    DutyBook --> IClock
    DutyStore ..> DutyFile : reads and writes duties.json
    DutyFile o-- Duty
    DutyFile o-- QueueRecord
    Duty *-- DutyCadence
    Duty *-- DutyEnd
    Duty *-- DutyRunState
    DutyCadence --> DutyCadenceKind
    DutyEnd --> DutyEndKind
    DutyRunState --> DutyOutcome
```

`DutyBook` is the one owner of duties in the process. It is a singleton built by `DutiesModule` over a `DutyStore` on
`duties.json`, and every change is made under its lock and saved whole before `Changed` is raised. A `Duty` is an
immutable record: each change returns a new one with a new `DutyRunState`. Who paused a duty matters: `PausedBy` holds
`owner` (the user), `theseus` (failure limit or a stopped project), or the key of the card whose session paused it, and
only the user can lift the first two. The book also keeps the overnight queue's memory of each card it woke, so the
queue does not wake a card again unless its piece has moved. Ended duties are dropped thirty days after they end.

### Duties: deciding and delivering

```mermaid
classDiagram
    class ShellViewModel {
        <<duties part>>
        +Duties DutyBook
        +TickDuties()
        +Deliver(card, reason, instruction) DutyDelivery
        +RecordDutyEvent(card, text)
        -FollowRuns(book, cards, limit)
        -Act(book, decision)
        -Run(book, duty, missed)
        -ResumeFromQueue(book, settings, cards, given)
        -GatherQueueCandidates(project, pieces, settings, into)
        -MirrorDutiesToProjects(live)
        -HandInFromTheseus(card, instruction)
        -DutyCardOf(card, settings) DutyCard
    }
    class DutyScheduler {
        <<static>>
        +TakeUpLimit$ 10 minutes
        +Decide(duties, cards, settings, now, zone, criterionTicked)$
        +Observe(duty, card, now)$ tuple
    }
    class DutyDecision {
        <<record>>
        +Duty
        +Action
        +Reason
        +Missed
    }
    class DutyAction {
        <<enumeration>>
        None
        Run
        Wait
        Skip
        End
    }
    class DutyCard {
        <<record>>
        +Key
        +Lifecycle
        +IsLive
        +PausedByOwner
        +PausedByCard
        +IsBlocked
        +IsArchived
        +StoppedByOwner
        +IsAsking
        +IsStopping
        +TellWaiting
        +IsBusy
    }
    class OvernightQueue {
        <<static>>
        +Choose(candidates, records, settings, now, zone)$
        +Refusal(candidate, record, settings, now, today)$
        +Instruction(candidate, zone)$
    }
    class QueueCandidate {
        <<record>>
        +Card DutyCard
        +Project
        +ProjectRunning
        +HasUnfinishedPiece
        +WaitsForOwner
        +IsVerifier
    }
    class QueueResume {
        <<record>>
        +Card
        +Status
        +Instruction
    }
    class QueueReasons {
        +Changed(now) reasons that changed
    }
    class DutySettings {
        <<record>>
        +DailyRunCap 24
        +FailureLimit 3
        +QuietHoursOn
        +QuietFrom
        +QuietUntil
        +QueueProjects
        +QueueIdleThreshold 30 min
        +QueueDailyCapPerCard 6
        +IsQuiet(time)
        +QueueIsOn(project)
    }
    class DutyDelivery {
        <<record>>
        +Kind Delivered or Failed
        +Detail
    }
    class DutyRunReason {
        <<enumeration>>
        Duty
        Queue
    }
    class DutyPrompt {
        <<static>>
        +For(duty, changes, missed, zone)$
        +Word(outcome)$
    }
    class ProjectDutyLines {
        <<static>>
        +Line(duty, cardTitle)$
        +Write(text, byObjective)$
    }
    ShellViewModel --> DutyScheduler : asks each look
    ShellViewModel --> OvernightQueue : asks each look
    ShellViewModel *-- QueueReasons
    ShellViewModel ..> DutyCard : builds from each board card
    ShellViewModel ..> DutyPrompt : words the run
    ShellViewModel ..> ProjectDutyLines : mirrors into project.md
    ShellViewModel ..> DutyDelivery : returns from Deliver
    DutyScheduler ..> DutyDecision : returns
    DutyScheduler ..> DutySettings : reads
    DutyDecision --> DutyAction
    OvernightQueue ..> QueueCandidate : filters
    OvernightQueue ..> QueueResume : returns
    QueueCandidate *-- DutyCard
    ShellViewModel ..> DutyRunReason
```

The decisions are pure: `DutyScheduler.Decide` is a function of the live duties, a `DutyCard` per board card, the
duty settings and the clock, and `OvernightQueue.Choose` likewise for the queue. Neither touches the board or a file,
so both are tested on their own. The shell's duties part is the side with effects. It reads each board card into a
`DutyCard`, asks for decisions, and carries out each: `Ran`, `Skipped`, `Waiting` or `End` on the book, and for a run,
`Deliver`. Delivering means handing the instruction in to an open session, or starting a card that has none. What
happened is written to the card's History as a `CardEvent` of kind `Duty`, and to the log. `QueueReasons` remembers why
the queue passed over each card, so the log says it once when the reason changes, not every half minute.

### Duties: windows, tools and use cases around the book

```mermaid
classDiagram
    class DutyBook
    class DutyTools {
        +SetDuty set_duty
        +ListDuties duties
        +PauseDuty pause_duty
        +EndDuty end_duty
        +Call(tool, session, arguments, board, allowed) tuple
    }
    class McpHandler {
        -DutyCall(name, session, arguments)
    }
    class DutyText {
        <<static>>
        +Interval(text)$
        +Times(text)$
        +Days(text)$
        +End(text)$
    }
    class DutiesViewModel {
        +Rows
        +RunNowCommand
        +PauseCommand
        +ResumeCommand
        +EditCommand
        +DeleteCommand
        +AddCommand
        +Reload()
    }
    class DutiesActions {
        <<record>>
        +Book
        +TitleOf
        +Record
        +Edit
        +ConfirmDelete
        +Cards
        +RunNow
        +History
    }
    class DutyEditViewModel {
        +Card
        +Name
        +Instruction
        +Every
        +At
        +Until
        +Refusal
        +Saved
        +Save() bool
    }
    class DutyRowViewModel
    class DutyOptionsViewModel {
        +SetCap(text)
        +SetFailures(text)
        +SetQuiet(text)
        +SetQueue(text)
    }
    class DutyFace {
        <<static>>
        +Lines(duties, zone)$
        +ToolTip(duties, titleOf)$
    }
    class ShellViewModel {
        +OpenDutiesCommand
        +ShowDutiesWindow Action
        +AskDuty Func
        +ConfirmDutyDelete Func
    }
    class DutiesModule {
        +Register(services)
        +Wire(services)
    }
    class ProjectShutdown {
        +Stop(project) bool
        +Resume(name) bool
    }
    class ProjectClosing {
        +Close(project, kind) bool
        +Reopen(name, title) bool
    }
    class ProjectStopScope {
        +DutiesToPause()
    }
    McpHandler --> DutyTools : duty tool calls
    DutyTools --> DutyBook : Set, Pause, End, Find
    DutyTools ..> DutyText : parses every, at, days, until
    ShellViewModel ..> DutiesViewModel : creates per opening
    DutiesViewModel --> DutiesActions
    DutiesActions --> DutyBook
    DutiesViewModel *-- DutyRowViewModel
    DutiesViewModel ..> DutyEditViewModel : creates for Add and Edit
    DutyEditViewModel --> DutyBook : Set on Save
    DutyOptionsViewModel ..> DutySettings : writes through ISettingsStore
    ShellViewModel ..> DutyFace : puts duties on card faces
    DutiesModule ..> DutyBook : builds the singleton
    DutiesModule ..> ShellViewModel : sets Duties and the window delegates
    ProjectShutdown --> ProjectStopScope
    ProjectClosing --> ProjectStopScope
    ProjectShutdown --> DutyBook : Pause by theseus, Resume
    ProjectClosing --> DutyBook : Pause by theseus, Resume
```

Three doors lead into the book. Sessions use the MCP tools: `McpHandler.DutyCall` takes the board snapshot, works out
which cards the calling session may act on (its own and those `workstreams` lists), and passes the call to `DutyTools`,
which parses the cadence with `DutyText` and changes the book. The user uses the Duties window: the shell builds a
`DutiesViewModel` with a `DutiesActions` record of what it may reach (the book, the History, the dialogs), and the
window's buttons act on the book directly. Project use cases are the third door: `ProjectShutdown` and `ProjectClosing`
pause every duty of a project's cards as `theseus`, so no session can lift the pause, and resume exactly those on Start
or Reopen. The limits (daily cap, failure limit, quiet hours, the queue) are in `DutySettings` inside the one settings
document, changed through `DutyOptionsViewModel` in Options.

### A duty's life

```mermaid
stateDiagram-v2
    [*] --> Live : Set by a session or the user
    Live --> PausedByCard : pause_duty from a session
    Live --> PausedByOwner : Pause in the Duties window
    Live --> PausedByTheseus : failure limit reached, or its project stopped or closed
    PausedByCard --> Live : Resume, or set_duty again by a session
    PausedByOwner --> Live : Resume by the user only
    PausedByTheseus --> Live : Resume by the user, or the project started or reopened
    Live --> Ended : End, card archived, end date, criterion ticked
    PausedByCard --> Ended : End
    PausedByOwner --> Ended : End
    PausedByTheseus --> Ended : End
    Live --> [*] : Delete
    Ended --> [*] : dropped 30 days after it ended
```

A paused duty is not looked at, except that Run now runs it once while it stays paused. `set_duty` from a session
resumes a duty a session paused, but a duty the user or Theseus paused stays paused and the tool's answer says so.

### One run of a duty

```mermaid
stateDiagram-v2
    state "Not due" as NotDue
    state "Due" as Due
    state "Held back, Waiting set" as Held
    state "Given, not yet taken" as Given
    state "Taken, SeenWorking" as Taken
    [*] --> NotDue : Set works out NextDueUtc
    NotDue --> Due : NextDueUtc passes, or RunNow
    Due --> Held : Decide says Wait
    Held --> Due : the reason clears at a later look
    Due --> NotDue : Decide says Skip, NextDueUtc moves on
    Due --> Given : Decide says Run, Ran then Deliver
    Given --> NotDue : delivery failed, Outcome NotDelivered
    Given --> Taken : Observe sees the card working
    Given --> NotDue : not taken within 10 minutes, Outcome NotDelivered
    Given --> NotDue : session lost, Outcome Crashed
    Taken --> NotDue : card no longer working, Outcome Finished
    Taken --> NotDue : session lost, Outcome Crashed
```

There is no run-state enumeration: these states are read from `DutyRunState`'s fields (`DeliveredUtc`, `SeenWorking`,
`Waiting`, `NextDueUtc`). Theseus, not the session, judges how a run went. `Ran` is recorded before `Deliver`, so a
delivery that throws counts as a failed run rather than being tried again at every look. Each outcome other than
Finished adds one to `FailuresInRow`; at the failure limit, three by default, the book pauses the duty as `theseus`.

### The overnight queue's checks

```mermaid
flowchart TD
    A([A current piece's card in a project]) --> B{Queue on for this project?}
    B -- no --> X([Passed over, reason kept])
    B -- yes --> C{Project running, piece unfinished, not a verifier?}
    C -- no --> X
    C -- yes --> D{Piece waits for the user?}
    D -- yes --> X
    D -- no --> E{Archived, paused, blocked, stopped or handing over?}
    E -- yes --> X
    E -- no --> F{Session open and idle, no question open?}
    F -- no --> X
    F -- yes --> G{Idle longer than the threshold?}
    G -- no --> X
    G -- yes --> H{Piece moved since the queue last woke it?}
    H -- no --> X
    H -- yes --> I{Under the daily cap for the card?}
    I -- no --> X
    I -- yes --> W([QueueResume: carry on with the next step])
```

This is `OvernightQueue.Refusal` as an activity: the first check that fails is the reason recorded. The queue is a
built-in duty of a project, off until the user switches it on for that project in Options. It never starts a stopped
card, only wakes an open one.

### S1. A session sets a duty with set_duty

```mermaid
sequenceDiagram
    participant Session as Card session
    participant Http as McpHttpServer
    participant Handler as McpHandler
    participant Snap as BoardSnapshotSource
    participant Tools as DutyTools
    participant Book as DutyBook
    participant Store as DutyStore
    participant Disp as Dispatcher
    participant Shell as ShellViewModel
    Session->>Http: tools/call set_duty(card, name, every or at, until)
    Http->>Handler: Handle(sessionId, body)
    Handler->>Snap: Current
    Handler->>Handler: Controllable(session, board)
    Handler->>Tools: Call(set_duty, session, arguments, board, allowed)
    alt card not the session's own nor one it may control
        Tools-->>Handler: refused, not a card you may set duties on
    else every and at both or neither given, or text not parsed by DutyText
        Tools-->>Handler: refused, with an example of what to give
    else criterion end on a card in no project
        Tools-->>Handler: refused, only a card in a project
    else accepted
        Tools->>Book: Find(card, name)
        Tools->>Book: Set(card, name, instruction, cadence, end, setBy, cap, quiet)
        Book->>Store: Save(DutyFile)
        Book-->>Shell: Changed event, posted to ShowDuties
        opt the session had paused it before
            Tools->>Book: Resume(id)
        end
        Tools->>Disp: BeginInvoke RecordDutyEvent(card, Set duty ...)
        Disp->>Shell: RecordDutyEvent appends a CardEvent
        Tools-->>Handler: Set duty, next run at, or stays paused by the user
    end
    Handler-->>Session: tool result
```

The tool runs on the server's thread. It never touches a view model: it reads the board through the published
snapshot, and the book is thread-safe. Only the History line goes through the window's dispatcher, because the shell
writes it. The card face updates when the book's `Changed` reaches `ShowDuties`.

### S2. The user adds or changes a duty

```mermaid
sequenceDiagram
    actor User
    participant Shell as ShellViewModel
    participant Module as DutiesModule delegates
    participant List as DutiesViewModel
    participant Edit as DutyEditViewModel
    participant Book as DutyBook
    User->>Shell: OpenDutiesCommand, or Duties on a card
    Shell->>Shell: OpenDuties(scope, shows, card)
    Shell->>List: new DutiesViewModel(DutiesActions, scope, shows, card)
    Shell->>Module: ShowDutiesWindow(model)
    Module->>Module: new DutiesWindow(model).ShowDialog()
    User->>List: Add or Edit
    List->>Edit: new DutyEditViewModel(duty, card, cards, book, history)
    List->>Module: actions.Edit(model), AskDuty opens DutyEditWindow
    User->>Edit: OK
    Edit->>Edit: Validate cadence, end and cap
    alt the text is not a cadence, date or number
        Edit-->>User: Refusal shown, the dialog stays open
    else valid
        Edit->>Book: Set(card, name, instruction, cadence, end, null, cap, quiet)
        Book-->>Edit: duty, or a refusal
        Edit-->>Module: true when saved
        List->>List: actions.Record(card, Duty set by you)
        List->>List: Notice with the next run, Reload()
    end
```

A duty set in the window has no `SetBy`, which marks it as the user's. The window acts on the book itself; the
shell's next look sees the new duty like any other.

### S3. A due duty is handed to an open session

```mermaid
sequenceDiagram
    participant Timer as DispatcherTimer, 30 s
    participant Shell as ShellViewModel
    participant Sched as DutyScheduler
    participant Book as DutyBook
    participant Events as CardEventLog
    participant Tells as Tells StopRequestStore
    participant Console as session console
    Timer->>Shell: TickDuties()
    Shell->>Shell: DutyCardOf each board card, with the settings read once
    Shell->>Shell: FollowRuns(book, cards, limit), see S6
    Shell->>Sched: Decide(book.Live, cards, settings, now, zone, CriterionTicked)
    Sched-->>Shell: DutyDecision Run, missed
    Shell->>Shell: Run(book, duty, missed)
    Shell->>Events: For(card) since the last run
    Shell->>Shell: DutyPrompt.For(duty, changes, missed, zone)
    Shell->>Book: Ran(id)
    Shell->>Shell: SafeDeliver then Deliver(card, Duty, text)
    Shell->>Shell: HandInFromTheseus(card, instruction)
    alt stop hook not installed, or no session to hand it to
        Shell-->>Shell: DutyDelivery.Failed(reason)
        Shell->>Book: Outcome(id, NotDelivered, reason, limit)
    else handed in
        Shell->>Tells: Queue(card, title, sessionId, instruction, now)
        Shell->>Console: Wake(step, HandInMarker)
        Shell->>Events: Duty run n given, handed in
    end
    Shell->>Shell: ResumeFromQueue, then ShowDuties and MirrorDutiesToProjects
```

The duty look runs on the window's thread, from the timer every thirty seconds and as the last-but-one step of every
board refresh, because a turn ending is what lets a waiting duty go. A card given a run in a look is busy for the rest
of it, so a second duty on the same card, or the queue, waits for the next look. The instruction is left as a tell for
the stop hook to give at the end of the session's turn, and the console is woken so an idle session takes it at once.

### S4. A due duty starts a card with no session

```mermaid
sequenceDiagram
    participant Shell as ShellViewModel
    participant Book as DutyBook
    participant Launcher as LaunchCoordinator
    participant Runs as IRunLog
    Shell->>Book: Ran(id)
    Shell->>Shell: Deliver(card, Duty, text), card not live
    Shell->>Shell: StartForSession(workstream with StartInstruction, Duty)
    Shell->>Runs: count runs of the card
    Shell->>Shell: StartMany(workstreams, Resume, explain false)
    alt project closed, launch refused, or nothing started
        Shell-->>Shell: did not start, with the reason from the notice
        Shell->>Book: Outcome(id, NotDelivered, reason, limit)
    else started
        Shell->>Launcher: Launch(workstream, plan path, Resume)
        Launcher-->>Shell: session id
        Shell->>Runs: count grew
        Shell-->>Shell: DutyDelivery.Delivered(started)
    end
```

A card with no open session is started with the duty's instruction as its opening prompt, through the same start the
board's Start button uses. The overnight queue never does this: for a queue resume `Deliver` refuses a card that is not
open.

### S5. A due duty is held back or skipped

```mermaid
sequenceDiagram
    participant Shell as ShellViewModel
    participant Sched as DutyScheduler
    participant Book as DutyBook
    participant Events as CardEventLog
    Shell->>Sched: Decide(live, cards, settings, now, zone)
    alt card paused by the user or a card, blocked, stopped by the user, or daily cap reached
        Sched-->>Shell: Skip, reason
        Shell->>Book: Skipped(id, reason), NextDueUtc moves on
        Shell->>Events: Duty skipped, reason
    else quiet hours, handing over, asking, busy, instruction not yet taken, session unreadable
        Sched-->>Shell: Wait, reason
        alt reason differs from the one already recorded
            Shell->>Book: Waiting(id, reason)
        end
    else a second run for a card already given one this look
        Shell->>Shell: decision turned into Wait, card busy
    end
```

A skip gives up this run and moves to the next due time; a wait keeps the run due and looks again in thirty seconds.
Waits are logged only when their reason changes, so a duty held through the night by quiet hours writes one line.

### S6. A run is followed to its outcome

```mermaid
sequenceDiagram
    participant Shell as ShellViewModel
    participant Sched as DutyScheduler
    participant Book as DutyBook
    participant Events as CardEventLog
    loop each live duty with DeliveredUtc set
        Shell->>Sched: Observe(duty, card, now)
        alt card seen working, still working
            Sched-->>Shell: no outcome, seen
            Shell->>Book: SeenWorking(id)
        else seen working, now idle, asking or ended
            Sched-->>Shell: Finished
            Shell->>Book: Outcome(id, Finished, null, limit)
        else not taken up within TakeUpLimit
            Sched-->>Shell: NotDelivered
            Shell->>Book: Outcome(id, NotDelivered, detail, limit)
        else session became a ghost
            Sched-->>Shell: Crashed
            Shell->>Book: Outcome(id, Crashed, detail, limit)
        end
        Shell->>Events: Duty run n finished, not delivered or crashed
        opt FailuresInRow reached the failure limit
            Book-->>Shell: paused by theseus
            Shell->>Events: paused by Theseus after n failed runs
            Shell->>Shell: Warn on the status bar
        end
    end
```

A short turn can start and finish between two looks, so a change of the card's status after delivery counts as taking
the run, provided the tell was taken too.

### S7. The user presses Run now

```mermaid
sequenceDiagram
    actor User
    participant List as DutiesViewModel
    participant Book as DutyBook
    participant Shell as ShellViewModel
    User->>List: RunNowCommand on the ticked duties
    loop each ticked duty
        List->>Book: RunNow(id), RunNowRequested set
        List->>List: actions.Record(card, run now by you)
    end
    List->>Shell: actions.RunNow, which is TickDuties()
    Shell->>Shell: Decide treats RunNowRequested as due, even paused or in quiet hours
    List->>Book: Get(id) for each
    alt given in this look
        List-->>User: Notice, was given to the card
    else held back
        List-->>User: Notice, runs as soon as the card allows, with the wait reason
    end
```

Run now still respects what would make a run pointless or harmful: a card that is busy, asking or handing over waits.

### S8. A duty ends on its own

```mermaid
sequenceDiagram
    participant Shell as ShellViewModel
    participant Sched as DutyScheduler
    participant Reads as BackgroundProjectReads
    participant Book as DutyBook
    participant File as project.md via WriteProjectFile
    Shell->>Sched: Decide(live, cards, settings, now, zone, CriterionTicked)
    opt duty ends on a criterion
        Sched->>Shell: CriterionTicked(duty)
        Shell->>Reads: Current project reading, its objectives' criteria
        Shell-->>Sched: ticked or not
    end
    alt card archived, end date reached, or criterion ticked
        Sched-->>Shell: End, reason
        Shell->>Book: End(id, reason)
        Shell->>Shell: Record, Duty ended, reason
    else card missing from the board
        Sched-->>Shell: None, nothing ends while the board loads
    end
    Shell->>Shell: MirrorDutiesToProjects(live)
    alt the Duty lines differ from the live duties
        Shell->>File: ProjectDutyLines.Write(text, byObjective)
    else the file moved on meanwhile
        File-->>Shell: ProjectEditRefusedException, tried at the next look
    end
```

Each project file carries a `Duty:` line per live duty under the objective whose table names the duty's card. The shell
rewrites them only when they differ, so a file that cannot be written now is tried again thirty seconds later.

### S9. The overnight queue wakes an idle card

```mermaid
sequenceDiagram
    participant Shell as ShellViewModel
    participant Queue as OvernightQueue
    participant Reasons as QueueReasons
    participant Book as DutyBook
    Note over Shell: each projects read calls GatherQueueCandidates
    Shell->>Shell: ResumeFromQueue(book, settings, cards, given)
    alt no project has the queue on
        Shell-->>Shell: nothing, logged once when it turns off
    else on
        Shell->>Shell: refresh each candidate with this look's DutyCard
        Shell->>Queue: Refusal(candidate, record, settings, now, today) for each
        Shell->>Reasons: Changed(reasons)
        Reasons-->>Shell: only the reasons that changed, logged
        Shell->>Queue: Choose(fresh, book.QueueRecordFor, settings, now, zone)
        loop each QueueResume
            Shell->>Shell: SafeDeliver(card, Queue, instruction)
            Shell->>Book: QueueResumed(card, status)
            Shell->>Shell: RecordDutyEvent, resumed or could not resume
        end
    end
```

The candidates come from the last read of the projects, but each card's state is this look's, so a card paused, asking
or stopped since then is not woken. A resume is recorded whether it reached the card or not, so a card the queue cannot
reach is not tried every half minute.

### S10. Stopping a project pauses its duties

```mermaid
sequenceDiagram
    actor User
    participant Shell as ShellViewModel
    participant Stop as ProjectShutdown
    participant Scope as ProjectStopScope
    participant Run as ProjectRun
    participant Book as DutyBook
    participant Settings as ISettingsStore
    User->>Shell: Stop on a project card
    Shell->>Stop: Stop(project)
    Stop->>Scope: members, DutiesToPause()
    Stop->>Shell: confirm once, naming what runs and the duties
    alt Cancel
        Stop-->>Shell: false, nothing changes
    else Stop
        Stop->>Run: Stop(project), cards asked to hand over
        loop each duty of a member card
            Stop->>Book: Pause(id, theseus, its project is stopped)
        end
        Stop->>Settings: Write, ProjectStops.Stop with the paused duty ids
    end
    User->>Shell: Start on the project later
    Shell->>Stop: Resume(name)
    Stop->>Book: Resume(id) for each duty still paused by theseus
```

`ProjectClosing` does the same for Close and Archive, and Reopen resumes exactly the duties the close paused. Because
the pause is by `theseus`, a session's `set_duty` cannot lift it.

### S11. Theseus restarts with duties due

```mermaid
sequenceDiagram
    participant Comp as TheseusComposition
    participant Module as DutiesModule
    participant Book as DutyBook
    participant Store as DutyStore
    participant Shell as ShellViewModel
    participant Sched as DutyScheduler
    Comp->>Module: Register(services), DutyBook singleton on duties.json
    Comp->>Module: Wire(services), which resolves the book
    Module->>Book: new DutyBook(store, clock)
    Book->>Store: Load()
    alt file unreadable
        Store-->>Book: empty, StoreHealth told, every later save refused so the file is kept
    else read
        Store-->>Book: duties and queue records, ended ones older than 30 days dropped
    end
    Module->>Shell: Duties = book
    Shell->>Shell: DispatcherTimer started, Changed hooked to ShowDuties
    Shell->>Sched: first look, Decide
    Sched->>Sched: missed = Cadence.CountBetween(SetUtc, NextDueUtc, now)
    Sched-->>Shell: Run with missed count
    Shell->>Shell: DutyPrompt says how many runs were missed, one run catches up
```

Duties are kept on disk, so they survive a restart of Theseus or the machine. A run given before the restart and never
followed is still `Given`; the first look's `Observe` settles it as finished, not taken, or crashed. Runs missed while
Theseus was closed are not replayed one by one: one run is given, and its prompt says how many were missed.

## Time

No one reports a duration. Theseus samples what is in front of the user and which sessions are working, writes
intervals, and every report reads those intervals again.

### Time: how it is recorded

```mermaid
classDiagram
    class AttentionSampler {
        +Interval$ 5 s
        +IdleAfter$ 5 min
        +Sampled event
        +Start()
        +Dispose()
        +FocusOf(handle, shell)$
        -SampleAsync()
    }
    class AttentionSampling {
        <<static>>
        +Sample(at, terminalInFront, tab, workstreams, live, context)$
    }
    class AttentionContext {
        <<record>>
        +Theseus TheseusFocus
        +SessionCards
        +StampOf
        +Zone
    }
    class TheseusFocus {
        <<record>>
        +Card
        +Project
    }
    class AttentionSample {
        <<record>>
        +BusySessions
        +AttendingSession
        +AttendingSource
        +AttendingStamp
        +Offset
    }
    class BusySession {
        <<record>>
        +Workstream
        +SessionId
        +Stamp
    }
    class AttentionStamp {
        <<record>>
        +Project
        +PieceId
        +Stage
    }
    class AttentionRecorder {
        +Observe(sample) closed intervals
        +Flush(at)
        +OpenIntervals()
        +DrainGaps()
    }
    class AttentionInterval {
        <<record>>
        +Kind Attended or Machine
        +Workstream
        +Start
        +End
        +Session
        +Project
        +PieceId
        +Stage
        +Offset
        +Source
    }
    class AttentionLog {
        +Append(intervals)
        +Read()
    }
    class AttentionCheckpoint {
        +Every$ 60 s
        +IsDue(at)
        +Write(open, at)
        +Close(at)
        +Recover(now, offset) tuple
    }
    class AttentionGap {
        <<record>>
        +From
        +To
        +Reason
    }
    class SessionCards {
        +Current() session to card
    }
    class IClaudeSessionRegistry {
        <<interface>>
        +Read() Live sessions
    }
    AttentionSampler --> IClaudeSessionRegistry : which sessions are live
    AttentionSampler --> SessionCards : which card a session belongs to
    AttentionSampler ..> AttentionSampling : one sample per tick
    AttentionSampler *-- AttentionRecorder
    AttentionSampler --> AttentionLog : attention.jsonl
    AttentionSampler --> AttentionCheckpoint : attention-open.json
    AttentionSampler ..> AttentionGap : attention-gaps.jsonl
    AttentionSampling ..> AttentionContext
    AttentionContext --> TheseusFocus
    AttentionSampling ..> AttentionSample : returns
    AttentionSample *-- BusySession
    BusySession --> AttentionStamp
    AttentionRecorder ..> AttentionInterval : closes
    AttentionInterval ..> AttentionStamp : stamped from
```

`AttentionSampler` is the only piece with the desktop in it: the foreground window, the last keyboard or mouse input,
the selected terminal tab and Theseus's own windows. It hands what it saw to `AttentionSampling.Sample`, a pure
function that says who is attended and which sessions are busy, each with its card, project, piece and stage.
`AttentionRecorder` turns the stream of samples into intervals: an interval stays open while the same thing is seen,
and closes when it changes or when sampling stops for longer than four sample periods. Attended time follows the one
window in front and stops after five minutes without input; machine time is kept per busy session and may overlap, so
the two are never added.

### Time: work marks, runs and queries

```mermaid
classDiagram
    class McpHandler {
        -StartWork(session, arguments)
        -StopWork(session)
        -TimeFor(arguments)
    }
    class ProjectTools {
        -NowAt(session, member, reading, arguments)
    }
    class StageReportBook {
        +Report(card, report)
        +NowAtOf(card) SessionStageReport
    }
    class WorkLog {
        +Append(WorkMark)
        +Read()
    }
    class WorkMark {
        <<record>>
        +SessionId
        +Workstream
        +Kind Start or Stop
        +Issue
        +Summary
        +At
    }
    class StaleStarts {
        <<static>>
        +IdleFor$ 8 h
        +Due(marks, intervals, now)$
    }
    class RunLedger {
        +Read() RunRecord list
    }
    class MachineTime {
        <<static>>
        +Merge(intervals, runs)$
    }
    class IssueTimeCalculator {
        <<static>>
        +For(issue, marks, intervals, from, to, now, lockWaits)$ IssueTime
    }
    class IssueTime {
        <<record>>
        +Attended
        +Machine
        +AttendedInTheseus
        +AttendedInTerminal
        +Workstreams
    }
    class LockWaits {
        <<static>>
        +From(history, cards)$
    }
    class TimeModule {
        +Measured(services)
        +WireRecording(services)
        +WireTimeWindow(services)
    }
    McpHandler --> WorkLog : start_work and stop_work append
    McpHandler ..> IssueTimeCalculator : time_for
    IssueTimeCalculator ..> IssueTime
    IssueTimeCalculator ..> LockWaits : machine time waiting on a lock is taken out
    ProjectTools --> StageReportBook : now_at
    TimeModule ..> StageReportBook : stamps each sample with the stage
    TimeModule ..> StaleStarts : every 10 min
    TimeModule ..> MachineTime : attention plus headless runs
    MachineTime ..> RunLedger
    StaleStarts ..> WorkMark : Stop marks to append
```

Sessions say what they work on and never how long. `now_at` records the stage of the card's piece in the
`StageReportBook`, which the sampler's stamp reads, so every interval carries its piece and stage. `start_work` and
`stop_work` append work marks to `work.jsonl`: each mark is a moment, never a length. Headless runs have no window to
sample, so their machine time comes from the run ledger and `MachineTime.Merge` folds it into the sampled intervals
with overlaps removed. `TimeModule` is where these are joined: it builds the sampler with a stamp function over the
projects and the stage reports, starts the stale-start timer, and gives the shell the `TimeSource` the Time window
reads.

### Time: the Time window's model

```mermaid
classDiagram
    class TimeViewModel {
        +RangeKind
        +Project
        +Card
        +FirstGroup
        +SecondGroup
        +Measures
        +Rows
        +Details
        +IsOpen
        +RefreshCommand
        +ExportExcelCommand
        +ExportCsvCommand
        +CopyMarkdownCommand
        +CopyWorklogAttendedCommand
        +ExportSelectedCommand
        +AskSavePath Func
        +SetClipboard Action
        +Refresh()
        +DrillInto(row)
    }
    class TimeData {
        <<record>>
        +Facts
        +Runs
        +Open
        +Gaps
        +Breaks
    }
    class TimeFactBuilder {
        <<static>>
        +Build(intervals, marks, lockWaits, cards, memberOf, zone, now)$
    }
    class TimeFact {
        <<record>>
        +Kind
        +Start
        +End
        +Day
        +Card
        +Project
        +Issue
        +PieceId
        +Stage
    }
    class TimeQuery {
        <<record>>
        +Filter
        +GroupBy up to 3
        +Measures
        +Run(TimeData) TimeTable
    }
    class TimeFilter {
        <<record>>
        +Range
        +Project
        +Card
        +Kind
    }
    class TimeTable {
        <<record>>
        +Rows
        +Total
        +Facts
        +Runs
        +AttendedNotMeasured
    }
    class TimeRowViewModel
    class TimeExcel {
        <<static>>
        +Write(table, facts, grain, caveats, at, stream)$
    }
    class TimeCsv {
        <<static>>
        +Summary(table)$
        +Detail(facts)$
    }
    class TimeCopy {
        <<static>>
        +Markdown(table)$
        +TabSeparated(table)$
    }
    class WorklogText {
        <<static>>
        +For(facts, kind, notMeasured)$
    }
    class TimeCaveats {
        <<static>>
        +For(data, table)$
    }
    TimeViewModel ..> TimeData : loads through the shell's TimeSource
    TimeData *-- TimeFact
    TimeFactBuilder ..> TimeFact : makes
    TimeViewModel ..> TimeQuery : builds from its filter bar
    TimeQuery *-- TimeFilter
    TimeQuery ..> TimeTable : produces
    TimeViewModel *-- TimeRowViewModel : one per TimeRow
    TimeViewModel ..> TimeExcel
    TimeViewModel ..> TimeCsv
    TimeViewModel ..> TimeCopy
    TimeViewModel ..> WorklogText
    TimeViewModel ..> TimeCaveats : status line
```

The Time window reads every record again and writes nothing back. One query, made of a filter, up to three groupings
and the chosen measures, produces one table, and the screen, the CSV file, the Excel workbook and the copies are all
written from that table, so they always agree. The view model asks the window for a save path and for the clipboard
through two delegates the `TimeWindow` sets, and writes the chosen file itself.

### S12. Attended and machine time are sampled

```mermaid
sequenceDiagram
    participant Timer as DispatcherTimer, 5 s
    participant Sampler as AttentionSampler
    participant Win as Win32 and TerminalWindows
    participant Reg as IClaudeSessionRegistry
    participant Sampling as AttentionSampling
    participant Rec as AttentionRecorder
    participant Log as AttentionLog
    participant Gaps as attention-gaps log
    participant Check as AttentionCheckpoint
    Timer->>Sampler: SampleAsync()
    Sampler->>Win: GetForegroundWindow, GetLastInputInfo
    alt no input for 5 minutes
        Sampler->>Sampler: nobody present, no attended time
    else a terminal in front
        Sampler->>Win: SelectedTab(foreground), off the window's thread
    else a Theseus window in front
        Sampler->>Sampler: FocusOf(handle), the card or project shown
    end
    Sampler->>Reg: Read().Live, off the window's thread
    Sampler->>Sampling: Sample(at, terminalInFront, tab, workstreams, live, context)
    Sampling-->>Sampler: AttentionSample, attended and busy, each stamped
    Sampler->>Rec: Observe(sample)
    Rec-->>Sampler: intervals that closed
    Sampler->>Log: Append(closed)
    Sampler->>Gaps: Append(DrainGaps())
    opt a minute since the last checkpoint
        Sampler->>Check: Write(OpenIntervals(), at)
    end
    Sampler->>Sampler: Sampled event, piece events watched
```

A sample that cannot read the registry or a file is skipped and logged at debug level; the next one five seconds later
carries on. A sample that is still running when the next tick comes is not started twice.

### S13. Time is attributed to a piece and its stage

```mermaid
sequenceDiagram
    participant Session as Card session
    participant Tools as ProjectTools
    participant Reports as StageReportBook
    participant Pieces as PieceEvents
    participant Sampler as AttentionSampler
    participant Module as TimeModule StampOf
    participant Rec as AttentionRecorder
    Session->>Tools: now_at(stage, doing)
    alt stage not in the piece's pipeline, or doing too long
        Tools-->>Session: refused, with the stages it has
    else accepted
        Tools->>Reports: Report(card, SessionStageReport)
        Tools->>Pieces: Stage(card, member, stage, doing)
        Tools-->>Session: Recorded, shown until the next now_at
    end
    Sampler->>Module: StampOf(workstream) at each sample
    Module->>Module: project, PieceOf(card), Reports.NowAtOf(card).Stage
    Module-->>Sampler: AttentionStamp
    Sampler->>Rec: Observe(sample with the stamp)
    alt the stamp differs from the open interval's
        Rec-->>Sampler: the old interval closes, a new one opens
    end
```

Changing stage with `now_at` changes the stamp, and a changed stamp closes the open interval, so time before and after
the change is attributed to the right stage without anyone saying when it changed.

### S14. Theseus stops or crashes while time is open

```mermaid
sequenceDiagram
    participant App as StartupState
    participant Sampler as AttentionSampler
    participant Rec as AttentionRecorder
    participant Check as AttentionCheckpoint
    participant Log as AttentionLog
    participant Gaps as attention-gaps log
    alt Theseus closes normally
        App->>Sampler: Dispose()
        Sampler->>Rec: Flush(now)
        Sampler->>Log: Append(open intervals, closed now)
        Sampler->>Check: Close(now)
    else Theseus is killed, crashes or the machine stops
        Note over Check: attention-open.json holds what was open at the last minute
    end
    App->>Sampler: Start() on the next run
    Sampler->>Check: Recover(now, offset)
    alt the checkpoint was closed
        Check-->>Sampler: nothing left open
    else left open
        Check-->>Sampler: the open intervals ended at the checkpoint, and a gap to now
        Sampler->>Log: Append(intervals)
        Sampler->>Gaps: Append(gap, not measured)
    end
```

At most a minute of time is lost on a crash, and the time Theseus was not running is written down as not measured,
never as idle, so a report can say why a day's figures are low.

### S15. A session marks its issue, and a forgotten start is stopped

```mermaid
sequenceDiagram
    participant Session as Card session
    participant Handler as McpHandler
    participant Work as WorkLog
    participant Timer as Timer, every 10 min
    participant Module as TimeModule
    participant Stale as StaleStarts
    Session->>Handler: start_work(issue, summary)
    alt not a tracker key
        Handler-->>Session: refused, give a key such as ABC-123
    else
        Handler->>Work: Append(WorkMark Start, issue, now)
        Handler-->>Session: working on the issue, Theseus measures the time
    end
    Session->>Handler: stop_work()
    alt no issue open for this session
        Handler-->>Session: nothing to stop
    else
        Handler->>Work: Append(WorkMark Stop, now)
    end
    Timer->>Module: tick
    Module->>Stale: Due(Work.Read(), Measured(), now)
    Stale-->>Module: a Stop for each open start whose card has had no time for 8 hours
    Module->>Work: Append(stop) for each
```

A start left open by a session that ended or forgot is closed by Theseus once its card has had no attended or machine
time for eight hours, with the summary `auto: idle`, so a worklog never runs on over a weekend.

### S16. A session asks time_for for a worklog

```mermaid
sequenceDiagram
    participant Session as Card session
    participant Handler as McpHandler
    participant Work as WorkLog
    participant Module as TimeModule Measured
    participant Calc as IssueTimeCalculator
    participant Breaks as MethodBreaks
    Session->>Handler: time_for(issue, from, to)
    alt bad key, bad date, or to not after from
        Handler-->>Session: refused, with the form expected
    else
        Handler->>Work: Read()
        Handler->>Module: attention with headless runs merged
        Handler->>Calc: For(issue, marks, intervals, from, to, now, lockWaits)
        Calc-->>Handler: IssueTime attended, machine, by place
        Handler->>Breaks: AttendedIsUnmeasured(from, to, breaks)
        Handler-->>Session: attended and machine minutes, never added
    end
    Session-->>Session: shows both to the user, who chooses which to log
```

The figure goes to the user, not straight to a worklog: they choose attended or machine time and approve it. A span
that crosses a change in how time was measured is labelled as such rather than shown as zero.

### S17. The Time window is refreshed and exported

```mermaid
sequenceDiagram
    actor User
    participant Main as MainWindow
    participant VM as TimeViewModel
    participant Shell as ShellViewModel TimeSource
    participant Builder as TimeFactBuilder
    participant Query as TimeQuery
    participant Win as TimeWindow
    participant Excel as TimeExcel
    User->>VM: OpenCommand, Ctrl+J
    VM-->>Main: IsOpen changed
    Main->>Win: new TimeWindow with DataContext VM, Show()
    User->>VM: RefreshCommand, or a filter change
    VM->>Shell: load(range)
    Shell->>Builder: Build(measured, work marks, lock waits, cards, memberOf, zone, now)
    Shell-->>VM: TimeData facts, runs, open time, gaps, breaks
    VM->>Query: Run(data)
    Query-->>VM: TimeTable
    VM->>VM: Rows, Details, Status from TimeCaveats
    alt a record file cannot be read
        VM-->>User: Notice, the time records could not be read
    end
    User->>VM: ExportExcelCommand
    VM->>Win: AskSavePath(name, filter)
    alt cancelled
        Win-->>VM: null, nothing written
    else chosen
        VM->>Excel: Write(table, facts, grain, caveats, now, stream)
        VM-->>User: Saved to path, or Could not save, reason
    end
```

The data is loaded again only when the range changes or Refresh is pressed; changing a grouping or a measure re-runs
the query over what is loaded. Copy as worklog uses `WorklogText` over the ticked rows' facts.

## Updates

Theseus checks the public releases with no token, a minute after start and every six hours, and installs one only when
the user presses Update.

### Updates: the object model

```mermaid
classDiagram
    class UpdatesModule {
        +Wire(services)
        -SayLastInstall(shell, logs)
    }
    class UpdateViewModel {
        +Offer AvailableRelease
        +Status
        +IsDownloading
        +DownloadProgress
        +UpdateCommand
        +LaterCommand
        +CheckNowCommand
        +CancelDownloadCommand
        +CheckQuietlyAsync()
        +CheckForRefreshAsync()
        +CheckNowAsync()
        +InstallFailed(why)
        -UpdateAsync()
        -Consider(latest)
    }
    class IReleaseFeed {
        <<interface>>
        +LatestAsync(token)
        +DownloadAsync(uri, progress, token)
    }
    class GitHubReleaseFeed {
        +InstallerAsset$ Theseus.msi
        +ChecksumsAsset$ SHA256SUMS.txt
        +LatestAsync(token)
        +Newest(json)$
    }
    class AvailableRelease {
        <<record>>
        +Version
        +Installer
        +Checksums
        +Page
    }
    class UpdatePolicy {
        <<static>>
        +IsNewer(current, candidate)$
    }
    class UpdateDownloader {
        <<static>>
        +FetchAsync(feed, release, directory, signature, token, progress)$
    }
    class Sha256Sums {
        <<static>>
        +HashFor(sums, fileName)$
        +Matches(bytes, expected)$
    }
    class IInstallerSignature {
        <<interface>>
        +Refusal(path)
    }
    class NoSignatureCheck
    class AuthenticodeSignature
    class UpdateInstaller {
        <<static>>
        +Start(msi, relaunch, processId, logs)$
        +Script(...)$
    }
    class InstallResult {
        <<record>>
        +Command
        +Ending
        +Log
        +Installed
        +Failure
    }
    UpdatesModule ..> GitHubReleaseFeed : builds
    UpdatesModule ..> UpdateViewModel : builds, sets shell.Updates
    UpdatesModule ..> UpdateInstaller : the install delegate
    UpdatesModule ..> InstallResult : reads install-result.txt at start
    UpdateViewModel --> IReleaseFeed
    UpdateViewModel --> IInstallerSignature
    UpdateViewModel ..> UpdatePolicy
    UpdateViewModel ..> UpdateDownloader
    IReleaseFeed <|.. GitHubReleaseFeed
    IReleaseFeed ..> AvailableRelease
    UpdateDownloader ..> Sha256Sums
    UpdateDownloader ..> IInstallerSignature
    IInstallerSignature <|.. NoSignatureCheck
    IInstallerSignature <|.. AuthenticodeSignature
```

`UpdateViewModel` holds the offer and drives a download, but knows neither GitHub nor `msiexec`: it is given an
`IReleaseFeed`, a signature check and an `install` delegate. `UpdatesModule` supplies them: the GitHub feed (which
includes pre-releases only when the setting is on), no signature check, and a delegate that hands the installer to
`UpdateInstaller` and closes the main window. An installer is used only if its SHA-256 matches the one published
with the release, which is what guards an update while the signature check accepts every installer. Theseus cannot
replace its own files or run elevated, so a small PowerShell helper waits for it to exit, runs `msiexec` elevated,
writes the result to the logs folder and starts Theseus again.

### The update offer's states

```mermaid
stateDiagram-v2
    [*] --> NoOffer
    NoOffer --> Offered : a check finds a newer version not put aside
    Offered --> NoOffer : Later, the version is put aside
    Offered --> NoOffer : a check finds nothing newer
    Offered --> Downloading : Update
    Downloading --> Offered : cancelled or refused, nothing installed
    Downloading --> Preparing : downloaded and verified
    Preparing --> Installing : data snapshot taken
    Installing --> Offered : helper could not start, InstallFailed
    Installing --> [*] : helper started, Theseus closes
```

### S18. The timed check for a new version

```mermaid
sequenceDiagram
    participant Timer as DispatcherTimer
    participant VM as UpdateViewModel
    participant Feed as GitHubReleaseFeed
    participant Policy as UpdatePolicy
    Timer->>Timer: first tick after 1 minute, then every 6 hours
    Timer->>VM: CheckQuietlyAsync()
    VM->>VM: CheckAsync, skipped while busy
    VM->>Feed: LatestAsync(token)
    alt network or JSON failure
        Feed-->>VM: exception
        VM->>VM: logged as a warning, nothing said on screen
    else a release
        Feed-->>VM: AvailableRelease, newest with an installer, drafts never
        VM->>Policy: IsNewer(current, latest)
        alt newer and not put aside with Later
            VM->>VM: Offer = latest, the board shows the offer
        else not newer
            VM->>VM: any offer withdrawn
        end
    end
```

The board's Refresh also waits for a check, `CheckForRefreshAsync`, and adds what it found to the status line, saying
plainly when the check failed so a failure never reads as up to date.

### S19. The user asks Check for updates

```mermaid
sequenceDiagram
    actor User
    participant VM as UpdateViewModel
    participant Feed as GitHubReleaseFeed
    participant Shell as ShellViewModel
    User->>VM: CheckNowCommand, Help menu
    VM->>Feed: LatestAsync(token)
    alt failed
        VM->>Shell: Said, could not check, with the reason
    else none published
        VM->>Shell: Said, no published release found
    else not newer
        VM->>Shell: Said, up to date
    else newer
        VM->>VM: a version put aside with Later is offered again
        VM->>Shell: Said, version available
    end
```

### S20. An update is downloaded, verified and installed

```mermaid
sequenceDiagram
    actor User
    participant VM as UpdateViewModel
    participant DL as UpdateDownloader
    participant Feed as GitHubReleaseFeed
    participant Sig as IInstallerSignature
    participant Snap as DataSnapshots
    participant Module as UpdatesModule install delegate
    participant Inst as UpdateInstaller
    participant Helper as PowerShell helper
    User->>VM: UpdateCommand
    VM->>DL: FetchAsync(feed, release, updates folder, signature, token, progress)
    DL->>Feed: DownloadAsync(SHA256SUMS.txt)
    DL->>Feed: DownloadAsync(installer, progress)
    DL->>DL: Sha256Sums.Matches, then write Theseus-version.msi
    DL->>Sig: Refusal(path)
    DL-->>VM: path of the verified installer
    VM->>Snap: TakeInTime(update), off the window's thread
    VM->>Module: install(path)
    Module->>Inst: Start(msi, Theseus path, process id, logs)
    Inst->>Helper: powershell with the script
    Module->>Module: MainWindow.Close()
    Helper->>Helper: Wait-Process for Theseus
    Helper->>Helper: msiexec elevated, Windows asks for permission
    Helper->>Helper: write install-result.txt to the logs folder
    Helper->>Helper: start Theseus again
    Note over Module: next start, SayLastInstall reads the result and deletes it
```

A copy of the user's data is kept before the installer runs, so an update that goes wrong can be undone from Options.

### S21. The download is refused or cancelled

```mermaid
sequenceDiagram
    actor User
    participant VM as UpdateViewModel
    participant DL as UpdateDownloader
    participant Feed as GitHubReleaseFeed
    participant Sig as IInstallerSignature
    User->>VM: UpdateCommand
    VM->>DL: FetchAsync(...)
    alt the release has no checksums file, or it lists no installer
        DL-->>VM: InvalidDataException
    else downloaded bytes do not match the published SHA-256
        DL-->>VM: InvalidDataException, nothing written
    else signature refused
        DL->>Sig: Refusal(path)
        DL->>DL: delete the file
        DL-->>VM: InvalidDataException(refusal)
    else the user presses Cancel
        User->>VM: CancelDownloadCommand
        DL-->>VM: OperationCanceledException
        VM-->>User: cancelled, nothing installed
    else network failure
        Feed-->>DL: HttpRequestException
    end
    VM-->>User: The update stopped, reason, shown as an error
    VM->>VM: SetBusy(false), the offer stays
```

### S22. The install does not happen

```mermaid
sequenceDiagram
    participant VM as UpdateViewModel
    participant Module as UpdatesModule
    participant Inst as UpdateInstaller
    participant Helper as PowerShell helper
    participant Shell as ShellViewModel
    Module->>Inst: Start(msi, relaunch, process id, logs)
    alt the helper process could not start
        Inst-->>Module: reason
        Module->>VM: InstallFailed(reason)
        VM-->>VM: error shown, offer kept, Theseus keeps running
    else helper started
        Module->>Module: MainWindow.Close()
        Helper->>Helper: msiexec elevated
        alt the user declines Windows' prompt, or msiexec fails
            Helper->>Helper: Ending is cancelled or an error code
        end
        Helper->>Helper: write install-result.txt, start Theseus again
        Module->>Module: SayLastInstall on the next start
        alt InstallResult.Installed is false
            Module->>Shell: Warn(failure, with the install log path)
        end
    end
```

Theseus is restarted whether or not the install succeeded, so a declined prompt leaves the old version running and
says why on the board.

## Settings

All preferences live in one document, `settings.json`, read once per process and authoritative in memory from then on.

### Settings: the object model

```mermaid
classDiagram
    class SettingsDocument {
        +Current TheseusSettings
        +Parses
        +Update(change) bool
        +Changed event
    }
    class ISettingsStore {
        <<interface>>
        +Read() TheseusSettings
        +Write(settings)
        +Update(change) bool
    }
    class SettingsStore {
        +Document
    }
    class SettingsSlice~T~ {
        +Value
        +Update(change) bool
    }
    class TheseusSettings {
        <<record>>
        +Theme
        +Lanes
        +Areas
        +PlanDirectory
        +ProjectsFolder
        +JiraBaseUrl
        +IncludePreReleases
        +Duties DutySettings
        +ProjectRunStates
        +board layout and window places
    }
    class DutySettings {
        <<record>>
    }
    class AppTheme {
        <<enumeration>>
        System
        Light
        Dark
    }
    class SettingsViewModel {
        +Theme
        +PlanDirectory
        +ProjectsFolder
        +IncludePreReleases
        +IsOpen
        +Duties DutyOptionsViewModel
        +LockTools
        +Guards
        +AutoMode
        +FolderTrust
        +Tags
        -Write(change)
    }
    class DutyOptionsViewModel
    class LimitSettingViewModel
    class ThemeApplier {
        <<static>>
        +Apply(theme)$
    }
    class FrameModule {
        +Register(services)
    }
    ISettingsStore <|.. SettingsStore
    SettingsStore --> SettingsDocument
    SettingsSlice~T~ --> SettingsDocument
    SettingsDocument --> TheseusSettings : current value
    TheseusSettings *-- DutySettings
    TheseusSettings --> AppTheme
    SettingsViewModel --> ISettingsStore
    SettingsViewModel *-- DutyOptionsViewModel
    SettingsViewModel *-- LimitSettingViewModel : headless limits
    DutyOptionsViewModel --> ISettingsStore
    SettingsViewModel ..> ThemeApplier : on a theme change
    FrameModule ..> SettingsDocument : one singleton
```

`FrameModule` registers one `SettingsDocument` on `settings.json` and one `SettingsStore` over it, and every feature
is given the store as `ISettingsStore`. `Update(change)` takes the settings as they are, under the document's lock, and
keeps and saves what the change returns, so two changes at once both land. `Write(settings)` replaces the whole record;
a caller that reads, changes and writes can lose another change made in between, which is why `Update` is the safer
call. A file that exists but cannot be read leaves the defaults in force and is never written over. The Options window
is one `SettingsViewModel` with a child view model for each area with its own rules: duties, headless limits, locks,
guards, auto mode, folder trust and tags.

### S23. The user changes an option

```mermaid
sequenceDiagram
    actor User
    participant Win as SettingsWindow
    participant VM as SettingsViewModel
    participant Store as SettingsStore
    participant Doc as SettingsDocument
    participant Json as JsonDocumentStore
    participant Theme as ThemeApplier
    participant Shell as ShellViewModel
    User->>Win: edits a row, for example Projects folder or Theme
    Win->>VM: property set by binding
    VM->>VM: Write(change), skipped while loading
    VM->>Store: Read(), then Write(change(current))
    Store->>Doc: Update(settings)
    Doc->>Json: Save(settings)
    alt the save failed, or the file was unreadable at start
        Json-->>Doc: false, the change kept in memory, the health bar says so
    end
    Doc-->>Doc: Changed event
    opt Theme changed
        VM->>Theme: Apply(theme), every window repainted
    end
    User->>Win: Close
    Win->>VM: IsOpen = false
    opt something was changed while open
        VM->>Shell: changedAndClosed, which is Refresh()
    end
```

Each row is saved as soon as it changes. Closing Options after a change refreshes the board once, so lanes, folders
and prompts take effect together. The duty limits work the same way through `DutyOptionsViewModel.SetCap`, `SetFailures`, `SetQuiet`
and `SetQueue`, each of which returns a refusal for text it cannot read.

### S24. The settings file cannot be read

```mermaid
sequenceDiagram
    participant Feature as any feature
    participant Doc as SettingsDocument
    participant Json as JsonDocumentStore
    participant Health as StoreHealth
    Feature->>Doc: Current, the first read in the process
    Doc->>Json: Load()
    alt the file is missing
        Json-->>Doc: null, defaults
    else unreadable or corrupt
        Json->>Health: report the failure
        Json-->>Doc: null, StoreFailureMode.Defaults
        Doc-->>Feature: TheseusSettings.Default
        Note over Json: every later save is refused, so the file is never written over
    else read
        Json->>Doc: Parse, LimitUpgrade.Apply, then JSON
        Doc-->>Feature: settings completed with defaults for empty fields
    end
```

Every later read is served from memory; the file is parsed once per process. Changes made after an unreadable start
work for this run and are not saved, and the store health bar on the board says why.

## Reporting

### Reporting: the standup and the day report

```mermaid
classDiagram
    class StandupViewModel {
        +Tabs
        +Rows
        +Day
        +Status
        +IsOpen
        +OpenAsync()
        +LoadAsync(day)
        +CopyCommand
        +ExportCommand
    }
    class StandupActions {
        <<record>>
        +Copy
        +ChooseFile
        +Write
        +Reveal
        +Open
    }
    class StandupDesktop {
        <<static>>
        +Actions$
    }
    class ShellViewModel {
        <<standup part>>
        +Standup
        +UseStandupRecords(links, work)
        -StandupSnapshotNow()
    }
    class StandupSnapshot {
        <<record>>
        +Cards
        +Readings
        +MemberOf
        +JiraSite
    }
    class StandupRecordsReader {
        +Read(snapshot, day, now, zone) StandupReport
    }
    class StandupRecords {
        <<record>>
        +Span
        +Cards
        +Projects
        +WorkItems
        +Work
        +CardEvents
        +OwnerEvents
        +Links
        +PieceEvents
    }
    class StandupBuilder {
        +Build(records) StandupReport
    }
    class StandupReport {
        <<record>>
        +Span
        +Projects
    }
    class StandupText {
        <<static>>
    }
    class StandupMarkdown {
        <<static>>
    }
    class DayReportViewModel {
        +Build(day)
        +Markdown
        +Path
    }
    class DayReport {
        <<static>>
        +For(...)$
        +SafeToClose(entries)$
    }
    class DayReportFile {
        <<static>>
        +Write(day, markdown)$
    }
    ShellViewModel *-- StandupViewModel
    ShellViewModel ..> StandupSnapshot : on the window's thread
    ShellViewModel --> StandupRecordsReader
    StandupViewModel --> StandupActions
    StandupDesktop ..> StandupActions : provides
    StandupRecordsReader ..> StandupRecords : gathers
    StandupRecordsReader ..> StandupBuilder
    StandupBuilder ..> StandupReport
    StandupViewModel ..> StandupText : Copy
    StandupViewModel ..> StandupMarkdown : Export
    DayReportViewModel ..> DayReport
    DayReportViewModel ..> DayReportFile
```

The standup says, for each work item the cards touched since the last working day, where it stands and what moved. It
is built from records alone: work items, links, card and user events, work marks, piece events (including the notes
sessions leave with `standup_note`) and each branch's reflog, and each line names the record it came from. The board's
state is copied into a `StandupSnapshot` on the window's thread; everything else is read on the thread pool. A card's
movement appears once, under the item it belongs to: the issue named with `start_work`, else the card's only work item,
else a key in the card's title, else the card on its own. The older day report reads the run log for one day and keeps
one Markdown file per day under the user's Documents folder.

### S25. The morning standup is built

```mermaid
sequenceDiagram
    actor User
    participant VM as StandupViewModel
    participant Shell as ShellViewModel standup part
    participant Reader as StandupRecordsReader
    participant Git as GitProcess
    participant Builder as StandupBuilder
    User->>VM: OpenCommand, or Previous and Next
    VM->>VM: LoadAsync(day), ignored while busy
    VM->>Shell: prepare(day)
    Shell->>Shell: StandupSnapshotNow(), cards, projects read, stages
    Shell-->>VM: a build function
    VM->>Reader: Task.Run, Read(snapshot, day, now, zone)
    Reader->>Git: each card's branch reflog, cards in parallel
    Reader->>Reader: work items, work log, card and user events, links, piece events
    Reader->>Builder: Build(StandupRecords)
    Builder-->>VM: StandupReport
    alt a record or a repository cannot be read
        VM-->>User: Status, could not read the records for the day
    else built
        VM->>VM: one tab per project that moved, All and Summary
        VM-->>User: rows by project, work item and card
    end
```

### S26. The standup is copied or exported

```mermaid
sequenceDiagram
    actor User
    participant VM as StandupViewModel
    participant Desk as StandupDesktop actions
    User->>VM: CopyCommand
    VM->>VM: StandupText.Of, OfProject or OfSummary, by the tab shown
    VM->>Desk: Copy(text), to the clipboard
    User->>VM: ExportCommand
    VM->>Desk: ChooseFile(StandupMarkdown.FileName(day))
    alt cancelled
        Desk-->>VM: null
    else a path
        VM->>Desk: Write(path, Markdown, or text for .txt)
        alt the write failed
            VM-->>User: Status, could not save
        else
            VM-->>User: Saved to path
        end
    end
```

### S27. The day report is built

```mermaid
sequenceDiagram
    actor User
    participant VM as DayReportViewModel
    participant Runs as IRunLog
    participant Report as DayReport
    participant Md as DayReportMarkdown
    participant File as DayReportFile
    User->>VM: OpenCommand, Yesterday or Tomorrow
    VM->>VM: Build(day)
    VM->>Runs: Read()
    VM->>Report: For(day, runs, workstreams, handedOverToday, isLive, now)
    Report-->>VM: entries, with the sessions safe to close
    VM->>Md: For(day, entries)
    VM->>File: Write(day, markdown)
    alt the folder cannot be written
        File-->>VM: null, Path says it could not be written
    else written
        File-->>VM: path, one file per day under Documents
    end
```
