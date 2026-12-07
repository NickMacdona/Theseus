# Theseus

A Windows desktop app that runs many [Claude Code](https://claude.com/claude-code) sessions at once and shows them on
one board, and the **agentic factory** method it runs.

- **[How Theseus works](docs/how-theseus-works.md)** shows how the system hangs together: its pieces, what Theseus
  does and what the agents do, and how a project turns an objective into working software.
- **[The help](docs/index.md)** is the starting point for both the app and the method.
- **On macOS, Linux, or without Theseus**, the method runs in plain Claude Code through the `agentic-factory` plugin in
  this repository: see [Getting started with the agentic factory](docs/getting-started.md). Theseus is optional.

Theseus does not host terminals. It launches Claude Code into Windows Terminal tabs, or headless with no tab, and
follows them from the outside, so a session you started by hand shows on the same board as the ones Theseus started.

Named for the thread through the Labyrinth: the point of the app is holding the thread back to yesterday's work.

## What it does

- **A board** of workstream cards in a grid: columns are stages, rows are areas. Drag a card to move it.
- **Start, stop and resume** sessions. Stopping asks the session to write its handoff first. Theseus chooses the
  session identifier before the tab opens, which is what makes a session resumable tomorrow, not only restartable.
- **Focus** a session's terminal tab, including sessions it did not start, and **adopt** a session that is already
  running into a card.
- **Projects** run through the method's pipelines and gates. The project view shows each piece of work and its stages,
  and Theseus makes a Review card and a Tests card for every coding step.
- **Locks** share the machine between sessions: test containers, solution builds, Docker builds, the local docker
  stack and the local model server. Only you reorder or release them.
- **Duties** give a card an instruction on a cadence, and the overnight queue wakes idle cards that still have work.
- **Time**, measured, never reported: your attended time at a card and the sessions' machine time, by any range,
  exported to Excel.
- **Guards** ship with Theseus and install from Options: the trunk guard, the holdout guard and the tests-lock guard.
- **Updates** from GitHub releases, checked against their SHA-256, with pre-releases if you choose them.
- **Account usage** in the status bar: the five-hour and weekly windows.
- **Automatic tab colours**, allocated farthest-first in OKLab so no two workstreams look alike.

## Requirements

- Windows 10 1809 or later
- [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0) (unless you build a
  self-contained installer)
- Windows Terminal
- Claude Code
- Node.js, for the guards

## Installing

Download the newest build:

**https://github.com/nigelbasel/Theseus/releases/latest/download/Theseus.msi**

Every push to `main` that builds and passes its tests is published as a release named after its version stamp, with a
`SHA256SUMS.txt` beside the installer. A push to the project's primary branch that passes is published as a
pre-release. Once installed, Theseus checks for a newer release a minute after it starts and every six hours, and offers
it under the toolbar. See [Updates](docs/updates.md).

Or build and install from source in one step:

```powershell
.\install.ps1
```

That packages what is in the working tree and installs it, asking for elevation only for the install itself. Sessions
running in terminal tabs are holding files the installer replaces, so it warns before closing them; stop them from
Theseus first, or pass `-Force`.

To produce the `.msi` without installing it, add `-BuildOnly`, or call `.\scripts\Build-Installer.ps1` directly. Add
`-SelfContained` to bundle the .NET runtime.

For a fast inner loop while developing, copy a build straight into Program Files instead. This one needs an elevated
terminal:

```powershell
.\scripts\Deploy-Theseus.ps1
```

## Building

```powershell
dotnet build Theseus.slnx
dotnet test Theseus.slnx
```

Before changing the code, read [AGENTS.md](AGENTS.md) and [Architecture](docs/architecture.md).

## How it finds sessions

Claude Code writes a registry entry to `%USERPROFILE%\.claude\sessions\<pid>.json` when a session starts and deletes
it on a clean exit. That file is how Theseus finds every session on the machine, including ones it did not start. A
session Theseus launches also gets its own address on Theseus's local tool server and a hook that carries stop
requests and questions.

A tab is opened by running `WindowsTerminal.exe new-tab` against a **launcher** rather than Claude Code directly. The
launcher collects its instructions over a named pipe, so no prompt, path or title ever travels on a command line. That
removes the terminal's quoting rules by construction rather than by escaping. The launcher is also the only process
with a real parent and child relationship to Claude Code, so it can report an exit code.

Identifying which terminal tab holds which session is the one genuinely hard problem. Windows Terminal exposes no
per-tab identifier through UI Automation and reports the same process for every tab. Theseus reads the title a session
gave its own console, by attaching to that console, and matches it against the tab titles. This works for sessions it
did not launch.

## Where it keeps things

| Path | Contents |
|---|---|
| `%LOCALAPPDATA%\Theseus\` | The data folder: the board, runs, links, proposals, locks, duties, time records and settings, one file each |
| `%LOCALAPPDATA%\Theseus\logs\` | A log a day, 14 days kept |
| The plan directory you choose | One plan file per card, which Claude Code sessions also write |
| The projects folder you choose | Each project's home folder: `project.md` and its records |

**Help > About** shows the paths on your machine. The installer neither writes nor removes your data.

## Licence

MIT. See [LICENSE](LICENSE).
