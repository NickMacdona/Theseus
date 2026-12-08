[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# Links, proposals, questions and waits

This page shows how cards hand work to each other, how a session proposes new work, how a session asks the user
something and how the answer gets back, and how everything that waits on the user is put in front of them. Each
scenario is drawn as its own event trace, naming the real classes and calls. Prose only says what a diagram shows and
why it is shaped that way.

## Scenarios

Links and reports:

1. [The user links two cards on the board](#the-user-links-two-cards-on-the-board), or is refused.
2. [A session links its card to another with `link_workstream`](#a-session-links-its-card-with-link_workstream).
3. [A session reports its document with `report_back`](#a-session-reports-with-report_back), or is refused.
4. [The user confirms a report](#the-user-confirms-a-report), which tells the reader or starts the parent.
5. [The user sends a report back](#the-user-sends-a-report-back).
6. [Theseus accepts a report between an objective's steps](#theseus-accepts-a-report-between-steps), or holds it.
7. [A writer stops without reporting, and the user satisfies the link by hand](#a-writer-stops-without-reporting).
8. [A verifier is made, reports, and stops when its report is confirmed](#a-verifier-checks-a-card).

Proposals:

9. [A session proposes a workstream and the user approves it on the board](#a-proposal-approved-on-the-board).
10. [The user rejects a proposal](#a-proposal-rejected), or the session withdraws it first.
11. [A session in a project creates a workstream at once](#a-session-in-a-project-creates-a-workstream), or nothing is made.

Questions:

12. [A session asks with `ask_owner`](#a-session-asks-with-ask_owner), attended, unattended or refused.
13. [A turn ends asking in prose, and the hook records a guess](#a-turn-ends-asking-in-prose).
14. [The user answers on the board](#the-user-answers-on-the-board), reaching a tab, a headless run, an ended session or a held card.
15. [The hook hands in what the board told a session, and the session reads `events()`](#the-hook-hands-in-a-tell).
16. [A session stops at a permission prompt](#a-session-stops-at-a-permission-prompt).
17. [A session is lost or Theseus restarts while a question waits](#a-session-is-lost-or-theseus-restarts).

Waits:

18. [A session asks to start a card the user paused](#a-session-asks-to-start-a-paused-card): allowed, refused or lapsed.
19. [The user answers a wait in a project](#the-user-answers-a-wait-in-a-project).

## Where it sits in the layers

```mermaid
flowchart TB
    subgraph App["Theseus.App"]
        Comp["Composition: LinksModule, ProposalsModule,<br/>ServerModule, SessionsModule"]
        VMs["App/ViewModels: ChainsViewModel, ProposalsViewModel,<br/>ReportDesk, WaitingForYouViewModel, ProjectWaitLines,<br/>WaitsViewModel, ShellViewModel partials"]
    end
    subgraph Model["Theseus.Model"]
        Links["Model/Links: LinkBook, LinkStatus,<br/>LinkStateStore, holdouts, verifiers"]
        Proposals["Model/Proposals: ProposalBook,<br/>ProposalCheck, ProposalStateStore"]
        Questions["Model/Questions: OwnerQuestionStore,<br/>HookInbox"]
        Waits["Model/Waits: WaitAnswer, LeftPaused"]
        Lifecycle["Model/Projects: WaitItem, WaitKind, WaitQuestions,<br/>OwnerAnswering, ProposalRow, ScenarioWriterCard,<br/>StartRequestBook, ProjectOverview"]
        Gates["Model/Projects/Gates: SessionTells,<br/>OwnerEventLog, ReportGate, SentBackBook"]
        Mcp["Model/Mcp: McpHandler, AskOwnerTool"]
        Persist["Model/Persistence: JsonDocumentStore"]
    end
    subgraph Hook["Theseus.Hook"]
        HookRun["HookRun"]
    end
    Server["Theseus.Server<br/>no code yet"]
    Comp --> VMs
    VMs --> Links
    VMs --> Proposals
    VMs --> Questions
    VMs --> Waits
    VMs --> Lifecycle
    VMs --> Gates
    Mcp --> Links
    Mcp --> Proposals
    Mcp --> Questions
    Mcp --> Lifecycle
    Links --> Persist
    Proposals --> Persist
    HookRun --> Questions
    HookRun --> Gates
    Server -.->|"target home of the tools"| Mcp
```

This is the code as it is. [Architecture](../architecture.md) puts the view models in `Theseus.ViewModels`, the MCP
tools in `Server/Tools/<Feature>`, and stores in `Infrastructure/Persistence/<Feature>`. Today the view models are in
`App/ViewModels`, the tools are in `Model/Mcp`, and each book's store sits beside it in Model. Waits are split: their
answers are in `Model/Waits`; the wait items, their wording and the start requests are in `Theseus.Model.Projects`.
What the board tells a session is in `Model/Projects/Gates`, under the namespace `Theseus.Model.Projects`. The feature order puts
Links, Questions and Waits on one level, below Proposals, so Proposals may read links but not the other way round.

## Links

### Links: the object model

```mermaid
classDiagram
    class Link {
        <<record>>
        +string Id
        +LinkKind Kind
        +string From
        +string To
        +DateTimeOffset CreatedUtc
        +string CreatedBy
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
        <<record>>
        +DateTimeOffset AtUtc
        +string SessionId
        +string Document
        +string Summary
        +string Verdict
        +MaxSummaryLength = 2000
    }
    class LinkRejection {
        <<record>>
        +DateTimeOffset AtUtc
        +string Reason
        +DateTimeOffset ReportAtUtc
    }
    class LinkBook {
        +All
        +Active
        +CurrentPieceOf
        +Changed event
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
    }
    class LinkStateStore {
        +Load() Link list
        +Save(links) bool
    }
    class JsonDocumentStore~T~ {
        +Load() T
        +Save(document) bool
        +IsUnreadable bool
    }
    class LinkChange {
        <<record>>
        +Link Link
        +string Refusal
    }
    class ReportOutcome {
        <<record>>
        +Links
        +string Refusal
    }
    class ReportVerdicts {
        <<static>>
        +All
        +Parse(text) string
    }
    class IClock {
        <<interface>>
        +UtcNow
    }
    Link --> LinkKind
    Link --> "0..1" LinkReport : latest report
    Link --> "0..1" LinkRejection
    LinkBook "1" o-- "*" Link
    LinkBook --> LinkStateStore : links.json
    LinkBook --> IClock
    LinkStateStore *-- JsonDocumentStore~T~ : ReadOnly on an unreadable file
    LinkBook ..> LinkChange : returns
    LinkBook ..> ReportOutcome : returns
    LinkBook ..> ReportVerdicts
```

A link is an edge between two cards and belongs to neither, so all links live in one file. A hand-over passes work
from a parent to a child; a report back carries a child's output to its parent. A link may name a document: its writer
writes it, its reader waits for it.

`LinkBook` is the only thing that changes links. Each change returns the new link or one sentence saying why it was
refused, never an exception, so the board and the tool server can show the sentence as it is. Links are never deleted,
only marked removed, so a removed card's key stays taken (`IsKeyTaken`). Sessions report on the tool server's threads
while the board changes links on the window's thread, so every read and write takes the book's lock and `Changed` is
raised after, outside the lock. `LinkStateStore` opens its file read-only when it is there but unreadable, so a broken
file is never saved over with an empty list.

### Links: status, chains and what a card shows

```mermaid
classDiagram
    class LinkStatus {
        +Links
        +Card(key) LinkCard
        +StateOf(link) LinkState
        +ReadinessOf(key) CardReadiness
        +WaitingOn(key)
        +Inputs(key)
        +ParentLink(key) Link
        +For(key)
    }
    class LinkCard {
        <<record>>
        +Key
        +Title
        +IsArchived
        +IsBlocked
        +IsLive
        +LastRunStartedUtc
        +IsDone
        +LastRunCrashed
        +Of(BoardSnapshotCard)$ LinkCard
    }
    class LinkState {
        <<enumeration>>
        Lineage
        Waiting
        Reported
        NoReportYet
        ReportLost
        Satisfied
        Rejected
        CardMissing
    }
    class CardReadiness {
        <<enumeration>>
        None
        Waiting
        Ready
    }
    class WaitingStarts {
        <<static>>
        +Among(workstreams, status)$
        +Summary(held, status)$ string
    }
    class LinkLine {
        <<static>>
        +For(key, status)$ LinkLineText
    }
    class RelatedWorkstreams {
        <<static>>
        +Paragraph(key, status)$ string
        +Since(key, status, lastStarted)$ string
    }
    class ChainEntry {
        <<record>>
        +SearchableCard Card
        +ChainRowFacts Facts
        +Children
    }
    class ChainRowFacts {
        <<record>>
        +Lifecycle
        +Readiness
        +ReportWaiting
        +ReportLost
        +StartAsked
    }
    class ChainRowStates {
        <<static>>
        +Of(facts)$ ChainRowState
        +WaitsOnOwner(facts)$ bool
    }
    class ChainView {
        <<static>>
        +Apply(roots, query, filters)$ ChainViewResult
    }
    class ChainFilters {
        <<record>>
        +ActiveOnly
        +WaitingOnMe
        +HideCompleted
    }
    LinkStatus o-- "*" LinkCard
    LinkStatus ..> LinkState
    LinkStatus ..> CardReadiness
    WaitingStarts ..> LinkStatus
    LinkLine ..> LinkStatus
    RelatedWorkstreams ..> LinkStatus
    ChainEntry *-- ChainRowFacts
    ChainRowFacts --> CardReadiness
    ChainRowStates ..> ChainRowFacts
    ChainView ..> ChainEntry
    ChainView ..> ChainFilters
```

A link's state is never stored. `LinkStatus` is built afresh from the book's active links and a `LinkCard` per card,
the few facts it needs, and works out each link's state, whether a card is ready, and what it waits on. The same
status feeds the card's link line (`LinkLine`), the paragraph a launched session is given about its links
(`RelatedWorkstreams`), the cards held back from a Start (`WaitingStarts`), and the chains panel's rows
(`ChainRowStates`, `ChainView`). Keeping one calculation means the card, the panel and the session's `related` reply
cannot disagree.

### Links: the screens that drive them

```mermaid
classDiagram
    class ChainsViewModel {
        +Roots
        +NeedsYou
        +WaitingForYou
        +Proposals
        +ReportArrived
        +ReportConfirmed
        +OpenReport
        +IsOwnersToAccept
        +Update()
        +FollowedOn(parent, child, reportTo)
        +Confirm(id) string
        +AcceptBetweenSteps(id) string
        +Reject(id, reason) string
        +Retire(id, reason) string
        +Deleted(key)
    }
    class NeedsYouRowViewModel
    class ChainNodeViewModel
    class WaitingForYouViewModel {
        +Questions
        +Projects
        +StartRefusals
        +Count
        +Show(cards, tabs)
        +SetCounts(reports, proposals)
    }
    class ReportDesk {
        +Open(linkId)
        +IsOwnersToAccept(link) bool
        +Reported(cardKey)
        +ChecksPassed(cardKey)
        +Confirmed(link)
        +SentBackLine(cardKey) string
    }
    class ReportDeskShell {
        +Confirm
        +Reject
        +AcceptBetweenSteps
        +Deliver
        +DiagramFaultsIn
    }
    class ReportWindowViewModel
    class ReportGate {
        +Of(link, objective, links, isCodingStep, converged) ReportGateKind
        +IsFinished(link, objective, links) bool
    }
    class ReportGateKind {
        <<enumeration>>
        Owner
        Theseus
        AfterChecks
    }
    class SentBackBook
    class ShellViewModel {
        +ReportConfirmed(link)
        +Deliver(cardKey, text) string
        +EventsFor(callerKey) string
    }
    class LinkBook
    ChainsViewModel --> LinkBook
    ChainsViewModel *-- "*" ChainNodeViewModel
    ChainsViewModel *-- "*" NeedsYouRowViewModel
    ChainsViewModel *-- WaitingForYouViewModel
    ReportDesk --> ReportDeskShell
    ReportDesk *-- ReportGate
    ReportDesk --> SentBackBook : sent-back.json
    ReportDesk ..> ReportWindowViewModel : opens
    ReportGate ..> ReportGateKind
    ReportDeskShell ..> ChainsViewModel : Confirm, Reject, AcceptBetweenSteps
    ReportDeskShell ..> ShellViewModel : Deliver, WriteProjectFile
    ChainsViewModel ..> ShellViewModel : ReportConfirmed callback
```

`LinksModule` builds the book and the chains panel, then wires the panel's callbacks to the shell and builds the
`ReportDesk` over a `ReportDeskShell`: a bag of delegates, so the desk reaches the panel and the shell without holding
either. The panel is the board's single route into the book for confirming, rejecting and retiring, so every accepted
report raises `ReportConfirmed` in one place. `ReportGate` decides who accepts a report: the user, Theseus between an
objective's steps, or Theseus once the step's review and tests converge.

### Links: the state of a link

```mermaid
stateDiagram-v2
    [*] --> CardMissing : a card at either end is gone
    [*] --> Satisfied : SatisfiedUtc set
    [*] --> Rejected : latest report rejected
    [*] --> Reported : a report is on it
    [*] --> Lineage : names no document
    [*] --> Waiting : writer live, or not run since the link was made
    [*] --> NoReportYet : writer ran and stopped without reporting
    [*] --> ReportLost : as NoReportYet, and the writer is done, archived or crashed
    Waiting --> Reported : Report
    NoReportYet --> Reported : Report
    ReportLost --> Reported : Report
    NoReportYet --> Satisfied : Satisfy with a reason
    ReportLost --> Satisfied : Satisfy with a reason
    Reported --> Satisfied : Confirm, or AcceptBetweenSteps
    Reported --> Rejected : Reject with a reason
    Rejected --> Reported : a newer report arrives
    Satisfied --> Rejected : Retire
```

`LinkStatus.StateOf` checks in a fixed order, top to bottom on the left, and the first match wins. Only runs that
started after the link was made count, so an old card linked as a writer does not alarm for runs that never knew of the
link. `NoReportYet` is neutral, since a clean stop at the end of a day is not a fault; `ReportLost` needs the user.
`Retire` is how a verifier's accepted link is undone when what it checked has moved on.

### The user links two cards on the board

```mermaid
sequenceDiagram
    actor User as The user
    participant Chains as ChainsViewModel
    participant Book as LinkBook
    participant Store as LinkStateStore
    participant Shell as ShellViewModel
    User->>Chains: BeginAddLinkCommand, picks a card, kind and document
    User->>Chains: AddLinkCommand
    Chains->>Book: Add(kind, from, to, output)
    Book->>Book: CurrentPieceOf(from), outside the lock
    alt to itself, a duplicate, a second parent, a loop, or a report back with no hand-over
        Book-->>Chains: LinkChange.Refused(sentence)
        Chains->>Chains: LinkRefusal = sentence, form stays open
    else accepted
        Book->>Store: Save(links)
        Book-)Chains: Changed
        Book-->>Chains: LinkChange.Made(link)
        Chains->>Shell: changed, which refreshes the board
        Shell->>Chains: Update(), every card's link line and the tree
    end
```

The book refuses rather than the screen, so a session making the same link meets the same rules. A hand-over records
which piece of a project the parent was working on (`ParentPiece`), so later pieces of the same card do not inherit
earlier hand-overs.

### A session links its card with link_workstream

```mermaid
sequenceDiagram
    participant S as Session
    participant H as McpHandler
    participant Snap as BoardSnapshot
    participant Rule as SessionPathRule
    participant Book as LinkBook
    S->>H: tools/call link_workstream(other, this_is, document, report_back)
    H->>Snap: Card(other) by key, else by title
    alt no such card, archived, or this_is missing
        H-->>S: error sentence
    end
    opt report_back with no report_path
        H->>H: BriefFolder.ReportPath(parent folder, brief folder name, child)
    end
    H->>Rule: Refusal(path, board), for each path
    alt a path is relative, or inside the plans or data folder
        H-->>S: error sentence
    end
    H->>Book: Add(HandsOver, parent, child, document, "session id")
    alt refused
        H-->>S: the book's sentence
    else made
        opt report_back
            H->>Book: Add(ReportsBack, child, parent, reportPath)
        end
        H-->>S: "Linked ... Tell the user in this tab what you linked."
    end
```

The tool is not pre-approved, so the session's tab asks the user before it runs. The session's card is known from the
address it called, never from what it says. `SessionPathRule` keeps a session from naming Theseus's own files as a
document. Removing is the mirror call, `unlink_workstream`, which refuses a link that does not touch the caller's card;
removing a hand-over also removes the report back that depended on it.

### A session reports with report_back

```mermaid
sequenceDiagram
    participant S as Session
    participant H as McpHandler
    participant Rule as SessionPathRule
    participant Book as LinkBook
    participant PE as PieceEvents
    participant Shell as ShellViewModel
    participant Desk as ReportDesk
    S->>H: tools/call report_back(document, summary, verdict, links)
    H->>Rule: Refusal(document, board)
    H->>H: append "Checks:" summary of the card's review and tests
    H->>Book: Report(card, sessionId, links, document, summary, verdict)
    alt no document or summary, summary too long, bad verdict, no eligible link, more than one, or another path
        Book-->>H: ReportOutcome.Refused(sentence)
        H-->>S: error sentence
    else recorded
        Book-)Shell: Changed, off the window's thread, so RefreshInBackground
        Book-->>H: ReportOutcome(links)
        H->>PE: Reported(card, link), for each link
        H->>Shell: Reported(card), on the window's thread
        Shell->>Desk: Reported(card), which may accept between steps
        H->>H: DiagramsNotDrawing(document)
        H-->>S: "Report recorded ... not satisfied until it is accepted"
    end
```

A report is a claim, never a fact: the link shows Reported and waits to be accepted. The document must be the path
already on the link, because changing it is the user's edit. When the report holds a diagram that does not draw, the
reply says so, because Theseus will not accept a report between steps until it draws. On the next refresh
`ChainsViewModel.Update` raises `ReportArrived` once per report, which becomes a notice line.

### The user confirms a report

```mermaid
sequenceDiagram
    actor User as The user
    participant Chains as ChainsViewModel
    participant Desk as ReportDesk
    participant Win as ReportWindowViewModel
    participant Book as LinkBook
    participant Shell as ShellViewModel
    participant Tells as SessionTells
    User->>Chains: Read on a Needs you row
    Chains->>Desk: Open(linkId)
    Desk->>Win: new, then LoadAsync(document)
    User->>Win: Accept
    Win->>Desk: Accept(linkId)
    Desk->>Chains: Confirm(linkId)
    Chains->>Book: Confirm(id)
    alt no report, already satisfied, or rejected
        Book-->>Chains: refusal, shown in the window
    else satisfied
        Chains->>Shell: ReportConfirmed(link)
        Shell->>Desk: Confirmed(link), ticks the objective when it finishes it
        Shell->>Tells: Tell(reader, OwnerEvents.Confirmed)
        alt reader running
            Tells-->>Shell: queued for its next turn
        else a report back whose parent is stopped
            Shell->>Shell: ReportConfirmStart.StartsParent, then StartForSession with the news
        end
        opt the writer is a live verifier
            Shell->>Shell: VerifierEnding.StopsOnConfirm, then BeginStop
        end
    end
```

Only the user confirms an owner-gated report. Accepting a report back to a stopped parent in a project starts the parent
with the news, resuming its pause first; if the start is refused the pause is put back and a warning shown. Accepting a
hand-over never starts anything, it only tells the card. A verifier's job ends with its accepted report, so it is
stopped.

### The user sends a report back

```mermaid
sequenceDiagram
    actor User as The user
    participant Win as ReportWindowViewModel
    participant Desk as ReportDesk
    participant Chains as ChainsViewModel
    participant Book as LinkBook
    participant Sent as SentBackBook
    participant Shell as ShellViewModel
    User->>Win: Send back, with a reason
    Win->>Desk: SendBack(linkId, reason)
    Desk->>Chains: Reject(linkId, reason)
    Chains->>Book: Reject(id, reason)
    alt no report, already satisfied, already rejected, or no reason
        Book-->>Desk: refusal
    else rejected
        Desk->>Sent: Add(SentBack)
        Desk->>Shell: LogFor(reader, notice)
        Desk->>Shell: Deliver(writer, instruction)
        alt writer running
            Shell-->>Desk: "told with its next turn"
        else stopped, in a project and not held
            Shell-->>Desk: "started with it"
        else otherwise
            Shell-->>Desk: "reads it in events() when it next starts"
        end
    end
```

A rejection is kept on the link with the time of the report it rejected, so a newer report clears it. `SentBackBook`
remembers what was sent back so the card's face says so until the writer reports again (`ReportDesk.Reported` marks it
answered).

### Theseus accepts a report between steps

```mermaid
sequenceDiagram
    participant H as McpHandler
    participant Shell as ShellViewModel
    participant Desk as ReportDesk
    participant Gate as ReportGate
    participant Check as DiagramCheck
    participant Chains as ChainsViewModel
    participant Book as LinkBook
    H->>Shell: Reported(card)
    Shell->>Desk: Reported(card)
    Desk->>Desk: ChecksPassed(card)
    loop each pending report from the card
        Desk->>Gate: Of(link, objective, links, isCodingStep, converged)
        alt Owner: not in an objective, or it finishes the objective
            Note over Desk: left for the user
        else AfterChecks: a coding step not yet converged
            Note over Desk: waits for ChecksPassed from the review and tests
        else Theseus
            opt the document holds a diagram
                Desk->>Check: FaultsInAsync(text)
                alt a diagram does not draw
                    Desk->>Shell: Notice "not accepted between steps"
                end
            end
            Desk->>Chains: AcceptBetweenSteps(id)
            Chains->>Book: AcceptBetweenSteps(id)
            Chains->>Shell: ReportConfirmed(link)
        end
    end
```

Inside a project, a report back between two steps of an objective is Theseus's to accept once the step's checks agree,
so a chain of steps runs on without the user. The report that finishes an objective is always the user's. When the
diagram check cannot run on the machine, the report is accepted as if it had no diagram; a broken diagram never blocks
the user, only Theseus.

### A writer stops without reporting

```mermaid
sequenceDiagram
    participant Run as Writer's session
    participant Shell as ShellViewModel
    participant Chains as ChainsViewModel
    participant Status as LinkStatus
    actor User as The user
    participant Book as LinkBook
    Run-->>Shell: session ends, cleanly or by crash
    Shell->>Chains: Update(), on the next refresh
    Chains->>Status: StateOf(link)
    alt the card is still in progress
        Status-->>Chains: NoReportYet, neutral
    else the card is done, archived, or its last run crashed
        Status-->>Chains: ReportLost
        Chains->>User: a Needs you row "no report, and ..."
        User->>Chains: Satisfy, with a reason
        Chains->>Book: Satisfy(id, reason)
        Book-->>Chains: SatisfiedBy "by hand: reason"
    end
```

This is the lost-session path for links. Nothing is inferred from a handoff file: either a report arrives (the writer
can still report later, from any state), or the user satisfies the link by hand and says why, and the reason is kept on
the link.

### Verifiers and holdout scenarios: the object model

```mermaid
classDiagram
    class VerifierCard {
        <<record>>
        +Title
        +WorkingDirectory
        +AddDirectories
        +Prompt
        +ReportPath
        +HandoffPath
        +Apply(created) Workstream
        +For(checkedCard, holdout, now, recordsFolder)$ VerifierCard
    }
    class VerifierBrief {
        <<static>>
        +For(title, slug, report, recordsFolder)$ string
    }
    class VerifierEnding {
        <<static>>
        +StopsOnConfirm(kind, fromRole)$ bool
        +HasEnded(links, verifierKey)$ bool
    }
    class ScenarioWriterCard {
        <<record>>
        +Title
        +WorkingDirectory
        +AddDirectories
        +Prompt
        +For(projectTitle, holdout, projectHome, slugs)$ ScenarioWriterCard
    }
    class HoldoutLocation {
        <<record>>
        +Folder
        +IsDefault
        +HoldoutSource Source
        +IsMissing
        +HasScenarios
        +Find(project, chosen, convention)$ HoldoutLocation
        +CheckedWork() set
        +Ensure() bool
    }
    class HoldoutSource {
        <<enumeration>>
        Chosen
        Recorded
        BesideRepo
        TheseusOwn
    }
    class HoldoutConvention {
        <<record>>
        +HomeClone
        +RecordedHoldout Recorded
        +RecordedFolder
        +BesideRepo
    }
    class HomeRepo {
        <<static>>
        +HoldoutSuffix
        +Clone(repoName, folders)$
        +HoldoutBeside(clone)$
    }
    class ScenarioChecks {
        <<static>>
        +NamesIn(text)$ set
    }
    class RunFamily {
        <<static>>
        +Of(card, board, links)$ string
    }
    class WorkstreamRole {
        <<enumeration>>
        Verifier
        ScenarioWriter
    }
    VerifierCard ..> VerifierBrief
    VerifierCard ..> WorkstreamRole : Apply sets Verifier
    HoldoutLocation --> HoldoutSource
    HoldoutLocation ..> HoldoutConvention : Find
    HoldoutConvention ..> HomeRepo
    HoldoutLocation ..> ScenarioChecks : CheckedWork
    ScenarioWriterCard ..> WorkstreamRole
```

A verifier is an ordinary card with the Verifier role. It starts in the checked card's own folder, with the holdout
folder as an extra folder: the holdout guard refuses any shell command run inside the holdout, so its builds and tests
run in the code and it reads the scenarios by path. Its report goes under the holdout's `results` folder.
`HoldoutLocation.Find` takes, in order, a folder the user chose for the project, the clone of the holdout repo recorded
in `project.md`, a `-holdout` folder beside the home clone, and Theseus's own folder. A recorded holdout that is not
found is missing, never replaced by Theseus's own, so a verifier is never pointed at an empty folder. A scenario names
the work it checks on a `Checks:` line. A verifier's runs count as the checked card's (`RunFamily`). The guard that keeps
building sessions out of the holdout is on [Locks, guards and the tool server](locks-guards-and-tool-server.md).

### A verifier checks a card

```mermaid
sequenceDiagram
    actor User as The user
    participant Shell as ShellViewModel
    participant HC as HoldoutChecks
    participant VC as VerifierCard
    participant Plans as ISessionPlanFiles
    participant Board as BoardViewModel
    participant Chains as ChainsViewModel
    participant V as Verifier session
    User->>Shell: Verify on a card
    Shell->>Shell: RefreshStandingVerifiers, then WhyCannotVerify(card)
    alt already checked, a verifier idle, no holdout or no scenarios
        Shell-->>User: refusal dialog with the reason
    else may verify
        Shell->>HC: LocationOf(card.Workstream)
        Shell->>VC: For(card, holdout, now, records folder)
        Shell->>Plans: Write(key, SessionPlan with the brief)
        Shell->>Board: Place(key, column, area), then Persist(VC.Apply)
        Shell->>Chains: FollowedOn(card, verifier, VC.ReportPath)
        Shell->>Shell: WriteVerifierRow, StartVerifier
        V->>Shell: report_back, as in the report scenario
        User->>Chains: Confirm, as in the confirm scenario
        Shell->>V: BeginStop, because VerifierEnding.StopsOnConfirm
    end
```

The standing verifiers are worked out again at the press, so a second press never makes a second verifier for the same
build. A verifier written but not found on the board is not given its role or linked, because a card with no role must
not be linked as a verifier.

## Proposals

### Proposals: the object model

```mermaid
classDiagram
    class ProposalBook {
        +MaximumPending = 3
        +All
        +Pending
        +Changed event
        +From(requesterKey)
        +Find(id) WorkstreamProposal
        +Propose(requester, sessionId, request, check, capped) ProposalOutcome
        +Withdraw(requester, sessionId, id) ProposalOutcome
        +Approve(id, resultingKey) ProposalOutcome
        +Create(id, resultingKey) ProposalOutcome
        +Reject(id, note) ProposalOutcome
    }
    class WorkstreamProposal {
        <<record>>
        +Id
        +ProposalStatus Status
        +RequesterKey
        +SessionId
        +ProposalRequest Request
        +Warnings
        +CreatedUtc
        +DecidedUtc
        +DecisionNote
        +ResultingKey
        +MadeBySession
        +IsPending
    }
    class ProposalRequest {
        <<record>>
        +Title
        +Brief
        +ReportBack
        +ExpectedOutput
        +DoneCriteria
        +JiraKeys
        +Reason
        +Slug
        +Objective
        +Branch
        +Repos
    }
    class ProposalStatus {
        <<enumeration>>
        Pending
        Approved
        Rejected
        Withdrawn
    }
    class ProposalCheck {
        <<static>>
        +MaximumProposerDepth = 1
        +Check(request, requester, board, links, paths, briefFolder, project)$ ProposalCheckResult
        +Depth(key, links)$ int
    }
    class ProposalCheckResult {
        <<record>>
        +Refusal
        +Warnings
    }
    class ProposalOutcome {
        <<record>>
        +Proposal
        +Refusal
        +IsRepeat
    }
    class ProposalApproval {
        <<record>>
        +Key
        +Refusal
        +Shortfall
    }
    class ProposalStateStore
    class ProposalRow {
        <<static>>
        +WhyNot(file, request)$ string
        +For(file, request, cardKey)$
    }
    class ProposalPrompt {
        <<static>>
        +For(request)$ string
    }
    class ProposalsViewModel {
        +Pending
        +Update()
        +Approved(id, key, bySession)
        +Reject(id, note) string
    }
    ProposalBook "1" o-- "*" WorkstreamProposal
    WorkstreamProposal --> ProposalStatus
    WorkstreamProposal *-- ProposalRequest
    ProposalBook --> ProposalStateStore : proposals.json
    ProposalBook ..> ProposalCheckResult : takes
    ProposalCheck ..> ProposalCheckResult
    ProposalBook ..> ProposalOutcome
    ProposalsViewModel --> ProposalBook
    ProposalsViewModel ..> ProposalApproval
```

A session that wants work carried on calls `propose_workstream` with a brief it has already written. `ProposalCheck`
refuses a missing title, brief or done criteria, a brief that is not a file, a requester that is archived or too deep in
a chain, and adds warnings the user sees. `ProposalBook` keeps it: at most three from one card wait at once, and a
second proposal under the same title updates the first rather than filing twice. `ProposalPrompt` turns the request
into the new card's prompt; `ProposalRow` checks that, in a project, the new card's row can be written to `project.md`.

### Proposals: the state of a proposal

```mermaid
stateDiagram-v2
    [*] --> Pending : Propose
    Pending --> Pending : Propose again under the same title, updated
    Pending --> Approved : Approve, after the card is made on the board
    Pending --> Approved : Create, made by its own session in a project
    Pending --> Rejected : Reject, by the user or the proposing session when told
    Pending --> Withdrawn : Withdraw, by the proposing card only
    Approved --> [*]
    Rejected --> [*]
    Withdrawn --> [*]
```

Approved, Rejected and Withdrawn are final: a decision on a decided proposal is refused with its status. A proposal is
marked approved only after its card exists, so a failed creation leaves it pending, never approved with no card.

### A proposal approved on the board

```mermaid
sequenceDiagram
    participant S as Proposing session
    participant H as McpHandler
    participant PC as ProposalCheck
    participant PB as ProposalBook
    participant PV as ProposalsViewModel
    actor User as The user
    participant Shell as ShellViewModel
    participant New as NewWorkstreamViewModel
    participant Chains as ChainsViewModel
    S->>H: propose_workstream(title, brief, done_criteria, report_back)
    H->>PC: Check(request, card, board, links, ...)
    H->>PB: Propose(card, session, request, check)
    alt refused, or three already waiting
        PB-->>H: refusal
        H-->>S: error sentence
    else kept
        PB-)PV: Changed, dispatched to the window's thread
        PV->>PV: Update(), notice "proposes a new workstream"
        H-->>S: "waiting for the user ... check with proposal_status"
        User->>PV: Review
        PV->>Shell: ReviewProposal(proposal), opens the proposal window
        User->>Shell: Approve
        Shell->>PB: Find(id), still pending?
        Shell->>Shell: WhyCannotApprove, project row writable?
        Shell->>New: CreateFromProposal(parent, proposal, startNow)
        New->>New: ISessionPlanFiles.Write(key, plan with ProposalPrompt)
        New->>Shell: created(key, parent, reportTo, proposalId)
        Shell->>Chains: FollowedOn(parent, key, reportTo)
        Shell->>PV: Approved(proposalId, key)
        PV->>PB: Approve(id, key)
        Shell->>Shell: Tell(parent, OwnerEvents.Approved), StartMany when start now
    end
```

Approval runs on the window's thread. The proposal window is not modal, so the shell asks the book again before it acts,
in case the session withdrew the proposal meanwhile. The new card gets a hand-over with no document from its parent,
since it starts from the brief, and, when the proposal asked, a report back naming the expected output or
`REPORT.md` in the child's brief folder (`BriefFolder`). The session hears the outcome through `events()` or
`proposal_status`. A session may approve its own card's proposal with `approve_proposal` when the user says so in its
tab; that runs the same `Approve` on the window's thread through `ShellViewModel.ApproveFromSession`.

### A proposal rejected

```mermaid
sequenceDiagram
    actor User as The user
    participant PV as ProposalsViewModel
    participant PB as ProposalBook
    participant Shell as ShellViewModel
    participant Tells as SessionTells
    participant S as Proposing session
    participant H as McpHandler
    alt the session withdraws first
        S->>H: withdraw_proposal(id)
        H->>PB: Withdraw(card, session, id)
        PB-->>H: Withdrawn, or refused when another card's
        User->>Shell: Approve in the still-open window
        Shell->>PB: Find(id)
        Shell-->>User: "already withdrawn", nothing made
    else the user rejects
        User->>PV: Reject, with a note
        PV->>PB: Reject(id, note)
        PB-->>PV: Rejected
        PV->>Shell: ProposalRejected(proposal, note)
        Shell->>Tells: Tell(requester, OwnerEvents.Rejected)
        PV->>PV: Update()
    end
```

The race between a window left open and a session that changed its mind is settled by asking the book again on the
window's thread. A rejection is told to the proposing card: queued for its next turn if it runs, and always logged for
its `events()`.

### A session in a project creates a workstream

```mermaid
sequenceDiagram
    participant S as Session in a project
    participant H as McpHandler
    participant PB as ProposalBook
    participant Shell as ShellViewModel
    participant New as NewWorkstreamViewModel
    S->>H: propose_workstream(..., objective, slug, start_now)
    H->>H: ProposalCheck.Check with ProposalProjectOf(project)
    alt no objective or no slug
        H-->>S: error sentence
    end
    H->>PB: Propose(..., capped false)
    H->>Shell: CreateForSession(proposal, startNow), on the window's thread
    Shell->>Shell: Approve(proposal, startNow, bySession)
    Shell->>New: CreateFromProposal(parent, proposal, startNow, bySession)
    New->>Shell: created, then FollowedOn, Approved with bySession, so PB.Create
    alt the row could not be written
        Shell-->>H: ProposalApproval with Shortfall, card ad hoc
    else cannot be made, or an IO failure
        Shell-->>H: ProposalApproval.Refused
        H->>PB: Withdraw(card, session, id), unless a repeat
        H-->>S: "Nothing was made: ..."
    else made
        Shell-->>H: ProposalApproval.Made(key)
        H-->>S: "Created ... under objective ..."
    end
```

In a project the session runs the project, so its proposal makes the card at once under an objective, with no cap, and
is recorded as made by its session (`MadeBySession`). The card event says who made it, and nothing is told back,
because the session already has the answer. A card that cannot be made leaves nothing behind: the proposal is
withdrawn, unless it was an earlier proposal this call only repeated.

## Questions

### Questions: the object model

```mermaid
classDiagram
    class OwnerQuestion {
        <<record>>
        +SessionId
        +Text
        +IsGuess
        +AskedUtc
        +Options
        +Why
        +Answer
        +AnsweredUtc
        +IsOpen
    }
    class IOwnerQuestionBook {
        <<interface>>
        +Read(sessionId) OwnerQuestion
        +Guess(question)
        +Clear(sessionId)
        +ClearAnswered(sessionId)
        +ClearGuess(sessionId)
    }
    class OwnerQuestionStore {
        +AnswerKept = 7 days
        +SweepsMissing = 3
        +Ask(question) bool
        +RecordAnswer(sessionId, answer, now)
        +RemoveExcept(running, before, keepAsked)
    }
    class HookQuestionView
    class HookInbox {
        +Post(fact) bool
        +Waiting(sessionId)
        +Sessions()
    }
    class HookFactSink {
        +Post(sessionId, kind, text)
    }
    class HookFact {
        <<record>>
        +SessionId
        +HookFactKind Kind
        +Text
        +AtUtc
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
        <<record>>
        +SessionId
        +Text
        +AskedUtc
        +Showing(prompt, status, question)$
    }
    class IPermissionPromptBook {
        <<interface>>
        +Write(prompt)
        +Clear(sessionId)
    }
    class PermissionPromptStore {
        +Read(sessionId)
        +RemoveExcept(waiting, now)
    }
    class HookPromptView
    OwnerQuestionStore ..|> IOwnerQuestionBook
    HookQuestionView ..|> IOwnerQuestionBook
    PermissionPromptStore ..|> IPermissionPromptBook
    HookPromptView ..|> IPermissionPromptBook
    HookQuestionView --> OwnerQuestionStore : reads
    HookQuestionView --> HookFactSink : writes facts
    HookPromptView --> HookFactSink
    HookFactSink --> HookInbox
    OwnerQuestionStore --> HookInbox : applies facts on read
    PermissionPromptStore --> HookInbox
    HookInbox o-- "*" HookFact
    HookFact --> HookFactKind
    OwnerQuestionStore o-- "*" OwnerQuestion : one file per session
```

The app is the only writer of question and prompt files. The hook runs in each session's process and never rewrites
them: through `HookQuestionView` and `HookPromptView`, the same two ports the app's stores implement, it reads the
record and posts `HookFact` files, each new and never changed, into a per-session inbox. The store applies the facts in
the order posted, under its lock, every time it reads or writes that session. This is what lets the hook work whether or
not Theseus is running, without two processes writing one file.

### Questions: the answer side

```mermaid
classDiagram
    class AskOwnerTool {
        +Name = ask_owner
        +MinOptions = 2
        +MaxOptions = 4
        +Call(session, arguments, unattended)
    }
    class OwnerAnswering {
        +Answer(target, answer, now, wake, resume) OwnerAnswerOutcome
    }
    class OwnerAnswerTarget {
        <<record>>
        +CardKey
        +CardTitle
        +SessionId
        +AnswerReach Reach
    }
    class AnswerReach {
        <<enumeration>>
        Tab
        Headless
        Ended
        HeldBack
    }
    class OwnerAnswerOutcome {
        <<record>>
        +AnswerRoute Route
        +Said
        +IsError
    }
    class AnswerRoute {
        <<enumeration>>
        None
        TypedIntoTab
        NextTurn
        Resumed
        Kept
    }
    class SessionTells {
        +Tell(card, title, isRunning, sessionId, text, now) bool
        +Queue(card, title, sessionId, text, now) bool
        +TakeForStart(sessionId, now) string
    }
    class StopRequestStore {
        +Write(request)
        +Waiting(sessionId)
        +Claim(sessionId, now)
    }
    class OwnerEventLog {
        +Add(event)
        +TakeNew(cardKey, now)
    }
    class OwnerQuestionStore
    AskOwnerTool --> OwnerQuestionStore
    OwnerAnswering --> OwnerQuestionStore
    OwnerAnswering --> SessionTells
    OwnerAnswering ..> OwnerAnswerTarget
    OwnerAnswerTarget --> AnswerReach
    OwnerAnswering ..> OwnerAnswerOutcome
    OwnerAnswerOutcome --> AnswerRoute
    SessionTells --> StopRequestStore : the tells folder
    SessionTells --> OwnerEventLog : every tell is logged
```

An answer from the board travels the way every tell does. `SessionTells.Tell` logs the event for the card, so the
session can read it with `events()`, and, when the card runs, queues it in the tells folder for the hook to hand in on
the session's next turn. A tell waits at most seven days (`AcceptedTell.Waits`). `OwnerAnswering` adds what is
particular to an answer: it must find an open question, and it chooses how to reach the session.

### Questions: the state of a question

```mermaid
stateDiagram-v2
    [*] --> Guessed : a turn ends asking in prose
    [*] --> Asked : ask_owner
    Guessed --> Asked : ask_owner replaces a guess
    Guessed --> [*] : next turn ends without asking, or not a question
    Asked --> [*] : the user types in the tab
    Asked --> [*] : ask_owner answered true
    Asked --> [*] : the question tool was answered since it was asked
    Asked --> Answered : answered on the board
    Answered --> [*] : the tell was handed in, AnsweredQuestionCleared
    Answered --> [*] : swept after seven days
```

A guess never replaces a question asked outright. An asked question stays with its card after its session ends, so it
can still be answered on the board; a guess is shown only while the session runs. An answered question shows as
answered but not yet received until the hook hands the answer in.

### A session asks with ask_owner

```mermaid
sequenceDiagram
    participant S as Session
    participant H as McpHandler
    participant T as AskOwnerTool
    participant Q as OwnerQuestionStore
    participant Shell as ShellViewModel
    S->>H: tools/call ask_owner(question, options, why)
    H->>T: Call(session, arguments, IsUnattended(session))
    alt answered true
        T->>Q: Clear(session)
        T-->>S: "Cleared"
    else no question, over 200 characters, or not two to four options
        T-->>S: error sentence
    else
        T->>Q: Ask(OwnerQuestion)
        alt the file could not be written
            T-->>S: error, "ask it here" or, unattended, "write it in your handoff"
        else recorded
            T->>Shell: changed, so RefreshInBackground on the window's thread
            alt unattended
                T-->>S: Parked: "carry on with what does not depend on the answer"
            else attended
                T-->>S: "Shown on the board ... ask the same question here with the question tool now"
            end
        end
    end
```

A question gives the user listed actions to choose, two to four; answering in their own words is offered below as a
last resort. An attended session asks in its tab too, so the user can answer where they are. An unattended card's
question tool is refused by the hook, so it records the question here and carries on with other work.

### A turn ends asking in prose

```mermaid
sequenceDiagram
    participant CC as Claude Code
    participant HR as HookRun
    participant HQ as HookQuestion
    participant View as HookQuestionView
    participant Q as OwnerQuestionStore
    participant Sink as HookFactSink
    participant Inbox as HookInbox
    CC->>HR: Stop event on standard input
    HR->>HR: HookTurn.Deliver, nothing to hand in
    HR->>HQ: OnEvent(input, view, TranscriptTail.Read, now, delivered false)
    HQ->>View: Read(session)
    View->>Q: Read(session), the record only
    HQ->>HQ: ProseQuestion.AskingLine(last message)
    alt a line asks the user something
        HQ->>View: Guess(question)
        View->>Sink: Post(session, QuestionGuessed, text)
    else no question
        HQ->>View: ClearGuess(session)
        View->>Sink: Post(session, GuessCleared)
    end
    Sink->>Inbox: Post(HookFact), a new file
    Note over Q,Inbox: on the app's next Read, the store applies the fact and removes it
```

A session that ends its turn with a question in prose would otherwise look finished on the board. The hook records a
guess instead, as a fact, and the app applies it on its next read. A failure here is logged by the hook and never stops
a delivery in the same turn.

### The user answers on the board

```mermaid
sequenceDiagram
    actor User as The user
    participant Shell as ShellViewModel
    participant A as OwnerAnswering
    participant Q as OwnerQuestionStore
    participant Tells as SessionTells
    participant Tab as Terminal tab
    User->>Shell: AnswerQuestion(card, option), or writes an answer
    alt a permission prompt, no open question, or the session waits in its terminal
        Shell->>Tab: FocusCardCommand, "answer there"
    end
    Shell->>Shell: ReachOf(card)
    alt Tab or Headless and the stop hook is not installed
        Shell-->>User: "cannot reach it, answer in its tab"
    end
    Shell->>A: Answer(target, answer, now, wake, resume)
    A->>Q: Read(session), open?
    A->>Tells: Tell(card, title, true, session, OwnerAnswerText)
    alt the tell could not be left
        A-->>Shell: AnswerRoute.None, error
    end
    A->>Q: RecordAnswer(session, answer, now)
    alt Tab
        A->>Tab: wake, types the hand-in marker
        A-->>Shell: TypedIntoTab, or NextTurn when the tab did not wake
    else Headless
        A-->>Shell: NextTurn, given when its turn ends
    else Ended
        A->>Shell: resume, StartMany with trigger AnswerOnTheBoard
        A-->>Shell: Resumed, or Kept when it did not start
    else HeldBack: paused, blocked, archived, stopped or project stopped
        A-->>Shell: Kept, given when it next runs
    end
    Shell->>Shell: CardEvents.Append(Answered), Notice = Said
```

The answer is left as a tell before it is recorded on the question, so a question never shows answered when its answer
could not be left. Waking a tab types a marker the hook recognises, so the session takes its next turn and the hook
hands in the tell; the marker is not mistaken for the user typing. `AnswerRoute` says which way the answer went, and the
shell shows it as a notice.

### The hook hands in a tell

```mermaid
sequenceDiagram
    participant CC as Claude Code
    participant HR as HookRun
    participant HT as HookTurn
    participant Stops as StopRequestStore stops
    participant Tells as StopRequestStore tells
    participant HQ as HookQuestion
    participant S as Session
    participant H as McpHandler
    participant Log as OwnerEventLog
    CC->>HR: Stop or UserPromptSubmit event
    HR->>HT: Deliver(input, stops, tells, now)
    HT->>Stops: Waiting(session), deliverable?
    alt a stop request waits
        HT->>Stops: Claim(session, now)
    else a tell waits
        HT->>Tells: Claim(session, now)
    end
    HT-->>HR: PendingStopRequest, or none
    HR->>HQ: OnEvent(..., delivered true)
    HQ->>HQ: an answered question with no tell left, ClearAnswered
    HR-->>CC: StopHookDelivery: the text becomes the session's next turn
    S->>H: tools/call events
    H->>Log: EventsFor(card), TakeNew(card, now)
    H-->>S: what the user did on the board since the last read
```

A stop request goes first, then a tell. Each is decided before it is claimed, because claiming on a subagent's turn and
then declining would consume it and leave the session none the wiser. The `events()` reply reads the owner event log
from a per-card mark, so a session that was not running when it was told still learns everything when it next starts
and asks.

### A session stops at a permission prompt

```mermaid
sequenceDiagram
    participant CC as Claude Code
    participant HR as HookRun
    participant HP as HookPrompt
    participant View as HookPromptView
    participant Inbox as HookInbox
    participant PS as PermissionPromptStore
    participant Shell as ShellViewModel
    CC->>HR: Notification, permission_prompt or elicitation_dialog
    HR->>HP: OnEvent(input, view, now)
    HP->>View: Write(PermissionPrompt)
    View->>Inbox: Post(PromptRecorded)
    Shell->>PS: Read(session), on refresh
    PS->>Inbox: apply waiting facts
    Shell->>Shell: card.Prompt = PermissionPrompt.Showing(prompt, status, question)
    CC->>HR: UserPromptSubmit or Stop
    HR->>HP: OnEvent
    HP->>View: Clear(session)
    View->>Inbox: Post(PromptCleared)
    Shell->>PS: RemoveExcept(sessions waiting), after a grace
```

A prompt the session is stopped at in its tab can only be answered there, so the card says so and the answer buttons
lead to the tab. It is kept apart from questions, because it takes precedence on the card and has its own lifetime.

### A session is lost or Theseus restarts

```mermaid
sequenceDiagram
    participant Shell as ShellViewModel
    participant Q as OwnerQuestionStore
    participant Inbox as HookInbox
    participant Tells as SessionTells
    participant Launch as Session start
    Note over Shell: Theseus starts, or a refresh finds the session gone
    Shell->>Q: RemoveExcept(live sessions, now minus 10 minutes, keepAsked)
    Q->>Inbox: Sessions(), apply every waiting fact
    loop each question file
        alt running, answered in the last seven days, or asked of a card on the board
            Q->>Q: kept
        else missing from three sweeps running and old enough
            Q->>Q: deleted
        end
    end
    Shell->>Q: Read(card's last session)
    Note over Shell: an asked question still shows on the card, a guess does not
    Launch->>Tells: TakeForStart(session, now)
    Tells-->>Launch: what waits, unless older than seven days
    Note over Launch: the waiting tell becomes the opening instruction
```

Nothing about a question lives only in memory. Facts the hook posted while Theseus was down are applied on the next
sweep. A question is removed only after three sweeps without its session, so a slow registry read never loses one.
A card resumed later takes what was told to it as its opening, so nothing is told twice or left behind. The books for
links, proposals and start requests are reloaded from their files at start-up; a file that is there but unreadable is
opened read-only and reported, never read as empty and saved over.

## Waits

### Waits: the object model

```mermaid
classDiagram
    class WaitItem {
        <<record>>
        +WaitKind Kind
        +Text
        +Pieces
        +CardKey
        +ProposalId
        +ReportLink
        +StartRequestId
        +Question
        +Options
        +Since
        +Button
    }
    class WaitKind {
        <<enumeration>>
        AcceptSpec
        ConfirmAcceptance
        Answer
        Delivering
        Unblock
        AddToObjective
        ConfirmReport
        Proposal
        StartRequest
        ClearVerifiers
        Decide
        Outside
        ResetBreaker
        RaiseBudget
        ChecksStuck
        KeepInOneProject
    }
    class WaitQuestions {
        <<static>>
        +For(item)$ WaitQuestion
    }
    class WaitQuestion {
        <<record>>
        +Question
        +Why
        +Answers
    }
    class WaitAnswer {
        <<record>>
        +Label
        +Then
        +WaitAnswerAction Action
        +Value
    }
    class ProjectOverview {
        +Waits
        +Others
        +Held
        +For(file, pieces, links, ...)$
    }
    class HeadlessWaits {
        <<static>>
        +ForProject(project, cards, readings, stateOf)$
        +For(cards, stateOf)$
    }
    class StartRequestBook {
        +Pending
        +Changed event
        +Ask(card, requester, instruction, reason)
        +Decide(id, status, note)
    }
    class ProjectWaitLines {
        +Line(item, project, answerable) WaitItemViewModel
    }
    class WaitItemViewModel
    class WaitsViewModel {
        <<record>>
        +Today
        +Later
        +Others
    }
    class LeftPaused {
        +IsLeft(card, pausedUtc) bool
        +Leave(card, pausedUtc)
    }
    class PlainWords {
        <<static>>
        +Explain(text)$ string
    }
    WaitItem --> WaitKind
    WaitQuestions ..> WaitItem
    WaitQuestions ..> WaitQuestion
    WaitQuestion *-- "1..*" WaitAnswer
    WaitQuestions ..> PlainWords
    ProjectOverview ..> WaitItem : makes
    HeadlessWaits ..> WaitItem : makes
    ProjectOverview ..> StartRequestBook : reads Pending
    ProjectWaitLines ..> WaitQuestions
    ProjectWaitLines ..> WaitItemViewModel : makes
    WaitsViewModel o-- WaitItemViewModel
    HeadlessWaits ..> LeftPaused : filtered by the shell
```

A wait is anything held up until the user acts. Each is a `WaitItem` of one `WaitKind`, made where the fact is known:
`ProjectOverview` for a project's specs, reports, proposals, start requests, questions and decisions, and
`HeadlessWaits` for headless runs that tripped a breaker or reached a spending limit. `WaitQuestions` turns every kind
into a plain question with its reason and answers, each labelled with its outcome, never a bare verb. The words are in
Model, so an MCP reply and the screen could say the same thing; the commands each answer runs are in the App's
`ProjectWaitLines`. `LeftPaused` remembers a pause the user chose to leave, so it is not asked about again.

### Waits: the state of a start request

```mermaid
stateDiagram-v2
    [*] --> Pending : Ask, from start_workstream or resume_workstream
    Pending --> Pending : asked again, updated
    Pending --> Allowed : the user allows and the card launches
    Pending --> Pending : allowed but the launch is refused, pause restored
    Pending --> Refused : the user refuses
    Pending --> Lapsed : StartRequestLapse.Why gives a reason
    Allowed --> [*]
    Refused --> [*]
    Lapsed --> [*]
```

A request lapses when its card is gone, archived, blocked, already started or resumed by the user, or no longer in the
requester's project, or when the requester has gone. A request is marked allowed only once the card has launched.

### A session asks to start a paused card

```mermaid
sequenceDiagram
    participant S as Session in a project
    participant H as McpHandler
    participant SR as StartRequestBook
    actor User as The user
    participant Shell as ShellViewModel
    participant Tells as SessionTells
    S->>H: start_workstream(card, instruction, reason)
    H->>H: Controllable(session, board)
    alt own card, not in the project, or ambiguous
        H-->>S: error sentence
    else paused by the user and not live
        H->>SR: Ask(card, requester, instruction, reason)
        H-->>S: "waits for them in Waits for you ... events() tells you"
        alt the user allows
            User->>Shell: AnswerStartRequest(id, true)
            Shell->>Shell: Resume, Persist, StartForSession with the instruction
            alt launch refused
                Shell->>Shell: WithHold(previous hold), Warn, request still waits
            else launched
                Shell->>SR: Decide(id, Allowed)
                Shell->>Tells: TellKey(requester, StartAllowed)
            end
        else the user refuses
            User->>Shell: AnswerStartRequest(id, false), with a note
            Shell->>SR: Decide(id, Refused, note)
            Shell->>Tells: TellKey(requester, StartRefused)
        else the facts change first
            Shell->>Shell: LapseStartRequests on refresh
            Shell->>SR: Decide(id, Lapsed, why)
            Shell->>Tells: TellKey(requester, StartLapsed)
        end
    else any other card
        H->>H: WorkstreamCall through IWorkstreamControl, or a refusal
    end
```

A session in a project may start and stop its project's cards, but a pause the user made is theirs to lift, so the
session's start becomes a request. While the board shows only archived cards, lapsing is skipped, because every other
card would look gone.

### The user answers a wait in a project

```mermaid
sequenceDiagram
    actor User as The user
    participant PV as ProjectViewBuilder and ProjectViewModel
    participant PO as ProjectOverview
    participant Lines as ProjectWaitLines
    participant WQ as WaitQuestions
    participant Cmd as IProjectCommands
    participant Shell as ShellViewModel
    PV->>PO: For(file, pieces, links, ...), on refresh
    PO-->>PV: Waits, Others, Held by phase
    loop each WaitItem
        PV->>Lines: Line(item, project)
        Lines->>WQ: For(item)
        alt no question for the kind
            Lines->>Lines: WaitsLog.Once, the wait is not shown
        else
            Lines->>Lines: AnswerCommand per WaitAnswer, or UnavailableCommand with a reason
            Lines-->>PV: WaitItemViewModel
        end
    end
    User->>PV: presses an answer
    PV->>Cmd: e.g. AnswerQuestion, ReviewProposal, OpenReport, AnswerStartRequest, ResetBreaker, LeavePaused
    Cmd->>Shell: the shell's own method
    User->>PV: All waits
    PV-->>User: WaitsViewModel: Today, Later, Waiting on others
```

Every answer a wait offers is either a command the screen can run now or shown off with the reason it cannot. A wait
whose answers none of the screen's commands can carry out falls back to opening its work, and a wait with no answers
at all is logged once as a fault rather than shown as a dead line.

## How it all reaches the user

```mermaid
flowchart TD
    LB["LinkBook.Changed"] --> CV["ChainsViewModel.Update"]
    PB["ProposalBook.Changed"] --> PVM["ProposalsViewModel.Update"]
    QS["OwnerQuestionStore and PermissionPromptStore,<br/>read on refresh"] --> SH["ShellViewModel.SyncLifecycles"]
    PVM --> CV
    CV --> NY["Needs you rows:<br/>reports to read, reports lost"]
    CV --> WFY["WaitingForYouViewModel:<br/>Count = reports, proposals, questions,<br/>project waits, refused starts"]
    SH --> WFY
    SH --> Face["the card's face: QuestionWords"]
    CV --> Notice["the notice line:<br/>ReportArrived, proposal Arrived, AnswerRoute"]
    WFY --> Badge["the chains button's count"]
    PO["ProjectOverview and HeadlessWaits"] --> PWL["ProjectWaitLines"] --> WW["project view and Waits window"]
    SH --> ST["SessionTells and OwnerEventLog:<br/>to sessions, next turn or events()"]
```

This component view shows the two directions. Toward the user, nothing raises a Windows notification: everything shows
inside Theseus, and the chains panel's "Waiting for you" tab counts every kind together, so one number says whether
anything is waiting. Toward the sessions, whatever the user does on the board that concerns a card is logged for that
card and told to its session.
