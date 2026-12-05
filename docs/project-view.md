# The project view

[Help home](index.md)

A project's view shows where the project is without asking any of its sessions. Open it by double-clicking the
project card, pressing Enter on it, choosing **Open** on its menu, or **View > Open project**. It fills the main area;
the drawer, the side panels and the status bar stay.

## Getting back and across

**← Board** at the top left, **Alt+Left**, or **View > Back to the board** goes back to the board. Next to it is a tab
for each project that reads, its stacked-card mark in the project's own colour; click one to open that project. A tab
whose project has anything in **Waits for you** carries a small amber dot, and its tooltip says how many ("3 waiting
for you"). **Esc** clears what is selected; it does not go back.

To get here from the board without choosing a project, press **Projects** on the toolbar or choose **View > Project
view**: it opens the project you last opened, or the first, and the tabs take you to the others.

## Where the project is

Under the tabs are the project's mark in its colour, its title and the word PROJECT, as on its card on the board, then
one sentence saying where it is: how many pieces of work it has across how
many objectives, how many are done, busy, waiting on you, waiting for their holdout check, stuck or still to do, which
session is working on what, and what comes next. Six counts follow, zeros included: "waiting on you" counts the lines of
**Waits for you**, the same number its heading and the sentence give, and choosing it shows the boxes those lines name.
The project card shows the same sentence and the same counts, leaving out the zeros. What Theseus is doing itself, such
as checking builds, is said on a line under Waits for you and is not counted in it. The colour is changed in **Project properties…** on the project
card's menu.

While something waits on you, a band lists it: **Accept the spec of …** opens that piece of work, selects its spec and
asks you to accept it, naming the version; **Answer … in its terminal** brings that session's terminal forward.
The same ask of the same person is one line, however many criteria or pieces of work it holds up: a line that several
criteria share says how many, and in which objectives. Only what waits on you is counted. A criterion's ask of someone
else, written `Waiting: on <who>: …`, is said on a line of its own under the band, **Waits on others**, and an ask in a
phase that has not started is held under that phase's heading in **Objectives only**. An objective with no workstream
yet waits on the project's lead, which plans it, so that is said under the band too and not counted. However much
waits, the top of the view takes at most part of its height and scrolls, so the work below always has room.

The band shows the first three lines; **and n more…** opens the **waits checklist**. So does **Respond…** on a
criterion's line, on an objective's banner, on the others' line and on a phase's held line, with those waits already
ticked. The checklist lists every wait, grouped by what it asks, each saying whom it waits on and which objectives and
criteria it covers; ticking a wait ticks its criteria. Its command bar acts on what is ticked: **Answer…** records one
answer for every ticked wait as a decision in project.md and clears them; **Mark done** records them as done and clears
them; **Ask the lead** gives them to the lead's session as its prompt and brings its tab forward; **Go to objective**
shows the one objective they concern; **Reassign to…** puts them on someone else, or back on you. An action that cannot
apply says why on hover. **Select all** (Ctrl+A) and **Clear** tick and untick everything; Space ticks a row; Esc closes.

With the "waiting on you" chip on, the view shows as many things as the chip says: the waits that have no piece of
work yet are listed at the top, and in **Objectives only** every objective a wait concerns is shown.

## The overview report

**Overview report** (Alt+O), above the sentence, writes one document a reader new to the project can follow, made from
its records and the board as they stand: what it is for, how it fits in, where the code is, the plan at a glance as two
diagrams, every phase and objective with its criteria and each workstream's report, the design decisions, the diagrams
the workstreams wrote, what blocks it, what was built and learnt, what is next, the words it uses, and every file it read.
It is written as `overview\OVERVIEW.md` in the project's home folder and opens in the Report window, with nothing to
accept. **Save as PDF** there prints it to `overview\OVERVIEW.pdf` beside it, with the diagrams drawn, using the Edge on
this machine with no network. A project whose home has no remote is marked confidential.

Two parts of the report are a session's prose rather than facts read from the records: how the project fits in, and its
design decisions in short. **Ask the lead to write its prose** gives the project's lead session a brief to write them in
`overview\notes.md`. That file keeps a snapshot of the records it was written from, so a later report says what has
moved since and asks for a refresh.

## The marks

Every stage says where it is in a mark and a word, so nothing depends on colour alone:

| Mark | Word |
|---|---|
| ✓ | Done |
| ◆ | Waiting on you |
| ● | Busy |
| ⚠ | Stuck |
| ◐ | Holdouts not run yet |
| – | To do |

A stage is stuck only because of its records or the card's **Blocked** mark, never because time has passed. Busy and a
session waiting on you come from the session itself.

## The boxes

Time runs down the page. Each box is a **piece of work**: a row of the project's file, shown by its name, with the
workstream that works it, its kind (feature, bug or freeform), its objective, and a line saying where it is.

- **Folded** (▸, the first time you open a project), a box shows a strip of its stages, each with the first three
  letters of its name. Hover over one for its state.
- **Open** (▾), a box shows its stages as a chain, then what you can do: **View spec** and **Accept spec…** while a
  spec waits on you, **Independent check…**, **⧉ Focus** the workstream's terminal, **▶ Start** or **■ Stop**, and
  **Open records**. Start, Stop, Focus and Verify act on the workstream's current piece of work only.

When another card of the project gives a card work, by starting or resuming it with an instruction, its box says so:
**← <that card>: <the instruction's first line>, <time>**. While the session that start opened is open, the box reopens
at its build or fix stage, until the card reports back after it and you have not rejected that report; a spec piece
reopens at its own last stage, leaving what it handed on. A later run for something else shows it no more.
Properties shows the whole instruction under **Handed in**.

Right-click a stage, or press Shift+F10 or the Menu key on it, for **Properties** and that stage's own actions.

The project's lead session is named at the top, **Lead: … · idle**, with **⧉ Focus** beside it. **Focus lead session**
on the **Workstream** menu, **Ctrl+L**, and the first icon in the toolbar do the same: they bring the lead's terminal
forward, and are disabled, saying why, while it has no session.

Three small icons follow, each named in its tooltip: **Collapse all** folds every box, **Expand all**
opens them all (with the headings of a round's states), and **Open what needs attention** opens what is busy,
waiting on you, stuck or waiting for its holdout check, and folds the rest. Grouped by objectives, they fold and open
the headings too, and Open what needs attention opens the headings on the way to what needs you. Each project keeps
its boxes and headings as you leave them, across restarts. Nothing opens or folds by itself: a folded box that starts
waiting on you stays folded and says so in its status line and strip.

## The spec window

**View spec**, beside every **Accept spec…** (a box, its stage, Properties, a line of Waits for you) and in the
**Workstream** menu, opens the spec in its own window, which can be resized and opens
where you last left it. It is titled with the piece of work and the spec's version. **Preview** shows the spec drawn,
**Source** its Markdown as written; **Ctrl+F** finds in it, and **Enter** or **F3** finds the next match. **Accept spec…** at its
foot accepts the version on screen, after the same question, which names the card Theseus then tells and says whether it
will be started; it is disabled, saying why, once that version is accepted. Accepting tells the card: a running session
with its next turn, a stopped card started and told to carry on to the plan. When you say "accept" in the session's tab
instead, the session reports it, and the box shows **You accepted this in <card>'s tab: Confirm…**: only your confirmation
on the board accepts it. **Properties** shows the record: the version, when, by whom, and how ("on the board", or "said in
<card>'s tab, confirmed on the board").
The window follows its file: a spec changed on disk is drawn again and says so, and one changed since it was drawn is
drawn again before it can be accepted. **Accept spec…** stays disabled until you have scrolled to the end of the version
on screen; the foot says so. **Send back…** beside Accept asks for your reason, which is required, then sends the version
on screen back with it: the reason is the card's next instruction, a running session is told with its next turn, and a
stopped card is started with it unless you paused or held it. The card shows **Sent back: <reason>** until it reports
again, and the send-back is in `events`. The gate waits for its next version; **Don't send it back** puts the reason away. A bug's
rule has the same window and buttons. **Open in editor** opens the file itself; **Close** or **Esc** closes the window.

### Diagrams

A diagram written in Mermaid, in a fenced block marked `mermaid`, is drawn wherever Markdown is shown: the spec, report,
proposal and records windows, and a Markdown box's **Preview**. Theseus draws it with Microsoft Edge, which comes with
Windows, and its own copy of Mermaid, with no network. It follows the theme, including a contrast theme, and the screen's
scale, and is drawn again when either changes; each drawing is kept, so a document opened again shows at once. A screen
reader reads the sentence before the diagram as its name. **Show code** shows the Mermaid under the picture, and **Copy
Mermaid** copies it.

A diagram that does not draw shows its code, a line saying where and why in plain words, and Mermaid's own message.
A session that reports a document with one is told which, and why, when it reports; Theseus does not accept a report
between an objective's steps while one of its diagrams does not draw; and `gates` names any diagram in a spec that does
not, though you can still accept the spec. A report's **Accept** waits until every diagram in it is drawn or shown as code,
and you have scrolled to its end. Without Edge, diagrams are shown as code and say so.

A session in a project creates a new workstream naming the objective it serves, its records folder, its branch and its
repos; the card is made at once and its row written under that objective, with branch `none` and repos `read-only` when
it names none. One naming no objective, or one the file does not have, is refused and nothing is made. A session's start
of a card you paused waits in **Waits for you** with **Allow or refuse…**. A verifier card's row
is written too, under the checked card's objective, its records folder named verify- and the checked one's.

## Writing prompts

The prompt boxes (a new workstream's prompt, Setup's two, and Settings' identity, standing, continue and stop prompts)
and Add objective's criteria take Markdown. The bar above each inserts it: **B** bold (**Ctrl+B**), **I** italic
(**Ctrl+I**), **H** a heading, a bulleted list, a numbered list, a check box, code, and a link (**Ctrl+K**). Bold,
italic, inline code and the line buttons take their Markdown off again when pressed on it. **Write | Preview** shows the text drawn. What is saved is exactly what is
typed; the bar only types Markdown for you.

## Group by

The two tabs over the page, **Rounds and work | Objectives only** (the arrow keys move between them), or **View > Group project by**, choose
how the boxes are laid out.
Each project keeps its own choice, across restarts.

- **Rounds and work** shows each round, and in it the pieces of work in the order of the plan: phase by phase, and
  under each phase a heading for each objective, such as **3.5 The layers exist · Under way**. An objective project.md
  marks Done starts folded, naming what it holds; the rest start open. Each box says its state in words on a line of its
  own. A piece another handed work to sits under its own objective, not beneath the piece that handed it on; its
  Properties say who handed it work and what it handed on.
- **Objectives only** shows every phase of the project's file as a heading, in file order, such as **Phase 3: Sound
  architecture · Under way · 4 of 7 done**, with its exit gate. Under each phase, every objective is a heading: its
  number, title and state, such as **3.5 The layers exist · Under way**, how many of its criteria are met, and the counts
  of its pieces of work; one with no card in its workstreams table says **No work started yet**. The state is the one project.md writes at
  the end of the heading: **Done**, **Under way**, **Next** or **Later**. Theseus never works one out. Where the file
  and the work disagree, the heading says so in words: an objective marked Later that a session is working on, or one
  marked Done with criteria not ticked. Under each objective are its pieces of work, as the same boxes, with the same stages, buttons and
  Properties. Pieces linked into the project but listed in no project file come last, under **Not in project.md**;
  each of their boxes, and its Properties, offers **Add to project…**, which opens the board's window with this project
  chosen, and once added the box moves under its objective.

Headings fold and open with their chevron; a phase or objective project.md marks Done starts folded, and the view opens
at the first phase that is not Done. A box whose row in project.md begins **Added &lt;date&gt;** shows an **Added**
tag with the date, and one beginning **Rework of &lt;what&gt;** a **Rework** tag, with what it reworks on hover. No line is drawn
between boxes, so a box says what lines would: **← handed on from …**, **→ handed on to …**, and,
where the same workstream moved on to another objective, **┈ worked on after …** and **┈ then worked on …**.

Click an objective heading to show it in Properties: its pieces of work, its criteria with ☐ or ☑, and **Rename
objective…**, which changes its title. Click a phase heading to see its exit gate and objectives, with **Add objective…**, which adds one at the
end of that phase. Sessions add work where it belongs instead: after the objective it follows, with the rest of the
phase renumbered and the move recorded in the Decisions table. Right-click a heading, or press Shift+F10 or the Menu key on it, for the same.

## The links

- A piece's Properties list its links: the piece that handed it work, the pieces it handed work to, and the piece its
  workstream then worked on.
- **↩ reported back to …** on a box: that workstream reported back to the piece it came from. A report that was lost is
  shown in the Stuck colour.

A button that cannot act now is shown disabled, and hovering over it says why, such as "No holdout scenarios for this
project yet". Where there is a way on, it is offered beside the button as a link, such as **Write scenarios…** or **Set the
holdout folder…**.

## The Properties pane

Click a box's name or status line to select the piece of work, or a stage to select the stage; from the keyboard, Tab
to a box's name or a stage and press Enter. The pane on the right shows its state in words, where its records are, its
workstream, its links with their state, and what you can do. For a piece of work in an objective, the pane also lists
the objective's criteria, ☑ met and ☐ not yet. A tick cannot be clicked: a criterion is ticked when you accept the
report that delivers it, and hovering says so. **Rename objective…** changes the objective's title. Its criteria's wording is edited in project.md itself.

Drag the splitter to resize the pane, or double-click it to put it back to its first width. The width is kept across
restarts and for every project.

When the window is too narrow for the boxes and the pane side by side (such as the narrowest window with the Live
sessions panel open), the pane steps aside: the boxes take the whole width, and the status bar says **Properties
hidden: the window is too narrow**. Selecting something then opens Properties over the right of the view; close it with
**×** or Esc, and what you selected stays selected. Make the window wider and the pane comes back beside the boxes, at
the width you left it.

## Selecting and copying text

The page's text is selected as in a document. Press on any text, or beside it, and drag: the selection runs from that
letter to the one under the pointer, across headings, criteria, chips and lines. Shift+click extends it, and a click
clears it. A drag never presses a button, link or heading it starts on or passes over; a heading is selected or folded
only by a click.

The page has three parts for this: the summary at the top, the boxes or objectives, and the Properties pane. Click in a
part, then press **Ctrl+A** to select all of it and **Ctrl+C** to copy it. Right-click text for **Copy** and **Select
all**. The copy is plain text in reading order: text on one row is joined by two spaces, a gap between blocks is a blank
line, indented text stays indented, and a criterion's box is `[x]` or `[ ]`. Icons and the words on command buttons are
left out. Text folded away is not copied. Each tab of **Project properties** is selected and copied the same way.

## Keys

| Keys | Does |
|---|---|
| Alt+Left | Back to the board |
| Alt+O | Makes the project's overview report and opens it |
| Esc | Clears selected text; otherwise closes Properties when it is open over the view; otherwise clears the selection |
| Ctrl+A, Ctrl+C | Select all of the part last clicked, and copy it |
| Tab | Moves through the chevrons, names, headings, stages and buttons in reading order |
| Enter or Space on a name or heading | Selects that piece of work or heading |
| Shift+F10, or the Menu key | A stage's or a heading's menu |
