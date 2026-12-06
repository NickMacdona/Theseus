[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Duties, time, updates and settings

This page covers the parts of Theseus that run in the background or report on what happened: duties and the overnight
queue, time measurement and the Time window, updates, settings, and the morning standup and day report.

## Code this page covers

| Part | Folders and files |
|---|---|
| Duties | `src/Theseus.Model/Duties`, `src/Theseus.Model/Duties/UseCases`, `src/Theseus.Model/Settings/DutySettings.cs`, `src/Theseus.Model/Mcp/DutyTools.cs`, `src/Theseus.App/ViewModels/ShellViewModel.Duties.cs`, `src/Theseus.App/ViewModels/Duties*.cs` and `Duty*.cs`, `src/Theseus.App/Composition/DutiesModule.cs` |
| Time | `src/Theseus.Model/Attention`, `src/Theseus.Model/Reporting/Time`, `src/Theseus.Model/Running` (the run ledger), `src/Theseus.App/Services/AttentionSampler.cs`, `src/Theseus.App/ViewModels/TimeViewModel.cs`, `src/Theseus.App/TimeWindow.xaml`, `src/Theseus.App/Composition/TimeModule.cs` |
| Updates | `src/Theseus.Model/Updates`, `src/Theseus.App/Services/UpdateInstaller.cs`, `src/Theseus.App/ViewModels/UpdateViewModel.cs`, `src/Theseus.App/Composition/UpdatesModule.cs` |
| Settings | `src/Theseus.Model/Settings`, `src/Theseus.App/ViewModels/SettingsViewModel.cs`, `src/Theseus.App/SettingsWindow.xaml`, `src/Theseus.App/Composition/FrameModule.cs` and `SettingsModule.cs` |
| Reporting | `src/Theseus.Model/Reporting`, `src/Theseus.App/Services/Standup*.cs` and `DayReportFile.cs`, `src/Theseus.App/ViewModels/Standup*.cs` and `DayReportViewModel.cs` |

Some of these features are spread over more than one folder today:

- **Duties** keep their records and rules in `Model/Duties`, but their limits sit in `Model/Settings/DutySettings.cs`,
  their MCP tools in `Model/Mcp`, and the timer that runs them in the shell view model's duties part. The project
  closing and stopping use cases also live in `Model/Duties/UseCases`, because they pause a project's duties.
- **Time** has no folder of its own. Recording is in `Model/Attention`, the Time window's queries and exports are in
  `Model/Reporting/Time`, headless run costs come from `Model/Running`, and the sampler is in `App/Services`.
- **The view models** for all of these live in `src/Theseus.App/ViewModels`. The `Theseus.ViewModels` project holds
  only the command types and one port today.
- **Stores** for these features are in Model (`DutyStore`, `SettingsDocument`, the JSON lines logs). Infrastructure
  holds none of them yet.

## Duties: what is kept

```mermaid
classDiagram
    class DutyBook {
        +All
        +Live
        +For(card)
        +Set(card, name, instruction, cadence, end)
        +Pause(id, by, reason)
        +Resume(id)
        +End(id, reason)
        +RunNow(id)
        +Ran(id)
        +Outcome(id, outcome, detail, failureLimit)
        +QueueRecordFor(card)
        +QueueResumed(card, status)
        +Changed event
    }
    class DutyStore {
        +Load() DutyFile
        +Save(DutyFile)
    }
    class DutyFile {
        +Duties
        +Queue
    }
    class Duty {
        +Id
        +Card
        +Name
        +Instruction
        +SetBy
        +DailyRunCap
        +ThroughQuietHours
        +PausedBy
        +EndedUtc
    }
    class DutyCadence {
        +Kind Every or At
        +Interval
        +Times
        +Days
        +NextAfter()
        +CountBetween()
    }
    class DutyEnd {
        +Kind Never, OnDate or OnCriterion
        +Date
        +Criterion
    }
    class DutyRunState {
        +NextDueUtc
        +LastRunUtc
        +LastOutcome
        +RunsThatDay
        +FailuresInRow
        +DeliveredUtc
        +SeenWorking
        +RunNowRequested
    }
    class QueueRecord {
        +Card
        +LastResumedUtc
        +StatusAtResume
        +ResumesThatDay
    }
    DutyBook --> DutyStore : saves through
    DutyStore --> DutyFile : reads and writes duties.json
    DutyFile *-- Duty
    DutyFile *-- QueueRecord
    Duty *-- DutyCadence
    Duty *-- DutyEnd
    Duty *-- DutyRunState
```

A duty is an instruction Theseus gives one card again and again. Its cadence is either "every so long" or "at these
times on these days". It can end on a date, when a project criterion is ticked, or never. The book keeps every duty in
one file, `duties.json`, together with the overnight queue's memory of each card it has woken. Ended duties are kept
for 30 days and then dropped. A duty set by a session records which card set it; one the user set records no card.

## Duties: lifecycle of one duty

```mermaid
stateDiagram-v2
    [*] --> Waiting : set_duty or the Duties window
    Waiting --> Due : next due time passes, or Run now
    Due --> Waiting : skipped or held, with a reason
    Due --> Delivered : instruction handed to the card
    Delivered --> Working : card seen working
    Delivered --> Failed : not taken up within 10 minutes
    Working --> Waiting : turn ended, counted as finished
    Working --> Failed : session died during the run
    Failed --> Waiting : fewer failures in a row than the limit
    Failed --> Paused : failure limit reached, paused by Theseus
    Waiting --> Paused : paused by the user or a card
    Paused --> Waiting : resumed
    Waiting --> Ended : end date, criterion ticked, card archived, or ended by hand
    Paused --> Ended : ended by hand
    Ended --> [*] : dropped after 30 days
```

Theseus, not the session, judges how a run went. A run is finished once the card has been seen working and is no
longer working. It counts as not delivered if the card never takes it up within ten minutes, and as crashed if the
session dies. After three failures in a row (the default limit), Theseus pauses the duty itself, so a session cannot
lift that pause.

## Duties: one look at the duties

```mermaid
sequenceDiagram
    participant Timer as Shell duty timer, every 30 s
    participant Shell as ShellViewModel duties part
    participant Sched as DutyScheduler
    participant Book as DutyBook
    participant Card as Card session
    participant Project as project.md
    Timer->>Shell: TickDuties()
    Shell->>Shell: read each board card as a DutyCard
    loop each duty with a run in flight
        Shell->>Sched: Observe(duty, card)
        Sched-->>Shell: finished, crashed, not delivered, or still running
        Shell->>Book: Outcome(...)
    end
    Shell->>Sched: Decide(live duties, cards, DutySettings)
    Sched-->>Shell: Run, Wait, Skip, End or None for each duty
    alt Run
        Shell->>Card: hand in the instruction and wake the session
        Note over Shell,Card: a card with no open session is started with the instruction
        Shell->>Book: Ran(id)
    else Wait, Skip or End
        Shell->>Book: Waiting, Skipped or End
    end
    Shell->>Shell: overnight queue, see below
    Shell->>Project: rewrite the Duty lines under each objective
```

Every half minute the shell asks the scheduler what each duty should do now. The scheduler is a pure function of the
duties, the cards and the duty settings. It skips a duty whose card is paused, blocked or stopped by the user, or whose
daily cap is reached. It holds one back while the card is busy, asking a question, handing over, in quiet hours, or
has an instruction it has not yet taken. Only one run is given to a card in each look. Each change is written to the
card's history, and the project file's `Duty:` lines are kept in step with the live duties.

## Duties: the overnight queue

```mermaid
flowchart TD
    A[Card in a project] --> B{Queue on for this project?}
    B -- no --> X[Not woken]
    B -- yes --> C{Project running, piece unfinished, not a verifier?}
    C -- no --> X
    C -- yes --> D{Piece waits for the user?}
    D -- yes --> X
    D -- no --> E{Archived, paused, blocked, stopped or handing over?}
    E -- yes --> X
    E -- no --> F{Session open and idle, with no question open?}
    F -- no --> X
    F -- yes --> G{Idle longer than the threshold, 30 min by default?}
    G -- no --> X
    G -- yes --> H{Piece moved since the queue last woke it?}
    H -- no --> X
    H -- yes --> I{Under the daily cap per card, 6 by default?}
    I -- no --> X
    I -- yes --> W[Hand in: carry on with the next step]
```

The overnight queue is a built-in duty of a project, off until the user switches it on for that project. It wakes an
open, idle card whose piece of work is unfinished and waits on nobody, so unattended hours are not lost. It never
starts a stopped card. It wakes a card again only if its piece has moved since the last time. Why it passed over each
card is remembered, so the log says it once when the reason changes rather than every half minute.

## Time: how it is recorded

```mermaid
flowchart LR
    subgraph App
        S[AttentionSampler, every 5 s]
    end
    subgraph Model_Attention[Model/Attention]
        SA[AttentionSampling.Sample]
        R[AttentionRecorder]
        AL[(attention.jsonl)]
        CP[(attention-open.json)]
        GP[(attention-gaps.jsonl)]
        WL[(work.jsonl)]
        SS[StaleStarts]
    end
    subgraph Model_Running[Model/Running]
        RL[(run-ledger.jsonl)]
    end
    MCP[start_work and stop_work tools] --> WL
    S -->|front window, busy sessions, idle input| SA
    SA --> R
    R -->|closed intervals| AL
    S -->|open intervals every minute| CP
    R -->|gaps not measured| GP
    SS -->|every 10 min: stop starts idle 8 h| WL
    AL --> SS
    RL -. merged into machine time .-> MT[MachineTime.Merge]
    AL --> MT
```

No one reports a duration. Every five seconds the sampler looks at which terminal tab or Theseus window is in front and
which sessions are working. Attended time follows the one window in front, and stops counting after five minutes with
no keyboard or mouse input. Machine time is kept per busy session and may overlap, so the two clocks are never added.
Each line is stamped with its card, project, piece, stage and UTC offset. A gap in sampling is written down as "not
measured" rather than idle. Sessions say which Jira issue they are on with `start_work` and `stop_work`; those work
marks hold a moment, never a length. A start left open while its card is idle for eight hours is stopped by Theseus.

## Time: the Time window and its exports

```mermaid
classDiagram
    class TimeViewModel {
        +RangeKind
        +Measures
        +RefreshCommand
        +ExportExcelCommand
        +ExportCsvCommand
        +CopyMarkdownCommand
        +CopyTabSeparatedCommand
        +CopyWorklogAttendedCommand
        +CopyWorklogMachineCommand
        +ExportSelectedCommand
    }
    class TimeData {
        +Facts
        +Runs
        +Open
        +Gaps
        +Breaks
    }
    class TimeFactBuilder {
        +Build(intervals, work marks, lock waits, cards)
    }
    class TimeFact {
        +Kind Attended or Machine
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
        +Filter
        +GroupBy up to three
        +Measures
        +Run(TimeData) TimeTable
    }
    class TimeFilter {
        +Range
        +Project
        +Card
        +Kind
    }
    class TimeTable {
        +Rows
        +Total
        +Facts
        +Runs
    }
    class TimeRow {
        +Level
        +Path
        +Cells
    }
    TimeViewModel --> TimeQuery : builds from its filter bar
    TimeViewModel ..> TimeData : asks the shell's TimeSource
    TimeFactBuilder --> TimeFact : makes
    TimeData *-- TimeFact
    TimeQuery *-- TimeFilter
    TimeQuery --> TimeTable : produces
    TimeTable *-- TimeRow
    TimeTable ..> TimeExcel : Export to Excel
    TimeTable ..> TimeCsv : Export CSV
    TimeTable ..> TimeCopy : Copy as Markdown or tab-separated
    TimeFact ..> WorklogText : Copy as worklog
```

The Time window reads every time record again on each refresh and writes nothing back. The composition gives the shell
a `TimeSource` that loads the attention lines with headless runs merged in, the work marks, lock waits, the run ledger
and the gaps, and turns them into facts. One query, made of a filter, up to three groupings and the chosen measures,
produces one table. The screen, the CSV file, the Excel workbook and the copies are all written from that table, so they
always agree. The user picks where a file is saved; the workbook has a summary sheet, a table of rows to pivot, and a
runs sheet when cost is shown. Session tools read the same records: `time_for` adds up one issue's attended and machine
time for a worklog.

## Updates: checking, downloading and installing

```mermaid
sequenceDiagram
    participant Timer as Update timer
    participant VM as UpdateViewModel
    participant Feed as GitHubReleaseFeed
    participant DL as UpdateDownloader
    participant Snap as Snapshots
    participant Inst as UpdateInstaller
    participant Helper as PowerShell helper
    Timer->>VM: CheckQuietlyAsync, 1 min after start, then every 6 h
    VM->>Feed: LatestAsync
    Feed-->>VM: newest release, pre-releases only if chosen
    VM->>VM: offer it when UpdatePolicy says it is newer
    Note over VM: the user presses Update
    VM->>DL: FetchAsync(release)
    DL->>Feed: download SHA256SUMS.txt, then the installer
    DL->>DL: check the SHA-256 and the signature check
    DL-->>VM: path of the verified installer
    VM->>Snap: keep a copy of the user's data
    VM->>Inst: Start(installer)
    Inst->>Helper: start, then Theseus closes
    Helper->>Helper: wait for Theseus to exit, run msiexec elevated
    Helper->>Helper: write the install result to the logs folder
    Helper-->>Inst: start Theseus again
    Note over VM: on the next start, UpdatesModule reads the result and warns if the install failed
```

Theseus checks the public releases on GitHub with no token, a minute after start and then every six hours. Drafts are
never offered. Pre-releases are offered only when the user ticks that option in Settings. An installer is used only if
it matches the SHA-256 published with its release. The signature check is a port, `IInstallerSignature`; an
Authenticode check exists, but the view model is given the check that accepts every installer today, so the checksum is
what guards an update. Theseus cannot replace its own files and must not run elevated, so a small helper does the
install and starts Theseus again. The feed and the downloader in `Model/Updates` still make their own web calls and
write the file themselves.

## Settings: one document, many features

```mermaid
classDiagram
    class SettingsDocument {
        +Current TheseusSettings
        +Update(change) bool
        +Changed event
    }
    class ISettingsStore {
        <<interface>>
        +Read()
        +Write(settings)
        +Update(change)
    }
    class SettingsStore
    class SettingsSlice~T~ {
        +Value
        +Update(change)
    }
    class TheseusSettings {
        +Theme
        +Lanes
        +PlanDirectory
        +JiraBaseUrl
        +IncludePreReleases
        +ProjectsFolder
        +Board layout fields
        +Project run states and closures
    }
    class DutySettings {
        +DailyRunCap
        +FailureLimit
        +QuietFrom
        +QuietUntil
        +QueueProjects
        +QueueIdleThreshold
        +QueueDailyCapPerCard
    }
    class AppTheme {
        <<enumeration>>
        System
        Light
        Dark
    }
    class SettingsViewModel {
        +Theme
        +Folders and prompts
        +IncludePreReleases
        +Duties DutyOptionsViewModel
        +LockTools
        +Guards
        +AutoMode
        +FolderTrust
        +Tags
    }
    ISettingsStore <|.. SettingsStore
    SettingsStore --> SettingsDocument
    SettingsSlice~T~ --> SettingsDocument
    SettingsDocument --> TheseusSettings : settings.json
    TheseusSettings *-- DutySettings
    TheseusSettings *-- CoreClampSettings
    TheseusSettings *-- BudgetSettings
    TheseusSettings --> AppTheme
    SettingsViewModel --> ISettingsStore
```

All preferences live in one file, `settings.json`, read once and kept in memory. Every change goes through `Update`
under one lock, so two changes made at the same moment both land. A file that exists but cannot be read leaves the
defaults in force and is never overwritten. `TheseusSettings` still holds preferences that belong to many features:
the board's layout, project run states, duty limits, lock options, budgets and the theme. A typed slice per feature
exists (`SettingsSlice<T>`), but no feature uses it yet; each reads the whole record. The Settings window is one view
model with a child view model for each area that has its own rules, such as duties, locks, guards and folder trust.

## Reporting: the morning standup

```mermaid
sequenceDiagram
    participant User
    participant VM as StandupViewModel
    participant Shell as ShellViewModel standup part
    participant Reader as StandupRecordsReader
    participant Builder as StandupBuilder
    participant Desk as StandupDesktop
    User->>VM: open, or move to another day
    VM->>Shell: build for that day
    Shell->>Shell: StandupSnapshot of cards and projects, on the UI thread
    Shell->>Reader: Read(snapshot, day), off the UI thread
    Reader->>Reader: work items, links, card events, user events, work marks, piece events, branch reflogs
    Reader->>Builder: Build(StandupRecords)
    Builder-->>VM: StandupReport
    VM-->>User: rows by project, work item and card
    User->>VM: Copy or Export
    VM->>Desk: StandupText to the clipboard, or StandupMarkdown to a file
```

The standup says, for each work item the cards touched since the last working day, where it stands and what moved. It
is built from records alone: work items, links, card and user events, work marks, piece events and each branch's
reflog. Each line names the record it came from. What the records cannot show, such as a Jira status, a session adds
with `standup_note`, which is kept with the piece events. The board's state is copied on the UI thread; the files are
read off it. The user can copy the report as plain text or export it as Markdown.

## Reporting: the standup's shape and the day report

```mermaid
classDiagram
    class StandupReport {
        +Span
        +Projects
    }
    class StandupProject {
        +Name
        +Title
        +Items
    }
    class StandupItem {
        +Heading
        +Now
        +Objectives
        +Parts
    }
    class StandupHeading {
        +Label Jira key, PR or card title
        +Title
        +Url
    }
    class StandupPart {
        +CardKey
        +Name
        +Lines
    }
    class StandupLine {
        +Text
        +Source record
    }
    class DayReport {
        +from the run log
    }
    class DayReportViewModel
    class DayReportFile {
        +Folder under Documents
    }
    StandupReport *-- StandupProject
    StandupProject *-- StandupItem
    StandupItem *-- StandupHeading
    StandupItem *-- StandupPart
    StandupPart *-- StandupLine
    DayReportViewModel --> DayReport : shows
    DayReportViewModel --> DayReportMarkdown : writes
    DayReportMarkdown ..> DayReportFile : one file per day
```

A card's movement appears once, under the item it belongs to: the issue named with `start_work`, else the card's only
work item, else a key in the card's title, else the card on its own. Several cards on one item each get a part. The
older day report is separate: it reads the run log for one day, says what was worked on and which tabs can be closed,
and keeps one Markdown file per day under the user's Documents folder.
