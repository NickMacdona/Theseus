# Starting and stopping

[Help home](index.md)

## Starting a session

**Start** opens a Windows Terminal tab, runs Theseus's launcher in it, and hands the launcher a ticket.
The launcher collects the session's instructions over a named pipe and starts Claude Code in the
workstream's folder. The session's identifier is chosen before the tab exists, which is what makes the
session resumable tomorrow.

A workstream that has run before is not given its original prompt again, because that prompt
describes starting the work. It is told to carry on from its handover notes instead. Every session is
told which workstream it is and where its handover notes go, which is why typing "stop and hand over"
into its tab always works.

One press of **Start** opens the tab. If a tab of the same name is already open with nothing running in it, the new
tab opens anyway and the status bar says the older one is there, so you can close it.

A card set to run **headless** (its menu's **Headless > Run mode**) starts with no tab. Its session runs inside its
budget, its latest output shows on the card, and **Headless > Output…** shows all it has written. **Open in a tab**
ends the headless run and carries on the same conversation in a tab. Headless runs share a machine-wide limit; the
status bar says how many are going and how many wait for a place. With **Project default**, a card takes its project's
run mode, and with none set, verifiers and scenario writers run headless and the rest in a tab.

A card Theseus has paused after several runs in a row that made no progress says so. In a project, its **Waits for
you** asks whether to let it run again. **Tools > Paused after failing runs…** lists every such card, with Resume for
those you tick.

### Folder trust

Claude Code asks you to trust a folder the first time a session starts in it or adds it. It looks for a trusted record
from the start folder upwards, so one record on a plain folder covers every folder under it, except a repository: its
look upwards stops at the repository's own root.

Theseus keeps your **base folders** trusted, one record each. They are set once, in **Tools > Options > Folders** and as
a step of **Tools > Set up Theseus…**, and default to the folder that holds your projects folder and to your worktrees
folder. Theseus checks the records when it starts and before every card starts, and writes only what is missing. Before
a card starts or resumes, it also trusts each repository or worktree under a base folder that the session starts in or
adds, with that folder's own record, so those are not asked about either. It never trusts your home folder, a drive's
root or a holdout folder, and never makes a folder inside a repository a base folder. **Add…** adds another base
folder, **Reset** goes back to the defaults, and **Undo** takes back every record Theseus set and empties the list.
Anything outside the base folders, Claude Code asks about as usual.

A card with worktrees starts in its workstream folder (`<worktrees>\<feature>`), the plain folder that holds them, and
adds its own records folder. It never adds a worktree, because Claude Code keys a worktree's trust by its main clone. The
session is told where its repositories are, and to read each one's `CLAUDE.md` and `AGENTS.md` before working in it. It
keeps the memory of its records folder. A session started before this resumes in the folder it began in.

### When starting goes wrong

| What happens | Why, and what to do |
|---|---|
| "That launch ticket is unknown or has already been used" | The tab reached a different copy of Theseus, or the ticket expired (it lasts two minutes). Usually two copies of Theseus were running. Close both and start again. |
| The tab opens in the wrong terminal | Theseus prefers a Windows Terminal that is already running, and the stable build over Preview. Set the path in **Tools > Options > Advanced**. |
| Start does nothing | Claude Code or Windows Terminal could not be found (the status bar says which), or the card is already following a live session. Set the paths in **Tools > Options > Advanced**. |
| Claude Code asks you to trust a folder in the tab | The folder has no trust record yet. The card says it needs you to trust the folder, and **Focus** brings the tab forward. Answer it there. A folder under one of your base folders (**Tools > Options > Folders**) is never asked about. |
| A tab says Claude Code exited with a code | The session failed, and the tab is held open for 15 minutes so you can read why. Press Enter to close it sooner. A held tab that is never closed is cleared up the next time Theseus starts. |
| "did not start: No clone of … was found" | The card's row names a repo with no clone in the clones folder. Clone it there yourself, or correct the row's Repos. See [Worktrees made at the start](project-layout.md#worktrees-made-at-the-start). |
| "did not start: … is on …, not …" | A worktree already at the card's place is on another branch. Put it on the row's branch, or correct the row. |
| A question about paused or blocked work | The card is marked. See [the board](board.md#paused-and-blocked). |
| A banner says cards are held for their inputs | The card waits on a hand-over document you have not accepted. **Start without their inputs** starts it anyway; **Skip them** leaves it. See [Chains and proposals](chains.md#links). |

A start that is refused is also listed under **Did not start** in [Waiting for you](board.md#waiting-for-you), with
why, and **Start again** once you have put it right.

## Stopping a session

**Stop** writes a request naming the session and the file it should write. A hook in your Claude Code
settings runs at the end of every turn. When it finds a request for its session, it hands the request
over instead of letting the turn end. The session writes its handover notes and stops. A request is
delivered exactly once.

An idle session has no turn coming, so Theseus starts one by typing a single word into that session's
own console. Nothing comes to the front and the window you are working in keeps the keyboard. Once the
handover is written and the session has gone quiet, Theseus types `/exit` the same way and the tab
closes. A session whose handover was already up to date, written earlier in the same run, closes once it
has answered the stop. Until the tab has closed, its card says it was asked to stop and is waiting.
A session that answered a stop more than ten minutes ago and is still open is asked afresh the next time it
is stopped, and a stop asked for after Theseus restarts is never held back with the ones it found waiting.

### Sessions that end by themselves

A session whose work is finished is asked to hand over and exit without anyone pressing **Stop**, once
it has been idle for half a minute with no question of its own unanswered. Its card's history says why.

| Card | Ends once |
|---|---|
| A verifier | It has filed its report. |
| A card that reports back | You have accepted its report, and no work has been handed to it since. |
| A scenario writer | It has written its scenarios. |

A project's lead never ends by itself. A project's sessions can also stop its verifiers and scenario
writers themselves, as they can stop any other card of the project.

### Work given to an open session

When a session starts a card whose session is already open and idle, the instruction it gives is
handed in as that session's next turn, the same way, and kept in the card's history as a hand-in. Only
a session that is in the middle of a turn, or waiting for you to answer it, turns the start away.

You can always stop a session yourself: type "stop and hand over" into its tab. The button only saves
the typing.

### When stopping goes wrong

| What happens | Why, and what to do |
|---|---|
| Nothing, and the hook is not registered | Nothing will be delivered. **Tools > Set up Theseus…** shows the exact entry and adds it if you agree; Theseus never writes your Claude Code settings otherwise. **Help > About** says whether the hook is registered. |
| The card offers **Exit session** | Theseus could not type `/exit` into the session. Press it to try once more with the terminal in front, or close the session yourself. |
| A banner says stops are waiting to finish | Sessions were asked to stop before this Theseus opened and are still open. **Close them** finishes the stop; **Leave them running** drops it. |
| Nothing, and the hook is registered | Hooks load when a session starts, so a session older than the hook does not have it. Restart that session. This is the usual answer. |
| The session is sitting idle | Theseus types into its console to start the turn that carries the request. If it cannot reach that console, it brings the tab to the front so you can press Enter. |
| The terminal runs as administrator | Windows will not let Theseus type into a more privileged window. Stop that session by hand, or run its terminal normally. |
| A request from yesterday | Requests expire after four hours, so one made in the evening cannot interrupt the next morning. |
