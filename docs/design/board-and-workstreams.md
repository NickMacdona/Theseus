[How Theseus works](../how-theseus-works.md) · [Design pages](index.md)

# The board, workstreams and repos

This page shows how a card is made from what is stored for it, how the board lays cards out, and how a card learns
about its repos, branches, worktrees and CI runs.

## The code this page covers

- `src/Theseus.Model/Domain`: the `Workstream` record, its stored shapes (`SessionPlan`, `WorkstreamSidecar`),
  `CardDocument`, `WorkstreamAssembler`, and board rules (`BoardAxis`, `BoardView`, `BoardSplit`, `LaneInsertion`,
  `BoardSnapshot`).
- `src/Theseus.Model/Workstreams`: only the value types `CardKey` and `JiraKey`.
- `src/Theseus.Model/Board`: colours, tags and search.
- `src/Theseus.Model/Persistence`: `PlanStore`, `BoardStore`, `WorkItemBook`, `DataSnapshots` and the JSON store
  under them.
- `src/Theseus.Model/Abstractions`: `IBoardRepository` and `ISessionPlanFiles`.
- `src/Theseus.Model/Settings`: the board's layout choices (`BoardColumnsBy`, `BoardRowsBy`, and fields of
  `TheseusSettings` such as lanes, areas, folds, tag and project colours).
- `src/Theseus.Model/Repos`, `src/Theseus.Model/Worktrees`, `src/Theseus.Model/CiStatus`: repos, branches, pull
  requests, worktrees and CI status.
- `src/Theseus.Infrastructure/Persistence/Migrations`: `BoardMigrations` and `BoardTidy`.
- `src/Theseus.App/ViewModels`: `BoardViewModel`, `BoardRowViewModel`, `ColumnViewModel`, `WorkstreamCardViewModel`,
  `BoardSearchViewModel`, `BoardTags`, `TagsViewModel`, `SnapshotsViewModel`, `CiStatusViewModel`, and the shell's
  `ShellViewModel.Board.cs` and `ShellViewModel.Worktrees.cs`.
- `src/Theseus.App/Composition`: `BoardModule` and `WorkstreamsModule`.

These features are spread over more folders than their names suggest. The `Workstream` type and the card's stored
shapes are in `Model/Domain`, not `Model/Workstreams`. The stores are in `Model/Persistence`, not in Infrastructure.
The board's screens are in `App/ViewModels`, not in the ViewModels project. Repos are split three ways: `Model/Repos`
reads branches and pull requests, `Model/Worktrees` makes worktrees and runs git, and `Model/CiStatus` reads GitHub.
`Model/Kanban` is the All projects kanban, which belongs to Projects, and `Model/Layout` places terminal windows; neither
is part of the board.

## A card and its facts

```mermaid
classDiagram
    class Workstream {
        +string Key
        +string Title
        +string ColorHex
        +bool ColorIsManual
        +string WorkingDirectory
        +string Column
        +string Area
        +int BoardOrder
        +bool IsBlocked
        +bool IsArchived
        +bool ReopenTomorrow
        +string LastSessionId
        +JiraKeys
        +Tags
        +WorkstreamRole Role
        +string ChecksFor
        +RunMode RunMode
        +string Project
        +Pause()
        +Resume()
        +TripBreaker(trip, pauser)
        +ResetBreaker(pauser, now)
        +MoveTo(stage, area)
        +Archive()
        +Unarchive()
    }
    class CardHold {
        +string By
        +string Reason
        +SinceUtc
    }
    class BreakerTrip {
        +BreakerKind Kind
        +string Detail
        +TrippedUtc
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
    }
    Workstream --> "0..1" CardHold : Hold
    Workstream --> "0..1" BreakerTrip : Breaker
    Workstream --> WorkstreamRole
    Workstream --> "0..1" RunMode
    class SessionPlan {
        +Title
        +Color
        +Cwd
        +AddDirs
        +Prompt
        +JiraKeys
    }
    class WorkstreamSidecar {
        +Column
        +Area
        +Order
        +IsBlocked
        +IsPaused
        +Tags
        +Role
    }
    class CardDocument {
        +Read(key, plan, sidecar) Workstream
        +Write(card, column, jiraKeys, stored, now) WorkstreamSidecar
    }
    CardDocument ..> SessionPlan : reads
    CardDocument ..> WorkstreamSidecar : reads and writes
    CardDocument ..> Workstream : makes
```

A card is one `Workstream` record. It is immutable: each change, such as a pause or a move, returns a new record. A
pause is a `CardHold`, which says who paused it and why; the owner's own pause has no name. A tripped breaker is kept
on the card until the user resets it. `Project` and `Slug` are never stored: they are filled in each time the
projects are read.

Each card has two stored halves. The plan file, `sessions\<key>.json`, is the session's own: title, colour, working
directory, extra folders, prompt and the Jira keys the session recorded. The board's entry in `board.json` holds what
the plan has no room for: stage, area, order, flags, pause, tags, role, run mode and breaker. `CardDocument` is the one
mapping between the two, and the plan wins on the fields it owns. The board never writes order or tags into a plan
file, because sessions rewrite their plans. Issues and pull requests that sessions record against a card are kept
apart, in `work-items.json`, through `IWorkItemBook`.

## Reading the board

```mermaid
sequenceDiagram
    participant Shell as ShellViewModel
    participant Board as BoardViewModel
    participant Plans as PlanStore
    participant Store as BoardStore
    participant Asm as WorkstreamAssembler
    participant Doc as CardDocument
    Shell->>Board: Reading()
    Note over Board,Plans: off the window's thread
    Board->>Plans: Keys() and TryRead(key)
    Plans-->>Board: PlanReading (plans, unreadable count)
    Note over Board: back on the window's thread
    Board->>Store: Read()
    Store-->>Board: sidecars
    Board->>Asm: Assemble(plans, sidecars)
    loop each plan
        Asm->>Doc: Read(key, plan, sidecar)
        Doc-->>Asm: Workstream
    end
    Asm-->>Board: workstreams
    Board->>Board: resolve stage and area with BoardAxis
    Board->>Board: update or create WorkstreamCardViewModel
    Board->>Board: Place() into rows and cells
```

A refresh reads the plan files off the window's thread and applies them on it. The board keeps the card view models
it already has and only updates their `Workstream`, so ticks and folds survive. A stage or area name the settings no
longer list is resolved to a known one by `BoardAxis`. Before the board is first built, `BoardModule` runs the data
folder's numbered migrations: split one row of lanes into stages and areas, tidy the grid, and move card order out of
plan files into `board.json`.

## Lanes, rows and the grid

```mermaid
classDiagram
    class BoardViewModel {
        +Stages
        +Areas
        +Rows
        +BoardColumnsBy ColumnsBy
        +BoardRowsBy RowsBy
        +BoardSearchViewModel Search
        +BoardTags Tags
        +Apply(PlanReading)
        +Regroup()
        +Move(key, destination, area, index)
        +Persist(card)
    }
    class BoardRowViewModel {
        +string Area
        +Cells
        +bool IsCollapsed
        +double Height
    }
    class ColumnViewModel {
        +string Column
        +string Area
        +Cards
        +Projects
        +bool IsCollapsed
        +double Weight
    }
    class IBoardCard {
        <<interface>>
    }
    class WorkstreamCardViewModel
    class ProjectCardViewModel
    class BoardAxis {
        +Stages
        +Areas
        +Resolve(stored, names)
    }
    class BoardView {
        +StateColumn(lifecycle, isInLastStage)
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
    BoardViewModel *-- "many" BoardRowViewModel
    BoardRowViewModel *-- "many" ColumnViewModel : cells
    ColumnViewModel o-- "many" WorkstreamCardViewModel
    ColumnViewModel o-- "many" ProjectCardViewModel
    WorkstreamCardViewModel ..|> IBoardCard
    ProjectCardViewModel ..|> IBoardCard
    BoardViewModel ..> BoardAxis
    BoardViewModel ..> BoardView
    BoardViewModel --> BoardColumnsBy
    BoardViewModel --> BoardRowsBy
```

The board is a grid. Columns are either the user's stages or the session states from `BoardView` (Needs you,
Working, Idle, Not running, Done). Rows are areas, projects, chains, or one row. Each cell is a `ColumnViewModel`
holding workstream cards and project cards. Only stage columns and area rows can be changed by dragging; the other
views are worked out from other facts. The stage and area lists, folds, column widths and row heights live in the
settings.

## Moving a card and keeping its order

```mermaid
sequenceDiagram
    actor User as The user
    participant Board as BoardViewModel
    participant Ins as LaneInsertion
    participant Doc as CardDocument
    participant Store as BoardStore
    User->>Board: drop card on a cell at a position
    Board->>Board: refuse a change to a worked-out axis, with a notice
    Board->>Ins: At(chosen, cameFrom, remaining)
    Ins-->>Board: index in the cell
    Board->>Board: card.Workstream with new Column and Area
    Board->>Store: Read()
    Board->>Doc: Write(card, column, jiraKeys, stored, now)
    Doc-->>Board: WorkstreamSidecar
    Board->>Store: Write(sidecars)
    opt columns are stages
        Board->>Board: Renumber(cell) and save each changed order
    end
```

A drop puts the card in its new cell and saves only the board's entry for it. Under stage columns the cell's cards are
numbered again from one, and each changed number is saved. That order is the order the cards' tabs open in when
several start together. Plan files are not touched.

## Pausing, blocking and archiving

```mermaid
stateDiagram-v2
    [*] --> OnBoard
    state OnBoard {
        [*] --> Active
        Active --> Paused : Pause() by the user
        Active --> Paused : Pause(by, reason) by a session
        Active --> Paused : TripBreaker(trip, pauser)
        Paused --> Active : Resume()
        Paused --> Active : ResetBreaker, when the breaker paused it
    }
    OnBoard --> Archived : Archive(), only when no session is live
    Archived --> OnBoard : Unarchive()
```

Paused and blocked are flags on a card, not columns, so a card keeps its stage while it waits. Blocked is a plain flag
the user sets. A pause records who made it and since when. A tripped breaker pauses the card and stays on it until
the user resets it; the reset ends the pause only if the breaker made it. A card with a live session cannot be
archived or deleted (`WorkstreamRemoval`). Archived cards are hidden unless the board is asked to show them.

## Colours

```mermaid
flowchart TD
    new["A new card"] --> state["ColourAllocationState<br/>colours in use, recently freed"]
    state --> any{"Any colour in use?"}
    any -- no --> first["First palette colour"]
    any -- yes --> free{"A palette colour<br/>not in use?"}
    free -- yes --> far["The free colour farthest<br/>from those in use (OkLab)"]
    free -- no --> freed{"A recently freed<br/>palette colour?"}
    freed -- yes --> oldest["The one freed longest ago"]
    freed -- no --> least["The least used colour"]
    hand["The user picks a colour"] --> manual["ColorIsManual = true<br/>never re-derived"]
    tags["A new tag"] --> tagp["TagPalette.Next"] --> tset["settings: TagColours"]
    projects["Projects on the board"] --> pc["ProjectColours.Assign"] --> pset["settings: ProjectColours"]
```

A new card's tab colour comes from `TabColourAllocator`, which picks the palette colour most unlike those already in
use. The callers today pass an empty list of freed colours, so the freed-colour step does not come into play. A
colour the user picks is marked manual and kept. Tags and projects have their own palettes, and their colours are kept
in the settings.

## Tags and search

```mermaid
classDiagram
    class BoardSearchViewModel {
        +string Text
        +SearchQuery Query
        +TickedTags
        +TagMatch Match
        +CardFilter Filter
        +History
        +Clear()
    }
    class SearchHistory {
        +Capacity = 8
        +Add(text)
    }
    class SearchQuery {
        +string Text
        +Words
        +Tags
        +Parse(text)
    }
    class CardFilter {
        +SearchQuery Query
        +TickedTags
        +TagMatch Match
        +Admits(SearchableCard)
    }
    class TagMatch {
        <<enumeration>>
        Any
        All
    }
    class SearchableCard {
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
        +Matches(words, card)
        +Highlights(text, words)
    }
    class BoardTags {
        +InUse()
        +ColourOf(tag)
        +Set(items, tag, on)
        +Rename(from, to)
        +Delete(tag)
    }
    class TagNames {
        +Normalise(typed)
        +WhyNot(typed)
    }
    BoardSearchViewModel *-- SearchHistory
    BoardSearchViewModel ..> SearchQuery
    BoardSearchViewModel ..> CardFilter
    CardFilter --> SearchQuery
    CardFilter --> TagMatch
    CardFilter ..> SearchableCard
    CardFilter ..> CardSearch
    BoardTags ..> TagNames
```

Search text is parsed into words and `#tags`. A card matches when every word is found in one of its fields, which
include its branches and repo names, so a card can be found by the code it works on. Ticked tags filter by any or all.
The recent searches are kept in memory only, eight at most. Tags belong to the user: they are kept in the board's
entry for each card, cleaned by `TagNames`, and renamed or deleted across every card by `BoardTags`. Project cards'
tags are kept in the settings.

## Snapshots

```mermaid
flowchart LR
    subgraph board["Board snapshot, in memory"]
        shell["ShellViewModel"] -->|BoardSnapshotReading.Read| snap["BoardSnapshot<br/>cards, lifecycle, live, handoff"]
        snap -->|Publish| source["BoardSnapshotSource"]
        source -->|Current| readers["MCP tools, locks,<br/>links, projects"]
    end
    subgraph data["Data folder snapshots, on disk"]
        start["Start-up, once the board is up"] --> take["DataSnapshots.TakeInTime"]
        update["Before an update"] --> take
        take --> zips["snapshots\\*.zip<br/>newest 14 kept"]
        options["Options: the user picks one"] -->|RequestRestore| pending["pending restore"]
        pending -->|next start-up, before any store opens| apply["ApplyPendingRestore"]
    end
```

There are two kinds of snapshot. A `BoardSnapshot` is the board as last seen, published after each refresh, so
readers on other threads, such as the MCP server, never touch the window's view models. `DataSnapshots` are zipped
copies of the data folder's state files. A restore the user asks for is applied at the next start, before any store
opens, so a running Theseus cannot save over it.

## Repos, branches, pull requests and CI

```mermaid
classDiagram
    class CardRepos {
        +Find(addDirectories)
        +Read(addDirectories)
    }
    class CardRepo {
        +string Path
        +string Name
        +string Branch
        +string ClonePath
    }
    class GitBranchReader {
        +Read(directory)
    }
    class BranchLines {
        +For(workingDirectory, repos)
    }
    class PullRequestResolver {
        +Resolve(workstream, repos)
    }
    class IGitRemoteReader {
        <<interface>>
        +ReadOriginUrl(directory)
    }
    class PullRequestLink {
        +int Number
        +string Url
    }
    class IWorkItemBook {
        <<interface>>
        +For(workstream)
        +Record(item)
    }
    class WorkItem {
        +string Workstream
        +WorkItemKind Kind
        +string Id
        +string Title
    }
    class CiStatusViewModel {
        +SetRepositories(repos)
        +StatusFor(repos)
        +PollAsync(refresh)
    }
    class GitHubStatusBook {
        +Due(repos, now, refresh)
        +Record(repo, read, now)
    }
    class IGitHubStatusClient {
        <<interface>>
        +ReadAsync(repo)
    }
    class CardStatus {
        +string ButtonText
        +CiState State
        +Rows
    }
    CardRepos ..> GitBranchReader
    CardRepos --> "many" CardRepo
    BranchLines ..> CardRepo
    PullRequestResolver --> IGitRemoteReader
    PullRequestResolver --> "many" PullRequestLink
    IWorkItemBook --> "many" WorkItem
    CiStatusViewModel *-- GitHubStatusBook
    CiStatusViewModel --> IGitHubStatusClient
    CiStatusViewModel ..> CardStatus
```

A card's repos are the git repositories among its extra folders. Each repo's branch is read from its `HEAD` file, and
the card shows one branch line, marked when the repos differ. Pull requests come from the work items sessions record
and from numbers in the prompt, turned into links by the repo's remote. CI status is read from GitHub without a token:
a one-minute timer asks `GitHubStatusBook` which repos are due, within GitHub's call limit, and reads their open pull
requests and newest runs. A card shows the worst state of its repos. `GitHubStatusClient` makes these HTTP calls from
inside `Model/CiStatus`.

## Worktrees before a session starts

```mermaid
flowchart TD
    start["The user starts a project card"] --> req{"Card in a project,<br/>on a branch, with both<br/>folders set?"}
    req -- no --> as["Start as it is"]
    req -- yes --> check["WorktreePreparer.Prepare<br/>check every repo first"]
    check --> each{"For each repo in the row"}
    each -- worked in place --> inplace["InPlace: use the clone"]
    each -- worktree already there on the branch --> adopted["Adopted"]
    each -- none yet --> made["Made: git worktree add<br/>on the row's branch"]
    each -- clone missing or conflict --> refused["Refused: nothing made,<br/>the start is refused"]
    inplace --> ready["Add the folders to the card<br/>and its plan file"]
    adopted --> ready
    made --> ready
    ready --> open["Open the session<br/>with an opening note"]
    archive["The card is archived"] --> clear["WorktreeClearUp.Find<br/>offer clean worktrees for removal"]
```

A card in a project gets one worktree per repo, all on its row's branch, under the worktrees folder. Every repo is
checked before any worktree is made, so a refusal leaves nothing half made. Theseus never clones, fetches, pushes or
deletes a branch here. The folders made are added to the card and its plan file. When the card is archived, its clean
worktrees are offered for removal. Git runs through `IGit`, whose `GitProcess` adapter sits in `Model/Worktrees`; only
the scratch worktree adapter is in `Infrastructure/Platform/Git`.
