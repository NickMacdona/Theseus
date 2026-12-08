# A guide to Theseus and the agentic software factory

This guide is for anyone starting with Theseus, and for anyone who wants the whole picture in one place. It explains
what the software factory is, how to set it up, how to use it day to day, and why it works the way it does. It does not
list every button: the reference pages do that, and the guide links to them as it goes.

It has three parts:

1. **Getting started**: what Theseus is, installing it, laying out your folders, and your first project.
2. **Using Theseus day to day**: the things you do most, each as "to do this, do that".
3. **How the agentic software factory works**: the ideas underneath, and the reasons for them.

If you only want to try it, read Part 1 and keep Part 2 open beside you. Read Part 3 when you want to know why a session
stopped to ask you something, or why it would not do something you expected.

# Part 1: Getting started

## What Theseus is

The **agentic software factory** is a way of building software with Claude Code sessions doing most of the work.
You set an objective and say what success looks like. Sessions research, write a spec, plan, build and test. Other
sessions, which did not write the code, review it and test it. You make the decisions that matter: you accept each spec,
you confirm each finished piece of work, and you are the only one who merges into main. Everything a session does is
written to plain files, so nothing important lives only in a conversation that will be lost.

**Theseus** is a Windows desktop app that runs the factory. It shows every Claude Code session on your machine as a
card on a board, starts and stops them, keeps track of where each piece of work has got to, and gathers everything
that needs you into one list. It does not write code and it does not host terminals: each session runs in its own
Windows Terminal tab (or with no tab at all), and Theseus follows it from the outside. The sessions are the agents.
Theseus is the foreman.

You can use the method without Theseus, and Theseus can run single pieces of work that belong to no project. Both are
covered below.

## What you need

- Windows 10 version 1809 or later, with Windows Terminal and the .NET 11 Desktop Runtime.
- Claude Code 2.1.295 or later (`claude --version`; `claude update` upgrades it).
- Node.js 18 or later, on the PATH.
- git. On Windows, Git for Windows, which also gives Claude Code its Bash.

Node matters more than it looks. The method's guards are small Node scripts that check every tool call a session makes.
If Node is missing, every tool call is refused, on purpose, so no session ever runs without its guards.

## Install Theseus

Download `Theseus.msi` from the newest release at https://github.com/nigelbasel/Theseus/releases and run it. Each
release has a `SHA256SUMS.txt` beside it if you want to check the download. Once installed, Theseus finds newer
releases by itself and offers them to you (see [Updates](updates.md)).

The installer is not signed, so Windows may warn that it comes from an unknown publisher.

## Let the first-run setup guide you

The first time Theseus opens, **Set up Theseus** opens by itself. It shows only what is still missing, one step at a
time, with **Back**, **Next** (**Finish** on the last step) and **Skip setup**. It never changes your Claude Code
settings without showing you the change first and asking.

- **Folders.** Theseus needs a **projects folder**, where each project's records live. It also asks, optionally, for a
  **worktrees folder** and a **clones folder**. With both of those set, Theseus makes each workstream's branch and
  worktrees for you when its card starts. The next section suggests where to put them.
- **The stop hook.** This lets Theseus ask a session to write its handover notes before it stops. Without it, Stop
  cannot reach a session.
- **The guards.** Three of them: the **trunk guard**, which stops a session pushing to main or merging a pull request;
  the **holdout guard**, which keeps a builder away from the hidden tests that judge its work; and the **tests-lock
  guard**, which makes heavy test runs and builds wait their turn. Until all three are in place, the status bar names
  the ones missing.
- **Folder trust.** Claude Code asks you to trust each new folder a session starts in. Theseus keeps a few **base
  folders** trusted, so you are not asked about every new worktree. **Use the defaults** is usually right.
- **The tools.** It checks for Claude Code, Node, git and the `agentic-factory` plugin, and says what it found. It
  installs nothing.

Once you finish or skip it, the setup does not open by itself again. **Tools > Set up Theseus…** opens it whenever you
like.

Then install the plugin, which carries the method into every session:

```bash
claude plugin marketplace add nigelbasel/Theseus
claude plugin install agentic-factory@theseus
```

Start a new session afterwards, because a session loads its hooks when it starts. In that session, run
`/agentic-factory:check`. It reports each thing the method needs, one line each, and ends with "Everything the method
needs is in place." or the number missing.

One more step is worth doing. In **Tools > Options > Guards**, enter your source-control hosts, internal domains and
production words, then **Write…** auto mode's environment. This lets Claude Code's auto mode treat pushing your own
branches as routine, while still being careful about everything else. As always, the change is shown before it is made.

[Getting started](getting-started.md) has every step in full, including how to do each one by hand.

## Lay out your folders

Where your code and records live matters more in the factory than in ordinary work, because many sessions work at once
and each needs its own copy of the code. This is the **recommended layout**: one base folder that holds everything,
with four parts.

```
<base>\
  hq\                                 your notes, and a home folder per project
    projects\<project>\               project.md, and work\<slug>\ for each workstream's records
  src\<host>\<owner>\<repo>\          your clones: on main, pull-only, shared by every project
  work\<project>\
    primary\<repo>\                   the project's primary branch, one worktree per repo
    branches\<workstream>\<repo>\     each workstream's branch, one worktree per repo
```

Each part has one job.

- **`hq`** holds what the work is and where it has got to: each project's `project.md` and the records its workstreams
  write. It sits outside every code repository, so a spec or a plan never needs a branch or a pull request, and every
  session sees the same copy the moment it is written. Keep `hq` in a local git repository with no remote: you keep
  every version of every spec, and nothing in it leaves your machine.
- **`src`** holds your clones, placed by their remote: `src\github\acme\shop-api` for
  `https://github.com/acme/shop-api`. A clone stays on main, clean, and is only ever pulled. Nobody works in it, so all
  your projects can share it. A project's private holdout scenarios go beside the repository they test, as
  `src\github\acme\shop-api-holdout`.
- **`work\<project>\primary`** holds the project's primary branch: the one long-lived branch that collects every
  workstream's finished work before a single pull request takes it into main.
- **`work\<project>\branches`** holds a folder per workstream, with a worktree for each repository it changes, all on
  the workstream's one branch.

Here is a worked example. Someone called Dana keeps everything under `D:\dev`. Her project `checkout-redesign` changes
two repositories, and one of its workstreams is called `payment-step`:

```
D:\dev\hq\projects\checkout-redesign\project.md
D:\dev\hq\projects\checkout-redesign\work\payment-step\spec.md
D:\dev\src\github\acme\shop-api\                                     clone, on main
D:\dev\src\github\acme\shop-web\                                     clone, on main
D:\dev\work\checkout-redesign\primary\shop-api\                      on dana/checkout-redesign
D:\dev\work\checkout-redesign\branches\payment-step\shop-api\        on dana/payment-step
D:\dev\work\checkout-redesign\branches\payment-step\shop-web\        on dana/payment-step
```

**Theseus does not build this layout by itself yet.** Set its projects folder to `<base>\hq\projects` and its clones
folder to `<base>\src`. Its worktrees folder places each workstream at `<worktrees folder>\<slug>\<repo>`, one level for
all projects, without the `<project>\branches` step; making the per-project layout above is planned. Until then you can
make the worktrees yourself, or let Theseus use its own shape. Neither the plugin nor any command assumes a layout: each
asks where things go. [How your work is laid out](project-layout.md) describes Theseus's folders in detail.

## Your first project

A project is a folder with a file, `project.md`, that says what you are trying to achieve. To make one:

1. Choose **File > New project…** (or the **New project** button on the toolbar).
2. Give it a title, such as "Checkout redesign". Theseus makes a short name from it, `checkout-redesign`, which names
   its folder. You can change it.
3. Optionally, write the objective in one paragraph, and the **primary branch**. Theseus suggests `<you>/<name>`, such
   as `dana/checkout-redesign`.
4. Leave **Workstreams may branch off the primary branch, push, and merge back into it without asking** ticked unless
   you want each workstream to ask you first. It never lets anything touch main.

Theseus makes the project's folder with a `project.md` filled in from what you gave, and an empty `work` folder. A
**project card** appears on the board.

Press **▷** on the project card to start it. A new project has no workstreams yet, so Theseus makes its **lead card**,
"Checkout redesign lead", and starts it. The lead is the session that runs the project for you. It reads the project
file, fills in what the starter left blank (the acceptance criteria, the repositories, the phases and their objectives)
and asks you, with a question on the board, wherever the file does not say. Then it proposes the workstreams the first
phase needs, and starts them.

That is the normal way work begins in a project: you set the objective and answer the lead's questions, and the lead
makes the workstreams. Each workstream is a card of its own, with its own session, branch and records.

```mermaid
flowchart TB
  NP(["You: File > New project,<br/>title and objective"]) --> PC["Project card<br/>on the board"]
  PC -->|"you press Start"| LD["Theseus makes and<br/>starts the lead card"]
  LD --> FILL["Lead fills in project.md:<br/>criteria, repos, phases, objectives"]
  FILL -->|"where the file is silent"| Q(["You answer its<br/>questions on the board"])
  Q --> FILL
  FILL --> WS["Lead proposes and starts<br/>the first phase's workstreams"]
  WS --> W1["Workstream card"]
  WS --> W2["Workstream card"]
```

The diagram shows a new project from your first click to its first workstreams. The rounded boxes are what you do.

You can also make a workstream yourself. On a project's tab, **New** makes a workstream in that project. On the board,
**New** makes a standalone workstream, which belongs to no project and runs without gates: a card, a session and its
handover notes. That is useful for small jobs. If one grows, **Add to project…** on its menu puts it into a project, and
**Convert to project…** makes a new project with it as the first workstream.

## What you see on the board

The board is a grid of cards. Each card is one workstream, and its colour and wording follow its live session: busy,
idle, waiting for you, or not running. A project shows as a single **project card**, marked **PROJECT** in the
project's own colour, so the board stays readable however many workstreams a project has. The project card shows the
current phase, how many objectives are met, one sentence saying where the project is, and counts: done, busy, waiting
on you, being checked, stuck and still to do. Its badge counts what waits on you.

Double-click the project card, or press **Enter** on it, to open the **project view**: the project's own page, with
every piece of work and every stage. **Ctrl+B** goes back to the board, and **Ctrl+0** opens All projects.

The status bar along the bottom says what just happened, and shows the locks in use, headless runs, how busy the
machine is, your Claude plan usage, and the version of Theseus. When something you asked for did not happen, the status
bar is the first place to look.

## Using the method without Theseus

Theseus is a Windows app. On macOS or Linux, or on Windows if you would rather not use it, the method still works: the
`agentic-factory` plugin carries it into plain Claude Code. Install it with the same two commands as above, then start a
new session.

The plugin gives every session the method's standing rules, its coding rules, a skill for each stage (`research`,
`spec`, `plan`, `implement`, `verify`, `review`), the commands, and the trunk and holdout guards. The commands do by hand
what Theseus does with a click:

- `/agentic-factory:new-project "<title>"` asks for the objective, a home folder, the repositories, the primary branch
  and the acceptance criteria, writes `project.md`, and offers to make the primary branch.
- `/agentic-factory:new-workstream <slug> <home folder>` adds a workstream to the project, makes its branch and
  worktrees, writes its brief, and gives you the command that starts its session.
- `/agentic-factory:verifier <slug>` gives you the command to start an independent verifier in a fresh terminal.
- `/agentic-factory:report` writes the workstream's report, and `/agentic-factory:handoff` writes what the next session
  needs to carry on.

What you lose without Theseus is a record no session can write. With Theseus, your acceptance of a spec is recorded by
Theseus itself, so no session can fake it. Without Theseus, you accept a spec by saying so in plain words, and the
acceptance is written as a dated row in the project file's Decisions table. Nothing stops a session writing that row
itself, so this gate rests on discipline. You also start verifiers yourself, read reports as files, and run one heavy
test suite at a time, because there is no lock service. The table in
[Getting started](getting-started.md#macos-linux-or-without-theseus-the-plugin-only) lists each difference.

# Part 2: Using Theseus day to day

This part is a set of tasks. Each says what to do, and links to the reference page with the details.

## Find your way around

**To see what needs you first**, group the board by session state: **View > Group by**, columns by **Session state**.
The left column, **Needs you**, is everything waiting on you. Rows by **Area** keep the kinds of work apart. This is
the view for the working day. Columns by **Stage** (Today, In flight, Parked, Done, or names of your own) is the view
for planning, and the one where you drag cards to move them.

**To show fewer cards**, use **Show** beside the toolbar: **Projects**, **Workstreams**, or **Active only**
(**Ctrl+K**), which hides every card with no session and nothing waiting on you.

**To find a card**, press **Ctrl+F** and type part of its title, project, tag, branch or repository. Cards that do not
match are dimmed. Type `#` and a tag to match only that tag.

**To fold things away**, use the chevron on a card, a row or a column. **View > Fold cards with no session** shrinks
everything that is not running, leaving live work full size.

**To open a side panel**, press **F7** for Live sessions, **F8** for Locks, or **F9** for Chains and Waiting for you.

[The board](board.md) covers every view, filter and panel.

## Work with a card

A card has a row of buttons. Hover over any of them to see what it does.

| To | Press |
|---|---|
| Start or restart the session | ▷ **Play** |
| Ask the session to hand over and stop | □ **Stop** |
| Stop it and set it aside on purpose | ‖ **Pause** |
| Bring its terminal tab to the front | ↗ **Focus** |
| Take it off the board, keeping everything | **Archive** |
| See every other action | ⋯ **More**, or right-click |

**To rename a card, edit its setup, add tracker keys or see its links**, open its **Properties**: double-click it, or
select it and press **Alt+Enter**.

**To mark a card as waiting**, use **Paused** (set aside on purpose) or **Blocked** (waiting on something outside your
control). These are marks, not columns, so the card keeps its place. Starting a marked card asks first whether the
mark still holds.

**To read what a card is telling you**, look under its title. "busy", "idle" and "waiting for you" come from the live
session. "ended" means the session has gone but ran today. **Sent back: …** means you sent its spec or report back.
**✓ Done** means its report was confirmed or it reached its last stage. Its tracker issues, pull requests and their CI
status show as small drop-downs. [Cards](cards.md) explains every line.

## Open a project and see where it stands

Open **All projects** with its toolbar button or **Ctrl+0**, and a project by double-clicking its card on the board or
its name on All projects. Over a project's view are tabs, one per project, to move between them. A tab with an amber dot
has something waiting on you.

**All projects** is a grid, a row per project and a column per stage, so you can see at a glance where every piece of
work is across everything you run. Each row says how its objectives stand, done, under way and next, and which are
under way. Each card names the session doing its stage, with **Focus** to bring its tab forward, and its chevron opens
it to show its objective, its stages and who it waits on.

**A project's tab** reads from the top down:

- **The lead line** names the lead card and its state. **Focus** (**Alt+S**) brings the lead's terminal forward.
- **One sentence** says where the project is: how many pieces of work, how many done, busy, waiting on you, being
  checked or stuck, and what comes next.
- **◆ Waits for you** lists everything that needs you, each with buttons for the answers.
- **The phase strip** shows how far each phase has got.
- **The pieces of work**, each as a box with its stages and a mark on each.

Each stage carries a mark and a word, so nothing depends on colour: ✓ Done, ◆ Waiting for you, ● Busy, ⚠ Stuck,
◐ Being checked, and – Not started. "Being checked" means the work is built and Theseus is reviewing and testing it by
itself; nothing waits on you while it does.

**To see the plan rather than the history**, switch from **Rounds and work** to **Objectives only**. Rounds and work
runs down the page in time, with a banner wherever the requirements changed. Objectives only shows each phase and each
objective, with **n of m criteria met**.

**To see everything about one piece of work**, click its name. The **Properties** pane on the right shows its state in
words, who acts next and why, its records (spec, plan, evidence and so on, each opening in a window), its links, and its
review and test passes in full.

**To get a document someone new can read**, press **Overview report** (**Alt+O**). Theseus writes one document from
the project's records: what it is for, the plan as diagrams, every objective with its criteria and reports, the design
decisions, what blocks it and what is next. **Save as PDF** prints it. [The project view](project-view.md) describes
every part of the page.

## Start and stop sessions

**To start a card**, press ▷. Theseus opens a Windows Terminal tab and starts Claude Code in the workstream's folder.
A card that has run before is not given its first instructions again: it is told to carry on from its handover notes.
That is what makes a session resumable the next day, rather than merely restartable.

**To stop a card**, press □. Theseus never kills a session, because a killed session writes nothing and the next one
would start blind. Instead it asks the session to write its handover notes at the end of its turn. Once the notes
appear and the session has been quiet for 20 seconds, Theseus closes the tab for you. While this happens the card's
stop icon is amber; hover over it to see how far the stop has got. You can also type "stop and hand over" into the
session's tab yourself.

```mermaid
stateDiagram-v2
  [*] --> NotRunning: card made
  NotRunning --> Working: Start
  Working --> Idle: turn ends
  Idle --> Working: new turn
  Working --> WaitingForYou: asks a question
  WaitingForYou --> Working: you answer
  Idle --> HandingOver: Stop
  Working --> HandingOver: Stop
  HandingOver --> NotRunning: notes written, tab closed
  NotRunning --> Done: report confirmed
  Done --> Working: Restart for more work
```

The diagram shows a card's life. Paused and Blocked are marks that can sit on any card with no session.

Some sessions end by themselves once they have been idle for half a minute with nothing left to ask: a verifier once
it has filed its report, a scenario writer once it has written its scenarios, and a card that reports back once you have
accepted its report. A project's lead never ends by itself.

**To run a card without a tab**, set its menu's **Headless > Run mode** to **Headless**. It runs inside its budget, its
latest output shows on the card, and **Open in a tab** carries on the same conversation in a terminal whenever you want
to watch.

**When a start does nothing**, look at the status bar and at **Did not start** in Waiting for you. Common causes are a
repository with no clone in your clones folder, a worktree on the wrong branch, or a folder Claude Code wants you to
trust. [Starting and stopping](starting-and-stopping.md) has a table of what goes wrong and what to do.

## Start and stop a project

A project starts and stops as a whole. The project decides what runs, so you do not pick cards from a list.

**To start a project**, press ▷ on its card, or **Start the project** on its tab. Theseus starts the project's lead,
and the lead starts the workstreams the work needs. By default the lead is the card in the first row of the project's
workstreams table; you can choose another in **Project properties**. A project with no workstreams yet gets a lead made
for it, as in Part 1.

**To stop a project**, press □. Theseus remembers which of its cards had a session at that moment and asks each to hand
over. The cards then say **⏸ Project stopped**. When you start the project again, Theseus brings back exactly those
cards, so it resumes where it was. This survives a restart of Theseus or of the machine.

**To stop one card of a running project**, press its □ as usual. Theseus asks first, because the project decides what
runs. A card you stop this way says **Stopped by you**, and nothing in the project starts it again until you do.

**To put a project away**, use **Close project**, which asks every running card to hand over, pauses its duties and
takes it off the board. **Archive project** does the same and archives its cards too. Both keep `project.md` and every
record. **View > Archive** lists closed and archived projects, with **Reopen**.

## Accept or send back a spec

Every piece of work in a project stops at its spec and waits for you. A spec says what the change must do, from the
user's side, as criteria a test can decide. It is the most important decision you make, because every later check
measures against it.

**To accept a spec**, find it in **Waits for you** ("Is the plan for … what you want built?") and press **Read the plan
and decide…**, or press **View spec** on its box. The spec opens in its own window. Read it to the end: **Accept
spec…** (**Alt+A**) stays disabled until you have scrolled to the bottom of the version on screen. Accepting tells the
card. A running session carries on with its next turn; a stopped card is started and told to go on to the plan.

**To send a spec back**, press **Send back…** (**Alt+B**) and give your reason, which is required. The reason becomes
the card's next instruction, and the card shows **Sent back: …** until it brings you a new version.

**If you said "accept" in the session's tab**, that alone does not accept it. The session reports what you said, and
Waits for you asks you to confirm with **Record my acceptance**. Only your action on the board counts. A spec that
changes after you accepted it waits for you again.

## Read and accept a report

A workstream ends with a **report**: what it did, the evidence for each criterion it met, every choice it made without
you, and anything still waiting on you. A report is a claim until it is accepted.

In a project you are asked about reports only at the end of an objective. Reports between an objective's steps are
accepted by Theseus itself once that step's review and tests agree.

**To accept a report**, press **Read the report…** in Waits for you. The report opens with each step's review and test
results above it. **Accept** stays disabled until you have read to the end. Accepting ticks the acceptance criteria the
report says it delivers, each with the report as its evidence, and marks the objective **Done** once all its criteria
are ticked.

**To send a report back**, press **Send back…** and say why. As with a spec, your reason becomes the card's next
instruction.

## Deal with what waits for you

Everything that needs you is gathered in two places.

**On the board**, press **F9** for **Waiting for you**. It has sections that appear only when they have something in
them: **Did not start** (starts that were refused, and why), **Questions**, **Proposed** (new workstreams a session
proposed), **Needs you** (reports and hand-overs to read), and **In projects** (each project with something waiting,
with **Open**).

**In a project**, the **◆ Waits for you** band at the top of its tab lists that project's waits, each as a question
with a button for each answer. The band shows three; **and n more** opens the **Waits** window with every one. Below the
band, the view also says what waits on others, on the lead, and on Theseus, so you can see it without it being counted
as yours.

The waits you meet most often are:

| The question | What to do |
|---|---|
| Is the plan for … what you want built? | Read the spec; accept or send back |
| … says it is finished. Accept its report? | Read the report; accept or send back |
| Start new work, …? | Read the proposal; approve or reject |
| A session's question | Press the answer you want |
| … is paused by you, and a session asks to start it | **Let it start** or **Keep it paused** |
| … was paused after several runs in a row with no progress | **Let it run again** or **Leave it paused** |
| … stopped at its spending limit | **Change the limit…** |

## Answer a session's question

A session that needs your answer asks it on the board as well as in its tab, with its options listed. Each option is a
button that names what it does.

**To answer**, press the option you want: **Answer: <option>**. If none fits, **Answer in my own words…** lets you
type a reply; use it as a last resort, because a listed option tells the session exactly what to do. Your answer goes to
the session as its next turn: typed into its tab, given to a headless run when its turn ends, or given with the start
that resumes a session that has ended. A card you stopped or paused keeps the answer until it next runs.

**If the session is waiting at a prompt in its own tab**, **Answer it** brings the tab forward so you can answer there.

A question Theseus guessed from the end of a session's turn, because the session did not ask it properly, says so and
offers **Not a question**.

## Review a proposed workstream

A session that thinks part of its work belongs in a separate workstream writes a short brief and proposes it.

- **In a project**, the card is made at once under the objective it names, because inside a project the cards are the
  sessions' to manage. You review the objectives and the specs, not the cards.
- **On the ordinary board**, nothing exists until you approve. The proposal shows in **Proposed** with **Review…**,
  **Open brief** and **Reject…**.

Approving a proposal never gives permission for a tracker item, a branch, a push or a pull request beyond what the
project's own branch rules already grant. [Chains and proposals](chains.md) explains links, hand-overs and proposals.

## See and manage locks

Many sessions share one machine, and some jobs cannot safely run two at once. Two test suites that each start a SQL
Server container starve each other and fail in ways that look exactly like real bugs. So Theseus holds the machine's
shared resources (test containers, build slots, a source tree's build output, docker compose projects, ports, the
shared docker stack, the local model server) and grants them in queue order.

Sessions ask for locks themselves; you do not need to. Heavy runs go through a lock script that works out from the
command what it needs, and releases it however the run ends, even on Ctrl-C.

**To see who holds what**, press **F8** for the **Locks** panel. Each resource folds to one line, such as *free* or
*held by 2 · 3 waiting*; unfold it to see each hold, how long, and the queue in order.

**To act on a lock**, use the Locks panel. Only you can reorder a queue, cancel a request or release a hold. Sessions
never ask a holder to give way and never stop another session's process.

**To notice trouble**, watch the lock count on the toolbar. It turns amber when a hold has lasted over 90 minutes, when
a session holding a lock has gone idle for 30 minutes, or when a test container is running that no session owns.
Nothing releases a hold by itself; you decide.

If Theseus is not running, nothing is granted, and sessions wait. [Locks](locks.md) lists every resource.

## See your time

Theseus measures time itself, so sessions never have to estimate it. It keeps two clocks, never added together:

- **Attended**: you at a card, with its tab or window in front and input in the last five minutes.
- **Machine**: a card's sessions working, less any time spent waiting for a lock.

**To see your time**, choose **File > Time…** (**Ctrl+J**). Pick a range (Today, This week and so on), narrow it to a
project or card, and group the rows the way you want: by project, card, day, week, tracker issue or clock.

**To log time to your tracker**, tick the rows and choose **Copy as worklog text**. It copies a line per issue per day,
ready to paste into the session that logs it. Theseus itself never writes to your tracker.

**To export**, use **Export to Excel** (**Ctrl+E**). **File > Day report** reads one day's runs, and **File > Morning
standup** (**Ctrl+Shift+J**) says where each work item the cards touched since the last working day stands.
[Time](time.md) defines every column.

## Give a card a recurring job

A **duty** is an instruction Theseus gives a card again and again, such as "check for new bugs and update the
register" every two hours. Theseus keeps duties itself, so they survive a restart, and you can see, pause and change
them, which you cannot do with a loop running inside a session's tab.

**To add a duty**, choose **Duties…** on a card's menu, then **Add…**. Give it an instruction and a cadence: every so
often (at least every five minutes), or at set times of day. Sessions can set duties too, and a duty you set is yours
alone: no session can change it.

When a duty comes due, the card's state decides what happens. An idle card is handed the instruction as its next turn;
a card that is not running is started with it; a busy card or one waiting on you is left until it is free; a paused or
blocked card is skipped. Runs missed while Theseus was closed run once, never in a burst. A duty pauses itself after
three failed runs in a row.

**To see every duty**, choose **Tools > Duties…**.

**To keep a project moving overnight**, switch on its **overnight queue**: tick **Resume idle cards** in its **Project
properties**, on the **Lead and branches** tab. The queue wakes a card that has sat idle for 30 minutes with unfinished
work, as long as nothing about it waits on you and it is not held at a gate. It never starts a card that is not running,
and it wakes each card at most six times a day. It is off for every project until you switch it on.

**To leave a project running with nobody at the desk**, tick **Run this project unattended** in its properties. Sessions
then park their questions on the board instead of waiting in their tabs, finished cards end themselves, and a turn cut
off by a network error is tried again. [Duties](duties.md) has the details.

## When a card keeps failing

A card that fails in a loop is paused by a **circuit breaker**: after three runs in a row that crash, that make no
progress (no commit, record, tick or report), or that fail with the same error. It shows in Waits for you as "paused
after several runs in a row with no progress". **Tools > Paused after failing runs…** lists every such card. Only you
can let it run again.

Headless runs can also have **budgets**: a limit on cost, tokens or time per run, and on cost per card or per project
per day. Every limit is off until you set one, in **Tools > Options** or for a single project.

## Keep Theseus up to date

Theseus checks for a newer release a minute after it starts, then every six hours. When there is one, a yellow bar
appears under the toolbar:

- **Update and restart** downloads it, checks it against its checksum, keeps a copy of your data, installs it and
  opens Theseus again. Your running sessions are not touched.
- **Skip this version** sets it aside until a newer one comes.

**To check at once**, choose **Help > Check for updates**. **To try work before it reaches main**, switch on
**Pre-releases** in **Tools > Options > General**. **If an update goes wrong**, **Tools > Options > Advanced > Restore
from snapshot** puts your board and settings back as they were at any of the last fourteen starts or updates.
[Updates](updates.md) has the rest.

# Part 3: How the agentic software factory works

## The idea

An agentic factory is a way of building software in which AI agents do most of the work of every stage and people set
direction and make the decisions that matter. It is called a factory because work passes through the same stations
every time, and each station leaves a record that the next station, and any person, can read.

It is not "ask a chatbot to write some code". Four things make the difference:

- **Work is broken into stages, and each stage writes a file.** Nothing important lives only in a conversation.
- **Stages have gates.** A stage does not pass because an agent says it is done. It passes on measured evidence, or
  on your decision.
- **Agents do not judge their own work.** A different session reviews and tests it, using scenarios the builder never
  saw.
- **Many sessions run at once**, sharing the machine through locks and handing work to each other through links.

The methodology behind it is called **Objective-Driven Agentic Development**: work is planned from outcomes, not from
a list of tasks.

## Projects, phases, objectives and criteria

A project has one **objective**: the outcome it exists for, in a paragraph. Under it are **acceptance criteria**:
observable facts that will be true when the objective is met. "Nine in ten test customers complete payment without
help" is a criterion. "Finish the payment page by Friday" is not, because it is a date, not a fact you can check.

The project is split into **phases**, worked in order. Each phase holds **objectives**, each with its own criteria, and
each phase has an **exit gate** that says who decides the phase is done, and on what evidence.

Each objective is served by one or more **workstreams**: pieces of work, each shown as a card, each with its own short
name (its **slug**), its own branch and its own records folder. An objective is **done** when every one of its criteria
is ticked, and a criterion is ticked only on evidence, with a pointer to what shows it is met.

```mermaid
flowchart TB
  P["Project objective<br/>and its acceptance criteria"] --> PH1["Phase 1<br/>with its exit gate"]
  P --> PH2["Phase 2<br/>with its exit gate"]
  PH1 --> O1["Objective 1.1"]
  PH1 --> O2["Objective 1.2"]
  O1 --> C1["Criteria:<br/>ticked on evidence"]
  O1 --> W1["Workstream:<br/>slug, branch, records"]
  O2 --> C2["Criteria"]
  O2 --> W2["Workstream"]
  O2 --> W3["Workstream"]
```

The diagram shows the shape of a project, from its objective down to the workstreams that do the work.

Why objectives rather than tasks? Because agents make many small decisions on their own. A task list says what to do
but not why, so an agent that meets something unexpected has nothing to decide against. An objective with criteria
says what success looks like, and lets an agent, a reviewer and you check the result against the same words.

All of this lives in `project.md`, a file people and agents both read. It has a fixed shape, so Theseus can read it
too: a title, a `Kit:` line naming the method version, a `Primary branch:` line, the objective, the criteria, a table
of repositories, then each phase with its objectives, and a Decisions table at the end. Each objective has a `Pipeline:`
line and a table of the workstreams serving it. Under a criterion, a `Waiting: owner: …` line says it waits on you, and
an `Evidence: …` line says what met it. A file that does not follow the shape is shown as unreadable, with the line
and the reason, never guessed at.

When you change the requirements and work goes back to research, a new **round** begins. The round is recorded with the
reason in your words, so an objective that is reopened is never mistaken for one that was never finished.

## The lead and the workstreams

Every project has a **lead**: one card whose session coordinates the project. It starts first when the project starts.
It plans objectives that have no workstream yet, proposes the workstreams the work needs, starts and restarts them, and
chases what waits on other people. Inside a project, a session may start, stop, pause and resume every card of the
project except its own, so the lead can run the project without you clicking through it.

The other cards are **workstreams**, each doing one piece of work through a pipeline. A workstream does not wait idly
when it is finished: once its report is in, it writes its handover and ends. If there is more work for it, the lead
restarts it with an instruction, which shows on its card so you can see who gave it work and why.

Some limits hold however the lead behaves. A card you paused is never started by a session: the request becomes a
question for you. And a session never touches another project's cards, or cards that belong to no project.

## Pipelines and stages

A **pipeline** is the ordered list of stages a kind of work goes through. There are three.

**freeform** is for ad hoc work: one stage, no gates. A card, a session and its handover notes. It is how every card
outside a project runs.

**feature** is for a new capability or a change in behaviour. It has seven stages:

| Stage | What it produces |
|---|---|
| **research** | `research.md`: what exists, what the change touches in each repository, earlier decisions, options and trade-offs. No code changes |
| **spec** | `spec.md`: what the change must do from the user's side, as criteria a test can decide; what is out of scope; which hidden scenarios apply, by name only |
| **plan** | `plan.md`: the steps, the files, the tests to write first, the risks, and how each step will be checked |
| **implement** | Tests first, then the code, on the workstream's branch; `implementation.md` lists every difference from the plan |
| **verify** | `evidence.md`: the build and test results for each repository, and each hidden scenario's result. Done by someone other than the builder |
| **review** | `review.md`: findings against the spec, the repository's own rubric and the method's coding rules |
| **compound** | `lessons.md`: what the method caught, what it missed, and what to change. Proposals only; you decide |

**bug** is for behaviour that differs from what was decided. It is shorter. It starts with **reproduce**: a test that
fails for the reported reason, committed on its own before any fix, so "it failed before and passes after, and was not
changed in between" is a plain fact anyone can check. If the fix needs a rule the code does not already state, a
**rule** stage writes it down in a few numbered lines, and you approve it, just as you accept a feature's spec. Then
**fix** makes the smallest change that passes the test, and **verify** checks it independently. Review and compound
follow only when a rule was written, because a new rule is new behaviour.

```mermaid
flowchart LR
  RE["Research"] --> SP{{"Spec:<br/>you accept it"}}
  SP --> PL["Plan"]
  PL --> IM["Implement:<br/>tests first"]
  IM --> VE{{"Verify:<br/>independent,<br/>evidence must pass"}}
  VE --> RV["Review"]
  RV --> CO["Compound:<br/>lessons"]
```

The diagram shows the feature pipeline. The two six-sided boxes are the stages that cannot pass on a session's word.

Theseus does not take a session's word for where it is. It works out each stage from the records folder: a stage is
reached when its file exists. A stage may be skipped only where the pipeline allows it, and the session must say why.
The spec and the verify stage are never skipped.

## The spec gate

The spec is where you decide what "right" means. A session that has written its spec stops and waits. It plans only
once you have accepted the version on disk. Approval of something else, or "looks fine", is not acceptance.

Your acceptance is recorded by Theseus, by the content of the exact version you accepted, together with when, by whom
and how. It is not a line in the spec, because a session can write any file it likes, and a line in a file would be
something a session could forge. Because acceptance is tied to the content, a spec changed after you accepted it waits
for you again.

A session that writes past an unaccepted spec stays shown at the spec, marked "ahead of your gate". It cannot move on
in the record, whatever it does in its tab.

Inside a project, the spec (a bug's rule) is one of only two gates that are yours. The other is the pull request that
takes the project's primary branch into main. Everything in between (plan, build, verify, review, starting the next
workstream) runs without you, on evidence.

## Independent review and tests

Whoever writes the code also writes its tests, and both share the same blind spots. A test written by the builder tends
to assert what the builder believed, including what it got wrong. So the builder never judges its own work.

In a project, Theseus makes sure of this itself. When a coding step says its change is ready, Theseus makes and starts
two cards beneath it:

- A **Review** card, a session that did not write the code. It reads the change against the step's brief, its spec,
  the repository's rubric and the method's coding rules, and checks every changed file for clear names, small classes,
  and comments that disagree with the code or record history.
- A **Tests** card, which runs the full test suite and the hidden **holdout scenarios** that name the step, in its own
  throwaway copy of the code. It may deliberately break the change in that copy to show the tests catch it.

If either finds something, the builder is told what to fix, and Theseus runs another pass. It repeats until a pass finds
nothing and every test passes. After five passes that do not settle, the step is paused and you are asked.

```mermaid
sequenceDiagram
  participant B as Builder card
  participant T as Theseus
  participant R as Review card
  participant X as Tests card
  B->>T: change is ready
  T->>R: start a review pass
  T->>X: start a test pass, in a throwaway copy
  R->>T: findings
  X->>T: results and scenario verdicts
  alt Something to fix
    T->>B: what to fix
    B->>T: fixed, ready again
  else Nothing to fix, every test passes
    T->>B: checks passed: merge and report
  end
```

The diagram shows one step's checks, pass by pass. The builder learns only the findings, counts and one-line verdicts.

**Holdout scenarios** are end-to-end checks the builder never sees. The name comes from machine learning, where a
holdout set is data kept back so it can test the result honestly. If the builder could read the scenarios, it would
build to pass them, and passing them would prove no more than its own tests. So the scenarios live in a separate
private repository. A spec names the scenarios that apply by name only. Only a verifier or a Tests card reads and runs
them, and it reports back only each scenario's name, pass or fail, and one line. A scenario that names a piece of work
must be run before verify can pass: if nobody can run it, the stage stays open, so the gap shows instead of being
passed over.

The **holdout guard** enforces the separation on every tool call: a session without the verifier or scenario-writer
role is refused when it reaches into a holdout folder. Scenarios are written by a **scenario writer**, the one kind of
session allowed to write there, and it writes scenarios and never code. For a card outside any project,
**Independent check…** on its menu starts a verifier for it on demand. [Verifying with holdouts](holdouts.md) has the
details.

## Reports, and how accepting one meets criteria

A workstream ends with a report, `REPORT.md`. Its first line, the **Delivers** line, names the criteria it met by
number: `Delivers: 1.1.1, 1.1.3` means criteria 1 and 3 of objective 1.1. The report also gives a verdict (done,
partial and so on), the evidence for each criterion, what was done, and two sections that matter to you: **Decided
without the owner**, every choice it made on its own with the option it passed over, and **Waiting on the owner**.

A report is a claim until it is accepted. When it is, Theseus ticks exactly the criteria its Delivers line names, each
with the report as its evidence, and marks the objective Done once every one of its criteria is ticked. A number the
file does not have is reported, never guessed at.

```mermaid
flowchart TB
  R["Session writes REPORT.md,<br/>Delivers line first"] --> K{"Between two steps<br/>of an objective?"}
  K -->|yes| TH["Theseus accepts it once the<br/>step's review and tests agree"]
  K -->|no| OW(["You accept it<br/>on the board"])
  TH --> TK["The criteria it delivers are ticked,<br/>with the report as evidence"]
  OW --> TK
  TK --> D{"Every criterion of<br/>the objective ticked?"}
  D -->|yes| DN["Objective Done"]
  D -->|no| OP["Objective stays open"]
```

The diagram shows what happens to a report once it is filed. Only what the report names is ticked, and only once it is
accepted.

## Deciding, recording, or parking

Sessions meet choices all the time, and most do not need you. A session that stopped to ask about each one would spend
most of the night waiting. So when a session meets a choice, it goes down a ladder of three rungs:

1. **Is it yours alone?** Some decisions never belong to a session: merging into main, deleting anything, creating a
   tracker item, accepting a spec or a report, changing a standing rule, machine-wide settings, production, secrets,
   customer data, and product decisions the brief leaves open.
2. **If not, decide and record.** The session takes the option it would recommend, as long as it keeps every rule, can
   be undone before the change merges, changes nothing you have accepted, and rests on facts it has checked. It records
   the choice in the project's Decisions table and lists it in its report, so you can overturn it at review.
3. **Otherwise, park.** The session writes the question with its options and its recommendation, shows it to you on the
   board, and carries on with everything that does not depend on the answer. When nothing is left, it commits what it
   has, reports as partial, and stops. Your answer starts it again.

A session never ends a turn on a question written only in prose, because an ended turn looks finished on the board.

## Branches: a primary per project, a branch per workstream

Each project has one **primary branch** off main, named by you, such as `dana/checkout-redesign`. Each workstream
branches off the primary as `<you>/<workstream>`, such as `dana/payment-step`. (It cannot be
`dana/checkout-redesign/payment-step`, because git stores a branch as a file and cannot also make it a folder.) A
workstream that changes several repositories uses the same branch name in each, with a worktree for each.

When you grant it in the project's properties, workstreams branch, push, merge the primary into their own branch, and
merge their branch into the primary, all without asking. Before merging into the primary, a workstream's full test
suite must pass and its review must be done; then the suite runs again on the merged result, and the merge is pushed
only if that passes. The primary must always be green, because every other workstream branches from it.

One pull request takes the primary branch into main, and **only you complete it**. The trunk guard refuses any session
that tries to push to main, or to merge, approve or abandon a pull request into it. "Go ahead" or "carry on" is never
taken as permission for this.

```mermaid
gitGraph
  commit id: "main"
  branch dana/checkout-redesign
  checkout dana/checkout-redesign
  commit id: "primary begins"
  branch dana/payment-step
  checkout dana/payment-step
  commit id: "payment step built"
  checkout dana/checkout-redesign
  merge dana/payment-step id: "payment step merged"
  branch dana/error-messages
  checkout dana/error-messages
  commit id: "error messages built"
  checkout dana/checkout-redesign
  merge dana/error-messages id: "error messages merged"
  checkout main
  merge dana/checkout-redesign id: "you merge the PR"
```

The diagram shows two workstreams merging into the project's primary branch, and the one merge into main that is yours.

Clones stay on main and are only pulled; work happens in worktrees. Builds reach your CI already known green on your
own machine, because CI agents are shared. When the primary's pull request completes, the worktrees and branches are
cleared away, asking you before anything is deleted.

## What Theseus does, and what the sessions do

The split between Theseus and the sessions is deliberate, and it explains most of how the factory behaves.

**Theseus never writes code and never decides anything that is yours.** It launches, resumes and stops sessions. It
measures time. It holds the machine's locks. It works out each piece of work's stage from its records. It records your
acceptances and confirmations. It writes the structured lines of `project.md` through its own tools, refusing any edit
that would leave the file unreadable. It makes the Review and Tests cards. It shows each question with a button per
answer, and delivers your answer.

**The sessions do the work.** They research, write specs and plans, build, test, review and verify. They write the
records and the reports. They say which stage they are in, ask for locks, and ask you questions through Theseus. They
never measure their own time, never record your acceptance themselves, and never change the board without going through
you or through rules you set.

```mermaid
flowchart LR
  subgraph T["Theseus"]
    direction TB
    T1["Launch, resume, stop"]
    T2["Measure time, hold locks"]
    T3["Work out each stage<br/>from the records"]
    T4["Record your acceptances"]
    T5["Ask you, deliver<br/>your answer"]
  end
  subgraph A["Sessions"]
    direction TB
    A1["Research, spec, plan"]
    A2["Build and test"]
    A3["Review and verify"]
    A4["Write records<br/>and reports"]
  end
  A4 -->|"files on disk"| T3
  A4 -->|"report filed"| T4
  T1 -->|"instructions"| A1
  T5 -->|"your answer"| A2
```

The diagram shows the two sides. Every arrow between them goes through a file or one of Theseus's tools.

The rule behind the split is simple: **a file a session can write is a claim**. Anything that must be true (a spec
accepted, a report confirmed, a lock held, a time measured) is recorded by Theseus, outside anything a session can
write. That is why your acceptance happens on the board and not in a tab, why stages come from records and not from
what a session says, and why the guards sit on every tool call rather than relying on instructions.

## Why it is built this way

Each rule in the method exists because something went wrong without it.

- **Gates exist because an agent is the worst judge of whether it is finished.** It cannot tell "I believe this is
  done" from "this is shown to be done". A gate makes that difference explicit.
- **Independent checks exist because builders' tests share builders' blind spots.** A test that asserts the
  implementer's own wrong words passes happily.
- **Holdout scenarios exist because a test you can see is a test you can build to.**
- **Records live outside the code** so that every session sees the same spec the moment it is written, and none of your
  process ends up in a repository other people clone.
- **Stopping never kills** because a killed session leaves no handover, and the next session starts blind.
- **Figures are never invented.** Where a number is not known, the record says `[not recorded]`. Agents asked to
  record how long a stage took wrote estimates, so stage times come from log lines and commits.
- **Some decisions stay with a person** because getting them wrong is expensive, hard to undo, or reaches people
  outside the project: merging into main, accepting specs, production data, secrets, deletes and new scope.

The method improves from its own use. Every feature ends with a compound stage that proposes changes to the method.
You decide which to accept, and accepted lessons make the next method version. A project names the version it follows
on its `Kit:` line, so a change to the method never reaches a running project unannounced.

Some parts are still proposals: the full definitions of the autonomy levels between "a person starts every stage" and
"unattended up to the pull request", a shaping pipeline for the work before a spec, the evidence check and holdouts
running in CI, and Theseus on macOS and Linux. Where you need them before they exist, the plugin covers the method on
any system.

## Where to go next

- [The software factory guide](factory-guide.md): the method in full, with a diagram for every concept.
- [How Theseus works](how-theseus-works.md): the app's parts and how they talk to each other.
- [The board](board.md), [Cards](cards.md) and [The project view](project-view.md): every button and view.
- [Starting and stopping](starting-and-stopping.md), [Locks](locks.md), [Time](time.md), [Duties](duties.md) and
  [Updates](updates.md): the reference for each task in Part 2.
- [Keyboard shortcuts](shortcuts.md): every key.

Press **F1** in Theseus to open the help pages in your browser.
