# Theseus help

These pages cover two things that work together:

- **The agentic software factory**: a method for building software with Claude Code sessions. Work is planned from
  objectives with acceptance criteria. Each piece of work goes through fixed stages and writes its records to disk. A
  person accepts each spec, an independent check judges the result, and only a person merges into main.
- **Theseus**: a Windows desktop app that runs the method. It shows every Claude Code session as a card on a board,
  starts and stops sessions, shows each project's progress, and asks you only what needs a person.

You can use the method without Theseus. Theseus also runs single workstreams that belong to no project.

![The menu bar and toolbar](images/menu-and-toolbar.png)

## Start here

**New to all of it?** Read [the Theseus guide](guide.md) first: getting started, using Theseus day to day, and how
the agentic software factory works, in one readable document of about 35 minutes. The pages below go deeper.

To see how Theseus is built, the [architecture](design/index.md) shows its layers, its object model and every scenario
as UML diagrams.

### Learn the software factory (the method)

Read these first if the method is new to you. They do not assume you have Theseus.

1. [The software factory guide](factory-guide.md): what an agentic factory is, why it has gates, independent checks
   and holdout scenarios, and the method exactly: pipelines, stages, the project file and the rules on branches.
2. [How Theseus works](how-theseus-works.md): a five-minute view of how a project and the method turn an objective
   into working software, and which parts the agents do and which Theseus does.

### Use Theseus (the Windows app)

1. [Getting started](getting-started.md#windows-theseus-and-the-plugin): install Theseus and the plugin, and walk
   through the setup that opens the first time.
2. [The board](board.md): the cards, the tabs, the side panels, Waiting for you, the banners and the filters.
3. [The project view](project-view.md): where a project is, what waits for you, its pieces of work and objectives,
   the spec window, diagrams and the overview report.
4. [Cards](cards.md): what each button on a card does, and what a card is telling you.
5. [Starting and stopping](starting-and-stopping.md): how a session starts and stops, and what to do when one of
   them does nothing.
6. [Keyboard shortcuts](shortcuts.md): every key and every menu command.

### On macOS, Linux, or without Theseus

The method runs in plain Claude Code on any system, through the `agentic-factory` plugin. There is no board: you run
the gates yourself. See [Getting started: the plugin only](getting-started.md#macos-linux-or-without-theseus-the-plugin-only).

## Reference

| Page | What it covers |
|---|---|
| [The software factory guide](factory-guide.md) | The method in full, with a diagram for every concept and flow. |
| [How Theseus works](how-theseus-works.md) | Theseus's parts, and what Theseus does and what the agents do. |
| [Getting started](getting-started.md) | The plugin, a first project and workstream, and setting up Theseus. |
| [The board](board.md) | Columns and rows, filters, folding, the side panels, banners, menus, toolbar and status bar. |
| [Cards](cards.md) | Selecting cards, Properties, project cards, the buttons on a card and what a card shows. |
| [The project view](project-view.md) | All projects, a project's tab, its waits, boxes, objectives, Properties, specs and reports. |
| [How your work is laid out](project-layout.md) | The projects folder, your clones and the worktrees folder, and why records stay out of code repos. |
| [Starting and stopping](starting-and-stopping.md) | Launching sessions, folder trust, stopping, and sessions that end by themselves. |
| [Chains and proposals](chains.md) | Links between cards, reports, proposals, and what a session may do to other cards. |
| [Verifying with holdouts](holdouts.md) | A verifier card that runs your private holdout scenarios and reports only a verdict. |
| [Duties and the overnight queue](duties.md) | Instructions Theseus gives cards on a cadence, and waking idle cards with work to do. |
| [The method](method-screen.md) | The method your workstreams follow, its rules and why, each pipeline drawn, and what Theseus enforces; open it with File › Method… (Ctrl+Shift+M). |
| [Time](time.md) | The time Theseus recorded, by range, project, card and clock, exported to Excel. |
| [Locks](locks.md) | The machine's shared locks for test runs, the docker stack and the local model server. |
| [Updates](updates.md) | How Theseus finds and installs a newer version. |
| [Keyboard shortcuts](shortcuts.md) | Every key, and every menu command with its key. |
| [Threat model](threat-model.md) | What Theseus's local server trusts and refuses, how an update is checked, and what none of it protects against. |
| [Architecture](architecture.md) | For anyone changing Theseus: its layers and features, and where new work belongs. |
| [Design pages](design/index.md) | For anyone changing Theseus: how each area is built, one page per area. |
| [The shell's partials](shell-shared-fields.md) | Which feature owns each file of the main view model, and the fields they share. |

Press **F1** in Theseus, or choose **Help > View help**, to open these pages in your browser.

The source is at https://github.com/nigelbasel/Theseus under the MIT licence.
