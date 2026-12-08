[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Locks, guards and the tool server

This page shows how Theseus shares the machine between sessions, how a session talks to Theseus while it works, and how
Theseus stops a session doing what only the user may do. It draws the code as it is: where each piece sits in the
layers, the classes and the ports between them, every scenario as an event trace naming the real classes and calls, and
the states each thing passes through. The rules for where code belongs are on [Architecture](../architecture.md).

Four parts work together here:

- **Locks.** One `LockBook` holds every lock on the machine. The lock script asks for a lock over plain HTTP, a session
  asks with the `lock_acquire` tool, and the user reorders, cancels and releases from the lock strip. All three end in
  the same book and the same queue.
- **The tool server.** One HTTP listener in the App serves the MCP tools at `/mcp/<session id>` and the lock calls at
  `/locks/`. `McpHandler` answers every tool by calling the model's books and ports.
- **Guards.** Node scripts Theseus ships and installs into Claude Code's settings, which refuse a command before it
  runs: a test run outside the lock, a push to the trunk, a read of the holdout folder. Beside them, `Theseus.Hook.exe`
  answers the hook events of the sessions Theseus launches.
- **Usage.** The usage strip reads how much of the account's limits is used, as rarely as the endpoint allows.

## Scenarios

Locks:

1. [A test run through the lock script](#s1-a-test-run-through-the-lock-script)
2. [The lock is busy and the script has no wait budget](#s2-the-lock-is-busy-and-the-script-has-no-wait-budget)
3. [Wait for the lock, then take it up later](#s3-wait-for-the-lock-then-take-it-up-later)
4. [A grant nobody takes up, and a waiter that stops asking](#s4-a-grant-nobody-takes-up-and-a-waiter-that-stops-asking)
5. [The holder's process dies mid-run](#s5-the-holders-process-dies-mid-run)
6. [A request is refused](#s6-a-request-is-refused)
7. [Leaving the queue without the token](#s7-leaving-the-queue-without-the-token)
8. [A sequence of steps keeps its place](#s8-a-sequence-of-steps-keeps-its-place)
9. [A session holds a lock with lock_acquire, then its session ends](#s9-a-session-holds-a-lock-with-lock_acquire-then-its-session-ends)
10. [A resource nobody has ruled on, and the arbiter's ruling](#s10-a-resource-nobody-has-ruled-on-and-the-arbiters-ruling)
11. [The user reorders, cancels or releases from the lock strip](#s11-the-user-reorders-cancels-or-releases-from-the-lock-strip)
12. [Stop the project releases its cards' locks](#s12-stop-the-project-releases-its-cards-locks)
13. [Theseus restarts, or its lock state cannot be read](#s13-theseus-restarts-or-its-lock-state-cannot-be-read)
14. [Listing the locks](#s14-listing-the-locks)

The tool server:

15. [Theseus starts its server, or the port is taken](#s15-theseus-starts-its-server-or-the-port-is-taken)
16. [A launched session connects and lists its tools](#s16-a-launched-session-connects-and-lists-its-tools)
17. [A tool call, and the calls that are refused](#s17-a-tool-call-and-the-calls-that-are-refused)
18. [A tool that changes the board, and a board that does not answer](#s18-a-tool-that-changes-the-board-and-a-board-that-does-not-answer)
19. [A Theseus tool is called while Theseus is not running](#s19-a-theseus-tool-is-called-while-theseus-is-not-running)
20. [An unattended card reaches for the question tool](#s20-an-unattended-card-reaches-for-the-question-tool)

Guards and usage:

21. [The tests-lock guard refuses an unlocked test run](#s21-the-tests-lock-guard-refuses-an-unlocked-test-run)
22. [Installing a guard from Options, and undoing it](#s22-installing-a-guard-from-options-and-undoing-it)
23. [The set-up check at start-up](#s23-the-set-up-check-at-start-up)
24. [Reading the account's usage, and being throttled](#s24-reading-the-accounts-usage-and-being-throttled)

## Where it sits in the layers

```mermaid
flowchart TB
    subgraph AppL["Theseus.App"]
        Comp["Composition: LocksModule, ServerModule,<br/>GuardsModule, MachineModule"]
        Http["Services/McpHttpServer<br/>(target: Server/Hosting)"]
        Disp["Services/DispatchedWorkstreamControl,<br/>DispatchedSpecGates, DiagramCheckedSpecGates"]
        VMs["ViewModels: LocksViewModel and its rows,<br/>GuardViewModel, AutoModeViewModel, UsageViewModel<br/>(target: Theseus.ViewModels)"]
    end
    subgraph ModelL["Theseus.Model"]
        Locks["Locks: LockBook, tickets, resources, planner,<br/>stores, LockHttpApi (target: Server/Http/Locks),<br/>process and Docker adapters (target: Infrastructure)"]
        Mcp["Mcp: McpHandler, tool classes, LocalRequestGate<br/>(target: Server/Tools and Server/Hosting)"]
        Guards["Guards: GuardCatalog, GuardInstallation,<br/>GuardSetupCheck, AutoModeEnvironment"]
        Status["Status, Questions: StatusHook, UnattendedHook,<br/>TheseusStatusFile (target: Contracts/Sessions)"]
        Usage["Usage: UsagePollSchedule, OAuthUsageClient,<br/>CredentialFileSource (target: Infrastructure)"]
    end
    subgraph Other["Other projects"]
        Server["Theseus.Server: no code"]
        Hook["Theseus.Hook: Program, HookRun"]
        Tools["tools/locks, tools/guards, tools/holdout:<br/>scripts embedded in the Model"]
    end
    Comp --> Http
    Comp --> Disp
    Comp --> VMs
    Http --> Mcp
    Http --> Locks
    Mcp --> Locks
    VMs --> Locks
    VMs --> Guards
    VMs --> Usage
    Hook --> Status
    Tools -.->|"embedded resources"| Locks
    Tools -.->|"embedded resources"| Guards
```

The diagram shows where each piece of this area is today, with the place [Architecture](../architecture.md) gives it
where that differs. The `Theseus.Server` project exists but holds no code: the MCP tools and the lock routes are in
`Model/Mcp` and `Model/Locks`, and the listener is in `App/Services`. Several Model files here still reach the machine
directly (the process tree, Docker, the usage endpoint, Claude Code's files) and are listed in
`src/Theseus.Model/BannedApiSuppressions.editorconfig`. In the feature order Locks sits above Links and below Projects,
and Guards sits above Duties: a lock knows a card's run family through Links, and nothing below Locks knows of locks.

## The pieces at run time

```mermaid
flowchart LR
    subgraph Session["A Claude Code session"]
        Tools["MCP tool calls"]
        Script["ndc-test-lock.sh"]
        JsGuards["guard scripts in<br/>Claude Code's bin folder"]
        HookExe["Theseus.Hook.exe"]
    end
    subgraph App["Theseus.App process"]
        Listener["McpHttpServer<br/>localhost:47813"]
        Strip["LocksViewModel"]
        Sweep["LocksModule timer<br/>every 15 s"]
    end
    subgraph Model["Theseus.Model, in the App process"]
        Handler["McpHandler"]
        LockApi["LockHttpApi"]
        Book["LockBook"]
    end
    Files[("locks.json<br/>locks-history.jsonl<br/>resources.json")]
    StatusFile[("status.json")]
    Tools -->|"POST /mcp/session id"| Listener
    Script -->|"POST /locks/verb"| Listener
    JsGuards -->|"GET /locks/"| Listener
    Listener --> Handler
    Listener --> LockApi
    Handler --> Book
    LockApi --> Book
    Strip --> Book
    Sweep --> Book
    Book --> Files
    HookExe -->|"reads"| StatusFile
```

The component view shows that every way in ends in one `LockBook`. A lock taken by the script, by a tool and seen on the
strip is the same ticket in the same queue. The hook does not talk to the server: it reads the status file the App
writes, so it can still answer when the App is gone.

## Locks: the object model

### The book and its tickets

```mermaid
classDiagram
    class LockBook {
        +Reservation$ 2 min
        +WaiterGrace$ 5 min
        +SequenceLimit$ 12 h
        +StepGap$ 2 min
        +Table ResourceTable
        +Request(LockRequest) LockAnswer
        +Check(token) LockAnswer
        +Attach(token, processId) LockAnswer
        +Finish(token, exitCode) LockAnswer
        +Release(token) LockAnswer
        +Leave(LockRequest) LockAnswer
        +ReleaseForSession(sessionId, lockName, scope) LockAnswer
        +Sweep()
        +Snapshot() list of LockTicket
        +Changed event
    }
    class LockTicket {
        <<record>>
        +Token
        +Lock
        +Who
        +Purpose
        +HoldMode Mode
        +RequesterKey
        +RequestedUtc
        +LastSeenUtc
        +SessionId
        +GrantedUtc
        +ReservedUntilUtc
        +ProcessId
        +ProcessStart
        +Card, Command, Commit
        +int Overtaken
        +bool HeldAlone
        +bool HeldUntilReleased
        +IsHolder bool
        +Claims
        +GrantClaims
        +PublicView() LockHolder
        +Needs(resource) bool
    }
    class LockRequest {
        <<record>>
        +Lock
        +Who
        +Purpose
        +HoldMode Mode
        +WorkingDirectory
        +SessionId
        +Scope
        +Card, Command, Commit
        +bool Again
        +Root
        +Since
    }
    class LockAnswer {
        <<record>>
        +LockStatus Status
        +Detail
        +Token
        +Lock
        +int Position
        +LockHolder Holder
        +ReservedUntilUtc
        +Scope
    }
    class LockHolder {
        <<record>>
        the ticket without its token
    }
    class LockStatus {
        <<enumeration>>
        Granted
        Waiting
        Ended
        Unknown
        Refused
    }
    class HoldMode {
        <<enumeration>>
        Process
        Session
    }
    class ResourceClaim {
        <<record>>
        +Resource
        +int Amount
        +All$
        +Normalise(claims)$
    }
    class HeldProcess {
        <<record>>
        +ProcessId
        +Start
        +Name
    }
    class RunResult {
        <<record>>
        +Card
        +Commit
        +Command
        +ExitCode
        +WhenUtc
    }
    LockBook "1" *-- "*" LockTicket : one queue, request order
    LockBook "1" *-- "0..200" RunResult : recent runs
    LockBook ..> LockRequest : takes
    LockBook ..> LockAnswer : returns
    LockRequest ..> LockTicket : becomes
    LockTicket --> HoldMode
    LockTicket "1" o-- "*" ResourceClaim : Scope
    LockTicket "1" o-- "*" HeldProcess : TestHosts
    LockTicket ..> LockHolder : PublicView
    LockAnswer --> LockStatus
    LockAnswer --> LockHolder : who it waits behind
```

`LockBook` is the aggregate root: every ticket, held or waiting, sits in one list in request order, and every change
goes through it. A ticket is a record, so a change replaces it. Its token is the one secret: only the requester is
given it, and `PublicView` leaves it out of every listing, so only the requester can attach, finish or release. A
ticket is a holder once `GrantedUtc` is set. `RequesterKey` is who asked and for what, so asking again finds the same
ticket and keeps its place.

### Resources, scopes and the granting rules

```mermaid
classDiagram
    class ResourceTable {
        +SqlContainers$ sql-containers
        +CpuBuild$ cpu-build
        +DockerBuild$ docker-build
        +SeedRules$
        +Rules
        +Seeded()$ ResourceTable
        +With(ResourceRule) ResourceTable
        +Rule(resource) ResourceRule
        +IsKnown(resource) bool
        +Capacity(resource) int
        +Fits(request, holds) bool
    }
    class ResourceRule {
        <<record>>
        +Name
        +int Capacity
        +ClashesWith
        +Why
        +RuledBy
        +RuledUtc
        +Covers(resource) bool
    }
    class ResourceClaim {
        <<record>>
    }
    class LockNames {
        <<static>>
        +Tests$
        +DevStack$
        +Llama$
        +All$
        +Find(name)$
    }
    class PredefinedScopes {
        <<static>>
        +Find(name, table)$ claims
    }
    class CommandClasses {
        +Shipped$
        +Classify(command)
        +LeastScope(command, root, folder) claims
    }
    class CommandClassFile {
        <<record>>
        +Exempt
        +Classes
    }
    class CommandClass {
        <<record>>
        +Name
        +Pattern
        +Scope
    }
    class GrantPlanner {
        <<static>>
        +OvertakeLimit$ 2
        +Plan(tickets, table, mayReserve)$ GrantPlan
    }
    class GrantPlan {
        <<record>>
        +Granted
        +Overtaken
        +Reserved
    }
    class DeadlockCheck {
        <<static>>
        +Stuck(tickets, table, reserved)$
        +ReservationIsSafe(tickets, table, reserved, candidate)$
        +Closes(tickets, request, table, reserved, now)$ StoppedDeadlock
    }
    class StoppedDeadlock {
        <<record>>
        +WhenUtc
        +Owners
        +Resources
        +Detail
    }
    ResourceTable "1" *-- "*" ResourceRule
    PredefinedScopes ..> LockNames
    PredefinedScopes ..> ResourceClaim : tests, dev-stack, llama
    CommandClasses ..> CommandClassFile : parsed from the embedded file
    CommandClassFile *-- CommandClass
    CommandClasses ..> ResourceClaim : least scope of a command
    GrantPlanner ..> ResourceTable : Fits
    GrantPlanner ..> GrantPlan : returns
    GrantPlanner ..> DeadlockCheck : mayReserve
    DeadlockCheck ..> ResourceTable : Fits
    DeadlockCheck ..> StoppedDeadlock : returns
```

A lock is a set of resource claims, and `ResourceTable` says what fits beside what: each rule has a capacity and the
resources it clashes with. The table is seeded with SQL test containers, whole-solution builds, Docker builds, a compose
project, a host port, a source tree's build output, the dev stack and the model server. Three names are shorthands for
a scope (`tests` is all of `cpu-build`, one `docker-build` and one `sql-containers`). `CommandClasses` reads the same
command-classes file the tests-lock guard reads, so what the guard refuses and the scope Theseus grants cannot drift
apart. The planner and the deadlock check are pure functions of the tickets and the table, which is why they are
tested without a clock or a process.

### The ports the book reaches the machine through

```mermaid
classDiagram
    class LockBook
    class ILockLiveness {
        <<interface>>
        +StartOf(processId) string
        +IsSessionAlive(sessionId) bool
    }
    class RegistryLockLiveness
    class IProcessTree {
        <<interface>>
        +TestHostsUnder(processId)
    }
    class WindowsProcessTree
    class IOrphanCleaner {
        <<interface>>
        +Clean(testHosts, fromUtc, toUtc) string
    }
    class OrphanCleaner {
        +ForThisMachine(probe, containers)$
    }
    class ITestContainers {
        <<interface>>
        +List()
        +Remove(id)
    }
    class DockerTestContainers
    class IClock {
        <<interface>>
        +UtcNow
    }
    class LockStateStore {
        +WasUnreadable bool
        +Load()
        +Save(tickets) bool
    }
    class ResourceTableStore {
        +Load() ResourceTable
        +Save(table) bool
    }
    class LockHistory {
        +Append(LockEvent)
        +Read()
    }
    class LockEvent {
        <<record>>
        +WhenUtc
        +LockEventKind Kind
        +WaitedSeconds
        +HeldSeconds
        +Detail
    }
    class IClaudeSessionRegistry {
        <<interface>>
    }
    LockBook --> ILockLiveness : is the holder alive
    LockBook --> IProcessTree : test hosts under a holder
    LockBook --> IOrphanCleaner : clear up after a dead run
    LockBook --> IClock
    LockBook --> LockStateStore : locks.json
    LockBook --> ResourceTableStore : resources.json
    LockBook --> LockHistory : locks-history.jsonl
    LockHistory ..> LockEvent
    RegistryLockLiveness ..|> ILockLiveness
    RegistryLockLiveness --> IClaudeSessionRegistry
    WindowsProcessTree ..|> IProcessTree
    OrphanCleaner ..|> IOrphanCleaner
    OrphanCleaner --> ITestContainers
    DockerTestContainers ..|> ITestContainers
```

The book never touches a process or a container itself: it asks through four ports. A process hold is alive while the
process with that id has the same start time it had when it attached, so a reused process id is not mistaken for the
holder. A session hold is alive while Claude Code's session registry lists the session. All four adapters sit in
`Model/Locks` today, not in Infrastructure. The stores save the whole ticket list on every change, and the history is
an append-only log of `LockEvent`s, which the time pages read to measure what waiting costs.

### What talks to the book

```mermaid
classDiagram
    class LockBook {
        +Request()
        +Check()
        +Attach()
        +Finish()
        +Release()
        +Leave()
        +ReleaseForSession()
        +Rule()
        +Overturn()
        +Reorder()
        +MoveNextTo()
        +Cancel()
        +ForceRelease()
        +ForceReleaseTicket()
        +NeedsRuling()
        +StoppedDeadlocks()
        +RecentRuns()
    }
    class LockHttpApi {
        +Handle(method, verb, body) McpResponse
    }
    class McpHandler {
        -Locks()
        -LockAcquire(session, arguments)
        -LockRelease(session, arguments)
        -RuleResource(session, arguments)
    }
    class LocksViewModel {
        +Rows
        +IsOpen
        -Refresh()
        -CheckContainers()
    }
    class LockRowViewModel
    class LockWaiterViewModel {
        +MoveUpCommand
        +MoveDownCommand
        +CancelCommand
    }
    class LockHolderViewModel {
        +ConfirmReleaseCommand
    }
    class LockRulingViewModel {
        +OverturnCommand
    }
    class CardLocks {
        <<static>>
        +Of(tickets, card, sessionId)$
        +Release(book, card, sessionId, isAlive)$ int
    }
    class LocksModule {
        +Register(services)
        +Wire(services)
    }
    LockHttpApi --> LockBook : script verbs
    McpHandler --> LockBook : session tools
    LocksViewModel --> LockBook : owner's actions, Changed
    LocksViewModel *-- LockRowViewModel
    LockRowViewModel *-- LockHolderViewModel
    LockRowViewModel *-- LockWaiterViewModel
    LocksViewModel *-- LockRulingViewModel
    CardLocks --> LockBook : Stop the project
    LocksModule ..> LockBook : builds, sweeps every 15 s
    LocksModule ..> LocksViewModel : builds
```

Each surface is given only the calls its caller may make. The script's HTTP API offers request, check, attach, finish,
release and leave. The tools offer a session hold, its release and, for the arbiter, a ruling. Reordering, cancelling,
releasing someone else's hold and overturning a ruling are reachable only from the strip's view models and from
`CardLocks` when the user stops a project. `LocksModule` builds the book with its adapters and starts the sweep timer.

## Locks: states and rules

### A ticket's life

```mermaid
stateDiagram-v2
    [*] --> Refused : bad request, same run already going, or wait cycle
    [*] --> Waiting : Request
    Waiting --> Waiting : Check, or moved by the user
    Waiting --> Reserved : granted, process hold
    Waiting --> Held : granted, session hold
    Waiting --> Ended : Release or Leave by the requester
    Waiting --> Ended : silent past WaiterGrace
    Waiting --> Ended : its session ended
    Waiting --> Ended : Cancel by the user
    Reserved --> Held : Attach with a live process id
    Reserved --> Ended : not taken up within Reservation
    Held --> Ended : Finish or Release
    Held --> Ended : holder process or session gone
    Held --> Ended : ForceReleaseTicket by the user
    Refused --> [*]
    Ended --> [*]
```

A process hold is granted first as a reservation: the script must attach its own process within two minutes or the
grant lapses and passes on. Once attached, the hold lasts exactly as long as that process. A session hold lasts until
its session releases it, the session ends, or the user releases it; no timer takes it. An ended ticket is removed from
the list, and its last words are kept for 500 tokens, so a late `check` still learns why it ended.

### How a request is scoped and placed

```mermaid
flowchart TD
    A(["LockBook.Request"]) --> B{"Lock name known,<br/>who and purpose given,<br/>session id for a session hold?"}
    B -- no --> R1(["Refused"])
    B -- yes --> C["ScopeOf: the named scope<br/>+ the declared scope<br/>+ CommandClasses.LeastScope(command)"]
    C --> D{"Any claims?"}
    D -- no --> R2(["Refused: needs a lock,<br/>a scope or a command"])
    D -- yes --> E{"Same RequesterKey<br/>already queued?"}
    E -- yes --> F["Keep the ticket and its place,<br/>refresh LastSeenUtc, no token returned"]
    E -- no --> G{"Same card family, commit and command<br/>already running, and not Again?"}
    G -- yes --> R3(["Refused: wait for that run"])
    G -- no --> H["New ticket at SequencePlace;<br/>HeldAlone if a resource is unknown"]
    H --> I{"DeadlockCheck.Closes?"}
    I -- yes --> R4(["Refused, recorded as a stopped deadlock"])
    I -- no --> J["Promote: GrantPlanner.Plan"]
    F --> J
    J --> K(["Answer: Granted or Waiting with position"])
```

This activity shows the order of the checks inside `Request`. A command the classes do not recognise, with nothing else
declared, is held for the whole `tests` scope, so an unknown command is never under-locked. The same run asked for
twice, by a card or by its verifier (`RunFamily`), is refused with how the first one stands, rather than queued twice.

### How the planner grants

```mermaid
flowchart TD
    A(["GrantPlanner.Plan"]) --> B["taken = the claims of every holder"]
    B --> C{"Next waiter, in queue order"}
    C -- none left --> Z(["GrantPlan: Granted, Overtaken, Reserved"])
    C --> D["passed = earlier waiters it clashes with"]
    D --> E["Reserve any passed waiter<br/>already overtaken twice"]
    E --> F{"Does its whole scope fit<br/>beside taken?"}
    F -- yes --> G["Grant it, add its claims to taken,<br/>count one overtake for each passed waiter"]
    G --> C
    F -- no --> H["It waits"]
    H --> I{"Overtaken twice?"}
    I -- yes --> J["Reserve it: its claims count as taken,<br/>if DeadlockCheck.ReservationIsSafe"]
    I -- no --> C
    J --> C
```

The planner lets a small request pass a large one, so one long test run does not hold up a quick model-server call. To
stop a large request waiting for ever, a waiter passed twice has what it needs held back as if already granted. A
reservation that would itself close a cycle is not made. The planner runs on every change and every sweep.

### A resource's ruling

```mermaid
stateDiagram-v2
    [*] --> Seeded : in the seeded table
    [*] --> Unruled : first named by a request
    Unruled --> Ruled : the arbiter calls rule_resource
    Seeded --> Ruled : the arbiter rules on it again
    Ruled --> Unruled : the user overturns it
    Seeded --> Unruled : the user overturns it
    state Unruled {
        [*] --> HeldAlone
        HeldAlone : clashes with every hold, listed by NeedsRuling
    }
```

A resource the table does not know is not refused: its ticket is held alone, clashing with everything, until a ruling
says what it shares with. Only the card the user names as the machine's arbiter in Options gets the `rule_resource`
tool. A ruling applies to later grants; a hold already granted keeps what it was granted.

## Locks: scenarios

### S1. A test run through the lock script

```mermaid
sequenceDiagram
    participant Sh as Session shell
    participant Sc as ndc-test-lock.sh
    participant H as McpHttpServer
    participant A as LockHttpApi
    participant B as LockBook
    participant L as ILockLiveness
    Sh->>Sc: run "who" "label" -- dotnet test ...
    Sc->>H: POST /locks/request (lock, who, purpose, cwd, card, commit, command)
    H->>A: Handle("POST", "request", body)
    A->>B: Request(LockRequest)
    B->>B: ScopeOf, insert ticket, Promote
    B-->>A: LockAnswer Waiting, token, position
    A-->>Sc: 200 waiting
    loop until granted, within NDC_TEST_LOCK_WAIT
        Sc->>H: POST /locks/check (token)
        H->>A: Handle
        A->>B: Check(token)
        B-->>Sc: waiting, or granted with reservedUntil
    end
    Sc->>H: POST /locks/attach (token, pid)
    A->>B: Attach(token, pid)
    B->>L: StartOf(pid)
    L-->>B: start time
    B-->>Sc: granted, scope
    Sc->>Sh: runs the command
    Sh-->>Sc: exit code
    Sc->>H: POST /locks/finish (token, exit)
    A->>B: Finish(token, exit)
    B->>B: record RunResult, End, Promote the next
    B-->>Sc: ended
    Note over Sc,B: On Ctrl-C or TERM the script's trap calls release instead of finish
```

This is the main path. The script is the only way a command takes a process hold. The book never waits: every call
returns the ticket's standing at once, and the script does the waiting. Each `check` also counts as the requester being
there. `finish` records the exit code against the card, commit and command, which `status` shows and which refuses the
same run being started twice (S6).

### S2. The lock is busy and the script has no wait budget

```mermaid
sequenceDiagram
    participant Sc as ndc-test-lock.sh
    participant A as LockHttpApi
    participant B as LockBook
    Sc->>A: POST request
    A->>B: Request
    B-->>Sc: waiting, token, held by another
    Sc->>A: POST check (budget 0)
    A->>B: Check(token)
    B-->>Sc: still waiting
    Sc->>A: POST release (token)
    A->>B: Release(token)
    B->>B: End as WaiterDropped, Promote
    B-->>Sc: ended
    Note over Sc: prints LOCK BUSY and exits 1
```

With no wait budget the script gives its place up at once, so a request that will not wait never lingers at the front
of a queue. It prints how to queue instead: a budget on `run`, or `wait` followed by `run --token`.

### S3. Wait for the lock, then take it up later

```mermaid
sequenceDiagram
    participant W as wait (one background call)
    participant R as run --token (another call)
    participant A as LockHttpApi
    participant B as LockBook
    W->>A: POST request
    A->>B: Request
    B-->>W: waiting, token
    Note over W: prints the token at once
    loop until granted or the budget runs out
        W->>A: POST check
        A->>B: Check(token)
    end
    B-->>W: granted, reserved for 2 minutes
    Note over W: exits 0, leaving the reservation in place
    R->>A: POST check (token)
    A->>B: Check(token)
    alt still reserved
        B-->>R: granted
        R->>A: POST attach, then runs, then finish
    else reservation lapsed
        B-->>R: ended
        Note over R: exits 5, the grant passed to the next
    end
```

Waiting and running are split so a long wait cannot use up the time a background task is allowed, which would kill the
suite part way. If `wait` runs out it exits 1 and keeps the place for one more `wait` within the waiter grace.

### S4. A grant nobody takes up, and a waiter that stops asking

```mermaid
sequenceDiagram
    participant T as LocksModule timer
    participant B as LockBook
    participant S as LockStateStore
    participant Hi as LockHistory
    participant V as LocksViewModel
    T->>B: Sweep()
    B->>B: Change: Expire(now)
    B->>B: Wake(now): was Theseus asleep?
    loop each ticket, last to first
        B->>B: Ending(ticket, now)
        alt reserved past ReservedUntilUtc
            B->>B: End(ReservationExpired)
        else waiting, silent past WaiterGrace
            B->>B: End(WaiterDropped)
        end
    end
    B->>B: Promote: GrantPlanner.Plan
    B->>S: Save(tickets)
    B->>Hi: Append(events)
    B-)V: Changed
    V->>V: Dispatcher.BeginInvoke(Refresh)
```

Every call to the book starts with `Expire`, and the 15-second sweep makes sure it runs even when nobody calls. A
reservation nobody attached to passes on after two minutes. A waiting process that has not called `check` for five
minutes is taken out, so a script killed outright does not hold a place for ever. `Changed` is raised on the caller's
thread, which is why the strip marshals its refresh onto the window's thread.

### S5. The holder's process dies mid-run

```mermaid
sequenceDiagram
    participant T as LocksModule timer
    participant B as LockBook
    participant P as IProcessTree
    participant L as ILockLiveness
    participant C as OrphanCleaner
    participant D as ITestContainers
    T->>B: Sweep()
    B->>B: Change: Expire(now)
    B->>L: StartOf(holder pid)
    L-->>B: null, or a different start time
    B->>C: Clean(ticket.TestHosts, grantedUtc, now)
    C->>C: end each recorded test host still running
    C->>D: List()
    D-->>C: containers and their creation times
    C->>D: Remove(id) for each created during the hold
    C-->>B: what was cleared
    B->>B: End(HolderGone), with what was cleared
    B->>B: RecordTestHosts: for each live SQL holder
    B->>P: TestHostsUnder(pid)
    P-->>B: new test hosts, kept on the ticket
    B->>B: Promote the next in line
```

A holder that dies leaves its test hosts and SQL containers running, which would starve the next run in exactly the way
the lock exists to prevent. So each sweep records the test hosts under every live holder of `sql-containers`, and when
the holder is found gone the book ends those hosts and removes the containers created during the hold before it grants
the next. The clean-up runs inside the book's lock, so a slow Docker call delays every other lock call until it ends.

### S6. A request is refused

```mermaid
sequenceDiagram
    participant Sc as ndc-test-lock.sh
    participant A as LockHttpApi
    participant B as LockBook
    participant D as DeadlockCheck
    Sc->>A: POST request
    A->>B: Request(LockRequest)
    alt unknown lock name, no who or purpose, no scope
        B-->>A: Refused, with the reason
    else same card family, commit and command already queued or running
        B-->>A: Refused, with how that run stands
    else the new ticket would close a wait cycle
        B->>D: Closes(tickets, request, table, reserved, now)
        D-->>B: StoppedDeadlock
        B->>B: remove the ticket, keep the deadlock, Append DeadlockRefused
        B-->>A: Refused, naming the cycle
    end
    A-->>Sc: 400 refused
```

A refusal is an answer, not an error: the script prints its detail and exits. A request that would close a cycle is
refused rather than queued, because a cycle among waiters is never broken by waiting. The last fifty refused cycles are
kept for the listing and the strip.

### S7. Leaving the queue without the token

```mermaid
sequenceDiagram
    participant Sc as ndc-test-lock.sh leave
    participant A as LockHttpApi
    participant B as LockBook
    Sc->>A: POST leave (lock, who, purpose, cwd)
    A->>B: Leave(LockRequest as a process hold)
    alt a waiting ticket with that key
        B->>B: End(WaiterDropped), Promote
        B-->>Sc: ended
    else that ticket already holds the lock
        B-->>Sc: refused, it ends when its run exits
    else nothing waiting
        B-->>Sc: unknown
    end
```

`leave` finds a waiting ticket by who asked and for what, the way it was asked, for a requester that lost its token. It
never ends a holder: a running holder's lock ends with its process, and taking it early would let the next run start
beside it.

### S8. A sequence of steps keeps its place

```mermaid
sequenceDiagram
    participant Sc as ndc-test-lock.sh steps
    participant A as LockHttpApi
    participant B as LockBook
    Note over Sc: since = the time the sequence began
    Sc->>A: POST request (step 1, since)
    A->>B: Request
    B-->>Sc: granted, then attach, run, finish
    Sc->>A: POST request (step 2, since)
    A->>B: Request
    B->>B: SequencePlace: did this requester finish a step within StepGap?
    alt yes, and since is within SequenceLimit
        B->>B: insert at the sequence's first request time
    else no
        B->>B: insert at the end
    end
    B-->>Sc: standing for step 2
```

A multi-step run asks again for each step. The next step goes back to where the sequence first asked, but only when
the same requester's previous step has just finished, so nobody can claim a place they never had.

### S9. A session holds a lock with lock_acquire, then its session ends

```mermaid
sequenceDiagram
    participant S as Claude Code session
    participant M as McpHandler
    participant B as LockBook
    participant L as RegistryLockLiveness
    participant T as LocksModule timer
    S->>M: tools/call lock_acquire (lock or scope, purpose)
    M->>B: Request(mode Session, sessionId, card)
    B-->>M: Granted, or Waiting with who holds it
    M-->>S: the standing, and to tell the user while it waits
    opt waiting
        S->>M: lock_acquire again later
        M->>B: Request: same RequesterKey keeps the place
    end
    alt the session releases it
        S->>M: tools/call lock_release
        M->>B: ReleaseForSession(sessionId, lock, scope)
        B->>B: Release(token)
    else the session ends without releasing
        loop each sweep
            T->>B: Sweep()
            B->>L: IsSessionAlive(sessionId)
        end
        Note over B: gone on two sweeps in a row
        B->>B: End(HolderGone), Promote
    end
```

A session hold is for something held across many commands, such as the shared dev stack or the model server. The
session never sees its token: the book finds the ticket by session id. A session is taken as ended only after two
misses in a row, so a moment when Claude Code's registry is being rewritten does not end a hold.

### S10. A resource nobody has ruled on, and the arbiter's ruling

```mermaid
sequenceDiagram
    participant S as A session
    participant Ar as The arbiter card's session
    participant M as McpHandler
    participant B as LockBook
    participant RS as ResourceTableStore
    participant V as LocksViewModel
    S->>M: lock_acquire (scope gpu)
    M->>B: Request
    B->>B: HeldAlone: clashes with every hold
    B-->>S: waiting, or granted alone
    Ar->>M: tools/list
    M-->>Ar: every tool, plus rule_resource
    Ar->>M: rule_resource (gpu, capacity 1, clashesWith llama, why)
    M->>M: IsArbiter(session), else refused
    M->>B: Rule(ResourceRule, ruledBy)
    B->>RS: Save(table)
    B->>B: Append Ruled, Promote
    B-)V: Changed
    V->>V: shows the ruling with Overturn
    opt the user disagrees
        V->>B: Overturn(gpu), off the window's thread
        B->>RS: Save(table)
    end
```

An unknown resource is safe by default: held alone, it clashes with everything until someone who knows the machine says
otherwise. Rulings come from one card the user chooses, and the user sees each one on the strip and can overturn it.

### S11. The user reorders, cancels or releases from the lock strip

```mermaid
sequenceDiagram
    actor U as The user
    participant W as LockWaiterViewModel or LockHolderViewModel
    participant V as LocksViewModel
    participant B as LockBook
    U->>W: Move up, Move down, Cancel, or Release then confirm
    W->>V: the callback it was given
    V->>V: OffTheUiThread
    alt move
        V->>B: MoveNextTo(token, anchor, after)
    else cancel a waiter
        V->>B: Cancel(token)
    else release a holder
        V->>B: ForceReleaseTicket(token)
    end
    B->>B: change, Save, Append, Promote
    B-->>V: false when it had already changed
    B-)V: Changed
    V->>V: Dispatcher.BeginInvoke(Refresh)
```

Only the user reorders the queue or takes a hold away, and only from the board. The strip calls the book off the
window's thread, because a change may run clean-up. A false answer means the ticket changed meanwhile, and the next
refresh shows what happened. A release asks for confirmation first, because ending a running test suite part way
leaves its containers behind.

### S12. Stop the project releases its cards' locks

```mermaid
sequenceDiagram
    actor U as The user
    participant Sh as ShellViewModel
    participant PS as ProjectShutdown
    participant CL as CardLocks
    participant B as LockBook
    U->>Sh: Stop the project
    Sh->>PS: stop, pause and release
    PS->>CL: Release(book, card, session, isAlive)
    CL->>B: Snapshot()
    CL->>CL: Of(tickets, card, session), Releasable
    loop each ticket whose session is not still alive
        alt holder
            CL->>B: ForceReleaseTicket(token)
        else waiter
            CL->>B: Cancel(token)
        end
    end
    CL-->>PS: how many were released
```

Stopping a project stops its cards' sessions and gives back their locks, so a stopped project does not keep the
machine. A ticket whose session is still alive is left for its process or session to end, for the same reason the
strip asks before releasing a running holder.

### S13. Theseus restarts, or its lock state cannot be read

```mermaid
sequenceDiagram
    participant LM as LocksModule
    participant B as LockBook
    participant S as LockStateStore
    participant RS as ResourceTableStore
    participant C as IClock
    LM->>B: new LockBook(store, history, liveness, clock, tree, cleaner, cardFamily, tableStore)
    B->>RS: Load()
    B->>S: Load()
    S-->>B: tickets
    B->>B: WithScope, then Resumed: waiters get a fresh grace, unattached grants a fresh reservation
    alt S.WasUnreadable
        B->>B: HeldByUnknown: one hold per resource, held until the user releases it
    end
    Note over B,C: later, on any call
    B->>C: UtcNow
    B->>B: Wake: a gap longer than WaiterGrace moves every waiter's and reservation's clock on by the gap
```

The queue survives a restart because the whole list is saved on every change. Nobody could reach Theseus while it was
down, so nobody is dropped for silence then: waiters get a fresh grace and reservations a fresh two minutes, and the
same is done after the machine sleeps. An unreadable state file is never read as empty, because a lost state may hide a
test run still holding its containers: every resource is held by "unknown" until the user releases it.

### S14. Listing the locks

```mermaid
sequenceDiagram
    participant Sc as ndc-test-lock.sh status
    participant G as tests-lock guard
    participant S as A session
    participant A as LockHttpApi
    participant M as McpHandler
    participant B as LockBook
    Sc->>A: GET /locks/
    A->>B: Snapshot, Table, StoppedDeadlocks, RecentRuns
    A-->>Sc: locks, tickets, resources, deadlocks, runs, rules
    G->>A: GET /locks/ before letting a locked run through
    A-->>G: the listing
    Note over G: says who holds it, if another session does
    S->>M: tools/call locks
    M->>B: Snapshot, NeedsRuling, StoppedDeadlocks
    M-->>S: one line per lock, held, then waiting in order
```

Everyone can see every hold and waiter, without tokens. The `locks` array keeps a row per named lock, so older clients
still read it; `tickets` and `resources` show the scoped view.

## The tool server: the object model

### Server, handler and the tool classes

```mermaid
classDiagram
    class McpHttpServer {
        +Port
        +Start() bool
        +DisposeAsync()
        -ServeAsync(context)
    }
    class LocalRequestGate {
        +For(origin) GateRefusal
    }
    class GateRefusal {
        <<record>>
        +StatusCode
        +Detail
    }
    class McpResponse {
        <<record>>
        +StatusCode
        +Body
    }
    class McpHandler {
        +IsUnattended
        +ProposalProjectOf
        +PieceEvents
        +CheckTools
        +ToolCalled
        +LockWaits
        +Handle(sessionId, body, protocolVersion) McpResponse
        +InstructionsFor(unattended)$
        -ToolsFor(sessionId)
        -CallTool(id, sessionId, parameters)
    }
    class McpSession {
        <<record>>
        +SessionId
        +WorkstreamKey
        +WorkstreamTitle
    }
    class TheseusMcp {
        <<static>>
        +DefaultPort$ 47813
        +ServerName$ theseus
        +ToolNames$
        +PreApproved$
        +AllowedTools$
        +ConfigJson(port, sessionId)$
    }
    class LockHttpApi
    class ProjectTools {
        +Names$
        +Call(name, session, arguments) ProjectToolOutcome
    }
    class CheckTools {
        +Call(name, session, arguments) ProjectToolOutcome
    }
    class DutyTools {
        +Names$
        +Call(tool, session, arguments, board, allowed)
    }
    class AskOwnerTool {
        +Name$ ask_owner
        +Call(session, arguments, unattended)
    }
    McpHttpServer --> McpHandler : /mcp/session id
    McpHttpServer --> LockHttpApi : /locks/
    McpHttpServer --> LocalRequestGate : every request
    LocalRequestGate ..> GateRefusal
    McpHandler ..> McpResponse
    LockHttpApi ..> McpResponse
    McpHandler ..> McpSession : found in the run log
    McpHandler ..> TheseusMcp : ToolNames
    McpHandler --> ProjectTools
    McpHandler --> CheckTools
    McpHandler --> DutyTools
    McpHandler --> AskOwnerTool
```

`McpHttpServer` is MCP's Streamable HTTP transport cut to what Theseus needs: one POST carries one JSON-RPC message
and gets one JSON object back, with no event stream. `McpHandler` routes by method and then by tool name. Project,
check, duty and question tools are handed to their own classes; the rest are private methods of the handler. The tool
list is defined in more than one place (`TheseusMcp.ToolNames`, the handler's list of descriptions, its routing switch
and `TheseusMcp.PreApproved`), and a new tool must be added to each.

### What the handler is given

```mermaid
classDiagram
    class McpHandler
    class WorkLog
    class LockBook
    class LinkBook
    class ProposalBook
    class IWorkItemBook {
        <<interface>>
    }
    class StartRequestBook
    class SessionPathRule
    class BoardSnapshot
    class IWorkstreamControl {
        <<interface>>
        +Start(key, instruction, caller) string
        +Stop(key, caller) string
        +Pause(key, caller, reason) string
        +Resume(key, instruction, caller) string
    }
    class ISpecGates {
        <<interface>>
        +Gates(callerKey) string
        +ReportAcceptance(callerKey, slug, version, ownerWords) string
    }
    class DispatchedWorkstreamControl {
        +Wait$ 30 s
    }
    class BoardWorkstreamControl
    class DispatchedSpecGates
    class DiagramCheckedSpecGates
    McpHandler --> WorkLog : start_work, stop_work, whoami
    McpHandler --> LockBook : locks tools
    McpHandler --> LinkBook : related, report_back, links
    McpHandler --> ProposalBook : proposals
    McpHandler --> IWorkItemBook : record_work_item
    McpHandler --> StartRequestBook : a start of a card the user paused
    McpHandler --> SessionPathRule : paths a session may name
    McpHandler ..> BoardSnapshot : board(), never the view models
    McpHandler --> IWorkstreamControl : start, stop, pause, resume
    McpHandler --> ISpecGates : gates, accept_spec
    DispatchedWorkstreamControl ..|> IWorkstreamControl
    DispatchedWorkstreamControl --> BoardWorkstreamControl : on the window's thread
    BoardWorkstreamControl ..|> IWorkstreamControl
    DiagramCheckedSpecGates ..|> ISpecGates
    DiagramCheckedSpecGates --> DispatchedSpecGates
    DispatchedSpecGates ..|> ISpecGates
```

`ServerModule` builds the handler with the model's books and with two ports the App implements. Reads come from the
`BoardSnapshot` the board publishes after each refresh, so the handler never touches a view model from a request
thread. Anything that changes what the board shows goes through a port whose App adapter dispatches to the window's
thread and waits at most 30 seconds. Approving and creating from a proposal and writing `project.md` are passed as
callbacks that do the same.

### Which part of the model each tool calls

```mermaid
flowchart LR
    subgraph Time
        T1["start_work, stop_work, whoami"] --> WL["WorkLog"]
        T2["time_for"] --> AT["attention intervals"]
    end
    subgraph Locks
        T3["locks, lock_acquire,<br/>lock_release, rule_resource"] --> LB["LockBook"]
    end
    subgraph Links
        T4["related, report_back,<br/>link_workstream, unlink_workstream"] --> LK["LinkBook"]
    end
    subgraph Proposals
        T5["propose_workstream, proposal_status,<br/>withdraw_proposal, approve_proposal,<br/>reject_proposal"] --> PB["ProposalCheck, ProposalBook,<br/>approve and create callbacks"]
    end
    subgraph Workstreams
        T7["start, stop, pause,<br/>resume_workstream"] --> WC["IWorkstreamControl,<br/>StartRequestBook"]
        T8["workstreams"] --> BS["BoardSnapshot"]
        T9["record_work_item,<br/>name_work_items"] --> WI["IWorkItemBook"]
    end
    subgraph Projects
        P1["now_at, record_round, tick_criterion,<br/>add_objective, set_criteria,<br/>record_decision, set_waiting"] --> PT["ProjectTools"]
        P2["gates, accept_spec"] --> SG["ISpecGates"]
        P3["record_review, record_tests"] --> CT["CheckTools"]
        P4["standup_note"] --> PE["PieceEvents"]
    end
    subgraph Questions
        Q1["ask_owner"] --> AO["AskOwnerTool"]
        Q2["events"] --> EV["the user's board actions for the card"]
    end
    subgraph Duties
        D1["set_duty, duties,<br/>pause_duty, end_duty"] --> DT["DutyTools: DutyBook"]
    end
```

This component view maps each tool to the model piece behind it. Tools that only read or record are pre-approved
through `--allowedTools`. These are asked about in the session's tab first, because they change the board or put a
session's words in front of the user: `report_back`, `propose_workstream`, `withdraw_proposal`, `link_workstream`,
`unlink_workstream`, `approve_proposal`, `reject_proposal`, the four workstream controls, `accept_spec`,
`add_objective`, `set_criteria`, `record_round`, `rule_resource`, `set_duty`, `pause_duty`, `end_duty` and
`standup_note`. Reports, proposals and questions are drawn on [Links, questions and waits](links-questions-and-waits.md);
the project tools on [Projects](projects.md); duties and time on
[Duties, time, updates and settings](duties-time-updates-and-settings.md).

## The tool server: scenarios

### S15. Theseus starts its server, or the port is taken

```mermaid
sequenceDiagram
    participant TC as TheseusComposition
    participant SM as ServerModule
    participant H as McpHttpServer
    participant LC as LaunchCoordinator
    participant SF as TheseusStatusFile
    TC->>SM: Register(services)
    SM->>H: new McpHttpServer(handler, 47813, LocalRequestGate, LockHttpApi)
    TC->>SM: WireHandler(services)
    SM->>SM: IsUnattended, PieceEvents, ProposalProjectOf
    TC->>SM: Serve(services)
    SM->>H: Start()
    alt listening
        H-->>SM: true
        SM->>LC: McpConfigFor = TheseusMcp.ConfigJson(port, sessionId)
        SM->>LC: SessionSettings and UnattendedSessionSettings = TheseusHookSettings.Json(hook)
        SM->>SF: Write(TheseusStatus pid, started, version)
    else the port is taken
        H-->>SM: false, logged as a warning
        Note over LC: McpConfigFor stays unset, so sessions start without the tools
    end
    Note over TC,SF: on exit, StartupState writes the status with StoppedUtc
```

When the port cannot be had, Theseus carries on and starts sessions without the tools, rather than pointing them at an
address that answers nothing. The status file is how the hook learns that Theseus is running, closed or gone (S19).

### S16. A launched session connects and lists its tools

```mermaid
sequenceDiagram
    participant LC as LaunchCoordinator
    participant AB as ClaudeArgumentBuilder
    participant C as Claude Code session
    participant H as McpHttpServer
    participant G as LocalRequestGate
    participant M as McpHandler
    LC->>AB: arguments for the session
    AB->>AB: --mcp-config with url /mcp/session id, --allowedTools TheseusMcp.AllowedTools
    LC->>C: launch in a tab or headless
    C->>H: POST /mcp/session id: initialize
    H->>G: For(Origin)
    G-->>H: null, no Origin
    H->>M: Handle(sessionId, body, MCP-Protocol-Version)
    M->>M: Initialize: protocol version, IsUnattended(sessionId)
    M-->>C: server info and InstructionsFor(unattended)
    C->>H: POST tools/list
    M->>M: ToolsFor(sessionId): add rule_resource for the arbiter card
    M-->>C: the tools
```

Each launched session is given its own address, ending in its session id, so the server knows who is calling from the
path, not from anything the session says. An unattended card gets instructions that tell it to ask with `ask_owner` and
carry on rather than wait.

### S17. A tool call, and the calls that are refused

```mermaid
sequenceDiagram
    participant C as Caller
    participant H as McpHttpServer
    participant G as LocalRequestGate
    participant M as McpHandler
    participant R as RunLog
    C->>H: request
    alt a web page: Origin header present
        H->>G: For(origin)
        G-->>H: GateRefusal 403
        H-->>C: 403 refused
    else not POST, or empty or nested session path
        H-->>C: 405 or 404
    else body over 1 MB
        H-->>C: 413
    else tools/call
        H->>M: Handle(sessionId, body, version)
        alt unsupported protocol version, or not one JSON-RPC message
            M-->>C: 400 with a JSON-RPC error
        else unknown tool name
            M-->>C: error -32602
        else
            M->>R: the newest run with this Claude session id
            alt no run: not launched by Theseus
                M-->>C: isError, no card to act for
            else
                M->>M: ToolCalled, then route by name
                M-->>C: one result
            end
        end
    end
```

The server is local only, and the gate refuses any request carrying an Origin header, so no web page can reach it by
DNS rebinding or from a local page. A call from a session that is not in the run log is refused, because it has no card
to act for. The lookup reads the run log off the window's thread, so a busy board never keeps a session waiting.

### S18. A tool that changes the board, and a board that does not answer

```mermaid
sequenceDiagram
    participant C as Session
    participant M as McpHandler
    participant SR as StartRequestBook
    participant D as DispatchedWorkstreamControl
    participant W as Window thread
    participant BW as BoardWorkstreamControl
    C->>M: tools/call start_workstream (card, instruction)
    M->>M: find the card among those this session may act on
    alt own card, unknown card, or not one it may act on
        M-->>C: isError with why
    else a project card the user paused
        M->>SR: Ask(card, requester, instruction, reason)
        M-->>C: waits for the user, events() tells the answer
    else refused by LiveStart or the card's flags
        M-->>C: isError with why
    else
        M->>D: Start(key, instruction, caller)
        D->>W: InvokeAsync
        alt answered within 30 s
            W->>BW: Start(key, instruction, caller)
            BW-->>D: null, or a refusal
            D-->>M: the same
            M-->>C: Started, or the refusal
        else a dialog keeps the window busy
            D->>D: Abort
            D-->>M: the board did not answer in time
            M-->>C: call workstreams to see whether it went ahead
        end
    end
```

A session may start, stop, pause or resume only cards it may act on: in a project, the project's other cards; on the
ordinary board, its descendants. A card the user paused is the user's: in a project the session's start becomes a
request the user allows. The 30-second limit means a modal dialog on the board cannot hang a session's tool call; the
session is told to check rather than ask again.

### S19. A Theseus tool is called while Theseus is not running

```mermaid
sequenceDiagram
    participant C as Claude Code session
    participant HK as Theseus.Hook.exe
    participant HR as HookRun
    participant SF as TheseusStatusFile
    participant SH as StatusHook
    participant N as TheseusStatusNotice
    C->>HK: PreToolUse for mcp__theseus__lock_acquire
    HK->>HR: Run(args, stdin, stdout, stderr)
    HR->>SF: Read(status file)
    SF-->>HR: TheseusStatus, or none
    HR->>SH: PreToolUseReply(tool, status, IsRunning, zone)
    SH->>N: WhyNotRunning(status, isRunning, zone)
    alt running
        N-->>SH: null
        SH-->>HR: null, the call goes ahead
    else no file, closed, or its process is gone
        N-->>SH: never started, closed at a time, or stopped unexpectedly
        SH-->>HR: deny, with ToolRefusal(why)
        HR-->>C: permissionDecision deny
        Note over C: told not to treat a lock as free meanwhile
    end
```

The settings Theseus gives a session it launches register `Theseus.Hook.exe` on PreToolUse for Theseus's own tools, so
a call made while Theseus is down is answered with why, rather than failing to connect with nothing said. The hook reads
only the status file, so it works whether or not the App is running. Any failure inside the hook is logged and the hook
exits 0, so the hook itself never blocks a session.

### S20. An unattended card reaches for the question tool

```mermaid
sequenceDiagram
    participant C as Claude Code session of an unattended card
    participant HK as Theseus.Hook.exe --unattended
    participant HR as HookRun
    participant UH as UnattendedHook
    C->>HK: PreToolUse for AskUserQuestion
    HK->>HR: Run(args with --unattended)
    HR->>UH: PreToolUseReply(toolName)
    UH-->>HR: deny with ToolRefusal
    HR-->>C: ask with ask_owner and carry on
    Note over C,UH: on Stop, UnattendedHook.StopRefusal refuses once a turn that ends asking in prose
```

A card of a project the user set to run unattended is launched with `UnattendedSessionSettings`, which add the hook on
the question tool and on Stop. Nobody is at the tab to answer, so the tool is refused and the session is told to record
the question with `ask_owner` and carry on with its best guess.

## Guards: the object model

### What ships and how it is installed

```mermaid
classDiagram
    class GuardCatalog {
        <<static>>
        +Holdout$ GuardDefinition
        +Trunk$ GuardDefinition
        +TestsLock$ GuardDefinition
        +All$
    }
    class GuardDefinition {
        <<record>>
        +Name
        +Explanation
        +GuardFile Guard
        +Companions
        +Tools
        +Prove
        +Matcher
        +Files
    }
    class GuardFile {
        +FileName
        +Text
        +Version
    }
    class GuardInstallation {
        +Definition
        +SettingsPath
        +State() GuardState
        +Install() GuardOutcome
        +Undo() GuardOutcome
        +Prove() GuardOutcome
        +HookEntryChange() string
        +AddHookEntry() GuardOutcome
    }
    class GuardState {
        <<record>>
        +IsInstalled
        +IsUpToDate
        +HookIsRegistered
        +CanUndo
        +IsReady
    }
    class GuardOutcome {
        <<record>>
        +Succeeded
        +Message
    }
    class CommandGuardProof {
        <<static>>
        +Run(guardPath, check, timeout)$ GuardOutcome
    }
    class CommandGuardCheck {
        <<record>>
        +Refused
        +Passed
        +Environment
    }
    class HoldoutGuardProof {
        <<static>>
    }
    class GuardVerdict {
        +Decision
        +Reason
    }
    class ClaudeSettingsFile {
        +Read()
        +Patch(editable, apply, written)
    }
    class GuardViewModel {
        +InstallCommand
        +UndoCommand
        +AddHookCommand
        +ConfirmChange
    }
    GuardCatalog --> "3" GuardDefinition
    GuardDefinition --> GuardFile : guard and companions
    GuardDefinition ..> CommandGuardProof : trunk, tests-lock
    GuardDefinition ..> HoldoutGuardProof : holdout
    CommandGuardProof ..> CommandGuardCheck
    CommandGuardProof ..> GuardVerdict : reads the guard's reply
    GuardInstallation --> GuardDefinition
    GuardInstallation --> ClaudeSettingsFile : hooks.PreToolUse
    GuardInstallation ..> GuardState
    GuardInstallation ..> GuardOutcome
    GuardViewModel --> GuardInstallation
```

Theseus ships three guards. Each is a Node script embedded in the Model from `tools/`, with any files it needs beside
it: the tests-lock guard brings the lock script and the command classes. `GuardInstallation` writes a guard into
Claude Code's `bin` folder, keeping the old copy for Undo, and proves it by running it on one command it must refuse and
one it must let through. A guard's version is read from its text, so an installed copy older than the one this Theseus
carries shows as out of date. Registering the hook in Claude Code's settings is a separate step, patched through
`ClaudeSettingsFile`, which changes only the named keys.

### The set-up check and the auto mode environment

```mermaid
classDiagram
    class GuardSetupCheck {
        +ForUser()$ GuardSetupCheck
        +IsReady
        +Findings() list of GuardFinding
        +Notice(findings, saidFor)$ string
        +Signature(findings)$ string
    }
    class GuardFinding {
        <<record>>
        +GuardState State
        +GuardProblem Problem
        +Line
    }
    class GuardProblem {
        <<enumeration>>
        NotInstalled
        OutOfDate
        NotRun
    }
    class GuardInstallation
    class GuardsModule {
        +WireConfirms(services)
        +SayNotice(services)
    }
    class AutoModeEnvironment {
        +SettingsPath
        +Build(entries)$
        +Matches(entries) bool
        +Change(entries) string
        +Write(entries) GuardOutcome
    }
    class AutoModeEntries {
        <<record>>
        +SourceControlHosts
        +InternalDomains
        +ProductionPatterns
    }
    class AutoModeViewModel {
        +WriteCommand
        +ConfirmChange
    }
    class ClaudeSettingsFile
    GuardSetupCheck --> "*" GuardInstallation
    GuardSetupCheck ..> GuardFinding
    GuardFinding --> GuardProblem
    GuardsModule ..> GuardSetupCheck : at start-up
    AutoModeViewModel --> AutoModeEnvironment
    AutoModeEnvironment ..> AutoModeEntries
    AutoModeEnvironment --> ClaudeSettingsFile
```

`GuardSetupCheck` turns each guard's state into a finding: not installed, out of date, or installed but not run because
no hook entry runs it. `GuardsModule` says those findings once, and again only when they change. Beside the guards,
Options writes the auto mode environment block into the same Claude Code settings: the source-control hosts, internal
domains and production patterns that Claude Code's auto mode treats as sensitive.

### A guard's set-up state

```mermaid
stateDiagram-v2
    [*] --> NotInstalled
    NotInstalled --> InstalledNotRun : Install, proved
    InstalledNotRun --> Ready : AddHookEntry, confirmed by the user
    Ready --> OutOfDate : this Theseus carries a newer version
    OutOfDate --> Ready : Install
    Ready --> OutOfDate : Undo puts back an older copy kept as previous
    state Ready {
        [*] --> Running
        Running : IsInstalled, IsUpToDate, HookIsRegistered
    }
```

A guard is ready only when its file is installed, is the version this Theseus carries, and a PreToolUse hook entry
runs it. Each of the other states is one `GuardProblem` the set-up check reports.

### What is refused before a tool runs

```mermaid
flowchart TD
    Call(["A session is about to run a tool"]) --> Which{"Which PreToolUse hooks match?"}
    Which -->|"Bash or PowerShell"| Tests["tests-lock guard"]
    Which -->|"every tool"| Trunk["trunk guard"]
    Which -->|"every tool"| Holdout["holdout guard"]
    Which -->|"mcp__theseus__*, launched sessions"| Status["Theseus.Hook: StatusHook"]
    Which -->|"AskUserQuestion, unattended cards"| Parked["Theseus.Hook --unattended:<br/>UnattendedHook"]
    Tests --> T1["Deny: container-backed test runs, compose builds<br/>and solution builds not run through the lock script"]
    Trunk --> T2["Deny: pushing to main, master or trunk,<br/>merging, approving or abandoning a pull request"]
    Trunk --> T3["Ask: deleting a branch, force-pushing"]
    Holdout --> T4["Deny: reading or writing a project's holdout folder,<br/>except as the card's role allows"]
    Status --> T5["Deny with the reason<br/>when Theseus is not running"]
    Parked --> T6["Deny the question tool:<br/>ask with ask_owner and carry on"]
```

This activity shows every refusal that happens before a tool runs. The shipped guards are registered in the user's own
Claude Code settings, so they reach every session on the machine, launched by Theseus or not. The tests-lock guard
matches the shell tools; the trunk and holdout guards are registered on every tool. `Theseus.Hook.exe` is registered
only in the settings Theseus gives a session it launches. The holdout guard's rules are drawn on
[Links, questions and waits](links-questions-and-waits.md).

## Guards and usage: scenarios

### S21. The tests-lock guard refuses an unlocked test run

```mermaid
sequenceDiagram
    participant C as Claude Code session
    participant G as tests-lock guard
    participant F as command-classes.json
    participant H as McpHttpServer
    C->>G: PreToolUse Bash, dotnet test Sample.Api.Tests
    G->>G: split the command, find segments that run the lock script
    G->>F: classify the other segments
    alt a container-backed run outside the lock
        G-->>C: deny, with how to run it through the lock script
    else the segment runs the lock script
        G->>H: GET /locks/
        H-->>G: the listing
        G-->>C: allow, saying who holds the lock if another session does
    else a unit test run or an exempt command
        G-->>C: allow
    end
```

The guard sees only the command line. It refuses any segment that matches a command class and does not itself run the
lock script, so mentioning the script in a commit message neither refuses a harmless command nor excuses an unlocked
one. In PowerShell it also refuses a bare `bash`, which is WSL's and would see a different process table.

### S22. Installing a guard from Options, and undoing it

```mermaid
sequenceDiagram
    actor U as The user
    participant V as GuardViewModel
    participant I as GuardInstallation
    participant D as GuardDefinition
    participant P as CommandGuardProof
    participant QW as QuestionWindow
    participant CS as ClaudeSettingsFile
    U->>V: Install
    V->>I: Install()
    I->>I: copy each file present to .previous, write the guard and companions
    I->>D: Prove(guard path)
    D->>P: Run(path, CommandGuardCheck)
    P-->>I: refused the one, let through the other, or what went wrong
    I-->>V: GuardOutcome, and add the hook entry if it is not there
    U->>V: Add hook entry
    V->>I: HookEntryChange()
    I-->>V: the entry to add, or null
    V->>QW: ConfirmChange(change)
    QW-->>V: confirmed
    V->>I: AddHookEntry()
    I->>CS: Patch hooks.PreToolUse
    CS-->>I: patched, or the problem
    opt Undo
        U->>V: Undo
        V->>I: Undo(): move each .previous back
    end
```

A guard is never written behind the user's back: installing, adding the hook entry and undoing are each a button in
Options, and the hook entry is shown and confirmed before it is written. `GuardsModule.WireConfirms` gives each guard's
view model a confirm owned by the active window.

### S23. The set-up check at start-up

```mermaid
sequenceDiagram
    participant GM as GuardsModule
    participant SC as GuardSetupCheck
    participant I as GuardInstallation
    participant SS as SettingsStore
    participant Sh as ShellViewModel
    GM->>SC: ForUser()
    GM->>SC: Findings()
    loop each guard in GuardCatalog.All
        SC->>I: State()
    end
    SC-->>GM: findings
    GM->>SS: Read().GuardNoticeFor
    GM->>SC: Notice(findings, saidFor)
    alt new findings
        SC-->>GM: the notice
        GM->>SS: Write GuardNoticeFor = Signature(findings)
        GM->>Sh: Warn(notice)
    else none, or said already
        SC-->>GM: null
    end
    Note over GM: an unreadable settings folder is skipped, and nothing is written
```

The check reads only. It says once that a guard is missing, out of date or not run, and says it again only when the
findings change, such as after an update brings a newer guard.

### S24. Reading the account's usage, and being throttled

```mermaid
sequenceDiagram
    participant V as UsageViewModel
    participant PS as UsagePollSchedule
    participant UC as OAuthUsageClient
    participant CS as CredentialFileSource
    participant API as usage endpoint
    loop every 20 seconds, and on Refresh
        V->>PS: MayPollNow
        alt allowed and not already reading
            V->>UC: FetchAsync
            UC->>CS: Read()
            CS-->>UC: the account's OAuth block
            UC->>API: GET usage
            alt limits
                API-->>UC: JSON
                UC->>UC: UsageResponseParser.Parse
                UC-->>V: UsageFetchResult.Ok
                V->>PS: RecordSuccess()
            else told to back off
                UC-->>V: Throttled
                V->>PS: RecordThrottled()
            else any other failure
                UC-->>V: Failed(problem)
                V->>PS: RecordFailure()
            end
        end
    end
```

The strip shows how much of the five-hour and weekly windows is used. The view model asks often, but the schedule
decides when a read may really happen, because the endpoint refuses far more readily than it answers. Credentials are
read from Claude Code's own file at the moment they are needed. `MachineModule` wires it, not the locks.

### The usage poll schedule

```mermaid
stateDiagram-v2
    [*] --> MayPoll
    MayPoll --> Resting : RecordSuccess or RecordFailure
    Resting --> MayPoll : MinimumInterval of 3 minutes passed
    MayPoll --> BackingOff : RecordThrottled
    BackingOff --> MayPoll : back-off passed
    BackingOff --> BackingOff : throttled again, back-off doubles up to 30 minutes
```

A throttled read starts a five-minute back-off that doubles on each further refusal, up to thirty minutes; a success
or any other failure only waits the three-minute minimum.

### What a session is told about Theseus's state

```mermaid
stateDiagram-v2
    [*] --> NeverStarted : no status file
    NeverStarted --> Running : ServerModule.Serve writes the status
    Running --> Closed : the App exits and writes StoppedUtc
    Running --> Gone : the process ends without writing
    Closed --> Running : started again
    Gone --> Running : started again
    note right of Running : StatusHook lets Theseus tools through
    note right of Gone : refused as stopped unexpectedly
```

`TheseusStatusNotice.WhyNotRunning` reads these states from the status file and whether its process id still runs. The
same notice, through `StatusHook.PromptReply`, tells a session on its next prompt that Theseus has stopped or restarted
since it last looked.
