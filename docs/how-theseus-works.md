# How Theseus works

[Help home](index.md)

This page is the five-minute view of Theseus: its pieces, what Theseus does and what the agents do, and how a project
and the method turn an objective into working software. Each part links to a page with more.

## What Theseus is

Theseus is a Windows desktop app that runs many Claude Code sessions at once and shows them on one board. Each piece of
work is a **workstream**, shown as a card. Theseus does not host terminals: it opens each session in a Windows Terminal
tab and follows it from the outside, so a session started by hand shows on the board beside the ones Theseus started.
The sessions are the agents. They plan, write and test the code. Theseus starts and stops them, measures their time,
holds the machine's shared locks, keeps the records the method needs, and puts every decision that belongs to the user
in front of the user.

The pieces:

- **The desktop app**: the board, the project view, and the windows for reports, questions, time, locks and settings.
- **The tool server**, hosted inside the app on `localhost` only. It gives every session Theseus launches its own MCP
  endpoint, `/mcp/<session id>`, so a session is known by the address it connects on, never by what it claims. On
  the same port, `/locks/` is the lock endpoint that the lock script asks for a lock.
- **Claude Code sessions** in Windows Terminal tabs, or headless with no tab.
- **The launcher**, the small program a new tab runs. It collects its prompt, folder and title from the app over a
  named pipe, so none of them ever travels on a command line, then starts Claude Code and reports its exit code.
- **The hook**, a small program Claude Code runs on a session's events. It hands a session a stop request at the end of
  a turn, records the question or permission prompt a session is waiting on, and tells a session when Theseus has
  stopped or restarted. It works while the app is down.
- **The files Theseus keeps**: its own records in its data folder (the board, runs, links, proposals, locks, time,
  spec acceptances, settings), a plan file per card, and each project's home folder (`project.md` and `work/<slug>/`).
  It reads Claude Code's session registry, one file per running session, to find every session on the machine.
- **The method kit and the plugin**: `method/` holds the pipelines, the project format and the coding rules, as
  plain files. The `agentic-factory` plugin in `plugin/` brings them to Claude Code as skills, a session-start hook
  with the standing rules, and the guards.

This diagram shows what talks to what.

```mermaid
flowchart TB
  U(["The user"]) --> APP["Theseus desktop app<br/>board and project view"]
  APP --- SRV["Tool server in the app<br/>MCP tools and /locks/"]
  APP -->|"opens a tab running"| L["Launcher"]
  L <-->|"named pipe:<br/>prompt, folder, title"| APP
  L --> CC["Claude Code session"]
  CC <-->|"MCP tools,<br/>one endpoint each"| SRV
  CC -->|"on its events"| H["Hook"]
  H <-->|"stop requests, questions,<br/>status, as files"| D[("Theseus data folder")]
  APP <--> D
  APP <-->|"watched, read and written"| P[("Project home folder<br/>project.md and work/")]
  CC -->|"writes its records"| P
  CC -.->|"session registry entry"| APP
  K[("Method kit and plugin<br/>pipelines, skills, guards")] -.->|"loaded by"| CC
```

More: [Sessions and runs](design/sessions-and-runs.md), [Locks, guards and the tool server](design/locks-guards-and-tool-server.md).

## What Theseus does, and what the agents do

Theseus never writes code, and it never decides anything that is the user's. The agents never measure their own time,
never record the user's acceptance themselves, and never change the board without passing the user first. The split is
deliberate: a file a session can write is a claim, so anything that must be true (a spec accepted, a report
confirmed, a lock held, a time measured) is recorded by Theseus.

| Theseus | The agents (Claude Code sessions) |
|---|---|
| Launches, resumes and stops sessions, asking each to write its handoff before it ends | Write the handoff when asked to stop |
| Measures time: the user's attended time at a card, and machine time while a session works | Say what they are working on: a stage with `now_at`, a tracker issue with `start_work` |
| Holds the machine's shared locks and queues requests in order | Ask for a lock before a container test run, a solution build, the local stack or the local model server |
| Shows the board, each project's view, and Waits for you | Plan, research, write specs and plans, build, test and review |
| Works out each piece's stage and gates from the files in its records folder | Write those records: `research.md`, `spec.md`, `plan.md`, `evidence.md`, `review.md` and the rest |
| Records the user's acceptance of a spec, by its content, and the user's confirmation of a report | Report with `report_back`, and pass on what the user said in the tab with `accept_spec` |
| Writes the structured lines of `project.md` through its tools | Call those tools, and write the prose by hand |
| Makes and starts the Review and Tests cards for each coding step, and the verifier and scenario writer cards | Do the reviewing, testing and verifying in those cards |
| Shows each question with a button per answer, and delivers the answer as the session's next turn | Ask with the question tool and `ask_owner` |
| Records tracker issues and pull requests on the card, and shows their CI status; reads trackers, never writes them | Call `record_work_item` for each issue and pull request |
| Installs the guards: the trunk guard, the holdout guard and the tests-lock guard | Are refused by the guards when they reach for what is not theirs |
| Runs duties: recurring instructions on a cadence | Set a duty with `set_duty` instead of looping in a tab |

The same split as a picture. Every arrow across the line goes through the tool server or a file.

```mermaid
flowchart LR
  subgraph T["Theseus"]
    direction TB
    T1["Launch, resume, stop"]
    T2["Measure time"]
    T3["Hold locks"]
    T4["Work out stage and gates<br/>from the records"]
    T5["Record acceptances<br/>and confirmations"]
    T6["Ask the user,<br/>deliver the answer"]
  end
  subgraph A["Agents"]
    direction TB
    A1["Research, spec, plan"]
    A2["Build and test"]
    A3["Review and verify"]
    A4["Write records<br/>and reports"]
    A5["Say where they are:<br/>now_at, start_work"]
  end
  A4 -->|"files in work/slug/"| T4
  A5 -->|"MCP tools"| T2
  A4 -->|"report_back"| T5
  T1 -->|"prompt, instruction"| A1
  T6 -->|"answer as next turn"| A2
```

More: [Board and workstreams](design/board-and-workstreams.md), [Links, questions and waits](design/links-questions-and-waits.md),
[Duties, time, updates and settings](design/duties-time-updates-and-settings.md).

## How the method and a project make software

Work that is not in a project runs as it always has: a card, a session and a handoff, with no gates. This is the
`freeform` pipeline. Work in a project follows the method.

**The project** is one file, `project.md`, in the project's home folder, outside any code repo. It names an objective
and breaks it into phases. Each phase holds objectives, and each objective has acceptance criteria (checkboxes), a
pipeline, and a table of the workstreams serving it. An objective is done when every criterion under it is ticked.

```mermaid
flowchart TB
  P["project.md:<br/>the objective"] --> PH["Phases,<br/>each with an exit gate"]
  PH --> O["Objectives"]
  O --> C["Acceptance criteria,<br/>ticked when met"]
  O --> PL["Its pipeline:<br/>feature, bug or freeform"]
  O --> W["Its workstreams:<br/>one card each, a slug, a branch"]
  W --> R[("work/slug/:<br/>the piece's records")]
```

**The pipelines**, in `method/pipelines/*.yaml`, say which stages a piece of work goes through and what each stage
produces. A feature runs research, spec, plan, implement, verify, review and compound. A bug runs reproduce (a failing
test first), rule (only when the fix needs one), fix, verify, and then review and compound when a rule was written.
Theseus does not trust a session's word for where it is. It works out each stage from the records folder: a stage is
reached when its file exists. Three gates hold:

- **The spec** (a bug's rule) is the user's gate. It passes only when the user accepts it on the board, and the
  acceptance is of that version of the text: a spec changed after it was accepted waits again.
- **Verify** passes only on a passing result block in `evidence.md`, or once review and tests on the step have
  settled.
- **Every other stage** passes once a later one is reached.

A card that writes past an unaccepted spec stays shown at the spec, marked "ahead of your gate".

```mermaid
flowchart LR
  RE["Research"] --> SP{{"Spec:<br/>the user accepts"}}
  SP --> PL["Plan"]
  PL --> IM["Implement:<br/>tests first"]
  IM --> VE{{"Verify:<br/>evidence passes"}}
  VE --> RV["Review"]
  RV --> CO["Compound:<br/>lessons"]
```

**The skills** in `plugin/skills/` tell a session how to do each stage: `research`, `spec`, `plan`, `implement`,
`verify`, `review` and `report`, with `handoff` for stopping and `new-project` and `new-workstream` to set things up.
A session can run them with or without Theseus.

**Independent checks.** The builder never judges its own work. When a coding step says its change is ready, Theseus
makes and starts two cards beneath it: a **Review** card, which reads the diff against the brief, the repo's rubric
and the method's coding rules, and a **Tests** card, which runs the full suite and the hidden holdout scenarios that
name the step, in its own throwaway worktree. Theseus repeats the pair, pass by pass, until a pass finds nothing to fix,
and pauses the step after five passes that do not settle. The builder learns only counts and one-line verdicts, never
the scenarios.

**Reports deliver criteria.** A workstream ends with `REPORT.md`, filed with `report_back`. Its `Delivers:` line names
the criteria it met. When the user confirms the report on the board, Theseus ticks those criteria with the report as
their evidence, and marks the objective Done once all of its criteria are ticked.

This is one objective from start to done.

```mermaid
sequenceDiagram
  participant U as The user
  participant T as Theseus
  participant B as Builder session
  participant C as Review and Tests cards
  B->>T: now_at research
  B->>B: research.md, then spec.md
  T->>U: Waits for you: accept the spec
  U->>T: Accept, on the board
  T->>B: Your spec was accepted: carry on
  B->>B: plan.md, tests, code
  B->>T: change is ready
  T->>C: makes and starts a pass
  C->>T: record_review, record_tests
  alt Something to fix
    T->>B: what to fix
    B->>T: fixed, ready again
  end
  T->>B: checks settled: finish
  B->>T: report_back with REPORT.md
  T->>U: Waits for you: confirm the report
  U->>T: Confirm
  T->>T: ticks the delivered criteria,<br/>objective Done when all are ticked
```

The other gate that is the user's alone is the project's primary branch's pull request into the trunk: it passes when
the user merges it. The trunk guard refuses a session that tries to merge, approve or push to the trunk.

More: [Projects](design/projects.md), and the [software factory guide](factory-guide.md) for the method in full.

## The layers

Theseus's code is in layers, the same feature folders in each. A higher layer may call a lower one, never the other
way. The Model holds the behaviour and does no I/O, so it is tested without a window, a disk or a clock.

```mermaid
flowchart TB
  APP["App<br/>WPF views and the composition root"] --> VM["ViewModels<br/>what each screen shows"]
  VM --> M["Model<br/>entities, use cases, rules, ports"]
  INF["Infrastructure<br/>files, processes, git, terminal"] --> M
  SRV["Server<br/>MCP tools and lock routes"] --> M
  HK["Hook"] --> M
  LA["Launcher"] --> M
  M --> CT["Contracts<br/>what processes exchange"]
  APP -.->|"composition only"| INF
  APP -.->|"composition only"| SRV
```

- **App**: windows, XAML and controls; `App/Composition` wires everything together.
- **ViewModels**: what each screen shows and the commands it offers, with no WPF.
- **Model**: the object model and every rule, with interfaces for anything outside.
- **Infrastructure**: implements those interfaces against files, processes, git, the terminal and Claude Code.
- **Server**: the MCP tools and the lock endpoint.
- **Contracts**: the file formats and names the app, the hook, the launcher and the sessions share.
- **Hook** and **Launcher**: small programs in their own processes.

The features, from the bottom of the order up: Settings, Workstreams, Repos, ClaudeCode, Machine, Sessions, Runs,
Links, Questions, Waits, Proposals, Locks, Projects, Duties, Guards, Time, Board, Updates and Frame. A feature may use
only those below it.

[Architecture](architecture.md) is the rule for where each piece of code belongs, and tests enforce it. Much of the
code still sits in Model and App: the view models are in `App/ViewModels`, and the MCP tools and the lock API are in
`Model/Mcp` and `Model/Locks`, served by the app's HTTP listener. [Layers and composition](design/layers-and-composition.md)
shows where each part is today.

## Where to read more

- [Architecture](architecture.md): the layers, the features, and where each new piece of code goes.
- [The software factory guide](factory-guide.md): the method in depth: pipelines, gates, the project file, holdouts,
  locks, and what Theseus adds.
- [Design pages](design/index.md), one per area:
  - [Layers and composition](design/layers-and-composition.md)
  - [Board and workstreams](design/board-and-workstreams.md)
  - [Sessions and runs](design/sessions-and-runs.md)
  - [Projects](design/projects.md)
  - [Links, questions and waits](design/links-questions-and-waits.md)
  - [Locks, guards and the tool server](design/locks-guards-and-tool-server.md)
  - [Duties, time, updates and settings](design/duties-time-updates-and-settings.md)
  - [Views and view models](design/views-and-view-models.md)
- [The method kit](https://github.com/nigelbasel/Theseus/blob/main/method/README.md): the pipelines, the project
  format and the coding rules, as plain files.
