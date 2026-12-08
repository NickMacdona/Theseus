[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# The board, workstreams and repos

This page shows how a card is made from what is stored for it, how the board lays cards out and saves what the user
changes, and how a card learns about its repos, branches, pull requests, worktrees and CI runs. Each use of the board
is drawn as its own event trace, naming the classes and calls that carry it out.

## Contents

- [Where it sits in the layers](#where-it-sits-in-the-layers)
- [Scenarios](#scenarios)
- [The object model](#the-object-model): [a card and its two stored halves](#a-card-and-its-two-stored-halves),
  [stores and ports](#stores-and-ports), [the grid](#the-grid), [search and tags](#search-and-tags),
  [colours](#colours), [repos and pull requests](#repos-and-pull-requests), [CI status](#ci-status),
  [worktrees](#worktrees), [snapshots](#snapshots)
- [States](#states)
- [Scenario traces](#scenario-traces)

## Where it sits in the layers

```mermaid
flowchart TB
    subgraph App["Theseus.App"]
        Comp["Composition<br/>BoardModule, WorkstreamsModule, FrameModule"]
        VMs["ViewModels (today; target: Theseus.ViewModels)<br/>BoardViewModel, BoardRowViewModel, ColumnViewModel,<br/>WorkstreamCardViewModel, BoardSearchViewModel, BoardTags,<br/>CiStatusViewModel, SnapshotsViewModel, BoardWorkstreamControl,<br/>ShellViewModel.Board / .Workstreams / .Worktrees"]
        Disp["Services<br/>DispatchedWorkstreamControl"]
    end
    subgraph Model["Theseus.Model"]
        Domain["Domain (today; target: Workstreams, Board)<br/>Workstream, SessionPlan, WorkstreamSidecar, CardDocument,<br/>WorkstreamAssembler, BoardAxis, BoardView, LaneInsertion,<br/>BoardSnapshot, BoardSnapshotSource, IWorkItemBook"]
        Abs["Abstractions (today; target: Workstreams, Board)<br/>IBoardRepository, ISessionPlanFiles"]
        Board["Board<br/>search, tags, colours"]
        WS["Workstreams<br/>CardKey, JiraKey"]
        Repos["Repos, Worktrees, CiStatus (today; target: Repos)<br/>CardRepos, PullRequestResolver, WorktreePreparer,<br/>GitProcess, GitHubStatusBook, GitHubStatusClient"]
        Pers["Persistence (today; target: Infrastructure)<br/>PlanStore, BoardStore, WorkItemBook,<br/>JsonDocumentStore, GuardedFile, MigrationRunner, DataSnapshots"]
        Mcp["Mcp (today; target: Theseus.Server)<br/>McpHandler: workstreams, record_work_item,<br/>start/stop/pause/resume_workstream"]
        Settings["Settings<br/>TheseusSettings: lanes, areas, folds, colours"]
    end
    subgraph Infra["Theseus.Infrastructure"]
        Mig["Persistence/Migrations<br/>BoardMigrations, BoardTidy"]
    end
    Comp --> VMs
    Comp --> Mig
    VMs --> Domain
    VMs --> Board
    VMs --> Repos
    VMs --> Abs
    Disp --> VMs
    Mcp --> Domain
    Mcp -.->|IWorkstreamControl| Disp
    Pers -.->|implements| Abs
    Mig --> Abs
    Domain --> Settings
```

The board is the Board and Workstreams features, with the Repos feature beside them. [Architecture](../architecture.md)
puts a card's own facts in Workstreams and its arrangement in Board. Not all of the code sits there. The card
record and its stored shapes are in `Model/Domain`, not `Model/Workstreams`. The two store ports are in
`Model/Abstractions`. The stores themselves (`PlanStore`, `BoardStore`, `WorkItemBook`) are in `Model/Persistence`, not
in Infrastructure. The board's screens are in `App/ViewModels`, not the ViewModels project. Repos is split across
`Model/Repos` (branches, pull request numbers), `Model/Worktrees` (git, worktrees) and `Model/CiStatus` (GitHub), and
`GitProcess` and `GitHubStatusClient`, both adapters, sit in the Model. The MCP tools that read and change cards are in
`Model/Mcp`, and the Server project has no code. Only the board's migrations sit where the target puts them, in
`Infrastructure/Persistence/Migrations`.

## Scenarios

| # | Scenario | Kind |
|---|---|---|
| S1 | [The board is read](#s1-the-board-is-read) | main |
| S2 | [A plan file cannot be read](#s2-a-plan-file-cannot-be-read) | unhappy |
| S3 | [The board's file cannot be read at start-up](#s3-the-boards-file-cannot-be-read-at-start-up) | unhappy |
| S4 | [The user creates a card](#s4-the-user-creates-a-card) | main |
| S5 | [The user drags a card to another cell](#s5-the-user-drags-a-card-to-another-cell) | main |
| S6 | [A drop on a worked-out axis is refused](#s6-a-drop-on-a-worked-out-axis-is-refused) | unhappy |
| S7 | [The user pauses and resumes a card](#s7-the-user-pauses-and-resumes-a-card) | main |
| S8 | [A session pauses another card](#s8-a-session-pauses-another-card) | main |
| S9 | [A session's resume is refused](#s9-a-sessions-resume-is-refused) | unhappy |
| S10 | [A breaker trips and the user resets it](#s10-a-breaker-trips-and-the-user-resets-it) | unhappy, then recovery |
| S11 | [The user archives a card](#s11-the-user-archives-a-card) | main |
| S12 | [The user deletes a card](#s12-the-user-deletes-a-card) | main |
| S13 | [The user searches the board](#s13-the-user-searches-the-board) | main |
| S14 | [The user tags cards and renames a tag](#s14-the-user-tags-cards-and-renames-a-tag) | main |
| S15 | [A session records a pull request](#s15-a-session-records-a-pull-request) | main |
| S16 | [CI status is read from GitHub](#s16-ci-status-is-read-from-github) | main |
| S17 | [GitHub limits the calls](#s17-github-limits-the-calls) | unhappy |
| S18 | [Worktrees are made before a project card starts](#s18-worktrees-are-made-before-a-project-card-starts) | main |
| S19 | [A start is refused because a worktree cannot be made](#s19-a-start-is-refused-because-a-worktree-cannot-be-made) | unhappy |
| S20 | [Theseus restarts and migrates the data folder](#s20-theseus-restarts-and-migrates-the-data-folder) | restart |
| S21 | [The board is published for the tool server](#s21-the-board-is-published-for-the-tool-server) | main |
| S22 | [The user restores a data folder snapshot](#s22-the-user-restores-a-data-folder-snapshot) | restart |

## The object model

### A card and its two stored halves

```mermaid
classDiagram
    class Workstream {
        <<record>>
        +string Key
        +string Title
        +string ColorHex
        +bool ColorIsManual
        +string WorkingDirectory
        +IReadOnlyList~string~ AddDirectories
        +string Prompt
        +int BoardOrder
        +string Column
        +string Area
        +bool IsBlocked
        +bool IsArchived
        +bool ReopenTomorrow
        +string LastSessionId
        +IReadOnlyList~string~ JiraKeys
        +IReadOnlyList~string~ Tags
        +WorkstreamRole Role
        +RunMode RunMode
        +string Project
        +string Slug
        +bool IsPaused
        +Pause() Workstream
        +Pause(by, reason) Workstream
        +Resume() Workstream
        +TripBreaker(trip, pauser) Workstream
        +ResetBreaker(pauser, now) Workstream
        +MoveTo(stage, area) Workstream
        +Archive() Workstream
        +Unarchive() Workstream
    }
    class CardHold {
        <<record>>
        +string By
        +string Reason
        +DateTimeOffset SinceUtc
        +ByOwner$ CardHold
    }
    class BreakerTrip {
        <<record>>
        +BreakerKind Kind
        +string Detail
        +DateTimeOffset TrippedUtc
        +PausedBy$ = "Theseus"
    }
    class WorkstreamRole {
        <<enumeration>>
        None
        Verifier
        ScenarioWriter
        ProjectUpdater
        Reviewer
        Tester
    }
    class RunMode {
        <<enumeration>>
        Tab
        Headless
    }
    class SessionPlan {
        <<record>>
        +int Order
        +string Title
        +string Color
        +string Cwd
        +IReadOnlyList~string~ AddDirs
        +string ResumeSessionId
        +string WrittenAt
        +string Prompt
        +IReadOnlyList~string~ JiraKeys
    }
    class WorkstreamSidecar {
        <<record>>
        +string Key
        +string Column
        +string Area
        +int Order
        +bool IsBlocked
        +bool IsArchived
        +bool IsPaused
        +string PausedBy
        +IReadOnlyList~string~ Tags
        +WorkstreamRole Role
        +BreakerTrip Breaker
    }
    class CardDocument {
        +Read(key, plan, sidecar) Workstream
        +Write(card, column, jiraKeys, stored, now) WorkstreamSidecar
    }
    class WorkstreamAssembler {
        <<static>>
        +Assemble(plans, sidecars)$ IReadOnlyList~Workstream~
    }
    Workstream --> "0..1" CardHold : Hold
    Workstream --> "0..1" BreakerTrip : Breaker
    Workstream --> WorkstreamRole
    Workstream --> "0..1" RunMode
    WorkstreamSidecar --> "0..1" BreakerTrip
    CardDocument ..> SessionPlan : reads
    CardDocument ..> WorkstreamSidecar : reads and writes
    CardDocument ..> Workstream : makes
    WorkstreamAssembler ..> CardDocument : one Read per plan
```

A card is one `Workstream` record. It is immutable: each change, a pause, a move, an archive, returns a new record that
the board then saves. A pause is a `CardHold` saying who paused it and why; the user's own pause has no name
(`CardHold.ByOwner`). A tripped breaker stays on the card until the user resets it. `Project` and `Slug` are never
stored: they are filled in each time the projects are read.

Each card is stored in two halves, because two parties write it. The plan file, `sessions\<key>.json`, is the session's
own: its title, colour, folders, prompt and the Jira keys it recorded. The board's entry in `board.json`, a
`WorkstreamSidecar`, holds what only the board knows: stage, area, order, flags, pause, tags, role, run mode and breaker.
`CardDocument` is the one mapping between the two, and the plan wins on the fields it owns, because a session that has
just written its plan knows more about the work than the board does. The board never writes order or tags into a plan,
because sessions rewrite their plans.

### Stores and ports

```mermaid
classDiagram
    class ISessionPlanFiles {
        <<interface>>
        +Keys() IReadOnlyList~string~
        +PathFor(key) string
        +TryRead(key) SessionPlan
        +Write(key, plan)
        +Delete(key)
        +NextOrder() int
    }
    class IBoardRepository {
        <<interface>>
        +Read() IReadOnlyList~WorkstreamSidecar~
        +Write(sidecars)
    }
    class IWorkItemBook {
        <<interface>>
        +Changed event
        +For(workstream) IReadOnlyList~WorkItem~
        +TitleOf(kind, id) string
        +Record(item) string
    }
    class PlanStore {
        +PlanStore(directory)
    }
    class BoardStore {
        +BoardStore(path, health)
    }
    class WorkItemBook {
        +WorkItemBook(path, health)
    }
    class JsonDocumentStore~T~ {
        +Durability Durability
        +bool IsUnreadable
        +Load() T
        +Save(document) bool
        +Flush()
    }
    class GuardedFile {
        +StoreFailureMode Mode
        +bool IsUnreadable
        +bool RefusesWrites
        +Open(parse) T
        +Write(contents) bool
        +RestoreBackup() string
    }
    class StoreFailureMode {
        <<enumeration>>
        ReadOnly
        Defaults
        FailClosed
    }
    class StoreHealth {
        +Report(problem)
        +Clear(file, kind)
    }
    class WorkItem {
        <<record>>
        +string Workstream
        +WorkItemKind Kind
        +string Id
        +string Title
        +string Url
    }
    class CardEventLog {
        +Append(cardEvent)
        +For(cardKey) IReadOnlyList~CardEvent~
    }
    PlanStore ..|> ISessionPlanFiles
    BoardStore ..|> IBoardRepository
    WorkItemBook ..|> IWorkItemBook
    BoardStore *-- JsonDocumentStore~T~ : board.json
    WorkItemBook *-- JsonDocumentStore~T~ : work-items.json
    JsonDocumentStore~T~ *-- GuardedFile
    GuardedFile --> StoreFailureMode
    GuardedFile --> StoreHealth : reports problems
    IWorkItemBook --> "*" WorkItem
```

The board reaches its files only through the two ports, `ISessionPlanFiles` and `IBoardRepository`, so a test can hand
it memory instead. `PlanStore` reads one JSON file per card from the plan folder; `BoardStore` keeps every card's entry
in one `board.json`. Both, and `WorkItemBook`, write whole files through `AtomicFile`, so a crash leaves the old file or
the new one, never half of each. The board's file opens `ReadOnly`: if it is there but cannot be read, the board opens
empty and refuses every save, so it never overwrites the cards it could not read ([S3](#s3-the-boards-file-cannot-be-read-at-start-up)).
`CardEventLog` is the card's History, appended to on each pause, resume, start and breaker.

### The grid

```mermaid
classDiagram
    class BoardViewModel {
        +ObservableCollection~string~ Stages
        +ObservableCollection~string~ Areas
        +ObservableCollection~BoardRowViewModel~ Rows
        +ObservableCollection~StageHeaderViewModel~ StageHeaders
        +BoardColumnsBy ColumnsBy
        +BoardRowsBy RowsBy
        +bool CanMoveColumns
        +bool CanMoveRows
        +BoardSearchViewModel Search
        +BoardTags Tags
        +Reading() Func~Action~
        +ReadPlans() PlanReading
        +Apply(reading)
        +Regroup()
        +Move(key, destination, area, index) string
        +Place(key, stage, area)
        +Persist(card)
        +Save(workstream)
        +SetArchived(card, archived)
        +Remove(card)
        +Card(key) WorkstreamCardViewModel
    }
    class BoardRowViewModel {
        +string Area
        +ObservableCollection~ColumnViewModel~ Cells
        +bool IsCollapsed
        +double Height
    }
    class ColumnViewModel {
        +string Column
        +string Area
        +ObservableCollection~WorkstreamCardViewModel~ Cards
        +ObservableCollection~ProjectCardViewModel~ Projects
        +bool IsCollapsed
        +double Weight
    }
    class StageHeaderViewModel {
        +string Stage
        +bool IsCollapsed
        +double Weight
    }
    class IBoardCard {
        <<interface>>
        +string Title
        +bool IsSelected
        +bool IsLive
        +string DragPayload
    }
    class WorkstreamCardViewModel {
        +Workstream Workstream
        +SessionLifecycle Lifecycle
        +bool IsLive
        +IReadOnlyList~CardRepo~ Repos
        +IReadOnlyList~PullRequestLink~ PullRequests
        +string Branch
        +string Clash
        +SetStatus(status)
    }
    class ProjectCardViewModel
    class PlanReading {
        <<record>>
        +Plans
        +int Unreadable
    }
    class BoardAxis {
        +Stages$ BoardAxis
        +Areas$ BoardAxis
        +Resolve(stored, names) string
        +Same(name, other) bool
    }
    class BoardView {
        <<static>>
        +StateColumns$
        +StateColumn(lifecycle, isInLastStage)$ string
    }
    class LaneInsertion {
        <<static>>
        +At(chosen, cameFrom, remaining)$ int
    }
    class BoardColumnsBy {
        <<enumeration>>
        Stage
        SessionState
    }
    class BoardRowsBy {
        <<enumeration>>
        Area
        Project
        Chain
        None
    }
    BoardViewModel *-- "*" BoardRowViewModel
    BoardViewModel *-- "*" StageHeaderViewModel
    BoardRowViewModel *-- "*" ColumnViewModel : cells
    ColumnViewModel o-- "*" WorkstreamCardViewModel
    ColumnViewModel o-- "*" ProjectCardViewModel
    WorkstreamCardViewModel ..|> IBoardCard
    ProjectCardViewModel ..|> IBoardCard
    BoardViewModel ..> PlanReading
    BoardViewModel ..> BoardAxis
    BoardViewModel ..> BoardView
    BoardViewModel ..> LaneInsertion
    BoardViewModel --> BoardColumnsBy
    BoardViewModel --> BoardRowsBy
```

The board is a grid of cells. Columns are the user's stages, or the session states `BoardView` names (Needs you,
Working, Idle, Not running, Done). Rows are areas, projects, chains, or a single row. Each cell is a `ColumnViewModel`
holding workstream cards and project cards, both seen by selection and drag through `IBoardCard`. Only stage columns and
area rows are stored facts of a card; the other views are worked out from sessions, projects or links, so they cannot be
changed by a drop ([S6](#s6-a-drop-on-a-worked-out-axis-is-refused)). The stage and area names, folds, column widths and
row heights are kept in `TheseusSettings`, not on the cards. `BoardAxis` maps a stored stage or area that the settings
no longer list to a known one, so a renamed lane never loses a card.

### Search and tags

```mermaid
classDiagram
    class BoardSearchViewModel {
        +string Text
        +SearchQuery Query
        +ObservableCollection~string~ TickedTags
        +TagMatch Match
        +CardFilter Filter
        +ObservableCollection~string~ History
        +Remember()
        +FilterByTag(tag)
        +Clear()
    }
    class SearchQuery {
        <<record>>
        +string Text
        +IReadOnlyList~string~ Words
        +IReadOnlyList~string~ Tags
        +Parse(text)$ SearchQuery
    }
    class CardFilter {
        <<record>>
        +SearchQuery Query
        +IReadOnlyList~string~ TickedTags
        +TagMatch Match
        +bool IsOn
        +Admits(card) bool
        +Describe(matching, total) string
    }
    class SearchableCard {
        <<record>>
        +Key
        +Title
        +Project
        +Area
        +JiraKeys
        +Tags
        +Branches
        +Repos
    }
    class CardSearch {
        <<static>>
        +Matches(words, card)$ bool
        +Highlights(text, words)$
    }
    class SearchHistory {
        +Capacity = 8
        +Add(text) bool
    }
    class TagMatch {
        <<enumeration>>
        Any
        All
    }
    class BoardTags {
        +InUse() IReadOnlyList~TagCount~
        +ColourOf(tag) string
        +EnsureColours(tags)
        +Set(items, tag, on)
        +Rename(from, to) int
        +Delete(tag) int
    }
    class TagNames {
        <<static>>
        +Normalise(typed)$ string
        +WhyNot(typed)$ string
    }
    class TagLists {
        <<static>>
        +With(tags, tag)$
        +Without(tags, tag)$
        +Renamed(tags, from, to)$
    }
    class TagPalette {
        <<static>>
        +Next(used)$ string
    }
    BoardSearchViewModel ..> SearchQuery : Parse
    BoardSearchViewModel ..> CardFilter : Filter
    BoardSearchViewModel ..> SearchHistory
    CardFilter --> SearchQuery
    CardFilter --> TagMatch
    CardFilter ..> SearchableCard : Admits
    CardFilter ..> CardSearch
    BoardTags ..> TagNames
    BoardTags ..> TagLists
    BoardTags ..> TagPalette
```

Search text is parsed into words and `#tags`. A card matches when every word is found in one of its fields, and the
fields include its branches and repo names, so a card can be found by the code it works on. Ticked tags filter by any
or all. Everything except the two screen classes is in `Model/Board`, so the same filter could answer an MCP call. Tags
belong to the user: they are kept in each card's board entry, cleaned by `TagNames`, and renamed or deleted across every
card by `BoardTags`. A project card's tags and every tag's colour are kept in the settings.

### Colours

```mermaid
flowchart TD
    start(["A card is created"]) --> state["NewWorkstreamViewModel builds ColourAllocationState<br/>colours in use from every plan file, freed list empty"]
    state --> alloc["TabColourAllocator.Allocate"]
    alloc --> any{"Any colour in use?"}
    any -- no --> first["First TabColourPalette colour"]
    any -- yes --> free{"A palette colour not in use?"}
    free -- yes --> far["The free colour farthest from those in use, in OkLab"]
    free -- no --> freed{"A recently freed palette colour?"}
    freed -- yes --> oldest["The one freed longest ago"]
    freed -- no --> least["The least used colour"]
    first --> plan["Written into the plan file's Color"]
    far --> plan
    oldest --> plan
    least --> plan
    plan --> done(["ColorIsManual stays true: never re-derived"])
```

This is an activity diagram of `TabColourAllocator`, the only `ITabColourAllocator`. The callers pass an empty list of
freed colours, so the freed-colour branch is never reached today. A colour the user picks is written to the plan and kept.
Tags use `TagPalette.Next`, and projects `ProjectColours.Assign`; both keep their colours in the settings.

### Repos and pull requests

```mermaid
classDiagram
    class CardRepoReading {
        <<record>>
        +IReadOnlyList~CardRepo~ Repos
        +IReadOnlyList~PullRequestLink~ PullRequests
        +BranchLine Branch
        +IReadOnlyList~CardStatusRepo~ StatusRepos
        +ShowOn(card)
    }
    class CardRepos {
        <<static>>
        +Find(addDirectories)$
        +Read(addDirectories)$ IReadOnlyList~CardRepo~
    }
    class CardRepo {
        <<record>>
        +string Path
        +string Name
        +string Branch
        +string ClonePath
    }
    class GitBranchReader {
        <<static>>
        +Read(directory)$ string
    }
    class BranchLines {
        <<static>>
        +For(workingDirectory, repos)$ BranchLine
    }
    class PullRequestResolver {
        +Resolve(workstream, repos) IReadOnlyList~PullRequestLink~
    }
    class PullRequestExtractor {
        <<static>>
        +Extract(text)$ IReadOnlyList~int~
    }
    class IGitRemoteReader {
        <<interface>>
        +ReadOriginUrl(directory) string
    }
    class GitRemoteReader
    class PullRequestSite {
        <<static>>
        +Url(remoteUrl, number)$ string
    }
    class PullRequestLink {
        <<record>>
        +int Number
        +string Url
    }
    CardRepoReading ..> CardRepos
    CardRepoReading ..> PullRequestResolver
    CardRepoReading ..> BranchLines
    CardRepos ..> GitBranchReader
    CardRepos --> "*" CardRepo
    PullRequestResolver --> IGitRemoteReader
    PullRequestResolver ..> PullRequestExtractor
    PullRequestResolver ..> PullRequestSite
    PullRequestResolver --> "*" PullRequestLink
    GitRemoteReader ..|> IGitRemoteReader
```

A card's repos are the git repositories among its extra folders. `GitBranchReader` reads each one's branch from its
`HEAD` file without running git, and `BranchLines` makes the one branch line the card shows, marked when the repos
differ. `PullRequestResolver` turns numbers from the prompt into links through the repo's `origin` remote. The work items
sessions record (`IWorkItemBook`) add pull requests and titles beside them. `CardRepoReading` does all of a card's reading
off the window's thread, and `ShowOn` copies the result onto the card's view model ([S15](#s15-a-session-records-a-pull-request)).

### CI status

```mermaid
classDiagram
    class CiStatusViewModel {
        +string Text
        +bool IsCaution
        +Changed event
        +SetRepositories(repos)
        +StatusFor(repos) CardStatus
        +PollAsync(refresh) Task
    }
    class GitHubStatusBook {
        +MinimumInterval$ = 5 min
        +PollingCallsPerHour = 48
        +CallsPerRead = 2
        +Reserve = 12
        +GitHubBudget Budget
        +Due(repos, now, refresh) IReadOnlyList~GitHubRepoRef~
        +Record(repo, read, now)
        +Reading(repo) RepoReading
        +LimitedUntil(now) DateTimeOffset
    }
    class IGitHubStatusClient {
        <<interface>>
        +ReadAsync(repo, cancellation) Task~GitHubRead~
    }
    class GitHubStatusClient {
        +RunsPerRead = 100
    }
    class GitHubRead {
        <<record>>
        +RepoReading Reading
        +GitHubBudget Budget
    }
    class RepoReading {
        <<record>>
        +RepoReadingKind Kind
        +DateTimeOffset At
        +PullRequests
        +Runs
    }
    class RepoReadingKind {
        <<enumeration>>
        Read
        Limited
        NotShown
        Failed
    }
    class GitHubRepoRef {
        <<record>>
        +string Owner
        +string Name
        +FromRemote(remoteUrl)$ GitHubRepoRef
    }
    class CardStatuses {
        <<static>>
        +For(repos, readingOf, limitedUntil, now, zone)$ CardStatus
    }
    class CardStatus {
        <<record>>
        +string ButtonText
        +CiState State
        +Rows
    }
    class CiState {
        <<enumeration>>
        Failed
        Running
        Ended
        Unknown
        NotRead
        NoneFound
        Passed
    }
    CiStatusViewModel *-- GitHubStatusBook
    CiStatusViewModel --> IGitHubStatusClient
    GitHubStatusClient ..|> IGitHubStatusClient
    IGitHubStatusClient ..> GitHubRead
    GitHubRead --> RepoReading
    RepoReading --> RepoReadingKind
    GitHubStatusBook --> "*" RepoReading : by repo
    CiStatusViewModel ..> CardStatuses
    CardStatuses ..> CardStatus
    CardStatus --> CiState
    CiStatusViewModel ..> GitHubRepoRef
```

CI status is read from GitHub without a token, so it has sixty calls an hour. `GitHubStatusBook` spends them: on the
one-minute timer it hands out at most one repo, no repo more often than every five minutes, at a spacing that keeps
polling to 48 calls an hour; an explicit Refresh reads everything due but never goes below a reserve of twelve calls.
`CardStatuses` words a card from the latest reading of each of its repos, worst state first. `GitHubStatusClient`, which
makes the HTTP calls, sits in `Model/CiStatus` today, though it is an adapter.

### Worktrees

```mermaid
classDiagram
    class WorktreePreparer {
        +WorktreePreparer(git, remotes)
        +Prepare(request) WorktreePreparation
    }
    class WorktreeRequest {
        <<record>>
        +string Slug
        +string Branch
        +string ReposCell
        +string ProjectText
        +string PrimaryBranch
        +string ClonesFolder
        +string WorktreesFolder
    }
    class WorktreePreparation {
        <<record>>
        +IReadOnlyList~PreparedRepo~ Repos
        +string Branch
        +string Refusal
        +bool MayStart
        +Folders
        +string Opening
        +Nothing$
        +Refused(reason, made)$
    }
    class PreparedRepo {
        <<record>>
        +string Repo
        +string ClonePath
        +string Folder
        +WorktreeKind Kind
    }
    class WorktreeKind {
        <<enumeration>>
        Made
        Adopted
        InPlace
    }
    class RowRepos {
        <<static>>
        +MakesWorktrees(branch)$ bool
        +For(reposCell, projectText, projectName)$
    }
    class CloneLocator {
        +Find(reference) CloneMatch
    }
    class IGit {
        <<interface>>
        +Run(workingDirectory, arguments) GitResult
    }
    class GitProcess
    class WorktreeClearUp {
        +Find(worktreesFolder, slug, branch, usedElsewhere) WorktreeClearUpList
        +Remove(worktree) string
    }
    class RemovableWorktree {
        <<record>>
        +string Folder
        +string Repo
        +string ClonePath
        +string Branch
    }
    WorktreePreparer ..> WorktreeRequest
    WorktreePreparer ..> RowRepos
    WorktreePreparer ..> CloneLocator
    WorktreePreparer --> IGit
    WorktreePreparer ..> WorktreePreparation
    WorktreePreparation *-- "*" PreparedRepo
    PreparedRepo --> WorktreeKind
    GitProcess ..|> IGit
    WorktreeClearUp --> IGit
    WorktreeClearUp ..> RemovableWorktree
```

A card in a project gets one worktree per repo, all on its row's branch, under the worktrees folder. The project's row
names the branch and the repos; `CloneLocator` finds each repo's clone in the clones folder. Theseus never clones,
fetches or pushes here, and never deletes a branch. `GitProcess`, the one `IGit`, sits in `Model/Worktrees` today.

### Snapshots

```mermaid
classDiagram
    class BoardSnapshotReading {
        +BoardSnapshotReading(handoffs, all, writerProject, taken)
        +Read() BoardSnapshot
    }
    class BoardSnapshot {
        <<record>>
        +IReadOnlyList~BoardSnapshotCard~ Cards
        +DateTimeOffset TakenUtc
        +Empty$
        +Card(key) BoardSnapshotCard
    }
    class BoardSnapshotCard {
        <<record>>
        +Workstream Workstream
        +string Handoff
        +SessionLifecycle Lifecycle
        +bool IsLive
        +bool IsDone
    }
    class BoardSnapshotSource {
        +BoardSnapshot Current
        +Publish(snapshot)
    }
    class DataSnapshots {
        +Kept = 14
        +bool HasPendingRestore
        +TakeInTime(why) string
        +List() IReadOnlyList~DataSnapshot~
        +RequestRestore(snapshot)
        +ApplyPendingRestore() string
    }
    class SnapshotsViewModel {
        +RestoreCommand
        +Load()
    }
    BoardSnapshotReading ..> BoardSnapshot
    BoardSnapshot *-- "*" BoardSnapshotCard
    BoardSnapshotSource --> BoardSnapshot : Current
    SnapshotsViewModel --> DataSnapshots
```

Two different things are called snapshots. A `BoardSnapshot` is the board as last read, held in memory by
`BoardSnapshotSource`, so readers on other threads, the MCP tools above all, never touch the window's view models
([S21](#s21-the-board-is-published-for-the-tool-server)). `DataSnapshots` are zipped copies of the data folder's files,
taken at start-up and before an update, and one of them can be restored at the next start
([S22](#s22-the-user-restores-a-data-folder-snapshot)).

## States

### A card's hold

```mermaid
stateDiagram-v2
    [*] --> Active
    Active --> PausedByUser : Pause() from the card or the details
    Active --> PausedBySession : Pause(by, reason) through pause_workstream
    Active --> PausedByBreaker : TripBreaker(trip, "Theseus")
    PausedByUser --> Active : Resume() by the user
    PausedBySession --> Active : Resume() by the user, or resume_workstream by the pauser
    PausedByBreaker --> Active : ResetBreaker, which ends the pause it made
    PausedBySession --> PausedBySession : another card in the project takes the pause over
```

Paused is a hold on the card, not a column, so a paused card keeps its stage. Who holds it matters: a session may not
pause over the user's pause, and may resume only a pause it made, unless both cards are in one project, where any
session's pause may be taken over or cleared ([S9](#s9-a-sessions-resume-is-refused)). A breaker's pause ends only when
the breaker is reset. Blocked is a separate plain flag that the user sets; it stops starts but holds no one's name.

### A card on the board

```mermaid
stateDiagram-v2
    [*] --> OnBoard : plan file written, board entry made
    state OnBoard {
        [*] --> NotLive
        NotLive --> Live : a session starts
        Live --> NotLive : the session ends
    }
    OnBoard --> Archived : SetArchived(card, true), only while NotLive
    Archived --> OnBoard : SetArchived(card, false), or Restore(keys)
    OnBoard --> [*] : Remove(card), only while NotLive
```

Archive and delete are both refused while a session is live; the refusal is the commands' `CanExecute`, which looks at
`IsLive`. Archive is reversible and on the card itself; delete destroys the plan file, the only copy of what the
sessions were told, so it sits in the details with a confirmation. Archived cards are hidden unless the board is asked
to show them.

### Which column a card shows in

```mermaid
flowchart TD
    in(["A card is placed"]) --> by{"BoardViewModel.ColumnsBy"}
    by -- Stage --> stage["BoardAxis.Stages.Resolve(card.Column, lanes)"]
    by -- SessionState --> life{"card.Lifecycle"}
    life -- NeedsAttention --> needs["Needs you"]
    life -- "Launching or Running" --> working["Working"]
    life -- Idle --> idle["Idle"]
    life -- "NotStarted, Ended or Ghost" --> last{"In the last stage?"}
    last -- yes --> doneCol["Done"]
    last -- no --> notRunning["Not running"]
```

An activity diagram of `BoardView.StateColumn`. Stage columns come from the card's stored stage; state columns are
worked out on every placing from the session's lifecycle, which is why only the stage view accepts a drop.

## Scenario traces

### S1. The board is read

```mermaid
sequenceDiagram
    participant Trigger as SessionRegistryWatcher or a store's Changed
    participant Shell as ShellViewModel
    participant Rec as Reconciliation
    participant Board as BoardViewModel
    participant Plans as PlanStore
    participant Store as BoardStore
    participant Asm as WorkstreamAssembler
    participant Doc as CardDocument
    Trigger->>Shell: RefreshInBackground()
    Shell->>Rec: RunInBackground()
    Rec->>Board: Reading() for the "board" step
    Note over Rec,Plans: off the window's thread
    Board->>Plans: Keys(), then TryRead(key) for each
    Plans-->>Board: PlanReading(plans, unreadable)
    Note over Rec,Board: back on the window's thread
    Rec->>Board: Apply(reading)
    Board->>Store: Read()
    Store-->>Board: sidecars
    Board->>Asm: Assemble(plans, sidecars)
    loop each plan
        Asm->>Doc: Read(key, plan, sidecar)
        Doc-->>Asm: Workstream
    end
    Asm-->>Board: workstreams in BoardOrder
    Board->>Board: BoardAxis.Resolve each stage and area
    Board->>Board: update the existing WorkstreamCardViewModel, or make one
    Board->>Board: Place() into rows and cells, Evaluate() the search
    Rec->>Shell: later steps: sessions, lifecycles, projects, snapshot, Regroup, pull requests
```

A refresh is one pass of `Reconciliation` over named steps, of which the board's is the first. Each reading step reads
off the window's thread and returns the work to apply on it, so a slow disk never freezes the window. The board keeps
the card view models it already has and only replaces their `Workstream`, so ticks and folds survive a refresh and the
window's element tree is not rebuilt. Nothing watches the plan folder itself: a refresh is started by Claude Code's
session registry changing, by a run ending, by a store raising `Changed`, or by the user.

### S2. A plan file cannot be read

```mermaid
sequenceDiagram
    participant Board as BoardViewModel
    participant Plans as PlanStore
    participant Store as BoardStore
    participant Asm as WorkstreamAssembler
    Board->>Plans: Keys()
    Plans-->>Board: every key in the plan folder
    Board->>Plans: TryRead(key)
    Plans-->>Board: null, the file is half written or not JSON
    Board->>Board: count it as unreadable, leave it out of the reading
    Board->>Store: Read()
    Board->>Asm: Assemble(readable plans, sidecars)
    Note over Board,Asm: the card's board entry is kept, untouched
    Board->>Board: Status = "N workstreams · 1 plan file(s) unreadable"
```

An unreadable plan leaves its card off the board for this refresh, never as an empty card, and its board entry is not
touched, so it comes back whole once the session finishes writing the file. The status line says how many could not be
read.

### S3. The board's file cannot be read at start-up

```mermaid
sequenceDiagram
    participant Mod as BoardModule
    participant Store as BoardStore
    participant Doc as JsonDocumentStore
    participant File as GuardedFile
    participant Health as StoreHealth
    participant Board as BoardViewModel
    Mod->>Store: new BoardStore(board.json, health)
    Board->>Store: Read()
    Store->>Doc: Load()
    Doc->>File: Open(parse)
    File->>File: Read(): unreadable, empty, or does not parse
    File->>File: keep the bad file aside, IsUnreadable = true
    File->>Health: Report(problem), shown on the board
    File-->>Doc: null
    Doc-->>Store: null
    Store-->>Board: no sidecars: cards from plans only
    Board->>Store: Write(sidecars) after a user change
    Store->>Doc: Save
    Doc->>File: Write(contents)
    File-->>Doc: false, RefusesWrites in ReadOnly mode
```

The board's file opens `ReadOnly`. A file that is there but cannot be read is never taken as empty and saved over: the
board opens with every card built from its plan alone, says so on the board, and refuses every save until the file is
mended or restored from its backup. A change the user makes meanwhile shows on screen but is not kept.

### S4. The user creates a card

```mermaid
sequenceDiagram
    actor User as The user
    participant New as NewWorkstreamViewModel
    participant Col as TabColourAllocator
    participant Plans as PlanStore
    participant Shell as ShellViewModel
    participant Board as BoardViewModel
    participant Store as BoardStore
    participant Chains as ChainsViewModel
    User->>New: OpenCommand
    New->>Col: Allocate(ColourAllocationState(colours in use, none freed))
    Col-->>New: ColourHex
    User->>New: title, prompt, folder, stage, area, then CreateCommand
    New->>New: Key = WorkstreamKey.Unique(title, taken keys)
    New->>Plans: Write(key, SessionPlan(NextOrder(), title, colour, cwd, prompt))
    New->>Shell: created(NewWorkstream(key, stage, area, startNow, parent, reportTo))
    Shell->>Shell: Refresh()
    Shell->>Board: Place(key, stage, area)
    Board->>Board: card.Workstream with Column and Area resolved
    Board->>Store: Persist: Read, CardDocument.Write, Write(sidecars)
    opt a follow-on of another card
        Shell->>Chains: FollowedOn(parent, key, reportTo)
    end
    opt Start now
        Shell->>Shell: start the card's session
    end
```

A card exists once its plan file does. The composer writes the plan first, because that is the half the session reads;
the board's entry is written when the card is placed in the chosen stage and area. A proposal approved into a card takes
the same path through `NewWorkstreamViewModel.CreateFromProposal`, which is drawn on
[Links, questions and waits](links-questions-and-waits.md).

### S5. The user drags a card to another cell

```mermaid
sequenceDiagram
    actor User as The user
    participant View as Board view
    participant Board as BoardViewModel
    participant Ins as LaneInsertion
    participant Doc as CardDocument
    participant Store as BoardStore
    User->>View: drops a card on a cell at a position
    View->>Board: Move(key, destination, area, index)
    Board->>Board: CanMoveColumns and CanMoveRows for this view
    Board->>Board: remove the card from every cell
    Board->>Ins: At(chosen, cameFrom, remaining)
    Ins-->>Board: index in the target cell
    Board->>Board: Cards.Insert(index, card)
    Board->>Board: card.Workstream with new Column and Area
    Board->>Store: Read()
    Board->>Doc: Write(card, column, jiraKeys, stored, now)
    Doc-->>Board: WorkstreamSidecar
    Board->>Store: Write(sidecars)
    opt columns are stages
        loop each card in the cell whose position changed
            Board->>Board: BoardOrder = position, Persist(card)
        end
    end
```

A drop saves only the board's entry for the card. Under stage columns the cell is numbered again from one and each
changed number saved, because that order is the order cards' tabs open in when several start together. `LaneInsertion`
corrects the index for the card's own old place in the same cell. Plan files are not touched.

### S6. A drop on a worked-out axis is refused

```mermaid
sequenceDiagram
    actor User as The user
    participant View as Board view
    participant Board as BoardViewModel
    participant Shell as ShellViewModel
    User->>View: drops a card into a Working column
    View->>Board: Move(key, "Working", area, index)
    Board->>Board: CanMoveColumns is false under session-state columns
    Board->>Board: DerivedAxisNotice says the column is worked out
    Board-->>View: notice, the card is not saved
    View->>Shell: DropRefused(notice)
    Shell->>Shell: Warn(notice) in the status bar
```

Under session-state columns, or project or chain rows, the place a card shows in is worked out from other facts, so a
drop cannot change it. The drop is refused with a sentence saying why, rather than moving the card on screen and
losing the move at the next refresh. A drop that also changes an axis that can move, such as an area row, still saves
that part.

### S7. The user pauses and resumes a card

```mermaid
sequenceDiagram
    actor User as The user
    participant Card as WorkstreamCardViewModel
    participant Shell as ShellViewModel
    participant Board as BoardViewModel
    participant Store as BoardStore
    User->>Card: TogglePausedCommand
    Card->>Shell: SetFlags(card, card.Workstream.Pause())
    Shell->>Board: Persist(card)
    Board->>Board: PausedSince(now) stamps when the hold began
    Board->>Store: Write(sidecars) with IsPaused, PausedBy empty
    Shell->>Shell: Drawer.Reload(card), Refresh()
    User->>Card: TogglePausedCommand again
    Card->>Shell: SetFlags(card, card.Workstream.Resume())
    Shell->>Board: Persist(card)
    Board->>Store: Write(sidecars) with IsPaused false
```

The user's pause carries no name, so no session may lift it. Pausing does not stop a running session: it keeps the card
from being started, by the user's Start or a project's. Several selected cards are paused together through
`MarkSelectedPausedCommand`, which applies the same change to each.

### S8. A session pauses another card

```mermaid
sequenceDiagram
    participant S as Calling session
    participant H as McpHandler
    participant Snap as BoardSnapshotSource
    participant D as DispatchedWorkstreamControl
    participant C as BoardWorkstreamControl
    participant Board as BoardViewModel
    participant Log as CardEventLog
    S->>H: tools/call pause_workstream(card, reason)
    H->>Snap: Current
    H->>H: ControlWorkstream: the card must be one it may act on
    H->>D: Pause(key, caller, reason)
    D->>C: Pause on the window's thread
    C->>C: Refusal(key, Pause, caller) is null
    C->>Board: card.Workstream.Pause(caller, reason), Persist(card)
    opt the card has a live session
        C->>C: ask the session to stop
    end
    C->>Log: Append CardEvent Paused
    C-->>H: null
    H-->>S: "Paused ... its project's Start leaves it alone until you resume it."
```

A session may act on a card only if `McpHandler` finds it among the cards it may control: in a project, every other card
of that project; on the ordinary board, the cards made from its own approved proposals. The handler reads the board
from the published snapshot, off the window's thread, and only the change itself is sent to the window's thread through
`DispatchedWorkstreamControl`. The pause names the calling card, so the History and the card say who paused it.

### S9. A session's resume is refused

```mermaid
sequenceDiagram
    participant S as Calling session
    participant H as McpHandler
    participant D as DispatchedWorkstreamControl
    participant C as BoardWorkstreamControl
    participant Board as BoardViewModel
    S->>H: tools/call resume_workstream(card, instruction)
    H->>H: ControlWorkstream: the card is controllable
    H->>D: Resume(key, instruction, caller)
    D->>C: Resume on the window's thread
    C->>Board: Card(key)
    C->>C: Refusal: PausedBy is empty, so the user paused it
    C-->>H: "... is paused by the user."
    H-->>S: isError, with that sentence
    Note over C,Board: nothing is saved, the user's pause stands
```

The same rule refuses a resume of a card that another session paused, outside a project, and a start of a card that is
archived, blocked or in a project the user closed. If a resume is accepted but the start then fails, the old hold is put
back and saved, so a failed start never leaves a card looking resumed.

### S10. A breaker trips and the user resets it

```mermaid
sequenceDiagram
    participant Run as Headless runner
    participant Shell as ShellViewModel
    participant Board as BoardViewModel
    participant Log as CardEventLog
    actor User as The user
    Run->>Shell: BreakerTripped(key, trip)
    Shell->>Board: card.Workstream.TripBreaker(trip, "Theseus"), Persist(card)
    Shell->>Log: Append CardEvent BreakerTripped
    Shell->>Shell: Notice, Refresh()
    Note over Board: the card is paused by Theseus and shows the breaker
    User->>Shell: ResetBreakerCommand on the card
    Shell->>Shell: ResetBreakers([key])
    Shell->>Board: card.Workstream.ResetBreaker("Theseus", now), Persist(card)
    Shell->>Log: Append CardEvent BreakerReset
    Shell->>Shell: Notice, Refresh()
```

A breaker pauses a card whose headless runs keep failing. It is kept on the card, with the reason, until the user resets
it; the reset clears it, starts the count of runs again from now, and lifts the pause only if the breaker made it. The
headless runner and its breakers are drawn on [Sessions and runs](sessions-and-runs.md).

### S11. The user archives a card

```mermaid
sequenceDiagram
    actor User as The user
    participant Shell as ShellViewModel
    participant Board as BoardViewModel
    participant Clear as WorktreeClearUp
    participant Git as GitProcess
    User->>Shell: ArchiveCardCommand, enabled only when not IsLive
    Shell->>Board: SetArchived(card, true)
    Board->>Board: card.Workstream.Archive(), Persist(card), Refresh()
    Shell->>Shell: OfferWorktreeRemoval([card])
    Shell->>Clear: Find(worktreesFolder, slug, branch, usedElsewhere)
    Clear->>Git: worktree list, status of each
    Clear-->>Shell: clean and kept worktrees
    opt there are clean worktrees
        Shell->>User: a checklist of the clean worktrees
        User-->>Shell: the ones ticked
        loop each ticked worktree
            Shell->>Clear: Remove(worktree)
            Clear->>Git: worktree remove
        end
    end
    Shell->>Shell: Notice: archived, worktrees removed or kept
```

Archiving hides the card and keeps everything. When the card was in a project with worktrees, only clean worktrees, no
uncommitted changes and no ignored files, that no other card uses are offered for removal, and the branches are always
kept. Restoring a card is the same call with `false`.

### S12. The user deletes a card

```mermaid
sequenceDiagram
    actor User as The user
    participant Drawer as DetailDrawerViewModel
    participant Shell as ShellViewModel
    participant Board as BoardViewModel
    participant Plans as PlanStore
    participant Store as BoardStore
    participant Chains as ChainsViewModel
    User->>Drawer: DeleteCommand, enabled only when not IsLive
    Drawer->>User: WorkstreamRemoval.Consequence(key)
    User->>Drawer: ConfirmDeleteCommand
    Drawer->>Shell: delete(card)
    Shell->>Board: Remove(card)
    Board->>Plans: Delete(key)
    Board->>Store: Write(every entry but this card's)
    Shell->>Chains: Deleted(key)
    Chains->>Chains: LinkBook.RemoveAllFor(key)
    Shell->>Shell: Refresh(), Notice
```

Deleting removes both halves of the card and marks its links removed; its handover notes and its code are left where
they are. Links are marked, not erased, so the key stays taken and a new card cannot inherit an old card's history.

### S13. The user searches the board

```mermaid
sequenceDiagram
    actor User as The user
    participant Search as BoardSearchViewModel
    participant Q as SearchQuery
    participant Board as BoardViewModel
    participant F as CardFilter
    participant CS as CardSearch
    User->>Search: types in the box, or ticks a tag
    Search->>Q: Parse(text)
    Q-->>Search: words and #tags
    Search->>Board: OnSearchChanged()
    Board->>Board: Place()
    Board->>Search: Filter
    Search-->>Board: CardFilter(query, ticked tags, match)
    loop each card and project card
        Board->>F: Admits(card.Searchable)
        F->>F: AdmitsTags(tags) by Any or All
        F->>CS: Matches(words, card)
        CS-->>F: every word found in some field
    end
    Board->>Board: mark matches, count per cell, row and stage
    User->>Search: Enter
    Search->>Search: Remember() into SearchHistory, eight at most
```

A search never hides the board's structure: matching cards are marked and counted in each cell, row and stage header, and
`HideRest` is a separate choice. A project card matches when it matches itself or holds a matching card. Branch and repo
names are searched once `S15`'s reading has set them on the cards. Recent searches are kept in memory only.

### S14. The user tags cards and renames a tag

```mermaid
sequenceDiagram
    actor User as The user
    participant Tags as BoardTags
    participant Board as BoardViewModel
    participant Store as BoardStore
    participant Settings as SettingsStore
    User->>Tags: MenuFor(card), then a tag
    Tags->>Tags: Targets(card): the card, or every selected card
    loop each target
        Tags->>Board: card.Workstream with TagLists.With(tags, tag), Persist(card)
        Board->>Store: Write(sidecars)
    end
    Tags->>Tags: EnsureColours([tag]) with TagPalette.Next
    Tags->>Settings: Write(TagColours)
    Tags->>Board: Regroup()
    User->>Tags: Rename(from, to) in Options
    Tags->>Tags: Change every card and project card carrying it
    Tags->>Settings: move the colour to the new name
    Tags->>Board: Search.RetypeTag(from, to), Refresh()
```

A tag lives on each card's board entry, never in a plan file, so a session rewriting its plan cannot drop it. The names
are cleaned by `TagNames` before they are kept. Renaming or deleting a tag acts on every card at once and keeps the
search's ticked tags in step.

### S15. A session records a pull request

```mermaid
sequenceDiagram
    participant S as Session
    participant H as McpHandler
    participant W as WorkItemBook
    participant Mod as WorkstreamsModule
    participant Shell as ShellViewModel
    participant R as CardRepoReading
    participant PR as PullRequestResolver
    participant CI as CiStatusViewModel
    S->>H: tools/call record_work_item(kind pr, id, title, url)
    H->>W: Record(WorkItem(card, PullRequest, id, title, url, now))
    W->>W: refuse an empty id, or a pull request id that is not a number
    W-->>H: null
    H-->>S: "Recorded. It shows in the card's drop-down on the board."
    W-)Mod: Changed
    Mod->>Shell: SyncPullRequests() on the window's thread
    Shell->>R: new CardRepoReading(workstream, isArchived, resolver, statusRepos)
    R->>R: CardRepos.Read(AddDirectories)
    R->>PR: Resolve(workstream, repo paths)
    R->>R: BranchLines.For(workingDirectory, repos)
    Shell->>R: ShowOn(card)
    Shell->>Shell: card.SetItems(Jira rows, pull request rows)
    Shell->>CI: SetRepositories(every card's GitHub repos)
```

A session is the only party that knows which issues and pull requests it raised in the middle of its work, so it records
them. They are kept apart from the card, in `work-items.json`, and shown in the card's drop-down with their titles. The
same reading runs as the "pull requests" step of every refresh, so new repos and branches reach the card and the CI poll
without a record.

### S16. CI status is read from GitHub

```mermaid
sequenceDiagram
    participant Timer as DispatcherTimer, every minute
    participant CI as CiStatusViewModel
    participant Book as GitHubStatusBook
    participant Client as GitHubStatusClient
    participant GH as GitHub
    participant Shell as ShellViewModel
    Timer->>CI: PollAsync(refresh false)
    CI->>Book: Due(repos, now, false)
    Book-->>CI: at most one repo, read longest ago
    CI->>Client: ReadAsync(repo)
    Client->>GH: open pull requests, newest workflow runs
    GH-->>Client: lists, rate-limit headers
    Client-->>CI: GitHubRead(RepoReading Read, GitHubBudget)
    CI->>Book: Record(repo, read, now)
    CI->>CI: UpdateLine(), Changed
    CI-)Shell: Changed
    Shell->>CI: StatusFor(card.StatusRepos) for each card
    CI-->>Shell: CardStatus, worst state first
    Shell->>Shell: card.SetStatus(status)
```

The poll spreads the hour's calls over the repos the board's cards work in, one repo per tick at most. A read that
throws is recorded as `Failed` rather than escaping the timer, so a network fault never ends the app. Refresh reads
every due repo at once, but only as far as the calls left above the reserve allow.

### S17. GitHub limits the calls

```mermaid
sequenceDiagram
    participant CI as CiStatusViewModel
    participant Book as GitHubStatusBook
    participant Client as GitHubStatusClient
    participant GH as GitHub
    CI->>Book: Due(repos, now, refresh true)
    Book-->>CI: the repos the calls above the reserve can pay for
    CI->>Client: ReadAsync(first repo)
    Client->>GH: GET
    GH-->>Client: 403, limit used up, resets at a time
    Client-->>CI: RepoReading Limited, LimitResetsAt
    CI->>Book: Record(repo, read, now)
    CI->>CI: stop reading the rest of this poll
    CI->>CI: Text says until when, IsCaution
    CI->>Book: Due(repos, later, false) on the next tick
    Book->>Book: LimitedUntil(now) is set
    Book-->>CI: nothing until the limit resets
```

Once GitHub says the calls are used up, the poll stops at once and asks for nothing more until the reset time it was
given. Cards keep their last reading and say how old it is; the status bar says until when GitHub is refusing.

### S18. Worktrees are made before a project card starts

```mermaid
sequenceDiagram
    actor User as The user
    participant Shell as ShellViewModel
    participant Prep as WorktreePreparer
    participant Loc as CloneLocator
    participant Git as GitProcess
    participant Plans as PlanStore
    participant Board as BoardViewModel
    User->>Shell: Start on a card in a project
    Shell->>Shell: WorktreeRequestFor(card): its project row's branch and repos
    Shell->>Prep: Prepare(request)
    loop each repo in the row, before anything is made
        Prep->>Loc: Find(reference)
        Loc-->>Prep: the clone
        Prep->>Git: worktree list --porcelain
        Prep->>Prep: InPlace, Adopted, or to be Made
    end
    loop each repo to be made
        Prep->>Git: worktree add on the row's branch
    end
    Prep-->>Shell: WorktreePreparation(repos, branch, no refusal)
    Shell->>Plans: Write(key, plan with the new folders in AddDirs)
    Shell->>Board: card.Workstream with AddDirectories, Persist(card)
    Shell->>Shell: open the session with prepared.Opening as its first instruction
```

A card in a project gets one folder per repo, all on its row's branch. Every repo is checked before any worktree is
made, so a missing clone or a worktree on the wrong branch refuses the start with nothing made. A worktree already on the
branch is adopted, and a repo the row marks as worked in place uses the clone itself. The new folders are written into
both the plan file, which the session reads, and the card.

### S19. A start is refused because a worktree cannot be made

```mermaid
sequenceDiagram
    participant Shell as ShellViewModel
    participant Prep as WorktreePreparer
    participant Git as GitProcess
    participant Refusals as StartRefusals
    participant Wait as WaitingForYouViewModel
    Shell->>Prep: Prepare(request)
    Prep->>Git: worktree add for the second repo
    Git-->>Prep: failed, or timed out
    Prep-->>Shell: Refused(reason, the worktrees already made)
    Shell->>Shell: refusals.Add(title did not start: reason)
    Shell->>Refusals: Refused(workstream, reason)
    Refusals->>Wait: SetStartRefusals(rows)
    Note over Shell: the card does not start, the plan file is unchanged
```

The checks before any `git worktree add` refuse most problems with nothing made. A failure during the adds can leave the
worktrees made before it; they stay, and are adopted as they are on the next start. A timed-out add says the worktree may
be half made and how to remove it. The refusal is listed under "Waiting for you" with a way to start again.

### S20. Theseus restarts and migrates the data folder

```mermaid
sequenceDiagram
    participant Comp as TheseusComposition
    participant Frame as FrameModule
    participant Snaps as DataSnapshots
    participant Mod as BoardModule
    participant Run as MigrationRunner
    participant Mig as BoardMigrations
    participant Board as BoardViewModel
    Comp->>Frame: RestoreAndSnapshot()
    Frame->>Snaps: ApplyPendingRestore()
    Comp->>Mod: Migrate(services)
    Mod->>Run: Run()
    Run->>Run: SchemaVersion from schema.json
    alt the data folder is newer than this build
        Run-->>Mod: reached is above Latest
        Mod->>Mod: Warning, nothing migrated
    else migrations are due
        Run->>Mig: 1 Split(), 2 Tidy(), 3 OrderOutOfPlans()
        Run->>Run: save the new version after each one
    end
    Comp->>Frame: BuildShell(services)
    Frame->>Board: constructed over PlanStore, BoardStore, SettingsStore
    Comp->>Frame: FirstDraw(services)
    Frame->>Frame: shell.Refresh(), the board is read as in S1
    Frame->>Snaps: TakeInTime("start-up"), once the window is interactive
```

Everything a card is made of is on disk, so a restart rebuilds the board from the plan files and `board.json` exactly
as they were. Before the board is built, the data folder's numbered migrations run once each, each recorded as it
finishes, so a crash part way resumes at the next one. A data folder written by a newer build is left alone.

### S21. The board is published for the tool server

```mermaid
sequenceDiagram
    participant Rec as Reconciliation
    participant Shell as ShellViewModel
    participant Read as BoardSnapshotReading
    participant Src as BoardSnapshotSource
    participant H as McpHandler
    participant S as Session
    Rec->>Shell: the "snapshot" step, after sessions and projects are read
    Shell->>Read: new BoardSnapshotReading(handoffs, all workstreams, writerProject, now)
    Note over Rec,Read: Read() runs off the window's thread
    Read-->>Shell: BoardSnapshot(cards with lifecycle, live, handoff)
    Shell->>Src: Publish(snapshot)
    S->>H: tools/call workstreams
    H->>Src: Current
    Src-->>H: the last published BoardSnapshot
    H-->>S: the cards this session may act on, and their state
```

The tool server answers on its own threads and must never read the window's view models. After each refresh the shell
publishes an immutable `BoardSnapshot` of every card, archived ones included, and `BoardSnapshotSource` swaps it in
with one volatile write. Tools, the lock service, the links and the projects all read `Current`.

### S22. The user restores a data folder snapshot

```mermaid
sequenceDiagram
    actor User as The user
    participant VM as SnapshotsViewModel
    participant Snaps as DataSnapshots
    participant App as StartupState
    participant Frame as FrameModule
    User->>VM: chooses a snapshot, RestoreCommand
    VM->>User: confirm "Restore and restart"
    VM->>Snaps: RequestRestore(snapshot), writes the pending file
    VM->>App: Restart()
    Note over App,Frame: the next start
    Frame->>Snaps: ApplyPendingRestore(), before any store opens
    Snaps->>Snaps: delete the pending file first
    alt the zip is gone
        Snaps-->>Frame: "nothing was restored"
    else
        Snaps->>Snaps: snapshot the folder as it is, so the restore can be undone
        Snaps->>Snaps: unpack the zip over the state files
        Snaps-->>Frame: what was restored
    end
```

A restore is never done under a running Theseus, which would save over it from memory. It is recorded and applied at
the next start, before any store opens. The pending file is removed before anything changes, so a restore that fails is
not repeated at every start.
