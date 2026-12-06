[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Locks, guards and the tool server

This page shows how Theseus shares the machine between sessions, how it stops a session doing what only the user may
do, and how a session talks to Theseus while it works.

It covers these folders:

| Folder | What it holds here |
|---|---|
| `src/Theseus.Model/Locks` | The lock book, tickets, resources, the granting rule, the lock HTTP calls, and the process and container clean-up. |
| `src/Theseus.Model/Guards` | The guards Theseus ships, installing them into Claude Code, and checking they work. |
| `src/Theseus.Model/Mcp` | The tool server's handler and every MCP tool. |
| `src/Theseus.Model/Status`, `src/Theseus.Model/Questions` | What the hook says on each event (`StatusHook`, `UnattendedHook`, `TheseusHookSettings`). |
| `src/Theseus.Model/Usage` | Reading the Claude account's usage limits. |
| `src/Theseus.Hook` | The hook program Claude Code runs on a session's events. |
| `src/Theseus.App/Services/McpHttpServer.cs` | The HTTP listener for the tools and the lock calls. |
| `src/Theseus.App/Composition` | `LocksModule`, `GuardsModule`, `ServerModule` and `MachineModule`, which wire these together. |
| `src/Theseus.App/ViewModels` | `LocksViewModel` and its rows, `GuardViewModel`, `UsageViewModel`. |
| `tools/locks`, `tools/guards`, `tools/holdout` | The lock script, the guard scripts and the command classes, embedded in the Model and installed for Claude Code. |

Two things are not where [the architecture](../architecture.md) says they will be. The `src/Theseus.Server` project
exists but holds no code: the MCP tools and the lock HTTP calls live in `Model/Mcp` and `Model/Locks`, and the listener
that serves them lives in the App, in `App/Services/McpHttpServer.cs`. And some of `Model/Locks` and `Model/Usage` still
reaches the machine itself: the process tree, the Docker containers, Claude Code's session registry and the usage
endpoint are read from there.

## Where the pieces sit

```mermaid
flowchart LR
    subgraph Session["A Claude Code session"]
        Tools["MCP tool calls"]
        Script["ndc-test-lock.sh"]
        JsGuards["Guard scripts in ~/.claude/bin"]
        HookExe["Theseus.Hook.exe"]
    end
    subgraph App["Theseus.App"]
        Listener["McpHttpServer<br/>localhost:47813"]
        Modules["ServerModule, LocksModule,<br/>GuardsModule"]
        Strip["LocksViewModel<br/>the lock strip"]
    end
    subgraph Model["Theseus.Model"]
        Handler["Mcp: McpHandler"]
        LockApi["Locks: LockHttpApi"]
        Book["Locks: LockBook"]
        Guards["Guards: GuardInstallation"]
        HookRules["Status and Questions:<br/>StatusHook, UnattendedHook"]
    end
    Tools -->|"POST /mcp/session id"| Listener
    Script -->|"POST /locks/verb"| Listener
    JsGuards -->|"GET /locks/"| Listener
    Listener --> Handler
    Listener --> LockApi
    Handler --> Book
    LockApi --> Book
    Strip --> Book
    Modules --> Listener
    Guards -->|installs| JsGuards
    HookExe --> HookRules
```

One listener in the App serves two things on localhost: the MCP tools at `/mcp/<session id>` and the plain lock calls
at `/locks/`. Both end in the same `LockBook`, so a lock taken by a tool and a lock taken by the script share one queue.
The guard scripts are files Theseus installs into Claude Code's folder; `Theseus.Hook.exe` is a separate program Claude
Code runs on a launched session's events.

## Locks: the main types

```mermaid
classDiagram
    class LockBook {
        +Request(LockRequest) LockAnswer
        +Check(token) LockAnswer
        +Attach(token, processId) LockAnswer
        +Finish(token, exitCode) LockAnswer
        +Release(token) LockAnswer
        +Leave(LockRequest) LockAnswer
        +ReleaseForSession(sessionId, lock, scope) LockAnswer
        +Reorder(token, position) bool
        +Cancel(token) bool
        +ForceRelease(lock) bool
        +Rule(ResourceRule, ruledBy)
        +Overturn(resource) bool
        +Sweep()
        +Snapshot() LockTicket list
        +Changed event
    }
    class LockTicket {
        Token
        Who
        Purpose
        Mode
        Scope
        GrantedUtc
        ReservedUntilUtc
        ProcessId
        TestHosts
        Overtaken
        +IsHolder bool
        +PublicView() LockHolder
    }
    class LockRequest
    class LockAnswer {
        Status
        Detail
        Token
        Position
        Holder
    }
    class HoldMode {
        <<enumeration>>
        Process
        Session
    }
    class LockStatus {
        <<enumeration>>
        Granted
        Waiting
        Ended
        Unknown
        Refused
    }
    class ResourceTable
    class LockStateStore
    class LockHistory
    class ILockLiveness {
        <<interface>>
    }
    class IProcessTree {
        <<interface>>
    }
    class IOrphanCleaner {
        <<interface>>
    }
    class LockHttpApi {
        +Handle(method, verb, body) McpResponse
    }
    LockBook "1" o-- "*" LockTicket : queue in request order
    LockBook --> ResourceTable : what clashes
    LockBook --> LockStateStore : locks.json
    LockBook --> LockHistory : locks-history.jsonl
    LockBook --> ILockLiveness : is the holder alive
    LockBook --> IProcessTree : test hosts under a holder
    LockBook --> IOrphanCleaner : clean up after a dead run
    LockRequest ..> LockTicket : becomes
    LockBook ..> LockAnswer : answers with
    LockTicket --> HoldMode
    LockAnswer --> LockStatus
    LockHttpApi --> LockBook
```

`LockBook` is the one place that holds and grants locks. Every ticket, held or waiting, sits in one list in request
order and is saved whole to `locks.json` on each change, so a restarted Theseus carries on with the same queue. Each
event is also added to the lock history. A ticket has a secret token: only the requester can attach, finish or release
it, and everyone else sees it through `PublicView`, which leaves the token out. Reordering, cancelling and forced
release are only called from the lock strip on the board, never from a tool or the script.

## Resources, scopes and granting

```mermaid
flowchart TD
    Ask["A request names a lock<br/>(tests, dev-stack, llama)<br/>or a scope of resources"] --> Scope["PredefinedScopes turns the name into claims<br/>tests = cpu-build all + docker-build 1 + sql-containers 1"]
    Scope --> Known{"Does the resource table<br/>know every resource?"}
    Known -- no --> Alone["Held alone: it clashes with every hold<br/>and waits for the arbiter's ruling"]
    Known -- yes --> Cycle{"Would it close a wait cycle?<br/>DeadlockCheck"}
    Alone --> Cycle
    Cycle -- yes --> Refused["Refused, and recorded<br/>as a stopped deadlock"]
    Cycle -- no --> Queue["Joins the end of the one queue"]
    Queue --> Plan["GrantPlanner, on every change and every sweep"]
    Plan --> Fits{"Does its whole scope fit<br/>beside every hold?"}
    Fits -- yes --> Granted["Granted, even ahead of an earlier waiter"]
    Fits -- no --> Waits["Waits"]
    Granted --> Count["Each earlier waiter it clashed with<br/>is counted as overtaken"]
    Count --> Limit{"Overtaken twice?"}
    Limit -- yes --> Reserve["What that waiter needs is held back for it,<br/>as if already held"]
```

A lock is a set of resource claims. The resource table starts with SQL test containers, whole-solution builds, Docker
builds, a compose project, a host port, a source tree's build output, the dev stack and the model server, each with a
capacity and the resources it clashes with. A request is granted as soon as all its claims fit beside what is already
held, so a small request can pass a large one. To stop a large request waiting for ever, a waiter passed twice has its
resources held back until it is granted. A request whose resource nobody has ruled on is held alone until a session
named as the machine's arbiter calls `rule_resource`; the user can overturn any ruling from the board.

## A ticket's life

```mermaid
stateDiagram-v2
    [*] --> Waiting : request
    [*] --> Refused : bad request or wait cycle
    Waiting --> Reserved : granted to a process hold
    Waiting --> Held : granted to a session hold
    Waiting --> Ended : released or left by the requester
    Waiting --> Ended : silent for five minutes (waiter dropped)
    Waiting --> Ended : cancelled by the user
    Waiting --> Waiting : moved by the user
    Reserved --> Held : attach with the process id
    Reserved --> Ended : not taken up in two minutes
    Held --> Ended : finish or release
    Held --> Ended : holder process or session gone
    Held --> Ended : released by the user
    Refused --> [*]
    Ended --> [*]
```

A process hold is granted first as a reservation: the script must attach its own process within two minutes, or the
grant lapses and passes on. Once attached, the hold lasts exactly as long as that process. A session hold, taken with
`lock_acquire`, lasts until the session releases it, the session's process ends, or the user releases it; no timer takes
it away. Every 15 seconds `LocksModule` runs `Sweep`, which ends holds whose holder has gone and grants the next. When a
test run's holder dies, `OrphanCleaner` first ends the test hosts recorded under it and removes the Testcontainers
containers created during the hold. Time while Theseus was not running is not counted against anyone in the queue.

## One test run through the lock script

```mermaid
sequenceDiagram
    participant S as Session shell
    participant Sh as ndc-test-lock.sh
    participant L as McpHttpServer /locks/
    participant B as LockBook
    S->>Sh: run "who" "label" -- dotnet test ...
    Sh->>L: POST request (lock, who, purpose, mode process, cwd, commit, command)
    L->>B: Request
    B-->>Sh: waiting, token, position
    loop until granted or the wait budget runs out
        Sh->>L: POST check (token)
        L->>B: Check
        B-->>Sh: waiting or granted
    end
    Sh->>L: POST attach (token, Windows process id)
    L->>B: Attach
    B-->>Sh: granted, scope
    Sh->>S: runs the command
    S-->>Sh: exit code
    Sh->>L: POST finish (token, exit code)
    L->>B: Finish, records the run result
    Note over Sh,B: On Ctrl-C or any other exit the script calls release instead
```

The script is the only way a command takes a process hold. Its verbs are `run`, `wait`, `run --token`, `status`,
`release` and `leave`; the HTTP calls behind them are `request`, `check`, `attach`, `finish`, `release` and `leave`,
plus `GET /locks/` for the listing. With no wait budget, a busy lock gives up its place at once; `wait` keeps the place
and prints the token, and `run --token` takes up the grant later. `finish` records the exit code against the commit and
command, so the same run asked for again on the same commit can be told how it ended.

## Guards: what ships and how it is installed

```mermaid
classDiagram
    class GuardCatalog {
        +Holdout GuardDefinition
        +Trunk GuardDefinition
        +TestsLock GuardDefinition
        +All list
    }
    class GuardDefinition {
        Name
        Description
        Guard GuardFile
        Companions GuardFile list
        Tools list
        +Matcher string
        +Prove(path) GuardOutcome
    }
    class GuardFile {
        FileName
        ResourceName
        +Text string
    }
    class GuardInstallation {
        +State() GuardState
        +Install() GuardOutcome
        +Undo() GuardOutcome
        +Prove() GuardOutcome
        +HookEntryChange() string
        +AddHookEntry() GuardOutcome
    }
    class GuardState {
        IsInstalled
        IsUpToDate
        HookIsRegistered
        CanUndo
        +IsReady bool
    }
    class GuardSetupCheck {
        +Findings() GuardFinding list
        +Notice(findings, saidFor) string
    }
    class GuardFinding
    class GuardProblem {
        <<enumeration>>
        NotInstalled
        OutOfDate
        NotRun
    }
    class GuardViewModel
    GuardCatalog --> GuardDefinition
    GuardDefinition --> GuardFile
    GuardInstallation --> GuardDefinition
    GuardInstallation ..> GuardState
    GuardSetupCheck --> GuardInstallation
    GuardSetupCheck ..> GuardFinding
    GuardFinding --> GuardProblem
    GuardViewModel --> GuardInstallation
```

Theseus ships three guards: the holdout guard, the trunk guard and the tests-lock guard. Each is a Node script embedded
in the Model, with any files it needs beside it; the tests-lock guard brings the lock script and the command classes.
From Options, `GuardViewModel` installs a guard into Claude Code's `bin` folder, keeping the old copy for Undo, then
proves it by running it on one command it must refuse and one it must let through. Adding the hook entry to Claude
Code's settings is a separate step the user confirms. At start-up, `GuardsModule` runs `GuardSetupCheck` and says once
if any guard is missing, out of date or not run; it never writes a guard by itself.

## What is refused before a tool runs

```mermaid
flowchart TD
    Call["A session is about to run a tool"] --> Which{"Which PreToolUse hooks match?"}
    Which -->|"Bash or PowerShell"| Tests["tests-lock guard"]
    Which -->|"Bash or PowerShell"| Trunk["trunk guard"]
    Which -->|"every tool"| Holdout["holdout guard"]
    Which -->|"mcp__theseus__*, launched sessions"| Status["Theseus.Hook: StatusHook"]
    Which -->|"AskUserQuestion, unattended cards"| Parked["Theseus.Hook --unattended:<br/>UnattendedHook"]
    Tests --> T1["Deny: container-backed test runs, compose builds<br/>and solution builds not run through the lock script"]
    Trunk --> T2["Deny: pushing to main, master or trunk;<br/>merging, approving, voting on, completing or abandoning a pull request"]
    Trunk --> T3["Ask: deleting a branch, force-pushing"]
    Holdout --> T4["Deny: reading or writing a project's holdout folder,<br/>except as its role allows"]
    Status --> T5["Deny with the reason when Theseus<br/>is not running"]
    Parked --> T6["Deny the question tool: ask with ask_owner<br/>and carry on"]
```

There are two kinds of guard. The three shipped guards are Node scripts registered in the user's own Claude Code
settings, so they reach every session on the machine, launched by Theseus or not. The tests-lock guard and Theseus
read the same command classes file, so what the guard refuses and what Theseus grants cannot drift apart.
`Theseus.Hook.exe` is registered only in the settings Theseus gives a session it launches. On PreToolUse it refuses
Theseus's own tools when Theseus is not running, so the session learns why rather than failing to connect, and in an
unattended project it refuses the question tool. The same program also handles Notification, Stop and
UserPromptSubmit events; those are covered with questions and stop requests.

## How a session reaches the tool server

```mermaid
sequenceDiagram
    participant SM as ServerModule
    participant H as McpHttpServer
    participant LC as LaunchCoordinator
    participant C as Claude Code session
    participant MH as McpHandler
    SM->>H: Start on port 47813
    SM->>LC: McpConfigFor, hook settings
    LC->>C: launch with --mcp-config (url /mcp/session id),<br/>--allowedTools (the pre-approved tools)
    C->>H: POST /mcp/session id: initialize
    H->>H: LocalRequestGate: refuse any request with an Origin
    H->>MH: Handle(session id, body)
    MH-->>C: server info and instructions
    C->>H: POST tools/list
    MH-->>C: every tool, plus rule_resource for the arbiter card
    C->>H: POST tools/call
    MH->>MH: find the session in the run log
    MH-->>C: one JSON result
```

When the App starts, `ServerModule` starts the listener; if the port is taken, sessions start without the tools rather
than pointed at nothing. Each launched session is given its own address, ending in its session id, so the server knows
who is calling from the path, not from anything the session says. Tools that only read or record are pre-approved; tools
that change the board, such as reports, proposals, links, starting other cards and project objectives, are asked about
in the session's tab first. A call from a session that is not in the run log is refused, because it has no card to act
for. The gate refuses any request carrying an Origin header, so no web page can reach the server.

## Which part of the model each tool calls

```mermaid
flowchart LR
    subgraph Time
        T1["start_work, stop_work, whoami"] --> WL["WorkLog: work marks"]
        T2["time_for"] --> ITC["IssueTimeCalculator"]
    end
    subgraph Locks
        T3["locks, lock_acquire,<br/>lock_release, rule_resource"] --> LB["LockBook"]
    end
    subgraph Links
        T4["related, report_back,<br/>link_workstream, unlink_workstream"] --> LK["LinkBook"]
    end
    subgraph Proposals
        T5["propose_workstream, proposal_status,<br/>withdraw_proposal, reject_proposal"] --> PB["ProposalCheck, ProposalBook"]
        T6["approve_proposal; propose in a project"] --> SH1["the shell, on the UI thread"]
    end
    subgraph Workstreams
        T7["start, stop, pause,<br/>resume_workstream"] --> WC["IWorkstreamControl,<br/>StartRequestBook"]
        T8["workstreams"] --> BS["BoardSnapshot"]
        T9["record_work_item,<br/>name_work_items"] --> WI["WorkItemBook"]
    end
```

```mermaid
flowchart LR
    subgraph Projects
        P1["now_at, record_round, tick_criterion,<br/>add_objective, set_criteria,<br/>record_decision, set_waiting"] --> PT["ProjectTools: writes project.md<br/>through the shell"]
        P2["gates, accept_spec"] --> SG["ISpecGates, with the diagram check"]
        P3["record_review, record_tests"] --> CT["CheckTools"]
        P4["standup_note"] --> PE["PieceEvents"]
    end
    subgraph Questions
        Q1["ask_owner"] --> AO["AskOwnerTool: the shell's questions"]
        Q2["events"] --> EV["the user's board actions for the card"]
    end
    subgraph Duties
        D1["set_duty, duties,<br/>pause_duty, end_duty"] --> DT["DutyTools: DutyBook"]
    end
```

`McpHandler` is one large class that routes each call by name. Project, check, question and duty tools are handed to
their own tool classes in `Model/Mcp`; the rest are answered inside the handler from the books and ports it was given.
`ServerModule` builds it with those books and with callbacks into the shell. Calls that change what the board shows,
such as approving a proposal or writing `project.md`, are sent to the UI thread; the lookups, such as which session is
calling, run off it, so a busy board does not keep a session waiting.

## Usage limits

```mermaid
sequenceDiagram
    participant VM as UsageViewModel
    participant PS as UsagePollSchedule
    participant UC as OAuthUsageClient
    participant CS as CredentialFileSource
    participant API as Claude usage endpoint
    loop every 20 seconds, and on Refresh
        VM->>PS: MayPollNow?
        alt allowed
            VM->>UC: read usage
            UC->>CS: the account's OAuth credentials
            UC->>API: GET usage
            API-->>UC: limits, or a request to back off
            UC-->>VM: UsageFetchResult
            VM->>PS: record success or throttling
        end
    end
```

The usage strip shows how much of the account's five-hour and weekly windows is used. `UsageViewModel` asks often, but
`UsagePollSchedule` decides when a read may really happen, because the endpoint refuses far more readily than it
answers and backs off further after each refusal. The credentials are read from Claude Code's own file at the moment
they are needed, and only the account's own block is taken. It is wired in `MachineModule`, not with the locks.
