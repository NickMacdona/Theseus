# Architecture

[Help home](index.md)

This page says where each piece of Theseus's code belongs, and the rules that keep it there. It is for anyone changing
Theseus: read it before adding a file. A change whose kind matches no row of the placement table is a placement
question for the owner, not a guess, and its answer is added to this page in the same pull request.

Tests check what this page says. The feature list, the feature order and the structural folders below are read by
those tests, so changing one of them here changes what the tests require.

## The layers

```
 Theseus.App            Views: XAML, windows, controls, behaviours, desktop adapters (App/Platform).
     │                  The composition root (App/Composition), the only code that sees Infrastructure and Server.
     ▼
 Theseus.ViewModels     What each screen shows and the commands it offers. No WPF.
     │
     ▼
 Theseus.Model          The object model: entities with behaviour, value objects, use cases, queries, domain events,
     ▲   ▲              and the interfaces it needs (repositories and ports). No I/O.
     │   │
     │   └──────────── Theseus.Infrastructure   Implements the model's interfaces: stores, formats, processes, the
     │                                          terminal, the console, git, Claude Code's files, the clock, the log.
     └──────────────── Theseus.Server           The second front end: the MCP tools and the lock HTTP endpoint.

 Theseus.Contracts      What processes exchange: file formats and names, MCP tool names, the status-file schema, and
                        the small exchange protocol. References nothing.
 Theseus.Hook, Theseus.Launcher   Front ends in their own processes, each wired by hand.
```

### Which project may reference which

<!-- references: read by the placement tests -->
| Project | May reference | Must never reference |
|---|---|---|
| Model | Contracts | any other Theseus project; files, directories, processes, HTTP, the clock, the machine's time zone, the environment, `Thread.Sleep`, WPF, any package not on its allow-list |
| ViewModels | Model, Contracts | Infrastructure, Server, App, WPF, file and process APIs |
| Infrastructure | Model, Contracts | ViewModels, Server, App |
| Server | Model, Contracts | ViewModels, App, Infrastructure, WPF |
| App | ViewModels, Model, Contracts; Infrastructure and Server only in `App/Composition` | anything else |
| Hook, Launcher | Contracts, Model | Infrastructure, ViewModels, Server, App |
<!-- /references -->

The project references are the compile-time wall. Model's and ViewModels' banned calls are listed in each project's
`BannedSymbols.txt` and enforced by the banned-API analyzer, with warnings as errors. Files that still make a banned
call are listed one section each in the project's `BannedApiSuppressions.editorconfig`. That list may only shrink: a
ratchet test pins its length, so a file leaves it by moving its call behind a port, and nothing joins it.

Model's package allow-list is the three packages it references today (ClosedXML, Serilog, Serilog.Sinks.File); a
ratchet pins the count, and each leaves when its use moves to Infrastructure behind a port.

The App references the Hook and the Launcher for build order only, to copy their executables beside it. It uses none
of their types.

## Features

The same feature folders appear in every layer. A new feature is added to this list in the same commit
as its folder.

<!-- features: read by the placement tests -->
- Workstreams
- Repos
- ClaudeCode
- Machine
- Sessions
- Runs
- Links
- Questions
- Waits
- Proposals
- Locks
- Projects
- Duties
- Guards
- Method
- Time
- Board
- Updates
- Settings
- Frame
<!-- /features -->

### The order they depend in

A feature may depend only on features before it in this order. A lower feature learns of a higher one only through
events, and an event type lives in the feature that raises it.

<!-- feature order: read by the placement tests; features on one line are at the same level -->
```
Settings
Workstreams
Repos, ClaudeCode, Machine
Sessions
Runs
Links, Questions, Waits
Proposals
Locks
Projects
Duties
Guards
Method
Time
Board
Updates
Frame
```
<!-- /feature order -->

Settings holds the preferences no single feature owns, so every feature may read it. What `TheseusSettings` stores for a
feature above Settings, such as a project's closure or the duties' cadence, sits in `Model/Settings` too: placed in the
feature, it would make Settings refer up the order. Frame composes the main
window from every feature, so it sits at the top.

**Board and Workstreams:** a card's own facts, including a colour chosen by hand, belong to Workstreams. The
arrangement (lanes, order, folds, saved searches, the allocated colour) belongs to Board.

### No namespace in a cycle

The namespaces of `Theseus.Model` depend one way only: no chain of references leads from a namespace back to itself.
`NamespaceEdgesTests` refuses a new reference that would close a cycle, and the ratchet "Theseus.Model namespaces in a
cycle" stands at 0. The packages and their dependencies, without the arrows that a longer path already implies:

```mermaid
flowchart TD
    Duties_UseCases["Duties.UseCases"]
    Projects_UseCases["Projects.UseCases"]
    Reporting_Time["Reporting.Time"]
    Abstractions -.-> Domain
    Attention -.-> Locks
    Board -.-> Primitives
    CiStatus -.-> Diagnostics
    Duties -.-> Settings
    Duties_UseCases -.-> Duties
    Duties_UseCases -.-> Projects_UseCases
    Guards -.-> Primitives
    Instructions -.-> Diagnostics
    Kanban -.-> Projects
    Launching -.-> Terminal
    Launching -.-> Trust
    Links -.-> Board
    Links -.-> Stopping
    Locks -.-> Persistence
    Locks -.-> Sessions
    Mcp -.-> Duties
    Mcp -.-> Projects
    Messaging -.-> Launching
    Method -.-> Guards
    Method -.-> Projects
    Persistence -.-> Abstractions
    Persistence -.-> Diagnostics
    Projects -.-> Attention
    Projects -.-> Markdown
    Projects -.-> Proposals
    Projects -.-> Questions
    Projects -.-> Settings
    Projects -.-> Waits
    Projects -.-> Worktrees
    Projects_UseCases -.-> Projects
    Proposals -.-> Links
    Questions -.-> Stopping
    Reporting -.-> Projects
    Reporting_Time -.-> Reporting
    Reporting_Time -.-> Running
    Repos -.-> Diagnostics
    Repos -.-> Domain
    Resources -.-> Settings
    Running -.-> Launching
    Running -.-> Projects
    Runs -.-> Primitives
    Sessions -.-> Abstractions
    Sessions -.-> Diagnostics
    Sessions -.-> Primitives
    Settings -.-> Breakers
    Settings -.-> Budgets
    Settings -.-> Layout
    Settings -.-> Links
    Setup -.-> Guards
    Setup -.-> Launching
    Setup -.-> Repos
    Status -.-> Mcp
    Stopping -.-> Persistence
    Stopping -.-> Sessions
    Terminal -.-> Abstractions
    Terminal -.-> Diagnostics
    Trust -.-> Settings
    Updates -.-> Diagnostics
    Usage -.-> Abstractions
    Usage -.-> Diagnostics
    Waits -.-> Persistence
    Workstreams -.-> Primitives
    Worktrees -.-> Repos
```

[Layers and composition](design/layers-and-composition.md#the-models-namespaces) shows the cuts that removed the cycle,
and the graph as it was before them.

## Structural folders

Besides its features, each project has a short fixed list of folders that belong to no feature. Nothing else may sit at
a project's top level.

<!-- structural folders: read by the placement tests -->
| Project | Structural folders |
|---|---|
| Model | Ports, Primitives |
| ViewModels | Ports, Primitives |
| Infrastructure | Platform, Persistence, Formats, Assets |
| Server | Tools, Hosting, Http |
| App | Composition, Platform, Views, Controls, Converters, Behaviors, Themes, Assets, Markdown |
| Contracts | (none: it uses the feature folders) |
<!-- /structural folders -->

- `Model/Ports` and `ViewModels/Ports`: interfaces used by more than one feature. A port used by one feature lives in
  that feature.
- `Model/Primitives`: value types with no domain meaning, such as text spans, `OkLabColour`, and the Markdown document
  and its parser.
- `ViewModels/Primitives`: the command types and the observable base.
- `Infrastructure/Platform/<Technology>`: one folder per external system, never per feature: Git, GitHub,
  WindowsTerminal, Console, Pipe, ClaudeCode, Pdh, Anthropic, Updater, Export, Windows, Docker, Node, Serilog.
- `Infrastructure/Persistence/<Feature>` for stores, and `Infrastructure/Persistence/Migrations` for numbered
  migrations; `Infrastructure/Formats` for parsers of files only Infrastructure reads; `Infrastructure/Assets/<Feature>`
  for scripts and files Theseus installs.
- `Server/Tools/<Feature>`, one class per MCP tool; `Server/Http/<Feature>` for lock API routes; `Server/Hosting`.
- App's `Controls`, `Converters`, `Behaviors`, `Themes` and `Markdown` hold general pieces only. A piece for one feature
  goes in `App/Views/<Feature>` or `App/<Feature>`. General dialogs go in `App/Platform/Dialogs`.

No folder anywhere is called Common, Shared, Utils, Helpers, Services or Managers.

## Where each new piece of work belongs

| If the work is... | It goes in... |
|---|---|
| a rule about one thing | a method on that entity or value object, in `Model/<Feature>` |
| a rule across several things of one aggregate | that aggregate's root |
| a sequence across aggregates or ports in one command | a use case in `Model/<Feature>/UseCases`, in the highest feature it changes |
| a new kind of thing to remember | an entity or value object in `Model/<Feature>`, its repository interface beside it, its store in `Infrastructure/Persistence/<Feature>` |
| a rule the MCP server could also need (which cards match, which lane, which colour) | `Model/<Feature>` |
| a report or read-only view over many records or logs | a query in `Model/<Feature>/Queries`, reading through repository and log interfaces |
| writing a report to a file the user picks | the `IExportTarget` port; adapters in `Infrastructure/Platform/Export` |
| an OS fact the model needs (process, file, clock, foreground window) | a port in `Model/Ports` (several features) or `Model/<Feature>` (one); adapter in `Infrastructure/Platform/<Technology>` |
| what a screen shows | a view model in `ViewModels/<Feature>` |
| grouping, sorting, filtering, folding or emphasis only a screen needs | a class in `ViewModels/<Feature>` beside its view model |
| wording, icons, tooltips | `ViewModels/<Feature>/Presentation` |
| a service a screen needs from the desktop | an interface in `ViewModels/Ports`, implemented in `App/Platform/<Name>` |
| how a screen looks; geometry, pixels, brushes, anything needing a WPF type | `App/Views/<Feature>`, `App/<Feature>` or `App/Platform` |
| a new MCP tool | one class per tool in `Server/Tools/<Feature>`, calling the model |
| the text an MCP tool or the lock API returns | `Server/<Feature>/Presentation` |
| a lock API route; HTTP hosting | `Server/Http/<Feature>`; `Server/Hosting` |
| a new option | that feature's settings slice, `Model/<Feature>/<Feature>Settings`, for a feature below Settings; in `Model/Settings` for a feature above it, and for preferences no single feature owns |
| a value type with no domain meaning (text span, `OkLabColour`, the Markdown document and its parser) | `Model/Primitives`; a parser for a file only Infrastructure reads goes in `Infrastructure/Formats` |
| text Theseus sends to a session as a prompt or instruction | `Model/<Feature>/Prompts` |
| a migration of a stored file | `Infrastructure/Persistence/Migrations` |
| a script or file Theseus installs for Claude Code | `Infrastructure/Assets/<Feature>`, embedded; the rule for when to install it in `Model/<Feature>` |
| a change to what a session, the hook or the launcher exchanges | `Contracts`, versioned |
| a check of a project's pieces | `Model/Projects/Checks`; any other check lives in its own feature, named `<Feature><What>Check` |
| wiring a feature into the app | `App/Composition/<Feature>Module.cs` |
| tests for a type | `tests/Theseus.<Layer>.Tests/<Feature>/<Type>Tests.cs` |

Rule of thumb for wording: if the answer would be the same in an MCP reply, it is Model. If only a screen needs it, it
is ViewModels. If it needs pixels or WPF, it is App.

### Names

- No class in Model has a name ending in -er, -or, -Manager, -Service or -Helper. A use case is named as a noun
  (`SessionStart`, `CardClosure`) and has one public method.
- `I*Repository` interfaces live only in `Model/<Feature>`; `*Repository` classes only in
  `Infrastructure/Persistence/<Feature>`; `*ViewModel` classes only in `ViewModels/<Feature>`; `*Tool` classes only in
  `Server/Tools/<Feature>`.
- A type's namespace is its folder path.

### No static code

In `src`, static classes, static mutable fields, non-private static methods and extension methods are not used, except:
P/Invoke declarations in one `NativeMethods` class per adapter folder; process entry points; on a value object, its
operators and well-known instances; `[GeneratedRegex]` members on the type that owns the pattern; private
`static readonly` immutable caches; in App, dependency-property fields and attached-property accessors; `const`; and
private static helpers that use no state. Ratchet tests count each kind per project and allow no count to rise.

## Files shared with other processes

Each shared file has exactly one writer per field.

| File | Writers | Readers | Protocol |
|---|---|---|---|
| A card's plan file | the app | sessions, the hook | shared: watched, re-read by stamp; card order moves out of it into the board's record |
| A project's `project.md` | the app; the session working on the project, by hand | the app, sessions | shared: watched, re-read by stamp; writes compare stamps and retry on a mismatch |
| Question and permission-prompt files | the app owns question state | the hook writes new fact files only | per-session inbox: each fact file created new with a unique name; the app applies and removes it |
| Stop requests addressed to a session | the app | the hook | claim by move, with unique temporary names |
| The status file and the status-seen file | the app | the hook | versioned schema in `Contracts/Sessions` |
| Claude Code's `~/.claude.json` and `~/.claude/settings.json` | Claude Code; Theseus only through one adapter per file | both | patch named keys only; re-read and compare before an atomic replace; verify; keep backups |

The hook never rewrites a file the app writes, and everything it reads or writes works whether or not the app is
running.

## Freshness and durability

Each repository declares how fresh its data is:

- **Owned:** only the app writes the file. It is loaded once, and memory is authoritative.
- **Shared:** others write it too (plan files, `project.md`, the inbox). One debounced watcher per file; on a change,
  only that file's stamp is checked and only the entity behind it is reloaded. The app's own writes never trigger a
  reload. A missed event is caught by a 30-second stamp scan.
- **External:** read only, such as Claude Code's session registry: a cached snapshot, invalidated by a watcher.

And how durable each write is:

- **Durable** (everything except layout): written before the call returns; a failure undoes the change and refuses it.
- **Deferred** (board layout and window positions only): coalesced for at most 500 ms, retried on failure, and flushed
  when Windows ends the session or the main window closes.

Saves never run on the UI thread. An unreadable file is never read as empty.

## Security

What the local server trusts and refuses, how an update is checked, and what Theseus cannot protect against are on
their own page: [Threat model](threat-model.md).

## Placement decisions

Cases the table above does not settle, each decided once. When a new case comes up, its decision is added here.

- The All projects kanban belongs to Projects. The terminal-window layout belongs to Sessions, with its desktop part in
  `App/Platform`.
- The Markdown document and its parser live in `Model/Primitives`, because view models and views need them too.
- Prompts sent to sessions live in `Model/<Feature>/Prompts`; migrations in `Infrastructure/Persistence/Migrations`.
- Command and observable base types live in `ViewModels/Primitives`; `OkLabColour` in `Model/Primitives`; `Money` in
  `Model/Runs`.
- The status-file schema lives in `Contracts/Sessions`; what the hook reads goes through Contracts or a small adapter
  inside the hook.
- Adapter folders exist for Windows, Docker, Node and Serilog, besides those named above.
- Contracts uses the feature folders.
- Frame is a feature at the top of the order: the main window's frame and the general pieces it composes.
- A value type's JSON converter sits beside it in Model, set by attribute, and writes the plain string files held
  before the type existed, so adopting it changes no file. Writing JSON text is not I/O.
- The model's ban on the environment covers its I/O members (variables, folders, process and machine facts, exit),
  not `Environment.NewLine`, which is a constant.
- Tests of the Hook and the Launcher live in `Theseus.App.Tests`, beside the other front end's tests.
