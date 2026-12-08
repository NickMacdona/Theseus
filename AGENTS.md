# AGENTS.md

The instructions for any coding agent working in this repository, whatever its vendor. `CLAUDE.md` points
here. Keep this file a map: short, current, and specific to this repo.

## What Theseus is

A Windows desktop app that runs Claude Code sessions ("workstreams") and shows them on one board. It launches them
into Windows Terminal tabs or headless, resumes them, stops them with a handover, measures their time, links them into
chains, runs projects through the method's pipelines and gates, gives cards duties on a cadence, holds the machine's
shared locks, and installs the guards. The method kit it runs is in [`method/`](method/README.md).

[`docs/how-theseus-works.md`](docs/how-theseus-works.md) is the overview: the pieces, what Theseus does and what the
agents do, and how a project turns an objective into working software. Read it first.
[`docs/architecture.md`](docs/architecture.md) is the rule for where each piece of code belongs, and
[`docs/design/`](docs/design/index.md) has a page per area.

## Where things live

[`docs/architecture.md`](docs/architecture.md) sets out the layers and features, and `tests/Theseus.Architecture.Tests`
enforces them. Much of the code is not where that page puts it. This table says where things are.

| Path | What it is | Rule |
|---|---|---|
| `src/Theseus.Model` | The object model and most behaviour: workstreams, sessions, launching, stopping, links, proposals, questions, projects, locks and the lock HTTP calls, the MCP tools (`Model/Mcp`), duties, guards, time, updates, settings, and most stores. Targets `net11.0`, with no WPF | Logic goes here, so it can be tested without a window. No new I/O: banned calls are refused by the analyzer, and the files that still make one may only leave the list. Each file in the data folder has one store: `DataFiles` refuses a second |
| `src/Theseus.ViewModels` | The command types (`Primitives`) and the dispatcher port (`Ports`) | Where view models belong: what each screen shows, with no WPF. The view models themselves are in `App/ViewModels` |
| `src/Theseus.App` | The WPF desk: windows and XAML, the view models and their `ObservableObject` base (`App/ViewModels`, including `ShellViewModel`), desktop services (`App/Services`, including the tool server's HTTP listener), and the composition root (`App/Composition`, one module per feature) | Views bind to view models; view models call the model. Only `App/Composition` sees Infrastructure and Server |
| `src/Theseus.Infrastructure` | Adapters that implement the model's ports: the project file store, Edge diagram drawing and PDF printing, scratch git worktrees, board migrations | Stores in `Persistence/<Feature>`, one folder per external system in `Platform/<Technology>` |
| `src/Theseus.Server` | The second front end: the MCP tools and the lock routes belong here. It holds no code: they are in `Model/Mcp` and `Model/Locks` | One class per tool in `Server/Tools/<Feature>` |
| `src/Theseus.Contracts` | What the processes exchange: the exchange folder and its format | References nothing |
| `src/Theseus.Launcher` | The shim a terminal tab runs: collects its launch spec over a named pipe and starts Claude Code | Nothing in a launch spec ever reaches a command line the terminal parses |
| `src/Theseus.Hook` | The hook a launched session runs: stop requests, questions, and learning Theseus has stopped or restarted | Must work while Theseus is down |
| `tests/Theseus.<Layer>.Tests` | NUnit tests, one project per layer: Model, ViewModels, Infrastructure, Server, App (WPF, the view models in `App/ViewModels`, and the Hook and Launcher), Architecture | A test goes in its subject's layer, in the subject's feature folder. Namespaces are `Theseus.Tests.<Feature>` |
| `tests/Theseus.Tests.Support` | Helpers more than one test project uses: `SourceTree`, fixtures, fakes | No tests in it |
| `tools/locks` | `ndc-test-lock.sh`, the script that asks Theseus for a lock; the tests-lock guard; the command classes both read | Tested from `tests/Theseus.App.Tests/Locks` |
| `tools/guards`, `tools/holdout` | The trunk guard and the holdout guard, Node scripts | Embedded in the model and installed from Options; the plugin runs them too |
| `tools/automode` | The template for Claude Code's auto mode environment | Embedded in the model; the user's own hosts and domains are entered in Options, never kept here |
| `tools/diagrams` | The copy of Mermaid and the page Theseus draws diagrams with | Embedded in Infrastructure; `plugin/scripts/diagrams.js` draws with the same files |
| `docs/` | The user help, published as the GitHub Pages site; `architecture.md`, `how-theseus-works.md` and `design/` for anyone changing Theseus | Public. Nothing internal, no work artefacts |
| `method/` | The method kit, generic: pipelines, project format, coding rules, and `starter/`, the files a new project begins with | Changes to it are reviewed like code. Nothing Theseus-specific |
| `.agents/` | This repo's own method files: the reviewer rubric | |
| `.claude-plugin/`, `plugin/` | The `agentic-factory` Claude Code plugin, and the marketplace that lists it. The repo root is the plugin's root, so its hooks run `tools/guards` and `tools/holdout`, its skills read `method/`, and `plugin/scripts` holds its checks, including `diagrams.js` | Nothing copied: `PluginTests` checks every path they name. Generic, like `method/` |
| `installer/`, `install.ps1`, `scripts/` | The WiX v6 MSI, the one-step build and install, and the deploy script | CI builds the MSI the same way |

## Build and test

```
dotnet build Theseus.slnx
dotnet test Theseus.slnx
```

- `global.json` pins the SDK (a .NET 11 release candidate). Do not change it to make a build pass.
- `Directory.Build.props` sets `TreatWarningsAsErrors`. A warning is a failure; fix it, do not suppress it.
- The tests start no containers and need no lock.
- CI (`.github/workflows/ci.yml`) builds and tests every pull request, and every push to `main` or to the project's
  primary branch, on `windows-latest`. A push to `main` that passes is published as a release with the MSI; a push to
  the primary branch that passes is published as a pre-release. A pull request is never published.

## Conventions

- **The method's coding rules hold here:** [`method/coding-rules.md`](method/coding-rules.md). Names and structure,
  small classes and no partial splits, behaviour with its state, one type per file, explicit types, braces, no
  regions, a `Program` class, and minimal comments. They are not repeated here. In this repo the build refuses `var`,
  top-level statements and an unbraced control structure, and the Architecture tests refuse a `#region`, a second type
  in a file, and any class newly split into partial files. The counts in
  `tests/Theseus.Architecture.Tests/Architecture/Ratchets.txt` (among them partial files, the shell's lines, static
  code, banned calls and `Process.Start` calls) only go down. The lists beside it only shrink: `LegacyFolders.txt`
  (folders outside the feature list), `FeatureEdges.txt` (references against the feature order) and
  `NamespaceEdges.txt` (references between the model's namespaces).
- **Placement follows [`docs/architecture.md`](docs/architecture.md).** A change whose kind no row there settles is a
  question for the owner, and its answer is added to that page in the same change.
- **A change to a feature's structure updates its page in `docs/design` in the same commit, and its diagrams still
  draw** (`node plugin/scripts/diagrams.js <file>`).
- **Tests are named as sentences**: `Subject_Behaviour_Qualification`, for example
  `TheFirstReading_HasNoRates_ButCountsProcessesAndMemory`. A test proves one behaviour.
- **Write the test first** for a bug: a failing test that reproduces it, then the fix.
- Work on the project's primary branch, or on a workstream branch off it. The pull request into `main` is the owner's
  to merge. **Push only when the owner says so.**

## Invariants

These are the decisions most often at risk. The full list, with sources, is the reviewer rubric:
[`.agents/reviewer-rubric.md`](.agents/reviewer-rubric.md). It is this repo's own: every item cites a Theseus decision,
so it is not part of the generic kit in `method/`.

- Anything that changes the board (a link, a proposal, an approval, a report) passes the user in the tab first. A
  report is a claim, never a fact, until confirmed on the board.
- Nothing starts a session on its own. Ready is shown, never acted on. The few exceptions are each a decision of the
  user's, recorded in the rubric. Among them: a start a session asks for with `start_workstream`, which passes the
  user in the tab; a duty's run, because the user set it or a session set it on a card it could start itself; the
  overnight queue, off until the user switches it on for a project, which only ever wakes an open, idle card; and the
  Review and Tests cards Theseus makes for each coding step in a project.
- Theseus reads trackers and never writes to them. Sessions never report durations.
- Only the user reorders, cancels or releases a lock, from the board. Clean-up touches only what can be proved to
  belong to the run being cleaned up.
- Nothing destructive happens at startup without asking.
- No secrets on the machine: nothing needs a token to run or update.

## The repo is public

- No screenshots of a real board, no secrets, no names of employers' internal systems, repos, issue keys or
  machine paths. Examples use placeholders such as `<root>\<feature>\<repo>`.
- Independent holdout scenarios judge changes to Theseus. They are kept outside this repo on purpose.
  Do not look for them; if you think one is needed or wrong, say so to the owner. The one exception is a verifier
  card (its session runs with `THESEUS_ROLE=verifier`): it reads them as its brief says, and writes only in the
  holdout's results folder.

## Working through the method

Ad hoc work needs nothing from the method: it runs as a card, a session and a handoff (the `freeform` pipeline). Work
in a project follows its pipeline, writes its artefacts under `work/<slug>/` in the project's **home folder**, outside
this repo (the folder Theseus's Options names as the projects folder, with one subfolder per project), and is reviewed
against the rubric. This repo holds code and the method kit only. See [`method/README.md`](method/README.md).
