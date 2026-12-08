---
name: report
description: Write the workstream's report, REPORT.md, when its work is done or can go no further without the owner, including everything decided without the owner. Then stop.
argument-hint: "[slug or report file]"
---

# Write the report

A report is the workstream's result for whoever it reports to. It is a **claim until the owner confirms it**.

## Where it goes

1. If the prompt or brief names a report file, that one.
2. In a project: `<home>/work/<slug>/REPORT.md`.
3. Otherwise ask the user where, once.

## What it says

```markdown
Delivers: <n>.<m>.<k>, <n>.<m>.<k>

# Report: <workstream>

**Verdict:** done | partial | go | needs-clarification | kill

## Summary
Three to five lines: what was asked, what was done, what is left.

## Criteria
| Criterion | Met? | Evidence |
|---|---|---|

## What was done
Each piece, with its evidence: commits, test figures, files, pull request URLs. Any coding rule
(`${CLAUDE_PLUGIN_ROOT}/method/coding-rules.md`) the change does not keep, with the reason.

## How it works
Optional: the diagrams the method's rule asks for, each after a sentence saying what it shows.

## Decided without the owner
| Decision | Option passed over | Why | Reversible by |
|---|---|---|---|

## Waiting on the owner
Each parked question, its options and the recommendation.

## Not done, and why
```

In a project, the first line names each criterion the work met, by its objective's number and its place under it:
`Delivers: 4.15.1, 4.15.2` is criteria 1 and 2 of objective 4.15. Accepting the report ticks exactly those, and an
objective is Done only when every one of its criteria is ticked. Name only criteria that are met; a line with no numbers
ticks nothing.

Put the diagrams the method's rule "Draw what prose explains poorly" asks for (the main flow, the design's parts, the
key interaction) under **How it works**; a short report needs none. Check they draw with
`node "${CLAUDE_PLUGIN_ROOT}/plugin/scripts/diagrams.js" <file>` and fix any it names.

Every choice taken on the "decide and record" rung of the ladder is listed under **Decided without the owner**, with
the option passed over, so the owner can overturn it at review. Verdict `partial` when anything waits on the owner.

## Then

- **With Theseus:** call `report_back` with the report's path, a short summary and the verdict, and tell the user it
  waits for their confirmation on the board.
- **Without Theseus:** tell the user the report's full path and that it is ready for them.

Write the handoff too (`/agentic-factory:handoff`), then stop. A finished session does not wait in its slot.
