# Theseus - notes for agents

## What this is

A Windows desktop kanban board (WPF, .NET 10) that launches and tracks Claude Code sessions, one card per workstream. This fork extends it with coordination between sessions.

The engine holds nothing specific to any issue tracker, pull-request host, company or machine. Such specifics live in a separate "pack" outside this repository, bound to the engine through a manifest.

The engine hands sessions facts and pointers (paths, states, ids of its own objects), never procedures or workflow prompts.

## Map

| Path | What |
|---|---|
| `src/Theseus.Core` | All logic, behind interfaces; no WPF. |
| `src/Theseus.App` | WPF shell: views, view models, composition root (`App.xaml.cs`). |
| `src/Theseus.Launcher` | Shim the terminal runs in each tab; starts Claude Code. |
| `src/Theseus.Hook` | The hook the board registers for each session it launches. Its `deliver` mode hands a session the messages waiting in its card's mailbox and records each session start; all of its behaviour is `HookProgram` in `Theseus.Core/Mailbox`. |
| `tests/Theseus.Tests` | NUnit tests for all of the above. |
| `src/Theseus.Core/Abstractions/TheseusPaths.cs` | Every on-disk location. Roots come from `THESEUS_DATA` and `THESEUS_CLAUDE_HOME`. |

## Build and test

Run from the repository root, so `global.json` resolves:

```
dotnet build Theseus.slnx
dotnet test Theseus.slnx
```

The live smoke runs one short turn of the real Claude Code and is never run otherwise: `dotnet test Theseus.slnx --filter TestCategory=Live`, with `THESEUS_LIVE_CLAUDE` set to the real `claude.exe` (found by the locator when unset) and, optionally, `THESEUS_LIVE_PACK` set to a pack directory.

The stand-in Claude Code the end-to-end tests drive (`tests/Theseus.StandIn`) runs hook commands through `cmd`, or through bash when `THESEUS_STANDIN_HOOK_SHELL` is the full path of a bash executable, which is how the real one runs them where it finds bash. The `Bash` category (`--filter TestCategory=Bash`) runs the delivery and guard scenarios that way and is skipped where no bash is on PATH. A hook command line must mean the same in both shells: see `Core/Launching/GuardCommandLine.cs`.

## Rules for new code

The existing code predates these rules (it uses `var` and long doc comments). Do not rewrite it wholesale; apply the rules to what you add or change.

- Explicit types, no `var`. The build enforces this in the folders listed in `.editorconfig`.
- Comments only for a load-bearing oddity, a cross-system constraint, a failure mode found the hard way, or a deliberate scope edge. Never restate the code; never record plans, state or TODOs; never cite issue or pull-request ids.
- No em dashes in code or string literals; use a plain hyphen.
- Fail loudly on missing or invalid configuration. Configuration may select between implementations at startup, and the choice is logged. No runtime fallback, no catch-log-continue on a primary path.
- Anything user-facing is async with a `CancellationToken` end to end. No synchronous I/O on the UI thread.
- Logic lives in `Theseus.Core` behind interfaces, so it is testable without a window.

## Tests

- NUnit. Names are `Member_SentenceInPascalCase`, one behaviour per test.
- For a bug, write the failing test first.
- File stores are tested against a temp folder created in `SetUp` and deleted in `TearDown` (see `tests/Theseus.Tests/Persistence/BoardStoreTests.cs`).
- Fixtures are synthetic only.

## Add files, do not edit the large shared files

`ShellViewModel.cs`, `MainWindow.xaml` and `App.xaml.cs` are shared by every stream of work. New features add their own files and register through seams; edits to those three files stay as small as the registration needs.

### Seams

A feature is a module plus the files it registers. Copy the named example; do not add a seam of your own without asking.

| Seam | What it is for | Where | Copy |
|---|---|---|---|
| Feature module | The one file a feature edits to plug in. Reads shared services with `registry.Service<T>()`, adds contributions with `registry.Add<T>(...)`. A stub per planned feature already exists and is already listed. | `src/Theseus.App/Features/<Feature>/<Feature>Module.cs`, listed in `Features/FeatureModules.cs` | `Features/Board/BoardModule.cs` |
| Shared services | What modules may ask the registry for. A missing one fails startup, naming the type. The application and the composition test both register through this one record. | `src/Theseus.App/Features/SharedServices.cs` | - |
| Tool | One tool on the session server. Listing, routing and the allowed-tools list follow from registering it: `registry.Add<IMcpTool>(...)`. | `src/Theseus.Core/Mcp/IMcpTool.cs` | `Core/Mcp/WhoAmITool.cs` |
| Refresh participant | A feature's share of a refresh: gather off the UI thread, return an action applied on it. `registry.Add<IRefreshParticipant>(...)`. Ask for a refresh after an action through the `IRefreshRequests` service. | `src/Theseus.Core/Refresh/` | the `Participant` class in `tests/Theseus.Tests/Refresh/RefreshPipelineTests.cs` |
| Card facet | A badge (chip) or line (row under the title) on a card, set from a participant with `surface.SetFacet(cardKey, CardFacet.Badge(...))`. Kept by card key, never on the card view model. | `src/Theseus.Core/Cards/CardFacet.cs` | `tests/Theseus.Tests/Features/CardFacetPresenterTests.cs` |
| Templates | How a facet, panel or drawer-section view model is drawn: a `DataTemplate` with a `DataType`, in a dictionary the module adds with `registry.Add<ResourceDictionary>(...)`. | beside the module | `Features/Board/BoardResources.xaml` |
| Side panel | A tab in the side area: `registry.Add(new PanelRegistration(title, order, viewModel))`. For a title that changes (a count), pass a `ChangingTitle` you keep in place of the text and set its `Text` on the UI thread. | `src/Theseus.Core/Features/PanelRegistration.cs` | `Features/Board/BoardModule.cs` |
| Drawer section | A titled section under the detail drawer's own content: `registry.Add(new DrawerSectionRegistration(title, order, viewModel))`. The card on show is `DetailDrawerViewModel.Key`. The title may be a `ChangingTitle`, as for a side panel. | `src/Theseus.Core/Features/DrawerSectionRegistration.cs` | `SampleModule` in `tests/Theseus.Tests/Views/ViewLoadingTests.cs` |
| Module stop | Whatever a module starts that outlives a refresh (a child process, a worker, a timer) is registered to be stopped: `registry.Add(ModuleStop.Of("The event sources", host))` for an `IAsyncDisposable` or `IDisposable`. At exit the application stops them in reverse registration order after the refresh pipeline has stopped, each within `ModuleStops.DefaultLimit`, and logs by name one that does not; the test fixture does the same on dispose. Never hook `Application.Exit`. | `src/Theseus.Core/Features/ModuleStop.cs` | `src/Theseus.App/Features/Liveness/LivenessModule.cs` |
| Feature settings | A feature's machine-level settings, in `features/<feature>.json` under the data folder (`IFeatureSettings`, a registry service). A feature owns exactly one settings record, named after itself; never add to `TheseusSettings`. Read it once at startup in the module's `Register`, never per refresh. A missing file means defaults; an unknown property is an error. | `src/Theseus.Core/Features/IFeatureSettings.cs` | `tests/Theseus.Tests/Features/FeatureSettingsTests.cs` |
| Card data | A feature's own file per card (`ICardDataStore`, one section name per feature) and the shared per-card history (`ICardLog`). Both are registry services. Deleting a card deletes its folder, so nothing done because a card was deleted is written to that card's log: say it in a board notice and the application log. A feature that holds something for a card outside its folder gives it up on `BoardViewModel.CardRemoved` (the locks feature releases the card's locks there, `ILocks.CardRemovedAsync`). | `src/Theseus.Core/Cards/` | `tests/Theseus.Tests/Cards/CardDataStoreTests.cs` |
| Card creation | The one way a card comes into being. `ICardMaker.Make(NewCard)` writes its plan file under a key of its own; `registry.Service<ICardCreator>().CreateAsync(card, stage, area, token)` does that off the UI thread and places the card through `ShellViewModel.PlaceNew`, as the new-card form does. Never write a plan file for a new card yourself. | `src/Theseus.Core/Cards/CardMaker.cs`, `src/Theseus.App/Features/CardCreator.cs` | `src/Theseus.App/Features/Lineage/BoardSplitHost.cs` |
| Inbox guest | Another feature's things that wait on the owner, shown in the Inbox panel and counted in its tab and in the card's inbox badge: `registry.Service<InboxGuests>().Add(guest)`, for modules listed after Inbox. The guest gathers off the UI thread, owns its rows and their template, and carries its own actions. | `src/Theseus.App/Features/Inbox/InboxGuests.cs` | `src/Theseus.App/Features/Proposals/ProposalInboxGuest.cs` |
| whoami facts | A feature's own facts about the calling card, added to what `whoami` answers: `registry.Service<WhoAmIFacts>().Add(source)`, for modules listed after Board. Facts and paths only. | `src/Theseus.Core/Mcp/WhoAmIFacts.cs` | `src/Theseus.Core/Proposals/ProposalWhoAmIFacts.cs` |
| Views | The card template, side panel and drawer. Edit these only to add a new extension point. | `src/Theseus.App/Views/` | - |
| Message to a session | The only way to put text in front of a session. Register the kind once, `registry.Add(new MessageKindInfo("notes.note", MessageUrgency.Normal, DeliverMidTurn: true))`; send with the `MessageKinds` and `ISessionMailbox` services: `await mailbox.EnqueueAsync(kinds.Create(cardKey, sessionId, kind, text, now, lifetime, pointer), token)`. Text is at most 1024 characters; anything longer goes in a file whose path is the pointer. `Pending` is queued, `Delivered` is handed over, and a receipt's `SeenUtc` is set once the message's `[board:<id>]` token is read back from the transcript. What left the queue another way is kept with its reason and time: `Expired` (never claimed, time passed), `Closed` (finished with after delivery) and `Withdrawn` (taken back with `Withdraw(id, now)` before any claim). A message that is neither pending nor delivered is not thereby delivered: check `Expired`. | `src/Theseus.Core/Mailbox/` | `Message_ReachesAWorkingSessionMidTurnAndIsConfirmedFromItsTranscript` in `tests/Theseus.Tests/StandIn/StandInEngineTests.cs` |
| Launch preparer | Work a card needs done before it can be launched (making a worktree, fetching), awaited off the UI thread before the launch is composed, while the card's Start action reads "Preparing...": `registry.Add<ILaunchPreparer>(...)`. Return `LaunchPreparation.Refused(reason)` to stop that card's launch with the reason shown; preparers run in registration order and the first refusal wins. Anything slow or able to fail belongs here, never in a launch contributor. | `src/Theseus.Core/Launching/ILaunchPreparer.cs` | `Core/Streams/StreamLaunchPreparer.cs` |
| Launch contributor | Adds to every launch before it is composed: an environment variable, a hook, a directory, a fact line for the opening, a wrapper. `registry.Add<ILaunchContributor>(...)`. Synchronous, on the UI thread: no I/O. The draft carries the card being launched (`draft.Workstream`) and the shipped hook executable (`draft.HookExecutablePath`); never look the card up in a refresh snapshot or work the hook path out again. The board itself sets `THESEUS_CARD`, `THESEUS_LAUNCH` and `THESEUS_DATA`; setting one of those throws. A launch the launcher could not start keeps the launcher's words on its run: `SessionRun.LaunchFailure`, read from the run log. | `src/Theseus.Core/Launching/ILaunchContributor.cs` | `Core/Launching/PackLauncherContributor.cs` |
| Transcript observer | Receives each new line of the transcripts of the board's sessions and their sub-agents: `registry.Service<ITranscriptFollower>().Subscribe(observer)`. The follower is pumped by the Delivery module on refresh. Delivery is at least once, so an observer must be idempotent: key what it records on the line's `Uuid`. An observer that throws loses those lines and is named in the notice strip. | `src/Theseus.Core/Transcripts/ITranscriptObserver.cs` | `Core/Mailbox/DeliveryConfirmation.cs` |
| Sleep log | When the machine slept, a registry service every module can read whatever its place in the list: `registry.Service<ISleepLog>()`. `OverlappingAsync` gives the sleeps in a range, `AwakeBetweenAsync` a span less its sleep. The Liveness module is the one writer; never read `power/sleep.jsonl` yourself. | `src/Theseus.Core/Liveness/ISleepLog.cs` | `src/Theseus.Core/AgentTime/AgentTimeService.cs` |
| Pack binding | The outcome of loading the configured pack, a registry service: `registry.Service<PackBinding>()` is `None`, `Loaded` (with its manifest) or `Invalid`. An invalid pack blocks every launch and lists its errors; a module treats `None` as "inert", never `Invalid`. | `src/Theseus.Core/Pack/PackBinding.cs` | `src/Theseus.App/Services/PackReport.cs` |
| Watch list | Which card watches which pull requests, a registry service for modules listed after Events, present with or without a pack: `registry.Service<ICardWatchList>()`. `Cards` and `Find` answer from memory. A refresh participant that reads it first awaits `RefreshAsync(snapshot.Cards, token)`; the first caller for a snapshot rebuilds it and the rest wait. `WatchAsync` / `UnwatchAsync` add and remove a watch for a card as a session's `watch_pull_request` does (`block_on` a pull request uses them). Never rebuild the list from card data yourself. The `CardWatchStore` behind it is a service too. | `src/Theseus.Core/Events/CardWatchList.cs` | `src/Theseus.App/Features/Links/LinksParticipant.cs` |
| Pack stages | Which lanes are pack stages, a registry service for modules listed after Pack: `registry.Service<IPackStages>().StageFor(laneName)` gives the stage's `HoldsLocks` and `Facts` (paths resolved against the pack root), or null. Lanes match stage names loosely. Empty with no pack. | `src/Theseus.Core/Pack/IPackStages.cs` | `src/Theseus.App/Features/Pack/PackModule.cs` |

Costs: the board's hook is a .NET process, and starting one takes about 60 to 80 ms (measured over 100 runs of the published hook with an empty mailbox; its own work is under 10 ms of that). It runs after every tool call so that a message can arrive mid-turn. `PerLaunchSettings.DeliverMidTurn` is the one switch that turns that registration off.

Application-level resources are declared in `src/Theseus.App/Views/ApplicationResources.xaml`, never in `App.xaml`: the test host is a plain `Application` that merges that one file, because the real application class would run its startup inside the tests.

XAML fails only at run time, so a feature that adds a view also adds a test of its own that loads it on the shared STA thread (`WpfHost.Run`), the way `tests/Theseus.Tests/Views/ViewLoadingTests.cs` does with `ShellFixture`.

## The repository is public

Nothing committed (code, comments, tests, fixtures, docs, commit messages) may contain a company or employer name, internal host names, internal repository or product names, issue-tracker keys, people's names, or machine paths such as a user profile folder. Use placeholders such as `<root>\<repo>`.

## Git

- Always `git -C <path> <command>`; never `cd` and then run git.
- Never push to a trunk branch.
- No attribution trailers (no `Co-Authored-By` or similar) in commits.
