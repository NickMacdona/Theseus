# Time

[Help home](index.md)

**File > Time…** (Ctrl+J) shows the time Theseus has recorded, for any range, sliced the way you choose, and exports
it to Excel. It reads Theseus's time records and changes nothing.

## Two clocks

- **Attended** is you at a card: its terminal tab, or its window in Theseus, in front, with input in the last five
  minutes. Where Theseus could not see you, it reads **not measured**, never 0.
- **Machine** is a card's sessions working, added up across sessions, less any time a session spent queued for a lock.

The two are never added together.

## The filter bar

- **Range**: Today, Yesterday, This week, Last week, This month or Custom, which takes a first and a last day. The
  arrows step back and forward by the same span. Weeks run Monday to Sunday, and each minute stays on the day it was recorded on, even after you change time
  zone.
- **Project** and **Card** narrow it to one. **(no project)** is ad hoc work.
- **Both**, **Attended** or **Machine** chooses the clock.
- **Group by** and **then** choose two levels of rows: project, card, area, day, week, Jira issue, clock or work item.

## Summary and Detailed

**Summary** shows a row per group with its subtotal, and the total at the foot. Double-click a row, or press Enter on
it, to see its intervals on **Detailed**. **Detailed** shows every interval, one row each; **Show all intervals** leaves a
drill-down and shows every interval of the range. Click a column heading to
sort by it, and type in **Find** to keep only the rows with that text.

The Summary shows four columns: Attended h, Machine h, Untracked h and Coverage %. Untracked h is time under no Jira
issue: machine time, or attended time when only attended time is shown. Coverage % is the share of that time a session
had put under a Jira issue. **Columns…**, or a right-click on a column heading, adds the others:

| Column | What it is |
|---|---|
| Wall h | Time when at least one session was working. Each total works out its own, so it does not add up |
| Open h | How long the card's sessions were open: the day report's figure. Blank when grouped by anything but project, card, area, day or week |
| Cost $, Tokens, Runs | From headless runs only. Blank, not 0, where none recorded one, and when grouped by issue or clock |

Hover over a column heading for its definition.

## Ticking rows

Tick rows to act on the intervals beneath them. Ticking a group ticks every row under it.

- **Show intervals** shows them on Detailed.
- **Open card** shows their card on the board.
- **Copy as worklog text** copies a line per Jira issue per day, on attended or on machine time as you choose, ready to
  paste into the session that logs the worklog. Theseus writes nothing to Jira itself.
- **Export selected** exports only them to Excel.

## Exports

- **Export to Excel** (Ctrl+E) saves a workbook with a **Summary** sheet (the table, with outline rows), a **Rows**
  sheet that is an Excel table you can pivot (a row per day per card, or every interval when **Every interval in Excel**
  is ticked), a **Runs** sheet when a cost column is shown, and an **About** sheet saying what each figure means.
- **Export CSV** saves the tab you are on, exactly as shown.
- **Copy** puts the table on the clipboard as Markdown or tab-separated.

Exports go to `Documents\Theseus\Reports` unless you choose somewhere else. **Open reports folder** opens it.

**Refresh** (F5) reads the time records again. The status bar says what range of data is loaded, the coverage, any
stretches nothing was measured, and what the figures cannot show.

The File menu also has the **Day report**, which reads the run log for one day, and the **Morning standup**
(Ctrl+Shift+J), which says where each work item the cards touched since the last working day stands.
