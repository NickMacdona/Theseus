[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Links, proposals, questions and waits

This page shows how cards hand work to each other, how a session proposes new work, how a session asks the user
something, and how everything that waits on the user is put in front of them.

The code it covers:

| What | Folders |
|---|---|
| Links | `src/Theseus.Model/Links` |
| Proposals | `src/Theseus.Model/Proposals` |
| Questions | `src/Theseus.Model/Questions`, and the hook's side in `src/Theseus.Hook` |
| Waits | `src/Theseus.Model/Waits` for the wording and answers; `src/Theseus.Model/Projects/Lifecycle` for the wait items themselves (`WaitItem`, `WaitKind`, `StartRequestBook`); `src/Theseus.Model/Running/HeadlessWaits.cs` for waits of headless runs |
| What the board tells sessions | `src/Theseus.Model/Projects/Gates` (`SessionTells`, `OwnerEventLog`, `SentBackBook`, `ReportGateKind`) |
| The tools sessions call | `src/Theseus.Model/Mcp` (`McpHandler`, `AskOwnerTool`, `ProjectTools`) |
| Screens | `src/Theseus.App/ViewModels` (`ChainsViewModel`, `ProposalsViewModel`, `ReportDesk`, `WaitingForYouViewModel`, `ProjectWaitLines`, `WaitsViewModel`, `ShellViewModel.Links.cs`, `ShellViewModel.Proposals.cs`, `ShellViewModel.Answers.cs`) |
| Wiring | `src/Theseus.App/Composition/LinksModule.cs`, `ProposalsModule.cs` |

Several of these features live in more than one folder today. Waits are split between `Model/Waits` and
`Model/Projects/Lifecycle`. What the board tells a session sits in `Model/Projects/Gates`, under the namespace
`Theseus.Model.Projects`. The stores for links, proposals and questions are in the Model folders beside their books, not
in Infrastructure.

## Links: the object model

```mermaid
classDiagram
    class Link {
        +string Id
        +LinkKind Kind
        +string From
        +string To
        +string Output
        +DateTimeOffset SatisfiedUtc
        +string SatisfiedBy
        +DateTimeOffset RemovedUtc
        +LinkReport LatestReport
        +LinkRejection Rejection
        +string ParentPiece
        +bool IsActive
        +bool ReportIsRejected
        +Touches(key) bool
    }
    class LinkKind {
        <<enumeration>>
        HandsOver
        ReportsBack
    }
    class LinkReport {
        +DateTimeOffset AtUtc
        +string SessionId
        +string Document
        +string Summary
        +string Verdict
    }
    class LinkRejection {
        +DateTimeOffset AtUtc
        +string Reason
        +DateTimeOffset ReportAtUtc
    }
    class LinkBook {
        +All
        +Active
        +Add(kind, from, to, output, createdBy) LinkChange
        +Remove(id) LinkChange
        +Report(from, sessionId, linkIds, document, summary, verdict) ReportOutcome
        +Confirm(id) LinkChange
        +AcceptBetweenSteps(id) LinkChange
        +Satisfy(id, reason) LinkChange
        +Reject(id, reason) LinkChange
        +Retire(id, reason) LinkChange
        +Restore(before) LinkChange
        +RemoveAllFor(key)
        +IsKeyTaken(key) bool
        +Changed event
    }
    class LinkStateStore {
        +Load() list of Link
        +Save(links) bool
    }
    class LinkChange {
        +Link Link
        +string Refusal
    }
    class ReportOutcome {
        +Links
        +string Refusal
    }
    Link --> LinkKind
    Link --> LinkReport : latest report
    Link --> LinkRejection : when rejected
    LinkBook "1" o-- "*" Link
    LinkBook --> LinkStateStore : links.json
    LinkBook ..> LinkChange : returns
    LinkBook ..> ReportOutcome : returns
```

A link is an edge between two cards. It belongs to neither card, so all links live in one file, `links.json`. There are
two kinds. A hand-over passes work from a parent to a child. A report back carries a child's output to its parent. A
link may name a document: the writer writes it and the reader waits for it.

`LinkBook` is the only thing that changes links. Every change returns either the new link or one sentence saying why
it was refused. It refuses a card linked to itself, the same link twice, a loop, a child with two parents, and a
report from a card that is not the link's writer. Links are never deleted, only marked removed, so a card's old key
stays taken. Sessions report on the tool server's threads while the board changes links on the window's thread, so the
book takes a lock on every read and write and raises `Changed` after each saved change.

## Links: how a link's state is worked out

```mermaid
stateDiagram-v2
    [*] --> CardMissing : a card at either end is gone
    [*] --> Satisfied : accepted
    [*] --> Rejected : latest report rejected
    [*] --> Reported : a report is on it
    [*] --> Lineage : names no document
    [*] --> Waiting : writer is live, or has not run since the link was made
    [*] --> NoReportYet : writer ran and stopped without reporting
    [*] --> ReportLost : as above, and the writer is done, archived or crashed
    Waiting --> Reported : report_back
    NoReportYet --> Reported : report_back
    ReportLost --> Satisfied : the user satisfies it by hand, with a reason
    Reported --> Satisfied : the user confirms, or Theseus accepts between steps
    Reported --> Rejected : the user rejects it, with a reason
    Rejected --> Reported : a newer report arrives
    Satisfied --> Rejected : a verifier's link is retired
```

A link's state is never stored. `LinkStatus.StateOf` works it out on every refresh from the link and from a
`LinkCard`, the small set of facts it needs about each card. The checks run in a fixed order, top to bottom on the left
of the diagram, and the first that matches wins.

The same class says whether a card is ready to start. A card with inputs is `Waiting` while any input is not
accepted. It is `Ready` once all are accepted and it has not run since. Ready only informs: nothing starts a card
because it is ready. `WaitingStarts` uses the same rule to hold back cards a Start was asked for.

## Links: a report, confirmed by the user

```mermaid
sequenceDiagram
    participant S as Child session
    participant T as Tool server (McpHandler)
    participant B as LinkBook
    participant C as ChainsViewModel
    participant D as ReportDesk
    participant U as The user
    participant Sh as ShellViewModel
    S->>T: report_back(document, summary, verdict)
    T->>T: refuse a path no session may name (SessionPathRule)
    T->>B: Report(from, sessionId, links, document, summary, verdict)
    B-->>T: ReportOutcome
    T-->>S: "Report recorded ... not satisfied until it is accepted"
    B-)C: Changed
    C->>U: the link shows Reported, under Needs you
    U->>D: opens the report
    alt the user accepts it
        D->>B: Confirm(id)
        B-)Sh: ReportConfirmed(link)
        Sh->>Sh: tell the reader's session, or start the parent of a report back
        Sh->>Sh: stop the writer if it is a verifier
    else the user rejects or sends it back
        D->>B: Reject(id, reason)
        D->>Sh: Deliver the reason to the writer
    end
```

A report is a claim, not a fact. It never satisfies a link on its own. The user confirms it in the report window, which
`ReportDesk` drives. Inside a project, a report between two steps of an objective is accepted by Theseus instead, once
that step's review and tests agree (`ReportGateKind`). When a report back is confirmed and the parent is not running,
the parent is started with the news. When the writer is a verifier, confirming its report also stops it, because its
job is done (`VerifierEnding`).

## Links: verifiers and holdout scenarios

```mermaid
flowchart TD
    Checked["A card whose change is ready to check"] -->|Independent check| Verifier["VerifierCard: role Verifier, its brief from VerifierBrief"]
    Verifier -->|reports back to| Checked
    Verifier -->|reads scenarios in| Holdout["HoldoutLocation"]
    Writer["ScenarioWriterCard: role ScenarioWriter"] -->|writes scenarios into| Holdout
    Holdout --> Find{"HoldoutLocation.Find"}
    Find -->|1| Chosen["a folder the user chose for the project"]
    Find -->|2| Recorded["the clone of the holdout repo named in project.md"]
    Find -->|3| Beside["a repo-holdout folder beside the home clone (HomeRepo)"]
    Find -->|4| Own["Theseus's own folder under its local data"]
    Holdout -->|"Checks: lines"| ScenarioChecks["ScenarioChecks: which work each scenario checks"]
    Verifier -.->|its runs count as the checked card's| RunFamily
```

A verifier is an ordinary card with the Verifier role. It works in the holdout folder, where scenarios the building
cards cannot see are kept, and it reports back to the card it checks. A project with no scenarios gets a scenario
writer card to write them. `HoldoutLocation.Find` picks the folder in the order shown, and `HoldoutConvention` reads the
project's records and clones to supply steps 2 and 3. A scenario names the work it checks on a `Checks:` line.
The guard that keeps building sessions out of the holdout folder is drawn on the locks and guards page.

## Proposals: the object model

```mermaid
classDiagram
    class ProposalBook {
        +MaximumPending = 3
        +All
        +Pending
        +From(requesterKey)
        +Find(id)
        +Propose(requesterKey, sessionId, request, check, ...) ProposalOutcome
        +Withdraw(requesterKey, sessionId, id) ProposalOutcome
        +Approve(id, resultingKey) ProposalOutcome
        +Create(id, resultingKey) ProposalOutcome
        +Reject(id, note) ProposalOutcome
        +Changed event
    }
    class WorkstreamProposal {
        +string Id
        +ProposalStatus Status
        +string RequesterKey
        +string SessionId
        +ProposalRequest Request
        +Warnings
        +string ResultingKey
        +bool MadeBySession
    }
    class ProposalRequest {
        +string Title
        +string Brief
        +bool ReportBack
        +string ExpectedOutput
        +string DoneCriteria
        +JiraKeys
        +string Objective
        +string Branch
        +Repos
    }
    class ProposalCheck {
        <<static>>
        +Check(request, requesterKey, board, ...) ProposalCheckResult
        +Depth(key, links) int
    }
    class ProposalStatus {
        <<enumeration>>
        Pending
        Approved
        Rejected
        Withdrawn
    }
    class ProposalStateStore
    WorkstreamProposal --> ProposalStatus
    ProposalBook "1" o-- "*" WorkstreamProposal
    WorkstreamProposal --> ProposalRequest
    ProposalBook --> ProposalStateStore : proposals.json
    ProposalBook ..> ProposalCheck : checked before it is kept
```

A session that wants new work carried on calls `propose_workstream` with a brief. `ProposalCheck` refuses a proposal
from a card that is itself too deep in a chain, and adds warnings the user sees. At most three proposals wait at once.
A proposal starts Pending. On the ordinary board it waits for the user, who approves or rejects it; the proposing
session may withdraw it meanwhile. In a project, the session's proposal makes the card at once and is recorded as
approved by its session (`MadeBySession`). Approved, Rejected and Withdrawn are final.

## Proposals: from proposal to card

```mermaid
sequenceDiagram
    participant S as Proposing session
    participant T as Tool server
    participant P as ProposalBook
    participant V as ProposalsViewModel
    participant U as The user
    participant Sh as ShellViewModel
    participant N as NewWorkstreamViewModel
    participant L as ChainsViewModel and LinkBook
    S->>T: propose_workstream(title, brief, done_criteria, report_back)
    T->>P: Propose(...)
    P-)V: Changed, on the window's thread
    V->>U: Waiting for you, and a notice
    U->>Sh: Review, then Approve in the proposal window
    Sh->>Sh: ask the book again, and check the project row can be written
    Sh->>N: CreateFromProposal(parent, proposal, startNow)
    N->>N: write the plan file with the brief as its prompt
    N-->>Sh: created(key, parent, reportTo, proposalId)
    Sh->>L: FollowedOn(parent, key, reportTo)
    Note over L: a hand-over from the parent, and a report back when asked for
    Sh->>V: Approved(proposalId, key)
    V->>P: Approve(id, key)
```

Approval runs on the window's thread. The proposal window is not modal, so the shell asks the book again before it acts,
in case the session withdrew the proposal meanwhile. The new card gets a hand-over link from its parent. When the
proposal asked to report back, it also gets a report-back link naming the report document, by default
`REPORT.md` in the child's brief folder (`BriefFolder`).

## Questions: the object model

```mermaid
classDiagram
    class OwnerQuestion {
        +string SessionId
        +string Text
        +bool IsGuess
        +Options
        +string Why
        +string Answer
        +DateTimeOffset AnsweredUtc
        +bool IsOpen
    }
    class OwnerQuestionStore {
        +Ask(question) bool
        +Guess(question)
        +Read(sessionId) OwnerQuestion
        +RecordAnswer(sessionId, answer, now)
        +Clear(sessionId)
        +ClearGuess(sessionId)
        +RemoveExcept(running, before, keepAsked)
    }
    class IOwnerQuestionBook {
        <<interface>>
    }
    class HookInbox {
        +Post(fact) bool
        +Waiting(sessionId)
    }
    class HookFact {
        +string SessionId
        +HookFactKind Kind
        +string Text
        +AppliedTo(question)
        +AppliedTo(prompt)
    }
    class HookFactKind {
        <<enumeration>>
        QuestionCleared
        AnsweredQuestionCleared
        QuestionGuessed
        GuessCleared
        PromptRecorded
        PromptCleared
    }
    class PermissionPrompt {
        +string SessionId
        +string Text
        +DateTimeOffset AskedUtc
    }
    class PermissionPromptStore
    class OwnerAnswering {
        +Answer(target, answer, now, wake, resume) OwnerAnswerOutcome
    }
    class AskOwnerTool {
        +Name = ask_owner
        +MinOptions = 2
        +MaxOptions = 4
    }
    OwnerQuestionStore ..|> IOwnerQuestionBook
    OwnerQuestionStore "1" o-- "*" OwnerQuestion : one file per session
    OwnerQuestionStore --> HookInbox : applies facts on read
    PermissionPromptStore --> HookInbox
    PermissionPromptStore "1" o-- "*" PermissionPrompt
    HookInbox o-- HookFact
    HookFact --> HookFactKind
    AskOwnerTool --> OwnerQuestionStore
    OwnerAnswering --> OwnerQuestionStore
```

A session that needs the user calls `ask_owner` with a one-line question and two to four options. It also asks in its
tab with the question tool, so the user can answer in either place. When a turn ends with a question written only in
prose, the hook records a guess (`ProseQuestion`), so the card still shows that it waits. A prompt the session is stopped
at in its tab, such as a permission prompt, is kept separately as a `PermissionPrompt`.

The app is the only writer of question and prompt files. The hook runs inside each session and never rewrites them.
It posts `HookFact` files, each new and never changed, into a per-session inbox. The store applies those facts the next
time it reads that session's question.

## Questions: a question's life, and an answer from the board

```mermaid
sequenceDiagram
    participant U as The user
    participant Sh as ShellViewModel.Answers
    participant A as OwnerAnswering
    participant Q as OwnerQuestionStore
    participant T as SessionTells
    participant H as Theseus.Hook
    participant S as Session
    U->>Sh: picks an option, or writes an answer
    Sh->>Sh: work out how it can reach the session (AnswerReach)
    Sh->>A: Answer(target, answer, now, wake, resume)
    A->>T: Tell(card, answer), logged for events()
    A->>Q: RecordAnswer(session, answer)
    alt open in a terminal tab
        A->>S: wake the tab so it takes its next turn
    else running headless
        Note over S: takes it when its turn ends
    else ended and free to start
        A->>S: resume the card with the answer
    else stopped, paused, blocked or archived
        Note over T: kept until it next runs
    end
    H->>T: delivers the waiting tell on the session's next turn
    H->>Q: posts AnsweredQuestionCleared to the inbox
```

A question starts either as a guess, when a turn ends asking in prose, or as asked, through `ask_owner`. Asking
replaces a guess. A guess goes when the next turn ends without asking, or when the user marks it as not a question.
An asked question goes when the user types in the tab, or the session calls `ask_owner` with answered true. An
answer given on the board leaves it answered until it is delivered.

An answer given on the board travels the way any tell does. It is left in the tells folder for the hook to hand in,
and logged so the session can read it with `events()`. Until the hook delivers it, the question shows as answered but
not yet received. `AnswerRoute` says which way the answer went, and the shell shows that in a notice.

## Waits: from facts to questions with answers

```mermaid
flowchart LR
    subgraph Sources["Where waits come from"]
        Overview["ProjectOverview and Project: specs to accept, reports to confirm, objectives, decisions, set_waiting lines"]
        Questions["OwnerQuestionStore: questions"]
        Proposals["ProposalBook: proposals"]
        Starts["StartRequestBook: a session asks to start a paused card"]
        Headless["HeadlessWaits: spending limits, runs that keep failing"]
    end
    Sources --> Item["WaitItem, with a WaitKind"]
    Item --> Words["WaitQuestions.For"]
    Words --> WQ["WaitQuestion: question, why, answers"]
    WQ --> WA["WaitAnswer: label, what then, WaitAnswerAction"]
    WA --> Lines["ProjectWaitLines: an answer becomes a command"]
    Lines --> Actions["IProjectCommands and the shell"]
    PlainWords["PlainWords: explains Theseus's own terms"] -.-> Words
```

A wait is anything held up until the user acts. Each is a `WaitItem` of one `WaitKind`, such as accepting a spec,
answering a question, confirming a report, approving a proposal, allowing a start, choosing an objective, or raising a
spending limit. `WaitQuestions` turns every kind into a plain question with its reason and its answers. Each answer is
labelled with its outcome, never a bare verb. A wait with no possible answer is logged once as a fault (`WaitsLog`).
`ProjectWaitLines` maps each answer's `WaitAnswerAction` to a command the screen can run, or leaves it unavailable
with a reason. `LeftPaused` remembers a pause the user chose to leave, so it is not asked about again.

## How it all reaches the user

```mermaid
flowchart TD
    Links["LinkBook.Changed"] --> Chains["ChainsViewModel"]
    Proposals["ProposalBook.Changed"] --> ProposalsVM["ProposalsViewModel"]
    Questions["questions and prompts, read on refresh"] --> Shell["ShellViewModel"]
    ProposalsVM --> Chains
    Chains --> Needs["Needs you rows: reports to read, reports lost"]
    Chains --> Waiting["WaitingForYouViewModel: the 'Waiting for you' tab and its count"]
    Shell --> Waiting
    Shell --> Card["the card's face: the question or prompt it waits on"]
    Shell --> Notice["the notice line: a report or proposal arrived, an answer's route"]
    Waiting --> Badge["the chains button's badge, shown as urgent while anything waits"]
    Project["ProjectOverview waits"] --> ProjectView["project view wait lines"]
    ProjectView --> WaitsWindow["Waits window: Today, Later, Waiting on others"]
    Shell -->|"SessionTells and OwnerEventLog"| Sessions["sessions: told with their next turn, or read events()"]
```

Nothing raises a Windows notification. Everything that waits shows inside Theseus. The chains panel has a
"Waiting for you" tab whose count is reports, proposals, questions, project waits and refused starts together, and the
panel's button shows that count. A card waiting on a question or a prompt says so on its face, worded by
`QuestionWords`. In a project, the project view lists its waits, and its Waits window groups them into what is asked
today, what is asked for a later phase, and what others must settle. In the other direction, whatever the user does on
the board that concerns a card is logged for that card and told to its session (`SessionTells`, `OwnerEventLog`).

`WaitsListViewModel` exists in `src/Theseus.App/ViewModels` but nothing in `src` uses it today.
