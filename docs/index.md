# Theseus help

Theseus is a Windows board for running many Claude Code sessions at once. Each piece of work is a
**workstream**, shown as a card. Starting a card opens a Windows Terminal tab running Claude Code in
that workstream's folder. Stopping it asks the session to write its handover notes first, so the next
session can carry on where it left off.

![The menu bar and toolbar](images/menu-and-toolbar.png)

## Contents

- [Getting started with the agentic factory](getting-started.md): the plugin that carries the method to plain Claude
  Code on Windows, macOS and Linux, a first project and workstream, and how to check it is all in place.
- [The software factory guide](factory-guide.md): what an agentic factory is, the method exactly (pipelines, gates,
  the project file, holdouts, locks), and what Theseus adds, with a diagram for every concept and flow.
- [The board](board.md): columns and rows, folding, the Paused and Blocked marks, and the menus,
  toolbar and status bar.
- [Cards](cards.md): what each button on a card does, and what a card is telling you.
- [The project view](project-view.md): where a project is, its pieces of work as they run down the page, their
  stages and links, and the Properties pane.
- [How your work is laid out](project-layout.md): the projects folder, your source clones and the worktrees
  folder, and why a project's records are kept outside your code repos.
- [Starting and stopping](starting-and-stopping.md): how a session starts and stops, and what to look
  at when one of them does nothing.
- [Chains and proposals](chains.md): workstreams that hand over to each other, and sessions that
  propose new ones.
- [Verifying with holdouts](holdouts.md): a verifier card that runs your private holdout scenarios and reports
  only a verdict.
- [Duties and the overnight queue](duties.md): instructions Theseus gives cards on a cadence, and waking idle cards
  that still have work to do.
- [The method](method-screen.md): the method your workstreams follow, its rules and why, each pipeline drawn,
  and what Theseus enforces.
- [Time](time.md): the time Theseus recorded, by range, project, card and clock, exported to Excel.
- [Locks](locks.md): the machine's shared locks for test runs, the docker stack and the local model
  server.
- [Updates](updates.md): how Theseus finds and installs a newer version.
- [Threat model](threat-model.md): what Theseus's local server trusts and refuses, how an update is checked, and
  what none of it protects against.
- [Architecture](architecture.md): for anyone changing Theseus: its layers and features, and where each piece of new
  work belongs.
- [The shell's partials](shell-shared-fields.md): which feature owns each file of the main view model, and the fields they share.
- [Keyboard shortcuts](shortcuts.md).

Press **F1** in Theseus, or choose **Help > View help**, to open these pages.

The source is at https://github.com/nigelbasel/Theseus under the MIT licence.
