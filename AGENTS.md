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

Filled in as the seams land.

## The repository is public

Nothing committed (code, comments, tests, fixtures, docs, commit messages) may contain a company or employer name, internal host names, internal repository or product names, issue-tracker keys, people's names, or machine paths such as a user profile folder. Use placeholders such as `<root>\<repo>`.

## Git

- Always `git -C <path> <command>`; never `cd` and then run git.
- Never push to a trunk branch.
- No attribution trailers (no `Co-Authored-By` or similar) in commits.
