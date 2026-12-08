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
| `src/Theseus.Hook` | Claude Code hook that delivers stop requests. |
| `tests/Theseus.Tests` | NUnit tests for all of the above. |
| `src/Theseus.Core/Abstractions/TheseusPaths.cs` | Every on-disk location. Roots come from `THESEUS_DATA` and `THESEUS_CLAUDE_HOME`. |

## Build and test

Run from the repository root, so `global.json` resolves:

```
dotnet build Theseus.slnx
dotnet test Theseus.slnx
```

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
| Shared services | What modules may ask the registry for. A missing one fails startup, naming the type. | The marked block in `App.xaml.cs` (`registry.AddService`) | - |
| Tool | One tool on the session server. Listing, routing and the allowed-tools list follow from registering it: `registry.Add<IMcpTool>(...)`. | `src/Theseus.Core/Mcp/IMcpTool.cs` | `Core/Mcp/WhoAmITool.cs` |
| Refresh participant | A feature's share of a refresh: gather off the UI thread, return an action applied on it. `registry.Add<IRefreshParticipant>(...)`. Ask for a refresh after an action through the `IRefreshRequests` service. | `src/Theseus.Core/Refresh/` | the `Participant` class in `tests/Theseus.Tests/Refresh/RefreshPipelineTests.cs` |
| Card facet | A badge (chip) or line (row under the title) on a card, set from a participant with `surface.SetFacet(cardKey, CardFacet.Badge(...))`. Kept by card key, never on the card view model. | `src/Theseus.Core/Cards/CardFacet.cs` | `tests/Theseus.Tests/Features/CardFacetPresenterTests.cs` |
| Templates | How a facet, panel or drawer-section view model is drawn: a `DataTemplate` with a `DataType`, in a dictionary the module adds with `registry.Add<ResourceDictionary>(...)`. | beside the module | `Features/Board/BoardResources.xaml` |
| Side panel | A tab in the side area: `registry.Add(new PanelRegistration(title, order, viewModel))`. | `src/Theseus.Core/Features/PanelRegistration.cs` | `Features/Board/BoardModule.cs` |
| Drawer section | A titled section under the detail drawer's own content: `registry.Add(new DrawerSectionRegistration(title, order, viewModel))`. The card on show is `DetailDrawerViewModel.Key`. | `src/Theseus.Core/Features/DrawerSectionRegistration.cs` | `SampleModule` in `tests/Theseus.Tests/Views/ViewLoadingTests.cs` |
| Card data | A feature's own file per card (`ICardDataStore`, one section name per feature) and the shared per-card history (`ICardLog`). Both are registry services. Deleting a card deletes its folder. | `src/Theseus.Core/Cards/` | `tests/Theseus.Tests/Cards/CardDataStoreTests.cs` |
| Views | The card template, side panel and drawer. Edit these only to add a new extension point. | `src/Theseus.App/Views/` | - |

Application-level resources are declared in `src/Theseus.App/Views/ApplicationResources.xaml`, never in `App.xaml`: the test host is a plain `Application` that merges that one file, because the real application class would run its startup inside the tests.

XAML fails only at run time, so a feature that adds a view also adds a test of its own that loads it on the shared STA thread (`WpfHost.Run`), the way `tests/Theseus.Tests/Views/ViewLoadingTests.cs` does with `ShellFixture`.

## The repository is public

Nothing committed (code, comments, tests, fixtures, docs, commit messages) may contain a company or employer name, internal host names, internal repository or product names, issue-tracker keys, people's names, or machine paths such as a user profile folder. Use placeholders such as `<root>\<repo>`.

## Git

- Always `git -C <path> <command>`; never `cd` and then run git.
- Never push to a trunk branch.
- No attribution trailers (no `Co-Authored-By` or similar) in commits.
