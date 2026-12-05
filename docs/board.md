# The board

[Help home](index.md)

## While Theseus starts

A small window with the Theseus name and icon shows at once, with one line saying what Theseus is doing, such as
"Reading your cards and projects…". It closes when the board is drawn. If starting takes longer than about ten
seconds, it also says how long it has been waiting on that step. A copy of your data is kept in the background once
the board is open, so a large data folder never holds the board up.

## Columns and rows

The board is a grid. **Columns are stages**: how far along a piece of work is. **Rows are areas**: what
kind of work it is. A new board starts with these, and you can change both in **Tools > Options**:

| Columns | Rows |
|---|---|
| New, Planning, In progress, Review, Done | Research & spikes, Dev, Support & admin, Side projects |

Drag a card to move it to another cell. Where a card sits is remembered.

## Resizing columns and rows

Drag the edge between two column headings to make one wider and the other narrower; the rest stay as
they are. Double-click an edge to make every column even again.

Drag the bottom edge of a row to give it a set height, and its cells scroll their cards inside it.
Double-click the edge to let the row fit its cards again.

Sizes are remembered across restarts, separately for each view.

## Views

The same cards can be laid out in different ways. Choose from **View > Columns by** and
**View > Rows by**. Theseus remembers your choice, and what you folded in each view.

| Columns by | Shows |
|---|---|
| **Stage** | The stages above. Drag cards between them. |
| **Session state** | What each session is doing: **Needs you**, **Working**, **Idle**, **Not running**, and **Done** for finished work. Cards move by themselves as their sessions change. |

| Rows by | Shows |
|---|---|
| **Area** | The areas above. Drag cards between them. |
| **Folder** | The folder each workstream works in, such as Theseus or TailHawk. (Its setting is still saved as Project, so a board left showing it opens showing it.) |
| **Chain** | Each chain of hand-overs, named after the card it starts from, then the cards in no chain. See [chains](chains.md). |
| **None** | One row holding everything. |

Columns by session state and rows by area is a good view for the working day: the left column is
everything waiting on you. Columns by stage is the view for planning.

A card is dragged only along what you place by hand: between columns while they show stages, and between rows while
they show areas. With columns by session state and rows by area, cards move up and down between areas only; with
neither, a card cannot be dragged. A card keeps its stage and its area whatever the board shows, so switching back shows
it where you put it. Dropped across a column or row that follows the work, nothing moves that way and the status bar
says so.

## Paused and Blocked

Paused and Blocked are **marks on a card**, not columns, so a card keeps its stage while it waits.

- **Paused**: set aside on purpose.
- **Blocked**: waiting on something outside your control.

Set either by right-clicking the card, from **Workstream > Mark as paused** or **Mark as blocked** for the selected cards, or in the card's Properties. The pause button on a card marks it paused too. A marked card says so in amber under its
title. Starting a paused or blocked card asks first whether the mark still holds:

- **Yes** clears the mark and starts it.
- **No** leaves it marked and does not start it. When you are starting several cards, the rest still
  start.
- **Cancel** starts nothing.

## Folding

Anything can be folded, and Theseus remembers what you folded when it restarts.

- **A card**: the **⌃** button beside its status folds it to its title. The **⌄** opens it again. A
  folded card keeps its status dot, which is lit while its session is running.
- **A row**: the chevron beside the row's name. A folded row shows how many cards are in each stage,
  and **● 2 live** when sessions are running in it.
- **A column**: the **‹** beside the stage's name folds it to a narrow strip in every row. The strip
  shows its card count and **● n** for running sessions. **›** opens it again.

**View > Fold cards with no session** folds every card that is not running, leaving live work full
size. **View > Unfold all cards** and **View > Unfold all rows and columns** open everything again.

## The archive

**View > Archive** shows what has been put away instead of the working cards. Archiving takes a
workstream off the board without losing anything: its plan, notes and history stay.

## The menus, toolbar and status bar

Every command is in a menu. The ones you use most also have a toolbar button with the same icon.
Hover over a toolbar button to see its name and shortcut. While **Refresh** (**F5**) reads the board again and checks for
a new version, the pointer shows it is busy, the status bar says **Refreshing…** and then what it found, and Refresh is
off until it ends.

| Menu | What is in it |
|---|---|
| File | New workstream, Time, Day report, Morning standup, Exit |
| Edit | Select all, Select live, Invert selection, Unselect all, Properties |
| View | The three panels, the archive, folding, Project view, the toolbar and status bar, Refresh |
| Workstream | Start, Stop and Archive the selected cards, and mark them paused or blocked |
| Window | Arrange the terminal windows |
| Tools | Options, Set up Theseus, Duties, Tripped breakers, and the logs and data folders |
| Help | These pages, Check for updates, What's new, About |

The toolbar's three panel buttons (live sessions, locks, chains) stay pressed while their panel is
open. Their count turns amber when something needs you: a lock held for over 90 minutes, a test
container nobody owns, or a chain waiting on you.

The **status bar** shows the latest notice at the left; click it to see earlier ones. On the right are
the card counts, plan usage, the locks in use, the account sessions run as, and the version.
