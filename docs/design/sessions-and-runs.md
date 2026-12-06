[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Sessions and runs

This page shows how Theseus starts a Claude Code session for a card, follows it while it works, stops it, and records
each run. It covers the Sessions, Runs, ClaudeCode and Machine features.

None of these four features has a single folder. The code lives in these folders today:

| Feature | Where the code is |
|---|---|
| Sessions | `src/Theseus.Model/Sessions`, `src/Theseus.Model/Launching`, `src/Theseus.Model/Stopping`, `src/Theseus.Model/Messaging` (the launch pipe), `src/Theseus.Model/Terminal`, `src/Theseus.Model/Status`; the card states `SessionLifecycle` and `CardState` in `src/Theseus.Model/Domain`; `src/Theseus.App/Services` (`LaunchCoordinator`, `BoardLaunchEventSink`, `TabNudge`, `TerminalWindows`); `src/Theseus.App/ViewModels` (`ShellViewModel.Sessions.cs`, `ShellViewModel.Stopping.cs`, `ShellViewModel.Endings.cs`, `SessionsViewModel`, `LiveSessionViewModel`); `src/Theseus.App/Composition/SessionsModule.cs` |
| Runs | `src/Theseus.Model/Running` (headless runs and their ledger), `src/Theseus.Model/Budgets`, `src/Theseus.Model/Breakers`; `SessionRun`, `RunEnd`, `BreakerTrip` in `src/Theseus.Model/Domain`; `RunLog` in `src/Theseus.Model/Persistence`; `src/Theseus.Model/Runs` holds only `RunId`; `ShellViewModel.Headless.cs`, `ShellViewModel.Runs.cs`; `src/Theseus.App/Composition/RunsModule.cs` |
| ClaudeCode | no folder of its own: the readers of Claude Code's files are in `src/Theseus.Model/Sessions`, `src/Theseus.Model/Usage` and `src/Theseus.Model/Trust`; the transcript readers are in `src/Theseus.App/Services` (`TranscriptLocator`, `TranscriptFacts`, `TranscriptTail`), and a second `TranscriptTail` is in `src/Theseus.Model/Questions` for the hook |
| Machine | no folder of its own: `src/Theseus.Model/Resources` (processor and memory), `src/Theseus.Model/Usage` (the account's usage limits), `src/Theseus.App/Composition/MachineModule.cs` |
| The other processes | `src/Theseus.Launcher`, `src/Theseus.Hook`, `src/Theseus.Contracts` |

## The processes and the files between them

```mermaid
flowchart LR
    subgraph App["Theseus app"]
        LC[LaunchCoordinator]
        Pipe[LaunchPipeServer]
        Sink[BoardLaunchEventSink]
        Shell[ShellViewModel]
        HR[HeadlessRunner]
    end
    WT[Windows Terminal tab]
    L[Theseus.Launcher]
    CC[Claude Code session]
    H[Theseus.Hook]
    subgraph Files["Files on disk"]
        Reg["~/.claude/sessions registry"]
        Trans["~/.claude/projects transcripts"]
        Stops[stop requests]
        Status[status file]
        Inbox[question inbox]
        Runs[runs.jsonl]
        Ledger[run ledger]
    end
    LC -->|starts wt.exe| WT
    WT --> L
    L <-->|named pipe| Pipe
    Pipe --> Sink
    L -->|starts| CC
    CC -->|runs on each event| H
    CC --> Reg
    CC --> Trans
    Shell -->|writes| Stops
    H -->|claims| Stops
    H -->|reads| Status
    H -->|writes facts| Inbox
    Shell -->|reads| Reg
    Sink -->|appends| Runs
    HR -->|starts headless| CC
    HR --> Ledger
```

A session in a tab involves four processes. The app starts Windows Terminal. The terminal runs the launcher in a new
tab. The launcher starts Claude Code. Claude Code runs the hook on its own events. The app and the launcher talk over a
named pipe. Everything else passes through files. A headless run has no terminal and no launcher: the app starts
Claude Code itself and reads its output.

## Planning a launch

```mermaid
classDiagram
    class LaunchCoordinator {
        +Launch(workstream, planPath, startMode, reason) string
        +CanLaunch bool
        +InFlight LaunchesInFlight
        +Headless HeadlessRunner
    }
    class StartModeChoice {
        +For(requested, hasTranscript, role, chosenOnTheCard) LaunchMode
    }
    class StartFolders {
        +Arrange(workstream, worktreesFolder, ...) StartArrangement
    }
    class SessionOpening {
        +For(...) string
        +ForResume(...) string
    }
    class WindowGroupName {
        +For(...) string
    }
    class WorkstreamLaunchRequest
    class WorkstreamLaunchPlanner {
        +Plan(request, expiresUtc) WorkstreamLaunchPlan
    }
    class WorkstreamLaunchPlan {
        Ticket
        TerminalExecutablePath
        TerminalArguments
    }
    class LaunchTicket {
        Ticket
        WorkstreamKey
        ExpiresUtc
    }
    class LaunchSpec {
        SessionId
        Mode
        WorkingDirectory
        Prompt
        PromptIfReminted
        Environment
        Headless
        MaxBudgetUsd
    }
    class WtCommandBuilder {
        +Build(TerminalTabRequest) arguments
    }
    class ITerminalResolver {
        <<interface>>
        +Resolve() TerminalResolution
    }
    class IRunLog {
        <<interface>>
        +Append(SessionRun)
        +AppendEnd(RunEnd)
        +Read() runs
    }
    LaunchCoordinator ..> StartModeChoice
    LaunchCoordinator ..> StartFolders
    LaunchCoordinator ..> SessionOpening
    LaunchCoordinator ..> WindowGroupName
    LaunchCoordinator ..> WorkstreamLaunchPlanner
    LaunchCoordinator --> ITerminalResolver
    LaunchCoordinator --> IRunLog
    WorkstreamLaunchPlanner ..> WorkstreamLaunchRequest
    WorkstreamLaunchPlanner ..> WtCommandBuilder
    WorkstreamLaunchPlanner --> WorkstreamLaunchPlan
    WorkstreamLaunchPlan --> LaunchTicket
    LaunchTicket --> LaunchSpec
```

`LaunchCoordinator` sits in `App/Services`, not in the model. It decides whether to resume the last conversation or
start fresh, which folder to start in, what the opening prompt says, and which terminal window the tab joins. The
model's `WorkstreamLaunchPlanner` turns that into a ticket holding the full launch specification, and into the
`wt.exe` arguments that open a tab running the launcher with the pipe name and the ticket. The specification itself
never goes on the command line. When the card's run mode is headless, the coordinator hands the same specification to
the `HeadlessRunner` instead.

## Starting a session in a tab

```mermaid
sequenceDiagram
    actor User
    participant Shell as ShellViewModel
    participant LC as LaunchCoordinator
    participant Pipe as LaunchPipeServer
    participant WT as Windows Terminal
    participant L as Theseus.Launcher
    participant CC as Claude Code
    participant Sink as BoardLaunchEventSink
    participant Log as RunLog
    User->>Shell: Start on a card
    Shell->>LC: Launch(workstream)
    LC->>LC: plan the ticket and the wt.exe arguments
    LC->>Pipe: Register(ticket)
    LC->>WT: start wt.exe with --pipe and --ticket
    LC->>Log: Append(SessionRun, not yet ended)
    WT->>L: run in a new tab
    L->>Pipe: Hello(ticket, launcher pid)
    Pipe->>Sink: ShimConnected (card shows Launching)
    Pipe-->>L: LaunchSpec
    L->>CC: start claude with the spec
    L->>Pipe: Started(session id, pid)
    Pipe->>Sink: Started (card shows Running)
    Note over L,CC: a resume that dies within seconds is started again fresh, and reported as Reminted
    CC-->>L: exits
    L->>Pipe: Exited(exit code, duration)
    Pipe->>Sink: Exited
    Sink->>Log: AppendEnd(RunEnd)
```

The launcher is a small separate program, wired by hand in its own `Program`; it references only the model and
the contracts. The messages it sends (`Hello`, `Started`, `Reminted`, `Exited`) are defined once, with
`ShimProtocol`, in `Model/Messaging`, so the app's pipe server and the launcher share them. It redeems its ticket for the launch specification, runs Claude Code in
its own tab, and reports back what happened. A ticket nobody redeems within two minutes lapses, and the card says the
start never reached its tab. If Windows refuses the terminal's own executable, the coordinator tries the `wt.exe`
alias with the same arguments. The run log gets one line when a run starts and one when it ends.

## A session's life on its card

```mermaid
stateDiagram-v2
    [*] --> NotStarted
    NotStarted --> Launching: the launcher connects
    Launching --> Running: Claude Code started
    Launching --> Ghost: ticket refused or lapsed
    Running --> Idle: registry says idle
    Idle --> Running: registry says busy
    Running --> NeedsAttention: registry says waiting
    Idle --> NeedsAttention: an open question to the user
    NeedsAttention --> Running: the user answers
    Running --> Ended: exited with code 0
    Idle --> Ended: exited with code 0
    Running --> Ghost: exited with an error
    Idle --> Ghost: exited with an error
    Ended --> NotStarted: next day
    Ghost --> Launching: Start again
    Ended --> Launching: Start again
```

`SessionLifecycle` holds the states a card can show. While a session is live, `SessionActivity` maps what Claude Code
writes in its registry entry: `busy` is Running, `idle` is Idle, and `waiting` is needs you. An idle session with an
open question for the user also counts as needs you. Once the session has gone, `CardLifecycle` looks at the run log:
a run during today makes the card Ended, and an older one makes it not started today, with when it last ran. Launching
and Ghost are set only by `BoardLaunchEventSink`, from what the launcher reports. Stopping is not a state of its own
here: it is a separate stop state, shown in the next sections.

## Following live sessions: Claude Code's own files

```mermaid
classDiagram
    class IClaudeSessionRegistry {
        <<interface>>
        +Read() SessionRegistrySnapshot
    }
    class SessionRegistryReader {
        reads ~/.claude/sessions
    }
    class SessionRegistryWatcher {
        +Changed event
        +ReadNow() SessionRegistrySnapshot
    }
    class SessionRegistrySnapshot {
        Live
        +WithSessionId(id) sessions
    }
    class LiveSession {
        Pid
        SessionId
        Cwd
        Status
        Entrypoint
        StartedUtc
        StatusSinceUtc
    }
    class IProcessProbe {
        <<interface>>
    }
    class SessionsViewModel {
        +Snapshot
        +Refresh()
        +Find(sessionId) LiveSessionViewModel
    }
    class RunEndings {
        +Reconcile(runs, live, now) runs
    }
    class LostSessions {
        +Find(workstreams, live) lost
    }
    class SessionTodoReader {
        reads ~/.claude/tasks
    }
    class WorkflowRunReader {
        reads projects/id/workflows
    }
    class SubagentActivityReader {
        reads projects/id/subagents
    }
    class TranscriptLocator {
        App/Services
        +Find(sessionId) path
    }
    class ClaudeAccountReader {
        reads ~/.claude.json
    }
    class ClaudeFolderTrust {
        patches ~/.claude.json trust
    }
    SessionRegistryReader ..|> IClaudeSessionRegistry
    SessionRegistryReader --> IProcessProbe
    SessionRegistryWatcher --> IClaudeSessionRegistry
    SessionRegistryReader --> SessionRegistrySnapshot
    SessionRegistrySnapshot o-- LiveSession
    SessionsViewModel --> IClaudeSessionRegistry
    RunEndings ..> LiveSession
    LostSessions ..> LiveSession
```

Theseus does not ask a session what it is doing. It reads the files Claude Code keeps. The registry under
`~/.claude/sessions` has one entry per live session; each entry is checked against a running process before it
counts. A watcher on that folder asks the shell to refresh. On each refresh `RunEndings` gives an ending to runs whose
session has gone without the launcher saying so, for example after a closed window or a shutdown; a run has to be
missed twice before it ends. `LostSessions` finds live sessions that belong to a card but are not followed by it.
Other readers pick up a session's task list, its workflow runs, its running subagents, the account and its usage, and
the folder trust that Claude Code asks about. Most of these readers sit in the model and read the files themselves;
the transcript readers sit in the app. The refresh itself is driven from `ShellViewModel.Sessions.cs`: it reads
the registry off the UI thread, settles the run log with `RunEndings`, and asks `CardLifecycle` for each card's
state.

## Stopping a session through the hook

```mermaid
sequenceDiagram
    actor User
    participant Shell as ShellViewModel
    participant Store as StopRequestStore
    participant CC as Claude Code
    participant H as Theseus.Hook
    participant Tab as the session's console
    User->>Shell: Stop on a card
    Shell->>Shell: StopRouting.For(lifecycle, hook installed)
    Shell->>Store: Write(PendingStopRequest)
    alt the session is idle
        Shell->>Tab: type the marker line to wake it
    end
    CC->>H: Stop or UserPromptSubmit event
    H->>Store: Waiting(session)? then Claim
    H-->>CC: the stop text (exit code 2 on Stop)
    CC->>CC: writes its handoff, then goes idle
    loop each refresh
        Shell->>Shell: SessionClosing.Decide(delivered, handoff, status)
    end
    Shell->>Tab: ConsoleTyping.TypeLine("/exit")
    Shell->>Store: Retire(session)
    CC-->>Shell: the session leaves the registry
```

A stop is a request written to a folder, addressed to one session. The hook runs inside each session Theseus started.
On the session's next Stop or prompt event it claims the request and hands its text back to Claude Code, which then
writes its handoff. On a Stop event the hook exits with code 2, which refuses the ending and makes the session read
the text. The app watches for the handoff file and for the session going quiet, then types `/exit` into the session's
console. If the console cannot be typed into, `TabNudge` tries the tab through the terminal window. `StopRouting`
picks the route first: wait for the turn to end, wake an idle session, ask the user to answer an open question first,
interrupt, or, with no hook installed, ask the user to paste the text in themselves.

The hook is wired by hand in its own `Program`. It never rewrites a file the app writes: it claims stop requests by
moving them, writes new fact files into the question inbox, and only reads the status file, so it works whether or
not the app is running. Besides stops it records the questions and permission prompts that make a card show needs
you (that code is in `Model/Questions`), refuses the question tool and an early ending for an unattended card, and
tells a session once when Theseus has stopped or restarted.

## The stop request and its stages

```mermaid
stateDiagram-v2
    [*] --> Asked: request written
    Asked --> HandedOver: the hook claimed it
    HandedOver --> HandoffWritten: handoff file newer than the request
    HandoffWritten --> ExitTyped: /exit typed
    HandoffWritten --> ExitFailed: typing refused or focus lost
    ExitFailed --> ExitTyped: tried again
    ExitTyped --> [*]: request retired
    Asked --> [*]: cancelled or expired
    HandedOver --> [*]: retired, a newer run of the session started
```

`StopState.Of` works out the stage from what is on disk and what the app tried: a waiting request, a delivered one,
the handoff file's time, and the last exit attempt. Nothing stores the stage itself. `SessionClosing.Decide` returns
Skip, Wait, Close or Retire. It closes only a session that is idle, has been quiet for twenty seconds, and has written
a handoff for this stop. It retires a request that was handed to an earlier run of the same session.

## Headless runs

```mermaid
classDiagram
    class HeadlessRunner {
        +Submit(HeadlessSubmission) queuePosition
        +Block(workstream) StartBlock
        +StateOf(workstream) HeadlessCardState
        +AskToStop(workstream) bool
        +InterruptAsync(workstream)
        +Tick()
        +Tripped
        +Ended
    }
    class HeadlessQueue {
        +Cap
        +Enter(workstream) position
        +TakeNext() workstream
        +Leave(workstream)
    }
    class HeadlessSubmission {
        Workstream
        Spec
        Reason
        StopText
    }
    class HeadlessRun {
        +Begin(prompt)
        +Observe(line)
        +Tick(now) HeadlessRunAction
        +AskToStop() bool
        +Interrupt(outcome, now)
        +Ended(exitCode, now, madeProgress) RunRecord
    }
    class HeadlessRunStart {
        RunId
        Reason
        Limits
        StartAllowance
        OverTimeGrace
    }
    class IHeadlessProcess {
        <<interface>>
    }
    class HeadlessProcess
    class RunStreamParser {
        +Parse(line) RunStreamEvent
    }
    class IRunLedger {
        <<interface>>
        +Append(RunRecord)
        +Read() records
    }
    class RunLedger
    class RunRecord {
        RunId
        Workstream
        Reason
        Outcome
        CostUsd
        Tokens
        Limit
        MadeProgress
    }
    class RunOutcome {
        <<enumeration>>
        Completed
        StoppedAtLimit
        Crashed
        FailedStart
        Failed
        OverTime
        Interrupted
    }
    class RunReason {
        <<enumeration>>
        Owner
        Duty
        Queue
        Verifier
    }
    HeadlessRunner --> HeadlessQueue
    HeadlessRunner --> IRunLedger
    HeadlessRunner ..> HeadlessSubmission
    HeadlessRunner o-- HeadlessRun
    HeadlessRun --> HeadlessRunStart
    HeadlessRun --> IHeadlessProcess
    HeadlessProcess ..|> IHeadlessProcess
    HeadlessRun ..> RunStreamParser
    RunLedger ..|> IRunLedger
    IRunLedger o-- RunRecord
    RunRecord --> RunOutcome
    RunRecord --> RunReason
```

A card whose run mode is headless runs without a tab. `HeadlessRunner` queues it when all slots are taken, starts
Claude Code with streamed JSON on standard input and output, and keeps one `HeadlessRun` per card. The run reads each
output line for tokens, cost and the last thing said. A clock tick every two seconds checks the run's limits. When a
headless run ends, the ledger gets a `RunRecord` with its outcome, cost and tokens, and whether it made progress. So
there are two records of runs: `SessionRun` lines in `runs.jsonl` for every session, in a tab or headless, and
`RunRecord` lines in the run ledger for headless runs only.

## Budgets and breakers

```mermaid
flowchart TD
    Start[Start pressed, or a duty or queue asks] --> B{HeadlessRunner.Block}
    B -->|card has a tripped breaker| R1[refused: shows the breaker and a Reset]
    B --> D{DayBudget.Check: card day and project day spend}
    D -->|spent| R2[refused: budget reached]
    D -->|allowed, with RunLimits| Run[run starts]
    Run --> T{HeadlessRun.Tick}
    T -->|time or tokens past the stop share| Ask[ask it to hand over and stop]
    T -->|time plus grace passed| Int[interrupt: OverTime]
    T -->|no session within the start allowance| End[end the process: FailedStart]
    Ask --> Rec[RunRecord: StoppedAtLimit]
    Int --> Rec2[RunRecord]
    End --> Rec2
    Run -->|exits by itself| Rec3[RunRecord]
    Rec --> J{BreakerJudge.After: runs since the last reset}
    Rec2 --> J
    Rec3 --> J
    J -->|crashes, no progress or the same error in a row, or a run over time| Trip[BreakerTrip: the card is paused]
    J -->|otherwise| Next[next queued card starts]
```

Budgets come from `BudgetSettings`, per project or overall: a cost, token and time limit for one run, and a cost
limit per card and per project for one day. Before a run, `DayBudget.Check` adds up the day's ledger and returns the
limits the run may use. During the run, the run is asked to hand over and stop at a share of its limit (ninety per
cent by default), and interrupted if it runs past its time and the grace. After each run, `BreakerJudge` looks at the
card's runs since its breaker was last reset. Three crashes or failed starts in a row, three runs in a row with no progress,
three in a row ending on the same error, or a single run over time trips the breaker; the counts are settings. The shell then pauses the card and records why; the user resets it from the card
or from the list of tripped breakers.

## The machine

```mermaid
classDiagram
    class MachineModule {
        App/Composition
    }
    class UsageViewModel
    class IUsageClient {
        <<interface>>
    }
    class OAuthUsageClient
    class ICredentialSource {
        <<interface>>
    }
    class CredentialFileSource
    class UsagePollSchedule
    class ResourcesViewModel
    class ResourceSampler
    class ICoreCounters {
        <<interface>>
    }
    class PdhCoreCounters
    class SessionResources
    class CoreClampWatch
    MachineModule ..> UsageViewModel
    MachineModule ..> ResourcesViewModel
    UsageViewModel --> IUsageClient
    UsageViewModel --> UsagePollSchedule
    OAuthUsageClient ..|> IUsageClient
    OAuthUsageClient --> ICredentialSource
    CredentialFileSource ..|> ICredentialSource
    class ResourceReading {
        +Session(rootProcessId) SessionResources
    }
    ResourcesViewModel --> ResourceSampler
    ResourcesViewModel --> ICoreCounters
    PdhCoreCounters ..|> ICoreCounters
    ResourceSampler ..> ResourceReading
    ResourceReading o-- SessionResources
    ResourcesViewModel --> CoreClampWatch
```

The machine feature tells the user how much of the account's usage is left and how hard the computer is working.
The usage client reads Claude Code's stored sign-in and asks the account's usage endpoint on a schedule. The resources
view model reads the processor through Windows' performance counters, and the sampler takes the process table and
works out each live session's share, finding a session's process through the session list. `CoreClampWatch` warns
when the machine keeps most of its processors parked while the rest are saturated. Both view models are registered in `MachineModule`.
