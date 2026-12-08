# The project view

[Help home](index.md)

The project view shows where your projects are without asking any of their sessions. It fills the main area in place of
the board; the side panels and the status bar stay.

The toolbar starts with the views you are not in: **All projects** on the board, **Board** on All projects, and both on
a project's view. **Ctrl+0** or **View > All projects view** opens All projects; **Ctrl+B** or **View > Back to the
board** goes back to the board. To open one project, double-click its card on the board, press **Enter** on it, choose
**Open** on its menu, choose it in **View > Open project**, or click its name on All projects.

## The tabs

Along the top of a project's view is a row of tabs, one per project, for moving between them, tinted and marked with its
stacked-card mark in the project's own colour; the open tab is that colour solid. A tab whose project has anything in **Waits for you** carries a small amber dot, and its tooltip
says how many ("3 waiting for you"). Closed and archived projects have no tab.

| To | Do this |
|---|---|
| Open a project's tab | Click it, or press **Ctrl+1** to **Ctrl+8** for that tab's number, **Ctrl+9** for the last tab |
| Go to the next or previous project | **Ctrl+Tab**, **Ctrl+Shift+Tab** |
| Go back to where you were, or forward again | **Back** and **Forward** at the left of the tabs, **Alt+Left** and **Alt+Right**, or the mouse's back and forward buttons |
| Act on a project | Right-click its tab: **Start the project**, **Stop the project**, **Close project**, **Archive project** |

When the tabs do not fit, **‹** and **›** at either end scroll them.

On a project's tab, the toolbar and the **Project** menu act on that project: **Start the project**, **Stop the
project…**, and under **More**, **Close project…**, **Archive project…** and **Properties**. **Fold all** and **Unfold
all** fold and open every piece of work and every heading. On All projects these commands are greyed, and say to
open a project's tab. See [Cards](cards.md#projects) for what starting, stopping, closing and archiving a project do.

## All projects

All projects lays every project out as a grid: **a row per project, a column per stage**. The columns are **Research /
Reproduce**, **Spec / Rule**, **Plan**, **Build (Implement, Fix, Work)**, **Verify**, **Review**, **Lessons** and
**Done**, naming the stages of the feature, bug and freeform pipelines that share a column. Each piece of work is a card
in the column of the stage it has reached.

- **A card** shows its kind, its title, where it is and who acts next, and **the session doing its stage**: `⧉` and
  the session's card, or "No session running". In Verify and Review that is the step's Review or Tests card when one
  is running. Then its verifier, whether it reported back, its branch, and links for its pull request and CI, its pull
  requests, its Jira items and its records. **Focus** brings that session's terminal tab forward; beside it is the
  action that matters most now. **Enter** or a double-click opens the piece of work on its project's tab; right-click
  it for every action the piece has.
- **Every card is Collapsed, Expanded or All details.** Collapsed shows its title line and session mark only;
  Expanded, the default, shows the card as above; All details adds its objective, every stage with its state, what its
  session last said it was doing, and who it waits on. The three buttons at the right of a card's title bar set it,
  the pressed one being its size now, and **Space** on the card steps through them. Each card's size is remembered for
  its project.
- **A row's header** names the project, says if it is closed or archived and how much waits for you. Under that, a bar
  with a segment per objective in plan order, coloured by state (done, under way, next, later; its tooltip gives the
  counts), then the objectives in words, such as "Objectives 41 done · 2 under way · 3 next · 1 waits on you", the
  objectives under way by name, and the card counts. Click the name, or press **Enter** on the header, to open the
  project's tab. The chevron, or **Space**, folds the row to its counts.
- **A column's header** has a chevron, or **Space** and **Enter**, to collapse it to a narrow strip showing its icon,
  name and count; click the strip to open it again. **Done** starts collapsed. Every column keeps its header however
  narrow the window and wherever the grid is scrolled. Drag a header's right edge to resize the column, or
  double-click the edge to fit it to its cards. **Ctrl+Left** and **Ctrl+Right** on the header make it narrower or
  wider, and **Ctrl+Plus** fits every open column.
- **Show** over the grid filters the cards: **All**, **Running only** (only the cards a session is working on now),
  and a toggle per kind of work, each with its count. Running only and the kinds combine. Beside them, **Cards:
  Collapsed, Expanded, All details** puts every card in that size at once; one shows pressed when every card is in
  it.

**View > All projects layout** has **Show closed projects**, which gives closed and archived projects rows of their
own after the open ones, **Fold all rows** and **Unfold all rows**, and **Reset columns**, which opens every column at
its default width and collapses Done again, then **Collapse all cards**, **Expand all cards** and **Show all
details**, as the Cards buttons do. Reset columns leaves card sizes alone. The arrow keys move between cards.

## Where the project is

A project's tab starts with its mark in its colour, its title and the word Project, as on its card on the board. Then:

- **The lead line**: "Lead: <card> · <state>", with **Focus** (**Alt+S**) to bring the lead session's terminal forward.
  **Focus lead session** on the **Workstream** and **Project** menus, and **Ctrl+L**, do the same. Each is greyed,
  saying why, while the lead has no session.
- **Overview report** (**Alt+O**) and **Ask the lead to write its prose**: see
  [The overview report](#the-overview-report).
- **One sentence** saying where the project is: how many pieces of work it has across how many objectives, how many
  are done, busy, waiting on you, being checked, stuck or still to do, which session is working on what, and what
  comes next.
- **What waits for you**, then what waits on others, on the lead and on Theseus: see
  [What waits for you](#what-waits-for-you).
- **The phase strip**: a cell per phase, saying how far it has got. It scrolls across rather than wrapping; hover over
  a cell for its exit gate.
- **Tallies**: what the method has done so far: phase gates passed, specs you accepted, builds through review and
  tests, reviews written, and how many times the requirements changed.

When a clear-up has removed cards Theseus made and no longer needs, a line says so, with **Undo** (**Ctrl+Z**) while it
shows and **Dismiss**.

The top of the view takes at most part of its height and scrolls, so the work below always has room. The colour is
changed in **Project properties…** on the project card's menu.

## What waits for you

**◆ Waits for you (n)** is the most prominent block of the view, and says **Nothing waits for you.** when that is so.
Each line is a question, with who asked it and why it matters, and a button for each answer. Each button is labelled
with what it does, and its tooltip says what happens next. For example:

| The question | The answers |
|---|---|
| Is the plan for … what you want built? | **Read the plan and decide…**, which opens the [spec window](#the-spec-window) |
| … says it is finished. Accept its report? | **Read the report and decide…**, which opens the report |
| Start new work, …? | **Read the proposal and decide…**, which opens the proposal |
| A session's question, with the options it gave | **Answer: <option>** for each, and **Answer in my own words…** as a last resort |
| … is paused by you, and a session asks to start it. Let it start? | **Let it start**, **Keep it paused** |
| … was paused after several runs in a row with no progress. Let it run again? | **Let it run again**, **Leave it paused** |
| … stopped at its spending limit. Raise the limit? | **Change the limit…** |
| A decision a criterion of project.md waits on you for | One button per option, your own words, and **Not now: ask me when phase n starts** |

The same ask is one line, however many criteria or pieces of work it holds up. The band shows the first three lines;
**and n more** opens the **Waits** window, which lists every question with its answers: those for you now, then those
**asked for later** phases (folded, and still answerable early), then those **waiting on others**. Pressing any answer
closes the window, and the view follows what the answer wrote.

Under the band, said and never counted as yours:

- **What waits on others**: a criterion's ask of someone else, written `Waiting: on <who>: …` in project.md, with
  **Show in Waits…**. Its question offers **Ask the lead to chase it**.
- **What waits on the lead**, such as an objective with no workstream yet, which the lead plans.
- **What Theseus is doing itself**, such as checking builds.

A phase that has not started holds its asks under its own heading in **Objectives only**, with **Show in Waits…**.

## The overview report

**Overview report** (Alt+O), above the sentence, writes one document a reader new to the project can follow, made from
its records and the board as they stand: what it is for, how it fits in, where the code is, the plan at a glance as two
diagrams, every phase and objective with its criteria and each workstream's report, the design decisions, the diagrams
the workstreams wrote, what blocks it, what was built and learnt, what is next, the words it uses, and every file it read.
It is written as `overview\OVERVIEW.md` in the project's home folder and opens in the Report window, with nothing to
accept. **Save as PDF** (**Alt+P**) there prints it to `overview\OVERVIEW.pdf` beside it, with the diagrams drawn,
using the Edge on this machine with no network. A project whose home has no remote is marked confidential.

Two parts of the report are a session's prose rather than facts read from the records: how the project fits in, and its
design decisions in short. **Ask the lead to write its prose** gives the project's lead session a brief to write them in
`overview\notes.md`. That file keeps a snapshot of the records it was written from, so a later report says what has
moved since and asks for a refresh.

## The marks

Every stage and piece of work says where it is in a mark and a word, so nothing depends on colour alone. Hover over a
mark for what it means.

| Mark | Word | Means |
|---|---|---|
| ✓ | Done | Finished: its record is written, and any gate you accepted. Shown dashed when it is done but nothing was recorded. |
| ◆ | Waiting for you | Nothing moves until you act. |
| ● | Busy | A session is working on it now. |
| ⚠ | Stuck | Its evidence failed, or its card is blocked. |
| ◐ | Being checked | Built. Theseus runs its review and its tests by itself, pass by pass, and its builder fixes what they find, until a pass finds nothing. Nothing waits on you. |
| – | Not started | No work recorded for this stage. |
| ↳ | Handed on | Done by the pieces this one handed work to. |
| · | Not needed | Skipped, with its reason. |
| … | Records kept elsewhere | Its records are not in the project. |
| + | Not in project.md | A linked card that no row of the project file lists. |

A stage is stuck only because of its records or the card's **Blocked** mark, never because time has passed. Busy and a
session waiting on you come from the session itself.

## Filtering by state

Under the two view tabs is a row of chips, one per state, each with its count: done, busy, waiting on you, being
checked, stuck and to do, zeros included, and handed on, records elsewhere and not in project.md when there are any.
"Waiting on you" counts the lines of **Waits for you**, the same number its heading and the sentence give.

Click a chip to show only the pieces in that state; **Ctrl+click** adds another state. A line beside the chips says what
is shown ("Showing: …"). Click the chip again, or press **Esc** with nothing selected, to show everything. With the "waiting on you" chip on,
the waits that have no piece of work yet are listed at the top, and in **Objectives only** every objective a wait
concerns is shown. The project card on the board shows the same sentence and the same counts, leaving out the zeros.

## The boxes

Each box is a **piece of work**: a row of the project's file, shown by its name, with the workstream that works it, its
kind (feature, bug or freeform) on a coloured bar, its objective as a link, and a line saying where it is. A box whose
row in project.md begins **Added &lt;date&gt;** shows an **Added** tag with the date, and one beginning **Rework of
&lt;what&gt;** a **Rework** tag, with what it reworks on hover.

- **Folded** (▸, the first time you open a project), a box shows a strip of its stages, each with the first three
  letters of its name and the gate mark after its spec; hover over one for its state. While its session runs, **Focus**
  brings the terminal forward.
- **Open** (▾), a box shows its stages by name, joined by ▶, then its actions as icons, each named in its tooltip:
  **View spec** and **Accept spec…** while a spec waits on you, **Independent check…**, **Focus**, **Start** or
  **Stop**, and **Open records**. An action that cannot run now is greyed, and a line under the row says why. Start,
  Stop, Focus and Independent check act on the workstream's current piece of work only.

When another card of the project gives a card work, by starting or resuming it with an instruction, its box says so:
**← <that card>: <the instruction's first line>, <time>**. While the session that start opened is open, the box reopens
at its build or fix stage, until the card reports back after it and you have not rejected that report; a spec piece
reopens at its own last stage, leaving what it handed on. A later run for something else shows it no more.
Properties shows the whole instruction under **Handed in**. A report the card filed after you confirmed an earlier one
is noted on the box, with **Open report**.

A proposal a session raised shows as a dashed box under the piece that raised it, **◆ Proposed: waiting for you**,
with **Review…** and **Reject…**. See [Chains and proposals](chains.md#proposals).

Right-click a stage, or press **Shift+F10** or the Menu key on it, for **Properties** and that stage's own actions.

Over the boxes, beside the chips, are two icons: **Focus lead session** and **Open what needs attention**, which opens
what is busy, waiting on you, stuck or being checked, and the headings on the way to it, and folds the rest. **Fold
all** and **Unfold all** are on the main toolbar. Each project keeps its boxes and headings as you leave them, across
restarts. Nothing opens or folds by itself: a folded box that starts waiting on you stays folded and says so in its
status line and strip.

A session in a project creates a new workstream naming the objective it serves, its records folder, its branch and its
repos; the card is made at once and its row written under that objective, with branch `none` and repos `read-only` when
it names none. One naming no objective, or one the file does not have, is refused and nothing is made. A verifier
card's row is written too, under the checked card's objective, its records folder named verify- and the checked one's.

## Rounds and work, or Objectives only

The two tabs over the page, **Rounds and work | Objectives only** (the arrow keys move between them), or
**View > Group by > Project by rounds and work** and **Project by objectives only**, choose how the boxes are laid out.
Each project keeps its own choice, across restarts.

- **Rounds and work** runs down the page in time. A **round** begins each time the requirements change: its heading
  gives its dates and state, and a banner before it says "⟲ The requirements changed", when, by whom and why, and which
  objectives it added or reopened. **Set out to meet** lists the objectives the round set out to meet, one line folded
  and a table open. In each round the pieces of work follow the plan: phase by phase, and
  under each phase a heading for each objective, such as **3.5 The layers exist · Under way**. An objective project.md marks Done starts folded,
  naming what it holds; the rest start open. A piece another handed work to sits under its own objective, not beneath
  the piece that handed it on.
- **Objectives only** shows every phase of the project's file as a heading, in file order, such as **Phase 3: Sound
  architecture · Under way · 4 of 7 done**, with its exit gate. Under each phase, every objective is a heading: its
  number, title and state, whether it waits for you and who works on it, **n of m criteria met** (click it to list the
  criteria, ☑ met and ☐ not yet), the counts of its pieces of work, and the waits that belong to it. One with no card
  in its workstreams table says **No work started yet**. Under each objective are its pieces of work, as the same
  boxes. Pieces linked into the project but listed in no project file come last, under **Not in project.md**; each of
  their boxes, and its Properties, offers **Add to project…**, which opens the board's window with this project chosen.

The state of a phase or an objective is the one project.md writes at the end of its heading: **Done**, **Under way**,
**Next** or **Later**. Theseus never works one out. Where the file and the work disagree, the heading says so in
words: an objective marked Later that a session is working on, or one marked Done with criteria not ticked.

Headings fold and open with their chevron, **Enter** or **Space**; a phase or objective project.md marks Done starts
folded, and the view opens at the first phase that is not Done. Click an objective heading to show it in Properties:
its pieces of work, its criteria, and **Rename objective…**, which changes its title. Click a phase heading to see its
exit gate and objectives, with **Add objective…**, which adds one at the end of that phase. Sessions add work where it
belongs instead: after the objective it follows, with the rest of the phase renumbered and the move recorded in the
Decisions table. Right-click a heading, or press **Shift+F10** or the Menu key on it, for the same.

## The links

No line is drawn between boxes, so a box says what lines would: **← handed on from …**, **→ handed on to …**, and,
where the same workstream moved on to another objective, **┈ worked on after …** and **┈ then worked on …**.

- A piece's Properties list its links: the piece that handed it work, the pieces it handed work to, and the piece its
  workstream then worked on.
- **↩ reported back to …** on a box: that workstream reported back to the piece it came from. A report that was lost is
  shown in the Stuck colour.

A button that cannot act now is shown disabled, and hovering over it says why, such as "No holdout scenarios for this
project yet".

## The Properties pane

Click a box's name or status line to select the piece of work, or a stage to select the stage; from the keyboard, Tab
to a box's name or a stage and press **Enter** or **Space**. The pane on the right shows:

- its state in words, where it is, who acts next and why, its kind, branch, worker and verifier, and the work handed
  in to it;
- its **Records**: each stage's document, which opens in the Records window (**Preview** or **Source**, **Open in
  editor**, **Open folder**);
- its **Links** and their state;
- its **Checks**: its review and its tests, pass by pass, with what each found and the reviewer's comments in full;
- what you can do;
- for a piece of work in an objective, the objective's criteria, ☑ met and ☐ not yet, and **Rename objective…**
  (**Alt+N**).

A tick cannot be clicked: a criterion is ticked when you accept the report that delivers it, and hovering says so. Its
criteria's wording is edited in project.md itself.

Drag the splitter to resize the pane, or double-click it to put it back to its first width. The width is kept across
restarts and for every project.

When the window is too narrow for the boxes and the pane side by side (such as the narrowest window with the Live
sessions panel open), the pane steps aside: the boxes take the whole width, and the status bar says **Properties
hidden: the window is too narrow**. Selecting something then opens Properties over the right of the view;
close it with **×** or **Esc**, and what you selected stays selected. Make the window wider and the pane comes back beside the boxes,
at the width you left it.

## The spec window

**View spec**, beside every **Accept spec…** (a box, its stage, Properties, a line of Waits for you) and in the
**Workstream** menu, opens the spec in its own window, which can be resized and opens where you last left it. It is
titled with the piece of work and the spec's version. **Preview** shows the spec drawn, **Source** its Markdown as
written; **Ctrl+F** finds in it, and **Enter** or **F3** finds the next match.

**Accept spec…** (**Alt+A**) at its foot accepts the version on screen, after a question that names the card Theseus
then tells and says whether it will be started. It stays disabled until you have scrolled to the end of the version on
screen, and the foot says so; once that version is accepted it is disabled, saying why. Accepting tells the card: a
running session with its next turn, a stopped card started and told to carry on to the plan. When you say "accept" in
the session's tab instead, the session reports it, and **Waits for you** asks "You accepted the plan for … in its
terminal. Record that?", with **Record my acceptance** and **Read the plan first…**: only your confirmation on the
board accepts it. **Properties** shows the record: the version, when, by
whom, and how ("on the board", or "said in <card>'s tab, confirmed on the board").

The window follows its file: a spec changed on disk is drawn again and says so, and one changed since it was drawn is
drawn again before it can be accepted. **Send back…** (**Alt+B**) beside Accept asks for your reason, which is
required; **Send this version back** (**Alt+S**) sends the version on screen back with it. The reason is the card's next
instruction: a running session is told with its next turn, and a stopped card is started with it unless you paused or
held it. The card shows **Sent back: <reason>** until it reports again. The gate waits for its next version. **Don't
send it back** (**Alt+N**) puts the reason away. A bug's rule has the same window and buttons. **Open in editor** opens
the file itself; **Close** or **Esc** closes the window.

### Diagrams

A diagram written in Mermaid, in a fenced block marked `mermaid`, is drawn wherever Markdown is shown: the spec, report,
proposal and records windows, and a Markdown box's **Preview**. Theseus draws it with Microsoft Edge, which comes with
Windows, and its own copy of Mermaid, with no network. It follows the theme, including a contrast theme, and the screen's
scale, and is drawn again when either changes; each drawing is kept, so a document opened again shows at once. A screen
reader reads the sentence before the diagram as its name. **Show code** shows the Mermaid under the picture, and **Copy
Mermaid** copies it.

A diagram that does not draw shows its code, a line saying where and why in plain words, and Mermaid's own message.
A session that reports a document with one is told which, and why, when it reports; Theseus does not accept a report
between an objective's steps while one of its diagrams does not draw; and a session asking about its spec's gate is told
of any diagram in the spec that does not draw, though you can still accept the spec. A report's **Accept** waits until
every diagram in it is drawn or shown as code, and you have scrolled to its end. Without Edge, diagrams are shown as
code and say so.

## Writing prompts

The prompt boxes (a new workstream's prompt, a card's setup, and the prompts in **Tools > Options > Prompts**) and Add
objective's criteria take Markdown. The bar above each inserts it: **B** bold (**Ctrl+B**), **I** italic (**Ctrl+I**),
**H** a heading, a bulleted list, a numbered list, a check box, code, and a link (**Ctrl+K**). Bold, italic, inline code
and the line buttons take their Markdown off again when pressed on it. **Write | Preview** shows the text drawn. What
is saved is exactly what is typed; the bar only types Markdown for you.

## Selecting and copying text

The page's text is selected as in a document. Press on any text, or beside it, and drag: the selection runs from that
letter to the one under the pointer, across headings, criteria, chips and lines. Shift+click extends it, and a click
clears it. A drag never presses a button, link or heading it starts on or passes over; a heading is selected or folded
only by a click.

The page has three parts for this: the summary at the top, the boxes or objectives, and the Properties pane. Click in a
part, then press **Ctrl+A** to select all of it and **Ctrl+C** to copy it. Right-click text for **Copy** and **Select
all**. The copy is plain text in reading order: text on one row is joined by two spaces, a gap between blocks is a blank
line, indented text stays indented, and a criterion's box is `[x]` or `[ ]`. Icons and the words on command buttons are
left out. Text folded away is not copied. Each tab of **Project properties** is selected and copied the same way, and
so is the text of every banner.

## Keys

| Keys | Does |
|---|---|
| Alt+Left, Alt+Right | Back and forward through the places you have been |
| Ctrl+0, Ctrl+1 to Ctrl+9 | All projects, or the project tab of that number (Ctrl+9 the last) |
| Ctrl+Tab, Ctrl+Shift+Tab | Next and previous project tab |
| Ctrl+B | Back to the board |
| Ctrl+L, Alt+S | Focus the lead session |
| Alt+O | Makes the project's overview report and opens it |
| Esc | Clears selected text; otherwise closes Properties when it is open over the view; otherwise clears the selection, or with nothing selected the state filter |
| Ctrl+A, Ctrl+C | Select all of the part last clicked, and copy it |
| Ctrl+Z | Undo a clear-up, while its line shows |
| Tab | Moves through the chevrons, names, headings, stages and buttons in reading order |
| Enter or Space on a name or heading | Selects that piece of work or heading |
| Enter or Space on a chevron | Folds or opens it |
| Shift+F10, or the Menu key | A stage's or a heading's menu |

The keys for All projects are in [Keyboard shortcuts](shortcuts.md#on-all-projects).
