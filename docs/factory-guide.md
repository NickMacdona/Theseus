# The software factory guide

This guide is for developers new to the agentic factory: the method for running software work with Claude Code
sessions, and Theseus, the Windows app that runs it. It is one of two places to start:

- **This guide** explains the method: what an agentic factory is, how work moves from an objective to merged code, and
  why each rule exists.
- **[How Theseus works](how-theseus-works.md)** is the five-minute view of the app: its pieces, and what Theseus does
  and what the agents do.

To set up, start with [Getting started with the agentic factory](getting-started.md): it installs the
`agentic-factory` plugin and makes a first project and workstream. Then come back here.

The guide has three parts:

1. **The software factory in general**: what an agentic factory is, what Objective-Driven Agentic Development means,
   and why the method has gates, independent checks and holdout scenarios.
2. **The method, exactly**: the kit and the plugin, the pipelines, their stages, records and gates, the project file,
   rounds, reports, the evidence block, the spec gate, the coding rules, diagrams, holdouts and locks.
3. **The factory in Theseus**: the board, cards, projects, links, proposals, the tools a session gets, review and tests
   on every step, verifiers, headless runs, budgets, breakers, duties and unattended projects.

**Parts 1 and 2 hold on any operating system, with or without Theseus.** Theseus runs on Windows only. On macOS or
Linux, or on Windows without Theseus, run the method in plain Claude Code with the `agentic-factory` plugin:
[the plugin-only path](getting-started.md#macos-linux-or-without-theseus-the-plugin-only) in Getting started says how.
Where Part 2 describes something only Theseus does, it says **Needs Theseus**, and what to do without it. Part 3 is
Theseus throughout.

Method version described: `method-v0.3`. The method is versioned like code: each project file names the version it
follows on its `Kit:` line, so a change to the method never reaches a running project unannounced. `method-v0.3` is
the version in the Theseus repository. It is not released as a tag yet; `method-v0.1` is the only tag.

Where this guide describes something that is proposed rather than built, it says so with a mark:
<span class="status proposed">Proposed</span>. Everything without that mark is in the method files, the plugin or
Theseus's code.

## How to read the diagrams

Every concept and flow has a diagram. They use one visual language throughout:

```mermaid
flowchart LR
  S["A stage or step"] --> G{"A gate:<br/>must pass to go on"}
  G -->|passes| N["The next stage"]
  R[("A record:<br/>a file on disk")]
  S -.writes.-> R
  O(["The owner,<br/>a human"])
  O -.decides.-> G
```

Figure 1. Boxes are stages, diamonds are gates, cylinders are records written to disk, and rounded boxes are people.
Dotted lines are "writes" or "decides"; solid lines are the order of work.

## Words used throughout

A short list here; the full glossary is at the end.

| Word | Meaning |
|---|---|
| **Session** | One running Claude Code conversation, in a terminal tab or headless |
| **Workstream**, or **card** | A piece of ongoing work, with its own session, prompt and handover notes. On the Theseus board it is a card |
| **The owner** | The human the factory works for: in your projects, you. Theseus's help pages call the owner "the user" |
| **Project** | A folder with a `project.md` that sets an objective, phases and derived objectives |
| **Pipeline** | The ordered stages a piece of work goes through: `freeform`, `feature` or `bug` |
| **Gate** | What has to be true before work moves past a stage |
| **Evidence** | Measured results: builds, test counts, warnings, scenarios run |
| **Holdout scenario** | A check the builder never sees, run by an independent session |

# Part 1: The software factory

## What an agentic factory is

An agentic factory is a way of building software in which AI agents do most of the work of each stage (research,
specification, planning, building, verifying, reviewing) and humans set direction and make the decisions that matter.
It is called a factory because the work goes through the same stations every time, and each station leaves a record
that the next station, and any person, can read.

It is not "ask a chatbot to write some code". The difference is structure:

- **Work is broken into stages with records.** Each stage writes a file, so nothing important lives only in a
  conversation that will be lost.
- **Stages have gates.** A stage does not pass because an agent says it is done. It passes on evidence, or on the
  owner's decision.
- **Agents do not judge their own work.** A different session reviews and tests the work, using scenarios the builder
  never saw.
- **Many sessions can run at once**, sharing one machine's resources through locks, and handing work to each other
  through links.

```mermaid
flowchart TB
  I(["Owner's intent"]) --> P["Project:<br/>objective and phases"]
  P --> O1["Derived objective 1.1"]
  P --> O2["Derived objective 1.2"]
  O1 --> W1["Workstream A<br/>feature pipeline"]
  O1 --> W2["Workstream B<br/>bug pipeline"]
  O2 --> W3["Workstream C<br/>feature pipeline"]
  W1 --> E[("Records and evidence")]
  W2 --> E
  W3 --> E
  E --> V["Independent review and tests,<br/>holdout scenarios"]
  V --> PR["Primary branch<br/>pull request into main"]
  PR --> M(["Owner merges"])
```

Figure 2. The factory from intent to merge. The owner sets the objective at the top and merges at the bottom. In
between, sessions do the work, write records and check each other.

## Objective-Driven Agentic Development

**Objective-Driven Agentic Development** is the name of the methodology. **The agentic factory** is the approach as a
whole, and planning inside it is **objective-driven**. (The names may still change.)

Objective-driven means work is planned from outcomes, not from a list of tasks:

- A **project** has one **objective**: the outcome the whole project exists for, with acceptance criteria that are
  observable facts ("evidence, not dates").
- The project is broken into **phases**. Each phase has **derived objectives**, each with its own acceptance criteria,
  and one **exit gate** that says who decides the phase is done, and on what evidence.
- **Workstreams** serve exactly one derived objective each. Several may serve the same one at once.
- An objective is **done** when every one of its criteria is ticked. A criterion is ticked on evidence, with a pointer
  to what shows it is met: usually the report that delivered it.

```mermaid
flowchart LR
  PO["Project objective<br/>with its acceptance criteria"]
  PO --> PH0["Phase 0<br/>exit gate"]
  PO --> PH1["Phase 1<br/>exit gate"]
  PH1 --> D11["Objective 1.1"]
  PH1 --> D12["Objective 1.2"]
  D11 --> C1["Criterion: ticked,<br/>Evidence: pointer"]
  D11 --> C2["Criterion: unticked,<br/>Waiting: owner"]
  D11 --> WS1["Workstream: slug, branch, repos"]
  D12 --> C3["Criterion"]
  D12 --> WS2["Workstream"]
  D12 --> WS3["Workstream"]
```

Figure 3. The objective tree. The project's current phase is the first phase with an objective that is not done.

Why objectives rather than tasks? Because the factory's agents make many small decisions on their own. A task list says
what to do but not why, so an agent that meets something unexpected has nothing to decide against. An objective with
acceptance criteria tells it what success looks like, and lets anyone (an agent, a reviewer, the owner) check the
result against the same words.

## Levels of autonomy

Autonomy is how much of a stage runs without a person. The method names four levels. Autonomy is set **per repository**,
and a workstream runs at the lowest level allowed by any repository it changes.

| Level | Name | What it means |
|---|---|---|
| L0 | Assist | A person starts and accepts every stage. Every gate is a question |
| L1 | Prepared | Named in the method; its definition is not written |
| L2 | Unattended to PR | Work runs from research to review without asking, stopping only for the owner's gates |
| L3 | Gated merge | The merge happens when every gate passes. Not proposed |

```mermaid
flowchart LR
  L0["L0 Assist<br/>person starts and<br/>accepts every stage"] --> L1["L1 Prepared<br/>definition<br/>not written"]
  L1 --> L2["L2 Unattended to PR<br/>owner accepts the spec<br/>and merges the PR"]
  L2 --> L3["L3 Gated merge<br/>not proposed"]
  classDef next fill:#FFF6E5,stroke:#B7791F,color:#1A202C
  class L1,L3 next
```

Figure 4. The autonomy ladder. Amber levels are named in the method but not defined.

The full definitions of L1 and L2 are a written proposal, not in the method <span class="status proposed">Proposed</span>.
What is decided, and in the method, is the practical core of L2 inside a project: the owner's gates are each
workstream's **spec** (a bug's **rule**) and the primary branch's **pull request into main**. Research, plan, build,
verify, review and starting the next workstream run without the owner.

## Why the method has gates

An agent that has worked hard on something is the worst judge of whether it is finished. It also cannot tell the
difference between "I believe this is done" and "this is shown to be done". Gates make that difference explicit.

There are three kinds of gate in the pipelines:

```mermaid
flowchart LR
  H1{"Human gate:<br/>the owner approves<br/>a spec or a rule"} ~~~ E1{"Evidence gate:<br/>a record exists and<br/>measured results pass"} ~~~ N1["No gate:<br/>the stage's record<br/>is enough"]
  classDef human fill:#FFF6E5,stroke:#B7791F,color:#1A202C
  class H1 human
```

Figure 5. Gate kinds. A human gate is passed only by the owner. An evidence gate is passed by what was measured,
never by what a session says.

Two rules make the gates honest:

- **A claim is not proof.** A session can write anything in a file, so a field it writes is information, never proof
  that a gate passed. With Theseus, the owner's acceptance of a spec is recorded by Theseus, not in a file a session can
  write. Without Theseus, this gate rests on discipline (see "The spec gate" in Part 2).
- **Never invent a figure.** Where a number is not known, the record says `[not recorded]` or a bracketed placeholder.
  Stage times are taken from log lines and commits, never estimated, because agents asked to record times wrote
  estimates twice in the method's first trial.

## Why independent checks

**The implementer never judges its own work alone.** Review and testing are done by a different session or person.
This is not because agents are careless. It is because whoever wrote the code also wrote the tests, and both share the
same blind spots: a test written by the implementer tends to assert what the implementer believed, including what it
got wrong.

The method learned this the hard way. Twice in one day, in the first trial, a test asserted the implementer's own wrong
words. Hence the rule: **text a user acts on is checked against its source** (the spec or the vendor's documentation),
not against the code that prints it.

```mermaid
flowchart TB
  B["Builder session<br/>writes code and tests"] --> BR[("Branch")]
  BR --> V["Testing session<br/>a different session"]
  SPEC[("spec.md")] --> V
  HO[("Holdout scenarios")] --> V
  V --> EVD[("Verdicts and evidence")]
  BR --> R["Reviewing session<br/>a different session"]
  RUB[("Repo's rubric and<br/>the coding rules")] --> R
  SPEC --> R
  R --> RV[("Findings")]
  HO -.never visible.-x B
```

Figure 6. Independence. The sessions that test and review are different from the builder, and the holdout scenarios
never reach the builder.

## Why holdout scenarios

A **holdout scenario** is an end-to-end check that the sessions doing the work never see or change. The name comes
from machine learning, where a holdout set is data kept back from training so it can test the result honestly.

If the builder could read the scenarios, it would build to pass them, and passing them would prove nothing more than
its own tests do. So:

- Scenarios live in a **separate private repository**, outside the project's code.
- A spec names the scenarios that apply **by name only**.
- Only a session started in the **verifier** role reads and runs them, and it reports back **only a verdict**: each
  scenario's name, pass or fail, and one line. The details stay in the holdout repository.
- **A named holdout scenario is run, or verify stays open.** If nobody can run it, the stage does not pass, so the gap
  shows instead of being passed over. In the first trial every spec named scenarios and none was run; this rule exists
  so that cannot happen again.

The holdout guard keeps builders out of the scenarios, with or without Theseus. Part 2 describes it under
"The plugin", and Part 3 under "The holdout guard".

## What a human keeps, and why

The factory runs a great deal without the owner, but some decisions are never delegated. Each is kept because getting
it wrong is expensive, hard to undo, or affects people outside the project.

```mermaid
flowchart LR
  subgraph F["Delegated in a project"]
    direction TB
    a1["Create, start and stop<br/>the project's cards"]
    a2["Research, plan, build,<br/>verify and review"]
    a3["Branch off the primary,<br/>push, merge back,<br/>when the owner grants it"]
    a4["Record decisions,<br/>tick criteria on evidence"]
    a1 ~~~ a2 ~~~ a3 ~~~ a4
  end
  subgraph K["The owner keeps"]
    direction TB
    k1["Merging into main"]
    k2["Accepting specs and rules"]
    k3["Changing standing rules<br/>and the method"]
    k4["Production and customer data"]
    k5["Secrets and credentials"]
    k6["New scope and new<br/>tracker items"]
    k1 ~~~ k2 ~~~ k3 ~~~ k4 ~~~ k5 ~~~ k6
  end
  F ~~~ K
  classDef human fill:#FFF6E5,stroke:#B7791F,color:#1A202C
  class k1,k2,k3,k4,k5,k6 human
```

Figure 7. The boundary: what is delegated inside a project (left), and what always stays with a person (amber).

| Kept by the owner | Why |
|---|---|
| **Merging into main** | Main is what everyone else builds on and what ships. One pull request takes a project's primary branch into main, and only the owner completes it |
| **Specs and rules** | The spec says what "right" means. If an agent could accept its own spec, every later gate would measure against the agent's opinion |
| **Standing rules and the method** | Rules are what every session is held to. Lessons from a project are offered as proposals; the owner decides which become the next method version |
| **Production and customer data** | Mistakes there reach customers. Changes reach production through deployment pipelines, never from a developer's machine |
| **Secrets** | A leaked credential cannot be un-leaked. Agents never generate, copy or store secrets without approval |
| **Scope and backlog** | Extra items are noise, and scope is the owner's call. Agents propose; they do not raise items unasked |
| **Deletes** | Branches, worktrees, files and records. A delete cannot be undone before merge, so it is never a session's default |

## Rules that hold everywhere

The method has a short list of rules that apply to every pipeline. Most came from a real failure, which is why each
says what it prevents. With the plugin installed, every session is given them when it starts.

| Rule | Why it exists |
|---|---|
| Code keeps the method's coding rules | One set of rules in every repo, checked by every review; a repo may add to them, never contradict them |
| Plain files, in the repo | Pipelines, projects and records are text, reviewed and versioned like code |
| Nothing assumes one repo | A workstream may change several repos on one branch name, with a worktree per repo |
| Never invent a figure | Write a bracketed placeholder and list it |
| Stage times are measured, never estimated | Agents asked to record times wrote estimates twice |
| A sub-agent's brief carries the rules it needs | A sub-agent does not inherit its parent's rules: no deletes, the files it may write, no tracker writes, no commits or pushes, the holdout off-limits |
| Stop patching when the edges keep coming | A third fix pass in the same place is the signal to write a spec instead |
| New tests go in a new file | So "the reproduction test is unchanged since it failed" stays a plain diff check |
| Never rewrite a file through Windows PowerShell's `Get-Content` | Version 5.1 reads UTF-8 without a BOM as ANSI, and the write-back double-encodes every non-ASCII character |
| Text a user acts on is checked against its source | Tests asserted the implementer's own wrong words |
| A named holdout scenario is run, or verify stays open | Every spec named scenarios and none was run |
| An existing test changes only to correct a wrong expectation | The verifier judges whether a change is a correction or a weakening |
| No machine paths or card ids in a public repo's records | Placeholders such as `<worktree>` instead; Theseus's own suite fails any change to its method files that adds them |
| A test of a decision moved out of the UI feeds it the state the caller really holds | A test passed because it handed in a request the app had stopped making |
| A child exits once its report is in | Its parent restarts it with an instruction when there is more work |
| Check for a live owner before resuming | Two sessions in one document corrupt it |
| Full paths and full URLs, as bare text | A bare name or number means a search every time; a markdown link may show only its label |
| One log per workstream, every line timestamped | One file to follow per workstream; an untimestamped line cannot tell slow progress from a hang |
| A live process is not a healthy build | A build stuck on a retry still has a live parent: a log silent for 90 seconds is a likely stall |
| Draw what prose explains poorly | A spec, plan, brief, research note or report draws its main flow, its design and its key interaction (see "Diagrams" in Part 2) |

### Branches, worktrees and merging

| Rule | What it means |
|---|---|
| A primary branch per project, a branch per workstream | `<user>/<project>` off the trunk, named by the owner; `<user>/<workstream>` off it, never `<user>/<project>/<workstream>`, which git cannot hold |
| Push and merge freely inside a granted project | With the owner's grant, a workstream branches, pushes, merges the primary in and merges into the primary without asking, its full suite green before and again on the merge result |
| Clones are pull-only | Work is done in a worktree per repo, `<work>/<workstream>/<repo>`; cleared away, asking first, once the primary's pull request completes |
| Up to date first | A session brings its branch up to date with its base before new work and says what came in |
| Verified here, not in CI | CI agents are shared: a build reaches them known green. Suites that start containers or build a whole solution run under the machine's lock when there is one |

Outside a project, or without the grant, a session makes no branch or worktree the owner has not named, and asks before
every push. The owner-only rung of the unattended ladder, in Part 2, lists what a session never decides, branches
included.

# Part 2: The method, exactly

## The kit

The method is a small, versioned set of plain files in the Theseus repository, under `method/`. Theseus was built with
it, and runs it for other projects. The `agentic-factory` plugin, under `plugin/`, carries the same files to any Claude
Code session.

| File | What it defines |
|---|---|
| `method/README.md` | The rules that hold everywhere, the branch conventions, the two modes, the autonomy levels, the decide, record or park ladder, decisions and open questions |
| `method/project.md` | The project file format, the owner's gates in a project, rounds, telling Theseus where you are, and the evidence block |
| `method/coding-rules.md` | The coding rules every change keeps and every review checks |
| `method/pipelines/freeform.yaml` | Ad hoc work: one stage, no gates |
| `method/pipelines/feature.yaml` | research, spec, plan, implement, verify, review, compound |
| `method/pipelines/bug.yaml` | reproduce, rule (only when needed), fix, verify, then review and compound when the rule ran |
| `method/starter/project.md` | The file a new project begins with |

Each repository keeps its own **reviewer rubric**, drawn from that codebase's dated decisions and named in its
`AGENTS.md`. The kit has none, because a rubric belongs to a codebase, not to the method. A rubric adds to the coding
rules and never contradicts them.

Versions are git tags, `method-v<major>.<minor>`, separate from app releases, and tagging a version is the owner's.
`method-v0.2` gave the project file the shape Theseus reads, added the evidence block and the rule that a named holdout
scenario is run, and made the spec and the pull request into main the owner's only gates in a project. `method-v0.3`
adds the decide, record or park ladder and the branch, worktree and merge conventions. It does not change the project
file's shape, so a `Kit:` line naming `method-v0.2` or `method-v0.3` is read alike.

## The plugin

The `agentic-factory` plugin is how the method reaches a session. It works in plain Claude Code on Windows, macOS and
Linux, and sessions that Theseus starts get it too, from the same Claude Code configuration.
[Getting started](getting-started.md) installs it.

```mermaid
flowchart TB
  M[("method/:<br/>README, coding rules,<br/>pipelines, project format")] --> SR["session-rules.js"]
  SR -->|"session start,<br/>three parts"| S["A Claude Code session"]
  SK["Skills:<br/>a stage each, and commands"] --> S
  S -->|"every tool call"| G{"Trunk guard and<br/>holdout guard"}
  G -->|allowed| T["The tool runs"]
  G -->|refused| X["Refused, with the reason"]
  S -.->|"checks diagrams with"| DG["diagrams.js"]
  S -.->|"/agentic-factory:check"| CK["check.js"]
```

Figure 8. The plugin: the rules go in when a session starts, the skills say how to do each stage, and the guards stand
on every tool call.

- **Session start.** Three hooks run `plugin/scripts/session-rules.js`, each adding one part to the session, read from
  `method/` so the rules are written once: the rules that hold everywhere and the branch conventions, with what to do in
  place of each Theseus tool when the session has none; the decide, record or park ladder; and the coding rules whole.
  They are three parts because Claude Code caps each hook's output at 10,000 characters.
- **Stage skills**: `research`, `spec` (a bug's `rule` too), `plan`, `implement` (a bug's `reproduce` and `fix` too),
  `verify`, and `review` (with `compound`). Each says what its stage produces, what has to be true before moving on,
  and, with Theseus, which `now_at` to call.
- **Commands**: `new-project`, `new-workstream`, `report`, `handoff`, `verifier` and `check`, run as
  `/agentic-factory:<name>`. `check` reports the versions of Claude Code, Node and git, whether the plugin's method files
  are there, whether the guards decide sample calls as they should, and, given a home folder, whether its `project.md`
  has the lines it needs.
- **Guards**, as PreToolUse hooks on every tool call. The **trunk guard** refuses pushing to `main`, `master` or
  `trunk` and merging, approving, voting on, completing or abandoning a pull request, and asks before a branch is
  deleted or force-pushed. The **holdout guard** keeps a session out of the holdout scenarios unless its role allows.
  Both are Node scripts: if Node is missing, every tool call is refused rather than run unguarded.
- **Diagrams**: `plugin/scripts/diagrams.js <file>` draws every Mermaid diagram in a Markdown file the way Theseus does,
  and names any that does not draw. It draws in Microsoft Edge, found through the Windows registry, so it runs on
  Windows only; elsewhere it exits saying the diagrams cannot be drawn.

### What works without Theseus

Everything the plugin gives works the same without Theseus. What Theseus adds is a record no session can write, and
the automation around it. Without Theseus, the session-start rules tell each session what to do instead:

| With Theseus | Without Theseus |
|---|---|
| `gates()` and `accept_spec`: the owner accepts a spec on the board, by its content | The session stops at its spec. Only the owner's explicit words accepting it count, quoted in a dated row of the Decisions table. Nothing stops a session writing that row, so this gate rests on discipline |
| `tick_criterion` and the other `project.md` tools, and ticks from an accepted report's `Delivers:` line | Edit `project.md` by hand, in the shape `method/project.md` gives |
| `record_decision` | A dated row in the Decisions table, by `<workstream> (default, for review)` |
| `ask_owner` and `set_waiting` | The question, its options and the recommendation in `work/<slug>/questions.md`, and a `Waiting: owner:` line under the criterion it holds |
| `report_back`, and the owner confirming on the board | `work/<slug>/REPORT.md`, written with `/agentic-factory:report`; the owner reads it |
| Review and Tests cards started on every coding step | Start the checks yourself: `/agentic-factory:verifier` gives the command for a verifier in a fresh terminal, and a different session runs `/agentic-factory:review` |
| `now_at` for each stage, and skips | Skips go in `work/<slug>/skipped.md`; stages are read from the records |
| Locks, duties, the overnight queue, unattended projects, time | Not available: run one container-backed suite at a time |
| Spec and report diagrams checked when filed | Run `diagrams.js` yourself, on Windows |

## Two modes

```mermaid
flowchart LR
  subgraph SA["Standalone, ad hoc"]
    c1["A card"] --> s1["A session"] --> h1[("Handoff notes")]
  end
  subgraph PJ["Project"]
    pf[("project.md")] --> ob["Derived objective"]
    ob --> c2["Card"]
    c2 --> pl["Pipeline:<br/>stages, gates"]
    pl --> rec[("work/slug/<br/>records")]
  end
  SA -- "Add to project, or<br/>Convert to project" --> PJ
```

Figure 9. The two modes. Ad hoc work can be promoted into a project; its handoff becomes the project's first record.

- **Standalone (ad hoc).** A card, a session and a handoff. It runs `freeform`: no project file, no records folder, no
  gates.
- **Project.** A project file sets an objective and phases. Each workstream serves one derived objective and runs a
  pipeline, with gates and evidence. Evidence is always shown when it exists; only project gates block on it.

Ad hoc work joins a project by adding its card, under a slug, to the workstreams table of the objective it serves: by
hand, or in Theseus with **Add to project…**. **Convert to project…** in Theseus makes a new project with the card as
its first workstream.

## The anatomy of a stage

Every stage in a pipeline file has the same fields:

| Field | Meaning |
|---|---|
| `id` | The stage's name, such as `spec` |
| `role` | Who does it: researcher, specifier, planner, implementer, verifier, reviewer, compounder |
| `independent_of` | A role it must not share a session with. Verify and review are independent of the implementer |
| `when` | A condition for the stage to run at all |
| `inputs` | What it reads |
| `outputs` | The records and commits it writes, under `work/<slug>/` |
| `produces` | What the record must say, in prose |
| `gate` | `kind` (human, evidence or none), `who`, `passes_when`, and whether it `blocks` |
| `skip` | When the stage may be skipped. A stage with no `skip` may not be skipped |

```mermaid
flowchart LR
  IN[("Inputs:<br/>earlier records,<br/>the code")] --> ST["Stage<br/>done by its role"]
  ST --> OUT[("Outputs:<br/>a record in work/slug/,<br/>commits")]
  OUT --> G{"Gate<br/>kind, who,<br/>passes_when"}
  G -->|passes| NX["Next stage"]
  G -->|does not pass| ST
```

Figure 10. One stage. The record is written before the gate is judged, so the gate always has something to judge.

## The freeform pipeline

`freeform` is ad hoc work: a card, a session and a handoff. One stage, called `work`, with no gate. Its inputs are the
card's prompt, or its handoff when it has run before; its outputs are the work itself and the handoff, written when the
session is stopped. Tests the session ran and pull requests it opened are shown on the card when present, but never
block anything.

```mermaid
flowchart LR
  P[("Prompt,<br/>or last handoff")] --> W["work<br/>implementer"]
  W --> R["The work itself,<br/>in each repo"]
  W --> H[("Handoff,<br/>written on stop")]
```

Figure 11. The freeform pipeline: one stage, no gates.

## The feature pipeline

A feature is a new capability, or a change in behaviour, inside a project. It has seven stages.

```mermaid
flowchart TB
  R["<b>research</b> · researcher<br/>writes research.md"] --> S["<b>spec</b> · specifier<br/>writes spec.md"]
  S --> SG{"Owner accepts<br/>spec.md"}
  SG --> P["<b>plan</b> · planner<br/>writes plan.md"]
  P -->|"evidence: plan.md exists"| I["<b>implement</b> · implementer<br/>commits, implementation.md"]
  I --> V["<b>verify</b> · verifier, independent<br/>writes evidence.md"]
  V -->|"evidence: every repo passes,<br/>named holdouts run and passed"| RV["<b>review</b> · reviewer, independent<br/>writes review.md"]
  RV -->|"evidence: no open finding"| C["<b>compound</b> · compounder<br/>writes lessons.md"]
  classDef human fill:#FFF6E5,stroke:#B7791F,color:#1A202C
  class SG human
```

Figure 12. The feature pipeline. The amber diamond is the owner's gate; the labelled arrows are evidence gates.

| Stage | Record | Gate | May skip? |
|---|---|---|---|
| **research** | `research.md`: what exists, what the change touches in each repo, prior decisions, options and trade-offs; for an external system, its failure modes as well as its happy path. No code changes | none | Yes, when an accepted spec or another piece's research already covers it |
| **spec** | `spec.md`: what the change must do, from the user's side, as acceptance criteria a test or a scenario can decide; what is out of scope; which holdout scenarios apply, by name only | **human**: the owner accepts `spec.md` | Never |
| **plan** | `plan.md`: the steps, the files in each repo, the tests to write first, the risks, how each step will be verified, and the code's shape kept to the coding rules. When code moves out of an existing sequence, what that sequence guaranteed and how the new path keeps it | evidence: `plan.md` exists and implement has been reached (does not block) | No |
| **implement** | Commits on the branch in each repo, tests first, and `implementation.md`: what was done and **every** difference from the plan, however small | none | No |
| **verify** | `evidence.md`: one result per repo (build, tests, each holdout scenario) with its evidence. Run by someone other than the implementer | evidence: every repo passes, and every holdout scenario the spec names has been run by an independent verifier and passed | Never |
| **review** | `review.md`: findings against the spec, the repo's rubric and the coding rules, each citing what it breaks | evidence: no open finding (each fixed in code or accepted by the owner) | No |
| **compound** | `lessons.md`: what the method caught, what it missed, and what to change; proposed changes to `method/` as a separate commit | none: proposals only, the owner decides | No |

Research, spec, plan and reports also carry the diagrams the method asks for (see "Diagrams", below).

The verify stage carries most of the method's lessons. Steps a person is asked to carry out are checked against the
code before they are given. For a user interface, "unchanged" is checked against what is rendered, not against the
markup. And the verifier **removes each guard or condition the change adds, in a copy, and reports any test that still
passes**: a test that passes without the code it is meant to test is testing nothing.

## The bug pipeline

A bug is behaviour that differs from what was decided or documented. Its pipeline is shorter, and two of its stages run
only when the fix needed a new rule.

```mermaid
flowchart TB
  RP["<b>reproduce</b> · implementer<br/>failing test committed alone,<br/>reproduction.md"] -->|"evidence: the test fails<br/>for the reported reason"| Q{"Does the fix need<br/>a rule the code<br/>does not state?"}
  Q -->|yes| RU["<b>rule</b> · specifier<br/>Spec section of fix.md"]
  RU --> RUG{"Owner approves<br/>the rule"}
  RUG --> FX["<b>fix</b> · implementer<br/>commits, fix.md"]
  Q -->|no| FX
  FX --> V["<b>verify</b> · verifier, independent<br/>writes evidence.md"]
  V -->|"evidence: all pass, repro test<br/>unchanged, holdouts run"| Q2{"Did the rule<br/>stage run?"}
  Q2 -->|yes| RV["<b>review</b>, then <b>compound</b>"]
  Q2 -->|no| D(["Done"])
  classDef human fill:#FFF6E5,stroke:#B7791F,color:#1A202C
  class RUG human
```

Figure 13. The bug pipeline. A rule means new behaviour, which is what review is for, so review and compound run only
when the rule stage ran. With Theseus in a project, every coding step is reviewed and tested as well (Part 3).

| Stage | Record | Gate |
|---|---|---|
| **reproduce** | A test that fails for the reported reason, **committed on its own before any fix**; `reproduction.md` with the steps, expected and actual behaviour, the decision or document that says what is expected, and the failing output. If the defect is in code no test can reach, a refactor that changes no behaviour may come first, as its own commit with characterisation tests | evidence: the new test fails, for the reported reason, on the unfixed code |
| **rule** (only when needed) | The rule the fix will follow, in a few numbered lines, in the Spec section of `fix.md`, including what the code protects against and what it does when it cannot be sure | **human**: the owner approves the rule. This is the bug's spec |
| **fix** | The smallest change that makes the test pass without weakening it; `fix.md` says the cause, and why the change addresses the cause rather than the symptom | none |
| **verify** | `evidence.md`: one result per repo (build, the full test suite, the reproduction test passing unchanged, any holdout covering the behaviour) | evidence: as feature, plus the reproduction test unchanged since it failed |
| **review**, **compound** | As in the feature pipeline, when the rule stage ran | as feature |

Why commit the failing test first? Because "the test failed before the fix and passes after it, and was not changed in
between" is then a plain fact anyone can check from the history. Do not push between that commit and the fix on a
branch that CI builds and releases from. Why a rule? In the first trial one bug took three fix passes, each closing one
class of input and opening another, until the rule was written down.

## Skipping a stage

A stage may be skipped only where its pipeline says so, in its `skip` field. A session says it skipped a stage with a
line `<Stage>: <reason>` in `work/<slug>/skipped.md`, or, with Theseus, `now_at(stage, "skipped: <reason>")`. A
feature's spec and the verify stage are never skipped: only the owner's acceptance passes the first, and only the
evidence and the independent check pass the second. A bug's rule is written only when the fix needs one; with none,
nothing needs saying. A stage before the furthest recorded one that is neither recorded nor skipped is shown as "done,
no record".

```mermaid
flowchart LR
  A{"Does the stage<br/>have a skip field?"} -->|no| N["Must run"]
  A -->|yes| B{"Does its condition<br/>hold?"}
  B -->|no| N
  B -->|yes| S["Skip, and say so:<br/>skipped.md or now_at"]
```

Figure 14. Deciding whether a stage may be skipped.

## The project file

A project is a folder, its **home folder**, holding `project.md` and `work/<slug>/`, the records of each workstream.
Home folders sit side by side in one **projects folder**, outside every code repository, so records never need a branch,
a merge or a pull request, and every session sees the same copy at once. Keep the projects folder in a local git
repository with no remote, so every version of every spec is kept.

`project.md` is prose with a fixed shape: people read it, agents read it, and Theseus reads the lines that have a fixed
form. A file that does not follow the shape is shown as unreadable, with the line and the reason, never guessed at.
Without Theseus, the shape is kept by hand, and `/agentic-factory:check <home>` checks its main lines.

```mermaid
flowchart LR
  subgraph TOP["Once, at the top"]
    direction TB
    T["Title"] --> K["Kit line and<br/>Primary branch line"]
    K --> OB["Objective:<br/>one paragraph"]
    OB --> AC["Acceptance criteria:<br/>observable facts"]
    AC --> RD["Rounds table,<br/>optional"]
    RD --> RP["Repos table:<br/>repo, role, autonomy"]
  end
  subgraph PH["For each phase"]
    direction TB
    PHH["Phase heading, its state,<br/>and exit gate"] --> OJ["Objective heading and state:<br/>Round line, criteria,<br/>Waiting and Evidence lines"]
    OJ --> PL["Pipeline line:<br/>feature, bug or freeform"]
    PL --> WT["Workstreams table:<br/>Workstream, Slug, Branch,<br/>Repos, What"]
  end
  DC["Decisions table:<br/>Date, Decision, By"]
  TOP --> PH
  PH --> DC
```

Figure 15. The shape of `project.md`: what comes once at the top, then each phase, then the decisions.

A short example:

```
# Checkout redesign

**Kit:** method-v0.3
**Primary branch:** dana/checkout-redesign

## Objective
Customers pay in one step on any device.

## Acceptance criteria
- [ ] Nine in ten test customers complete payment without help.

## Rounds
| Round | Name | Began | Why | By |
|---|---|---|---|---|
| 1 | First requirements | 2026-11-18 | The first requirements | Dana |

## Repos
| Repo | Role | Autonomy |
|---|---|---|
| github/acme/shop-api | home | L0 |
| github/acme/shop-web | changed by phase 1 | L0 |

## Phase 1: Payment (Under way)
**Exit gate:** the owner accepts the evidence for each objective.

### Objective 1.1: One payment step (Under way)
- [x] Card and wallet payments share one form.
      Evidence: work/payment-step/REPORT.md, accepted 2026-11-21
- [ ] Errors are shown beside the field that caused them.
      Waiting: owner: choose the wording for declined cards

**Pipeline:** feature
| Workstream | Slug | Branch | Repos | What |
|---|---|---|---|---|
| Payment step | payment-step | dana/payment-step | shop-api, shop-web | One form for every method |

## Decisions
| Date | Decision | By |
|---|---|---|
| 2026-11-20 | Wallets come before saved cards | Dana |
```

### The lines Theseus reads

| Line | Rule |
|---|---|
| `# <title>` | The first heading of the file |
| `**Kit:** <version>` | The method version the file follows. A file at `method-v0.1` is shown as pinned to it and not read further |
| `**Before method-v0.2:** <slug>, …` | Optional: workstreams finished before the project moved to `method-v0.2`, shown at their stage with no gate marks |
| `**Primary branch:** <branch>` | The project's long-lived branch, off the trunk. Workstream branches come off it and merge back; one pull request takes it into the trunk |
| `## Phase <n>: <name> (<state>)` and `**Exit gate:**` | A phase, numbered from 0 or 1, where it stands, and who decides it is done, on what evidence. Any other `## ` heading ends the phase |
| `### Objective <n>.<m>: <title> (<state>)` | A derived objective, numbered within its phase. Top to bottom is the order of work |
| `(Done)`, `(Under way)`, `(Next)`, `(Later)` | A phase's or objective's state, at the end of its heading. Theseus shows the state the file writes and never works one out; where the file and the work disagree, it says so |
| `## Rounds` and `**Round:** <n>` | Optional: the rounds table, and under an objective's heading the round that added or reopened it |
| `- [ ]` and `- [x]` | Criteria, ticked when met |
| `Waiting: owner: …`, `Waiting: work: …`, `Waiting: on <who>: …` | Optional, under an unticked criterion: who it waits on, in plain words. Several may share one line, separated by `; ` |
| `Evidence: <pointer>` | Optional, under a ticked criterion: what shows it is met |
| `**Pipeline:** <name>` | Once under every objective: `feature`, `bug`, `freeform`, `feature or bug` when its workstreams differ, or `[to be chosen]` while none serves it |
| The workstreams table | One row per workstream slug, after the Pipeline line. The table alone puts a card in the project |

In the workstreams table, **Workstream** names the card as it appears on the board; **Slug** names both the records
folder, `work/<slug>/`, and the branch, `<user>/<slug>`; **Branch** is where its work is until merged into the primary;
**Repos** lists every repository it changes. The optional **What** column says in a few words what the piece achieves;
a What cell beginning `Added <yyyy-MM-dd>: ` marks work added after the plan was written, and one beginning
`Rework of <what>: ` a fix to something built. A card named in several rows has worked under several slugs in turn; its
last row is its current one.

### Criteria, waits and evidence

A criterion moves through a small set of states, and each state is a line in the file, so anyone can read it without
asking a session:

```mermaid
stateDiagram-v2
  [*] --> Open: criterion written
  Open --> WaitsOnOwner: Waiting owner line
  Open --> WaitsOnWork: no Waiting line, or Waiting work
  Open --> WaitsOnOthers: Waiting on someone
  WaitsOnOwner --> Open: owner answers
  WaitsOnOthers --> Open: they answer
  WaitsOnWork --> Met: delivered and accepted
  Open --> Met: delivered and accepted
  Met --> Open: unticked, Evidence line removed
  Met: Ticked, with an Evidence line
```

Figure 16. A criterion's life. With Theseus, a Waiting line on the owner puts it in the owner's "Waits for you" list.

### Who writes which lines

**Needs Theseus.** With Theseus, **Theseus writes the structured lines; sessions write the prose.** Every line Theseus
reads is written through its tools, never by hand, so a session cannot leave the file unreadable. Each tool is refused,
with its reason, when the file changed since Theseus read it, or when the edit would not read. Without Theseus, a
session edits these lines by hand, keeping the shape `method/project.md` gives.

```mermaid
flowchart LR
  S["A session"] -->|record_round| T["Theseus"]
  S -->|add_objective| T
  S -->|set_criteria| T
  S -->|tick_criterion| T
  S -->|set_waiting| T
  S -->|record_decision| T
  S -->|propose_workstream<br/>in a project| T
  O(["Owner accepts<br/>a report"]) -->|"Delivers line"| T
  T -->|"checks the file has not<br/>changed since it read it"| F[("project.md")]
  S -.prose by hand:<br/>descriptions, notes.-> F
```

Figure 17. Structured lines go through Theseus's tools; prose is written by hand.

| Tool | Writes |
|---|---|
| `record_round(name, why, objectives)` | A row of the Rounds table (making the table when there is none) and a Round line on each objective the round adds or reopens. Asks the owner first |
| `add_objective(phase, after, title, criteria, pipeline, state, waiting)` | An objective where it belongs, after the objective named, with the rest of the phase renumbered and the move recorded as a decision; or at the end of a phase. Asks the owner first |
| `set_criteria(objective, criteria, waiting)` | Criteria in an existing objective, in place of its `[criteria to be written]` line or after those it has; existing lines are never changed. Asks the owner first |
| `tick_criterion(objective, criterion, text, ticked, evidence)` | A tick with its Evidence line; unticking removes the Evidence line |
| `set_waiting(objective, criterion, text, who, what)` | A criterion's Waiting line, or removes it |
| `record_decision(decision, by)` | A dated row of the Decisions table |

Theseus also writes a workstream's row when a session in the project creates its card with `propose_workstream`, and
the ticks an accepted report delivers (see "Reports", below).

## Rounds

When the owner changes the requirements and work goes back to research, a new **round** begins. The session that
records the change adds a row to the Rounds table, with the round's name, why the requirements changed in one sentence
in the owner's words, and a Round line on each objective it adds or reopens. With Theseus it does this with
`record_round`, and the project view lists rounds in order, each after a banner saying when, by whom and why the
requirements changed. A file with no Rounds table reads as one round, "Round 1".

```mermaid
timeline
  title A project's rounds
  Round 1 : The first requirements : Objectives 1.1 to 1.4 added
  Round 2 : Owner changes a requirement : the Rounds row names why : Objective 1.2 reopened : Work returns to research
  Round 3 : A new need found in use : Objective 1.5 added
```

Figure 18. Rounds. Each round opens with the reason the requirements changed, so the history of "why" is kept.

Rounds exist so the record stays truthful. Without them, an objective that was finished and then reopened looks as if
it was never finished, and a reader cannot tell new scope from slipped work.

## Reports, and how they tick criteria

A workstream ends with a **report**, `work/<slug>/REPORT.md`, written with `/agentic-factory:report` when its work is
done or can go no further without the owner. A report is a **claim until it is accepted**. Its shape:

- the first line, `Delivers: <n>.<m>.<k>, …`, names each criterion the work met, by its objective's number and its
  place under it: `Delivers: 1.1.1, 1.1.3` is criteria 1 and 3 of objective 1.1. A line with no numbers delivers
  nothing;
- a **Verdict**: `done`, `partial`, `go`, `needs-clarification` or `kill`; `partial` when anything waits on the owner;
- a short summary, the criteria with their evidence, what was done, and, under **How it works**, the diagrams the
  method asks for;
- **Decided without the owner**: every choice taken on the "decide and record" rung, with the option passed over;
- **Waiting on the owner** and **Not done, and why**.

Then the session writes its handoff and stops: a finished session does not wait in its slot.

**Needs Theseus.** With Theseus, the session files the report with `report_back`. A report between two steps of one
objective is accepted by Theseus itself, once its diagrams draw and, for a coding step, once the step's review and
tests agree. An objective's finished report is the owner's to accept, on the board. Accepting it ticks exactly the
criteria its `Delivers:` line names, each with the report as its evidence, and marks the objective Done once every one
of its criteria is ticked. A criterion already ticked keeps its own evidence, and a number the file does not have is
reported, never guessed at. Without Theseus, the owner reads the report and ticks the criteria by hand, with the report
as their evidence.

```mermaid
flowchart TB
  R["Session writes REPORT.md,<br/>Delivers line first"] --> RB["report_back"]
  RB --> K{"Between two steps<br/>of an objective?"}
  K -->|yes| TH["Theseus accepts it once its<br/>diagrams draw and, for a coding<br/>step, its checks agree"]
  K -->|no| OW(["Owner accepts it<br/>on the board"])
  TH --> TK["Ticks each criterion<br/>it delivers, the report<br/>as evidence"]
  OW --> TK
  TK --> D{"Every criterion of<br/>the objective ticked?"}
  D -->|yes| DN["Objective marked Done"]
  D -->|no| OP["Objective stays open"]
```

Figure 19. A report with Theseus. Only what the report names is ticked, and only once it is accepted.

## The evidence block

The verify stage's result is written as a fenced block tagged `theseus-evidence` inside `work/<slug>/evidence.md`. It
holds JSON; the rest of the file stays prose. A file may hold several blocks (part 1 and part 2, or attempts); the
**last** one is the current one.

```
{
  "kit": "method-v0.3",
  "pipeline": "feature",
  "stage": "verify",
  "result": "open",
  "repos": [
    { "repo": "<repo>", "build": "pass",
      "tests": { "passed": "<n>", "total": "<n>" }, "warnings": "<n>" }
  ],
  "scenarios": [
    { "name": "<scenario>", "result": "not-run", "by": null }
  ],
  "gates": [ { "gate": "spec", "accepted": null } ]
}
```

| Field | Rule |
|---|---|
| `result` | `pass` only when every repo passes and every named scenario was run by an independent verifier and passed; otherwise `fail` or `open` |
| `repos[]` | One entry per repo changed: `build`, `tests` (passed and total, as numbers), `warnings` |
| `scenarios[]` | `pass`, `fail` or `not-run`, and `by`: who ran it |
| `gates` | **Information only.** A session can write it, so it is a claim, never proof |

```mermaid
flowchart LR
  A{"Every repo<br/>has a result?"} -->|no| O["result: open"]
  A -->|yes| B{"Every repo build<br/>and tests pass?"}
  B -->|no| F["result: fail"]
  B -->|yes| C{"Every named scenario<br/>run by an independent<br/>verifier?"}
  C -->|no| O
  C -->|yes| D{"Every scenario<br/>passed?"}
  D -->|no| F
  D -->|yes| P["result: pass"]
```

Figure 20. How the verify result is decided. A scenario nobody ran keeps it open, never passed.

With Theseus in a project, the verify stage also passes once the step's review and tests have settled, without an
evidence block (Part 3).

## The spec gate

The spec gate is the owner's main lever in a project. **A session stops at its spec.** Once `spec.md` (a bug's rule) is
written, the session says so and waits, and plans only once the version on disk is accepted. Only the owner's explicit
acceptance of this spec counts: approval of something else, or "looks fine", is not acceptance. A spec changed after it
was accepted waits for the owner again.

**Needs Theseus.** With Theseus, before it plans the session calls `gates()`, which returns this workstream's gate, the
version of the spec on disk, and whether that version is accepted, when, by whom and how. It also names any diagram in
the spec that does not draw; the owner can still accept it. The owner accepts on the board, naming the version, or can
send the spec back with a reason. The owner saying "accept" in the session's terminal is not the gate: the session
reports it with `accept_spec(slug, version, owner_words)`, quoting the owner, and Theseus asks the owner to confirm on
the board. Only then is it recorded, by the content of the version accepted.

```mermaid
sequenceDiagram
  participant S as Builder session
  participant F as spec.md
  participant T as Theseus
  participant O as Owner
  S->>F: writes the spec
  S->>T: now_at spec, waiting for acceptance
  T->>O: Waits for you: accept the spec of this piece
  alt Owner accepts on the board
    O->>T: Accept spec, naming the version
  else Owner says accept in the session's tab
    O->>S: accept
    S->>T: accept_spec with the owner's words
    T->>O: You accepted this in its tab: confirm?
    O->>T: Confirm
  end
  T->>T: records version, when, by whom, how
  T->>S: Your spec was accepted: carry on to the plan
  S->>T: gates()
  T-->>S: version on disk is accepted
  S->>S: plan
```

Figure 21. The spec gate with Theseus. Whichever way the owner accepts, only the owner's action on the board records
it, and the session is told; a stopped card is started.

Why so careful? Because a file a session can write is a claim. If acceptance were a line in `spec.md`, a session could
write it. Recording it in Theseus, by the content of the version accepted, makes the owner's decision something no
session can forge or carry across to a changed spec.

**Without Theseus** there is no record a session cannot write, so the gate is weaker and rests on discipline. Best, the
owner writes the dated Decisions row accepting the spec themselves. Otherwise the session writes it only after the
owner's explicit words, quoting them exactly, naming the spec, and saying in the row that the session wrote it.

## The coding rules

`method/coding-rules.md` holds the rules every change keeps, in every repo that runs the method. Each says why in one
line and shows the shape. A repo's `AGENTS.md` names its build and its own decisions, and may add rules, never
contradict these. Where a repo's build can refuse a breach, it does: a rule only written down is a rule sessions keep
breaking.

| Rule | Why |
|---|---|
| Naming and structure carry the meaning | A name is read every time the code is; a comment is read once, believed, and left behind when the code changes |
| Small classes, never a partial split | A class split across partial files is still one large class with shared state |
| Behaviour lives with its state | A type switch drops each case's behaviour from the type that owns it, and a new type silently misses it |
| One type per file | A reader finds a type by its file name, and a diff of one file is a change to one type |
| Explicit types, never `var` | A reader without an IDE cannot hover to find the type |
| Braces on every control structure | A second line added under an unbraced `if` runs every time |
| No regions | A region hides length instead of fixing it |
| A Program class for every executable | An explicit entry point can be found, named and tested |
| Comments say only what the code cannot | A comment that has drifted from the code is a second, wrong source of truth: no history, decisions, plans or restated code |

The plugin puts them into every session when it starts. The plan skill keeps the code's shape to them, the implement
skill checks every comment in a file touched against them, and every review checks the changed files against them,
whatever the repo's own conventions say. With Theseus, each coding step's Review card is given them in full and
reports readability findings by kind (Part 3).

## Diagrams

The method's rule **draw what prose explains poorly** asks a spec, plan, brief, research note or report to include a
Mermaid diagram of each of these it describes: the main flow (a flowchart or state diagram), the design (its parts and
what calls what), and the key interaction across sessions, systems or people (a sequence diagram). Not one per
paragraph, and never a diagram of a list or of one box. Each diagram follows a sentence saying what it shows, uses the
text's own names, marks proposed parts as proposed, and holds one idea. The text is the authority, and the diagram
agrees with it. Handoffs, bug fixes and short reports are exempt.

A diagram that does not draw shows the reader code where the picture should be, so diagrams are checked:

- **Any session, on Windows:** `node plugin/scripts/diagrams.js <file>` draws each diagram and names those that do not.
  The research, spec, plan and report skills ask for it.
- **Needs Theseus:** `gates()` names any diagram in the spec that does not draw. `report_back` names any in the
  report, and Theseus does not accept a report between an objective's steps while one does not draw.
- **Needs Theseus:** each Review card checks the diagrams in the changed documents, the spec and the report against
  their text and the code, as findings of kind Diagram.
- **Needs Theseus:** a project's overview report collects every diagram its specs, reports, plans and briefs drew
  (Part 3).

## The independent check and holdouts

The verify stage must be run by someone other than the implementer, and review too. How that happens depends on
whether Theseus is there.

**Without Theseus**, the implementer's session gives the owner a command, from `/agentic-factory:verifier <slug>`, that
starts a fresh verifier session in a new terminal with the verifier role set in its environment
(`THESEUS_ROLE=verifier`), which the session's own commands cannot set. The verifier runs `/agentic-factory:verify`:
it builds the branch, runs the full suite and every holdout scenario that names the slug, writes `evidence.md` and its
details in the holdout's `results` folder, and reports only the verdicts. A different session runs
`/agentic-factory:review`.

**Needs Theseus.** In a project, every coding step gets two cards, made and started by Theseus when the step says its
change is ready (it calls `now_at` for verify or review, or reports back with no check yet): a **Review** card, which
reads the diff against the brief, the spec, the repo's rubric and the coding rules, and always checks readability; and
a **Tests** card, which runs the full suite and the holdout scenarios that name the step, in its own throwaway
worktree. Theseus repeats the pair, pass by pass, until a pass finds nothing to fix and every test passes, and pauses
the step after five passes that do not settle. Part 3 describes the loop.

```mermaid
flowchart LR
  SPEC[("spec.md names<br/>scenarios by name")] --> VC["Tests card,<br/>or a verifier"]
  BR[("Builder's branch")] --> VC
  HO[("Holdout repository<br/>private")] --> VC
  VC --> RES[("Dated results file<br/>in the holdout repo")]
  VC --> RB["Verdicts only:<br/>name, pass or fail,<br/>one line each"]
  RB --> B["Builder's card"]
  RES -.details stay here.-x B
```

Figure 22. The independent check. Details stay in the holdout repository; the builder learns only the verdict.

Scenarios are tied to work by a line in each scenario, such as `Checks: payment-step`, naming the slugs it checks. Only
the scenarios that name a piece of work are run against it, so one folder's scenarios never judge work they were not
written for. Scenarios are written by a **scenario writer**, the one kind of session allowed to write in the holdout
folder, which writes scenarios and never code.

The **holdout guard**, a hook on every tool call, keeps the separation, with or without Theseus. A session with no role
is refused reading, searching or fetching in a holdout folder. A verifier may read the scenarios and write only in the
holdout's results folder. Only a scenario writer, started with `THESEUS_HOLDOUT_AUTHOR=1`, can change the scenarios.
Without Theseus, keep each project's scenarios in a private repository cloned beside the code as `<repo>-holdout`: the
guard protects any folder named that way, wherever it is.

## Locks

Many sessions can share one machine. Some jobs cannot safely run twice at once: two container-backed test suites starve
each other and fail in ways that look exactly like real defects. So the method runs suites that start containers, and
whole-solution builds, under the machine's lock when there is one, granted in queue order.

**Needs Theseus.** Theseus is the lock service. It holds the machine's shared **resources** (SQL test containers, build
slots, a source tree's build output, a docker compose project, a port, the shared docker stack, the local model server)
and grants each request the resources it needs, all at once or not at all. A test run or build goes through the lock
script, which works out from the command what it needs; something held across many commands is taken with
`lock_acquire` and given back with `lock_release`. The older names still work: `tests`, `dev-stack` and `llama`.
[Locks](locks.md) lists every resource.

```mermaid
sequenceDiagram
  participant A as Session A
  participant L as Lock service
  participant B as Session B
  A->>L: request what the suite needs
  L-->>A: granted
  B->>L: request the same resources
  L-->>B: queued, place 1
  A->>A: runs the suite
  A->>L: released, on any exit
  L-->>B: granted
  B->>B: runs the suite
```

Figure 23. A lock and its queue. A session never asks a holder to give way and never stops another session's process.
Only the owner reorders a queue, cancels a request or releases a lock.

**Without Theseus** there is no lock service: the lock script runs under Git Bash on Windows and waits for Theseus, and
the tests-lock guard is installed only from Theseus. Run one container-backed suite at a time.

## Working unattended: decide, record, or park

Sessions left unattended spend most of their waiting on questions a rule already answers, or that they could answer
themselves and record. In one night of unattended bug fixing, 73 waits held sessions for about 68 hours of session
time, and only 9 of them were truly the owner's call. So when a session meets a choice it would otherwise ask about, it
goes down a ladder of three rungs:

```mermaid
flowchart TB
  Q["A choice the session<br/>would otherwise ask about"] --> C1{"Rung 1:<br/>is it owner-only?"}
  C1 -->|yes| P["<b>Rung 3: park</b><br/>write the question, options and<br/>recommendation; ask_owner;<br/>set_waiting; carry on with<br/>everything that does not depend on it"]
  C1 -->|no| C2{"Rung 2: does the recommended<br/>option keep every rule, undo<br/>before merge, change nothing<br/>accepted, rest on checked facts?"}
  C2 -->|no| P
  C2 -->|yes| D["<b>Rung 2: decide and record</b><br/>take it; record_decision as<br/>default, for review; list it in<br/>REPORT.md under Decided<br/>without the owner"]
  P --> E["When nothing is left: commit,<br/>handoff, report partial, stop.<br/>The owner's answer starts it again"]
  classDef human fill:#FFF6E5,stroke:#B7791F,color:#1A202C
  class P,E human
```

Figure 24. Decide, record, or park. Nothing that belongs to the owner is decided for the owner; a session never holds its
slot waiting for an answer. Without Theseus, `ask_owner` and `set_waiting` are a `questions.md` entry and a
`Waiting: owner:` line, and `record_decision` is a Decisions row written by hand.

**1. Owner-only: never decided by a session.**

- Completing, approving, abandoning or auto-completing a pull request into the trunk, voting on it or changing its
  reviewers, bypassing a branch policy, deleting its source branch, pushing or force-pushing to the trunk, and
  force-pushing the primary. The trunk guard refuses the trunk's. "Go ahead", "carry on" or "do it" is never this
  authorisation. A session may create a pull request it was asked for, edit its title and description, comment,
  resolve threads it has answered, and read its state.
- Deleting anything: branches, worktrees, files, records.
- Creating a tracker item. An analysis recommending one, an option picked in a plan, a defect found mid-task and
  "carry on" are none of them the owner's say-so. Transitions, worklogs, comments and links on the item the work
  belongs to are fine.
- Accepting a spec or a bug's rule, and confirming a report.
- Changing a standing rule, and naming a new project's primary branch.
- Machine-wide configuration: drive mappings, PATH and persistent environment variables, the registry, services,
  scheduled tasks, installed software and global tool configuration.
- Production, secrets, customer data, and every change to shared cloud infrastructure outside its pipeline.
  Read-only queries are fine; a data fix on a production-like database is a script for a person to run, in a
  transaction with the commit left out, printing counts before and after.
- A product decision the brief and the project's decisions leave open.

**2. Decide and record.** Anything else, the session decides. It takes the option it would recommend, provided all of
these hold: it keeps every standing rule; it can be undone before the change merges, because it lives on the
workstream's branch or in its own records; it changes no spec, rule or decision the owner has accepted; and the facts it
rests on are checked against the real system, not remembered. It records the choice with `record_decision`, by
`<card> (default, for review)`, and lists it in its report under **Decided without the owner**, with the option it
passed over. The owner can overturn it at review.

**3. Park.** When rung 1 applies, or rung 2's conditions do not hold, the session writes the question with its options
and its recommendation, calls `ask_owner`, and records who it waits on with `set_waiting`. Then it carries on with every
part of the work that does not depend on the answer. When nothing is left, it commits what it has, writes its handoff,
reports with verdict `partial`, and stops.

A session never ends a turn on a question written in prose, because an ended turn looks finished. Claude Code's
question tool holds the session until it is answered, so it is used only when the owner is at the desk. In a Theseus
project set to run unattended, the question tool is refused, and the session parks instead (Part 3).

Further rules for unattended runs:

| Rule | Why |
|---|---|
| Check a fact before it becomes a decision or a brief: the tracker's real workflow states, tests whose expectations the fix reverses, how live code uses what a change blocks | A wrong fact written into a brief became one night's longest single wait, about 10 hours |
| Once the report is in, stop: write the handoff, report, end the session | The owner confirms a report without a live session. Finished sessions held their slots for about 12 hours |
| Commit a shared notes repository with care: stage only your own paths, never `git add -A`; on a lock file, retry with a growing delay up to five times; never delete a lock file | Concurrent commits and a stale lock blocked notes overnight |
| A wait is never a sleep: a locked run is one command line in its own call; anything long runs in the background, watched by a monitor | The lock guard reads only the line it is given |
| A failed turn is not the end of the work: after a network or API error, the next session to look, or Theseus, resumes it with "carry on where you were" | Seven sessions sat idle after a short network outage until someone typed "try again" |

## Lessons and the compound stage

The method improves from its own use. Every feature, and every bug that needed a rule, ends with a **compound** stage
that writes `lessons.md`: what the method caught, what it missed, and what to change in a pipeline, the rubric or
`AGENTS.md` so it is caught next time. These are proposals only. The owner accepts or rejects them, and accepted lessons
make the next method version.

```mermaid
flowchart LR
  W["A piece of work"] --> C["compound stage"]
  C --> L[("lessons.md:<br/>caught, missed,<br/>proposed change")]
  L --> O{"Owner accepts?"}
  O -->|yes| M["Next method version,<br/>a new tag"]
  O -->|no| X["Recorded, not applied"]
  M --> P["Projects move up<br/>when the owner chooses"]
```

Figure 25. How the method compounds. A project moves to a new method version deliberately, never by accident.

# Part 3: The factory in Theseus

## What Theseus is

Theseus is a Windows desktop application that runs many Claude Code sessions at once and shows them on one board. It
does not host terminals. It launches Claude Code into Windows Terminal tabs (or headless, with no tab) and tracks them
from the outside, so sessions you started by hand appear on the same board as the ones it started. Its pieces (the app,
the tool server inside it, the launcher, the hook and the files it keeps) and the split between what Theseus does and
what the agents do are in [How Theseus works](how-theseus-works.md).

A few design points matter for everything that follows:

- **Session identity is minted before the tab opens**, which is what makes a session resumable tomorrow rather than
  merely restartable.
- **Each session gets its own tool endpoint**, identified by the path it connects on rather than by anything it says,
  so a session cannot act as another workstream.
- **The project file is the source of truth.** Theseus watches the projects folder and reads a project again within a
  couple of seconds of a file changing.
- **Theseus never trusts a session's word for where it is.** It works out each stage from the records folder.

## The board

The board is a grid. **Columns** are stages you name (a new board has Today, In flight, Parked and Done) or, in another
view, session states (Needs you, Working, Idle, Not running, Done). **Rows** are areas you name (a new board has one,
Unfiled), or folders, chains, or none. Cards are dragged only along what you place by hand. [The board](board.md) has
the details.

**Paused** and **Blocked** are marks on a card, not columns, so a card keeps its stage while it waits. Paused is set aside
on purpose; Blocked is waiting on something outside your control.

```mermaid
flowchart LR
  subgraph C1["Needs you"]
    direction TB
    a["Card asking<br/>a question"]
  end
  subgraph C2["Working"]
    direction TB
    b["Card: busy"] ~~~ p["PROJECT card"]
  end
  subgraph C3["Idle"]
    direction TB
    c["Card: idle"]
  end
  subgraph C4["Not running"]
    direction TB
    d["Card: ended"] ~~~ e["Card with<br/>Paused mark"]
  end
  subgraph C5["Done"]
    direction TB
    f["Report back<br/>confirmed"]
  end
  C1 ~~~ C2 ~~~ C3 ~~~ C4 ~~~ C5
  classDef human fill:#FFF6E5,stroke:#B7791F,color:#1A202C
  class a human
```

Figure 26. The board viewed with columns by session state: the left column is everything waiting on you.

## A card's lifecycle

A card is one workstream. Its colour and wording follow its live session, not its plan file.

```mermaid
stateDiagram-v2
  [*] --> NotStarted: created
  NotStarted --> Starting: Start
  Starting --> Working: session opens
  Working --> Idle: turn ends
  Idle --> Working: new turn
  Working --> NeedsYou: asks a question
  NeedsYou --> Working: answered
  Idle --> Stopping: Stop requested
  Working --> Stopping: Stop requested
  Stopping --> Ended: handover written, exit
  Ended --> Starting: Start again, resumes
  Ended --> Done: report confirmed, or last stage
  Done --> Starting: Restart for more work
  Ended --> Archived: Archive
  Done --> Archived: Archive
  Archived --> Ended: Restore
```

Figure 27. A card's lifecycle. Paused and Blocked are marks that can sit on any state that has no session.

**Stopping never kills.** Stop writes a request; a hook in Claude Code, which runs at the end of every turn, hands the
request to the session instead of letting the turn end. The session writes its handover notes; once they appear and the
session has been quiet for 20 seconds, Theseus types `/exit` into its tab. A killed session writes nothing, and the next
session would start blind.

```mermaid
sequenceDiagram
  participant O as Owner
  participant T as Theseus
  participant H as Stop hook
  participant S as Session
  O->>T: Stop
  T->>T: writes a stop request
  alt Session is idle
    T->>S: types one word into its console, to start a turn
  end
  S->>H: turn ends
  H->>S: stop request delivered, once
  S->>S: writes handover notes
  T->>T: notes appear, 20 s quiet
  T->>S: types /exit
  S-->>T: tab closes
```

Figure 28. Stopping a session with its handover. Requests expire after four hours, so an evening request cannot
interrupt the next morning.

Some sessions end by themselves once idle for half a minute with no question of their own open: a verifier once it has
filed its report, a scenario writer once it has written its scenarios, a card that reports back once its report is
accepted, and, in an unattended project, a card that has filed its report and written its handoff. A project's lead
never ends by itself.

## Projects and the project view

Every project in the projects folder shows on the board as one **project card**, marked PROJECT, in the project's own
colour, with its current phase, how many objectives are done, one sentence saying where it is, and counts: done, busy,
waiting on you, being checked, stuck, still to do. The project's own cards leave the board while the
project card stands for them. The project view also has an **All projects** tab beside one tab per project.

A project has a **lead card**, which starts first and plans objectives that have no workstream yet. A project starts and
stops as a whole: Stop remembers which cards had a session and asks each to hand over; Start starts exactly those again.

```mermaid
flowchart TB
  PC["Project card on the board"] -->|Open| PV["Project view"]
  PV --> SUM["Where it is: one sentence,<br/>six counts"]
  PV --> WFY["Waits for you band"]
  PV --> OVR["Overview report"]
  PV --> LENS{"Group by"}
  LENS --> RW["Rounds and work:<br/>pieces phase by phase,<br/>objective by objective"]
  LENS --> OO["Objectives only:<br/>phases, objectives,<br/>criteria counts"]
  RW --> BOX["A box per piece of work"]
  OO --> BOX
  BOX --> STG["Its stages, each<br/>with a mark"]
  BOX --> ACT["View spec, Accept spec,<br/>Independent check,<br/>Focus, Start, Stop,<br/>Open records"]
  PV --> PROP["Properties pane:<br/>state in words, records,<br/>links, checks, criteria to tick"]
```

Figure 29. The project view. It shows where the project is without asking any session.

Each stage of a box carries a mark and a word, so nothing depends on colour alone:

| Mark | Word | Comes from |
|---|---|---|
| ✓ | Done | The stage's record, or a later stage recorded |
| ◆ | Waiting on you | A gate or a question that is the owner's |
| ● | Busy | The session's own `now_at` |
| ⚠ | Stuck | The records, or the card's Blocked mark; never the passing of time |
| ◐ | Holdouts not run yet | The evidence block |
| – | To do | Nothing recorded yet |

**How a stage is worked out.** A stage is reached when its record file is in `work/<slug>/`; a numbered one, such as
`review-2.md`, counts too. A bug's stages sit under the feature's columns: reproduce under research, rule under spec,
fix under implement, and a bug has no plan. The spec stage takes its state from the spec gate; verify passes on a
passing evidence block or once the step's review and tests have settled, and review is reached when they settle. Every
other stage passes once a later one is reached. A card that writes past an unaccepted spec stays shown at the spec,
marked "ahead of your gate".

**The overview report.** **Overview report** (Alt+O) writes one document a reader new to the project can follow, made
from its records and the board as they stand: what it is for, how it fits in, the plan at a glance as two diagrams,
every phase and objective with its criteria and each workstream's report, the design decisions, the diagrams the
workstreams drew, what blocks it, and what is next. It is written as `overview\OVERVIEW.md` in the project's home
folder, with **Save as PDF**. Two parts are a session's prose rather than facts from the records; the lead writes them
in `overview\notes.md` when asked, and a later report says when they have fallen behind. See
[The project view](project-view.md#the-overview-report).

**Project properties** hold the project's colour, its holdout folder, its run mode, whether workstreams may branch off
the primary and merge back without asking, whether the overnight queue resumes idle cards, and whether it runs
unattended.

### Worktrees made at the start

When a project card starts, Theseus reads its row in `project.md`. If the row names a branch of its own, Theseus gets a
worktree ready for each repository in the row before the session opens: `<worktrees folder>/<slug>/<repo>`, on the
row's branch, made off the project's primary branch. Every repository is checked before anything is made, so a refused
start leaves nothing half made. **Theseus never clones, fetches or pushes.**

```mermaid
flowchart LR
  ROW["Row: slug payment-step,<br/>branch dana/payment-step,<br/>repos shop-api, shop-web"] --> F{"Clone found for<br/>every repo?"}
  F -->|no| R["Start refused,<br/>status bar says why"]
  F -->|yes| W1["work/payment-step/shop-api<br/>on dana/payment-step"]
  F -->|yes| W2["work/payment-step/shop-web<br/>on dana/payment-step"]
  W1 --> S["Session opens, told<br/>each folder and branch"]
  W2 --> S
```

Figure 30. One branch name across repositories, one worktree each.

## Links, hand-overs and reports

A **chain** is work that passes from one workstream to the next: analysis, then design, then implementation. Two cards
are joined by a link of one of two kinds:

- **Hands over**: the parent hands its work to the child, which carries it into the next stage. A child waiting on a
  hand-over document is held back until it is accepted.
- **Reports back**: the child reports its own result back to its parent when it is done.

```mermaid
flowchart LR
  P["Parent card"] -->|"hands over:<br/>hand-over document"| C["Child card"]
  C -->|"reports back:<br/>REPORT.md"| P
```

Figure 31. The two kinds of link. Each can name the document it carries.

A report is a claim until it is accepted. The child files its document with `report_back`; the link shows Reported and
waits. Inside a project, a report between two steps of an objective is accepted by Theseus once its diagrams draw and
the step's checks agree; any other report is the owner's to confirm, on the board. Theseus then tells the parent.

```mermaid
sequenceDiagram
  participant C as Child session
  participant T as Theseus
  participant O as Owner
  participant P as Parent session
  C->>C: writes REPORT.md
  C->>T: report_back with the document and a summary
  T->>O: Needs you: confirm this report
  C->>C: exits once its report is in
  O->>T: Confirm
  T->>T: ticks the criteria it delivers
  T->>P: Report confirmed, with its next turn
  alt In a project, parent stopped
    T->>P: starts it, unless paused, blocked or archived
  end
  opt More work for the child
    P->>T: start_workstream child, instruction
    T->>C: started with the instruction
  end
```

Figure 32. A report back the owner confirms. A report by itself never satisfies a link.

## Proposals

A session that thinks part of its work belongs in a new workstream writes a **brief** (what to do, what to read, what is
out of scope) and proposes it with `propose_workstream`. What happens next depends on where the session is.

```mermaid
flowchart TB
  S["Session writes a brief,<br/>calls propose_workstream"] --> W{"Is the session<br/>in a project?"}
  W -->|yes| PJ["Card made at once,<br/>no approval"]
  PJ --> ROW["Row written under the<br/>objective it names"]
  ROW --> SN{"start_now?"}
  SN -->|yes| RUN["Card starts"]
  SN -->|no| WAIT["Card waits to be started"]
  W -->|no| OB["Nothing exists yet:<br/>no card, link or tab"]
  OB --> REV{"Owner reviews<br/>on the board or in the tab"}
  REV -->|Approve| MK["Card and links made"]
  REV -->|Reject| NO["Session told, with a note"]
```

Figure 33. Proposals: approval on the ordinary board, none inside a project.

- **In a project** the owner reviews objectives and their specs; the cards are the sessions'. A proposal must name an
  objective already in the project file, or it is refused and nothing is made.
- **On the ordinary board** the owner approves each proposal. A workstream may have at most three proposals waiting, and
  a child may propose but a grandchild may not.
- **Either way**, approving never authorises a tracker item, a branch, a worktree, a push or a pull request, except what a
  project's branch rules grant. Theseus refuses a proposal whose brief is missing, that points at another workstream's
  handoff, or that names a tracker issue the proposing card does not hold.

**Which cards a session may act on.** In a project, every card of the project but its own. On the ordinary board, only
its **descendants**: cards made from proposals it raised and the owner approved. Theseus works this out from its own
records, not from what the session says. A card the owner paused is never started by a session; the request becomes a
line in Waits for you, which the owner allows or refuses. A session gives work to an existing card with
`start_workstream` and an instruction, never by a message to that session, so the instruction shows on the card.

## The tools a session gets

Every session Theseus launches is connected to Theseus's MCP server. Read-only and self-annotating tools run without
asking; tools that act on other cards ask for permission unless the session runs in a mode that approves tools itself.

| Group | Tools | What they do |
|---|---|---|
| Identity and time | `whoami`, `start_work`, `stop_work`, `time_for` | Which workstream this is; which tracker issue (a Jira key, for example) it is on; attended and machine time for an issue |
| Work items | `record_work_item`, `name_work_items` | Tell the card about a tracker issue or pull request, so its drop-downs show titles |
| Board events | `events` | What the owner did on the board that concerns this session since it last asked |
| Links | `related`, `report_back`, `link_workstream`, `unlink_workstream` | See links, file the document a link asks for, link or unlink when asked |
| Proposals | `propose_workstream`, `proposal_status`, `approve_proposal`, `reject_proposal`, `withdraw_proposal` | Propose new work, and act on proposals only when the owner says so |
| Other cards | `workstreams`, `start_workstream`, `stop_workstream`, `pause_workstream`, `resume_workstream` | List and act on the cards this session may reach |
| Gates and asking | `gates`, `accept_spec`, `ask_owner` | The spec gate's state; report an acceptance said in the tab; show a question on the board |
| Project file | `now_at`, `record_round`, `add_objective`, `set_criteria`, `tick_criterion`, `set_waiting`, `record_decision` | Say which stage it is in; write the structured lines of `project.md` |
| Checks | `record_review`, `record_tests` | A Review or Tests card records its half of a pass |
| Reporting | `standup_note` | Tell the owner's morning standup something the records cannot show |
| Duties | `set_duty`, `duties`, `pause_duty`, `end_duty` | Recurring instructions, kept by Theseus |
| Locks | `locks`, `lock_acquire`, `lock_release`, and `rule_resource` for the lock arbiter only | Take and give back resources held across many commands; rule on a resource the lock table does not know |

**Asking the owner.** A session that needs an answer asks with Claude Code's question tool **and** calls `ask_owner`
with the same question, so it shows on its card and in Waits for you; once the question tool has the answer, it calls
`ask_owner` again to say it is answered. A turn that ends with a question written only as prose looks finished on the
board. `ask_owner` takes two to four options, each naming an action and its outcome, and tells the session to name every
card, file or setting by its title or full path and to say which project a card is in. A question whose answers cannot
be listed is split until they can.

**Answering on the board.** **Answer it** on a question asked with `ask_owner` opens it in Theseus: the question, why it
is asked, each of its options as a button, and a smaller **Answer in my own words…** below them. In Waits for you, each
question says which card asked it and in which project. Your answer goes to the session as its next turn: typed into its
tab, given to a headless run when its turn ends, or given with the start that resumes a session that has ended. A card
you stopped or paused keeps the answer until it next runs, and the wait says "answered, waiting to be delivered" until
the answer has reached it. A session stopped at a prompt in its tab, or at the question tool, is answered there:
**Answer it** brings the tab forward.

## Review and tests on every step

In a project, every coding step is reviewed and tested by Theseus itself. Nobody writes the checking cards and nobody
starts them.

```mermaid
sequenceDiagram
  participant B as Builder card
  participant T as Theseus
  participant R as Review card
  participant X as Tests card
  B->>T: now_at verify or review, change ready
  T->>R: makes or starts it, pass n
  T->>X: makes or starts it in a throwaway worktree
  R->>T: record_review: findings by kind, fixed ids
  X->>T: record_tests: run, failed, scenario verdicts
  alt Nothing to fix and every test passed
    T->>B: checks passed: merge, report, report_back
  else Findings or failures
    T->>B: each finding and failure to fix
    B->>T: fixed, now_at review for pass n+1
  else Five passes without settling
    T->>B: paused, the owner is asked
  end
```

Figure 34. One step's checks, pass by pass. The builder learns only findings, counts and one-line verdicts, never the
scenarios.

- The **Review** card is a session that did not write the code. It reads the branch's diff against the step's brief,
  its spec, the repo's rubric and the coding rules, which its brief carries in full. Whatever the brief says, it checks
  every changed file for clear names and structure, small classes and methods, no partial split, minimal comments, and
  comments that disagree with the code, restate it or record history or a plan, and it checks the diagrams. Each
  finding has a kind, so findings can be counted.
- The **Tests** card runs the full suite, then the hidden scenarios whose `Checks:` line names the step. It reads the
  scenarios as a verifier does, writes its details to the holdout's `results` folder, and reports only each scenario's
  name, pass or fail, and one line. It works in a throwaway worktree of the step's own worktree, where it may break the
  change in a copy to show the tests catch it; the worktree is removed when the pass is in.
- When a pass finds nothing and every test passes, the step finishes by itself: it merges, reports, and its report
  carries the checks, such as "Review: 3 passes, 7 findings, all fixed · Tests: 4,612 run, 0 failed".
- After five passes that do not settle, the step is paused and one line in Waits for you names what it cannot get past.

The passes are kept in `checks.jsonl` in the step's records folder, and the **Checks** section of its Properties lists
every one. [Verifying with holdouts](holdouts.md) has the details.

## Verifiers and scenario writers

**Independent check…** on a card's menu makes a **verifier card** for that card on demand, mostly for cards in no
project: a fresh session in the checked card's folder, with the holdout folder in reach, linked both ways and started
at once. It runs the scenarios whose `Checks:` line names the change, writes its details to a dated file in the
holdout's `results` folder, and reports back only each scenario's name, pass or fail, and one line. A build that has a
verifier gets no second one. Confirming a verifier's report also stops the verifier.

Theseus finds each project's holdout folder in this order: a folder chosen in the project's **Project properties**; the
clone of a holdout repository the project's Repos table names, with a role beginning "holdout"; a folder named after the
project's home repository with `-holdout`, beside its clone; otherwise Theseus's own, under its data folder, made as a
local git repository. A **scenario writer** card, the one kind of session allowed to write there, writes the scenarios
and their `Checks:` lines, and never code.

### The holdout guard

The holdout guard is installed as a Claude Code hook from **Tools > Options > Guards**, or by the plugin. A role
reaches the guard through an environment variable set on the session's process, which the session's own commands
cannot change: Theseus sets it for verifier, Tests and scenario writer cards.

```mermaid
flowchart LR
  A["Any tool call"] --> G{"Holdout guard:<br/>does it name a<br/>holdout folder?"}
  G -->|no| OK["Allowed"]
  G -->|yes| R{"Session's role"}
  R -->|none| X["Refused"]
  R -->|"verifier, or Tests card"| V["Read scenarios,<br/>write only results"]
  R -->|scenario author| SW["Write scenarios"]
```

Figure 35. The holdout guard decides by the session's role, which the session cannot set itself.

The guard is a tripwire against accidents, not a wall. It reads the paths, commands and addresses a tool is given, so a
shell command that builds a path the guard cannot see could still reach the folder. The separation holds because
builders have no reason to look and are refused when they do, and because the verdict is the only thing that flows back.

## Locks in Theseus

Theseus holds the machine's resources and shows them in the Locks panel: who holds each, for how long, and who is
waiting, in order. If Theseus is not running, nothing is granted and sessions wait. Builds and container suites go
through the lock script, which asks Theseus for what the command needs and releases it however the run ends; anything
held across many commands is taken with `lock_acquire` and given back with `lock_release`.

```mermaid
sequenceDiagram
  participant S as Session
  participant SC as Lock script
  participant T as Theseus
  S->>SC: wait, naming the command
  SC->>T: request what it needs
  T-->>SC: queued, token printed
  T-->>SC: granted
  S->>SC: run with token, the test command
  Note over S,SC: must start within 2 minutes of the grant
  SC->>SC: runs the suite
  SC->>T: release, on any exit, including Ctrl-C
```

Figure 36. Waiting and running are separate calls, so a long wait cannot use up a long run's time.

A request that could never be granted, because two of one session's requests would wait on each other, is refused at
once. If a holder of the SQL test containers dies without releasing them, Theseus ends its test hosts and removes the
test containers it started before granting the next. The toolbar count turns amber when a hold has lasted over 90
minutes, when a session's hold has gone idle, or when a test container is running that no session owns.
[Locks](locks.md) has the details.

## Headless runs, budgets and breakers

A card can run **headless**: Claude Code in print mode, with no tab, its input and output streamed as JSON, started and
read by Theseus. A card's run mode is its own choice if it has one, else its project's, else headless for verifier,
scenario writer, Review and Tests cards (whose work nobody watches), else a tab. A headless run can be followed in its
output window, or ended and resumed as the same conversation in a tab. At most three headless runs go at once on the
machine; the rest queue.

Headless runs can work inside **budgets**, checked before a run starts and watched while it runs. Every limit is off
until it is set, in Options or for one project:

| Limit | Default |
|---|---|
| Cost per run | Off |
| Tokens per run (input, output and cache creation) | Off |
| Time per run | Off |
| Cost per card per day | Off |
| Cost per project per day | Off |
| Asked to hand over and stop at | 90% of a run's token or time limit |
| Allowance for the handover after a hard cost stop | 1 US dollar |

A cost limit is also passed to Claude Code as its own cost cap, the hard backstop, because cost is known only at the end
of a turn; if that cap ends a run without a handover, the run is resumed once, told only to write it.

**Circuit breakers** stop a card that is failing in a loop:

| Breaker | Trips when |
|---|---|
| Crashes | Three runs in a row crashed or failed to start |
| No progress | Three runs in a row ended with no commit, record, tick or report |
| Same error | Three runs in a row failed with the same error |
| Over time | One run went 15 minutes past its time limit, and was interrupted |

```mermaid
flowchart TB
  RQ["Run requested:<br/>owner, duty, queue,<br/>or Theseus itself"] --> BK{"Breaker tripped?"}
  BK -->|yes| RF["Refused: only the<br/>owner's Reset clears it"]
  BK -->|no| BU{"Day's budget left<br/>for card and project?"}
  BU -->|no| RF2["Refused: budget reached"]
  BU -->|yes| SL{"A free slot?"}
  SL -->|no| QU["Queued"]
  QU --> SL
  SL -->|yes| RN["Run, with limits:<br/>least of run limits<br/>and what is left today"]
  RN --> LG[("Run ledger:<br/>cost, tokens, outcome")]
  LG --> JD{"Breakers judged"}
  JD -->|trips| PA["Card paused,<br/>wait shown to owner"]
  JD -->|ok| DN["Ready for next run"]
```

Figure 37. A headless run. Every run is recorded in the ledger, and a tripped breaker or spent budget shows as a wait
for the owner.

## Duties and the overnight queue

A **duty** is an instruction Theseus gives a card again and again on a cadence, such as "check for new bugs and update
the register" every two hours. Without duties, a session that should look at something periodically has to loop in its
own tab, and that loop dies with the session. Theseus keeps duties itself, so they survive a restart of Theseus or the
machine.

```mermaid
flowchart TB
  DUE["A duty comes due"] --> ST{"The card is"}
  ST -->|"open and idle"| HI["Instruction handed in<br/>as its next turn"]
  ST -->|"not running"| SS["Session started<br/>with the instruction"]
  ST -->|"working"| WT["Waits until<br/>the turn ends"]
  ST -->|"asking the owner"| WQ["Waits: nothing is typed<br/>into a waiting session"]
  ST -->|"paused, blocked,<br/>or stopped by you"| SK["Skipped, and<br/>the skip recorded"]
```

Figure 38. What a duty does, by the card's state. Missed runs run once, never in a burst.

Duties have a daily cap (24 runs by default), pause themselves after three failed runs in a row, and can wait out quiet
hours. A session sets a duty with `set_duty` on its own card or on cards it may start; a duty the owner set is the owner's, and
no session can change it.

The **overnight queue** is a duty Theseus runs for each project. It wakes an **open, idle** card to carry on when all of
these hold: the project is running; the card's piece of work is not done; nothing about it waits for the owner and it
is not held at a gate; the card is not paused, blocked, stopped by the owner, or a verifier; and it has been idle longer
than the threshold (30 minutes by default). It never starts a card that is not running, wakes a card at most six times a
day by default, and having woken a card does not wake it again until the card's work has moved on. It is off for every
project until the owner ticks **Resume idle cards** in the project's properties.

```mermaid
flowchart TB
  C["An idle card"] --> A{"Project running?"}
  A -->|yes| B{"Its work<br/>not done?"}
  B -->|yes| D{"Nothing waits<br/>on the owner,<br/>not at a gate?"}
  D -->|yes| E{"Not paused, blocked,<br/>stopped by you,<br/>or a verifier?"}
  E -->|yes| F{"Idle longer than<br/>the threshold?"}
  F -->|yes| G["Told to carry on"]
  A -->|no| N["Left alone"]
  B -->|no| N
  D -->|no| N
  E -->|no| N
  F -->|no| N
```

Figure 39. The overnight queue's test for waking a card.

## Unattended projects

**Run this project unattended**, in a project's properties, says nobody is expected at the desk. Only the owner can set
it: no session and no project file can. From each card's next start:

- the question tool is refused, so a session parks its question on the board with `ask_owner` and carries on, rather
  than holding its slot;
- a card that has filed its report and written its handoff is ended, and its report waits on the board;
- a turn cut off by a network or API error is tried again with "carry on where you were", after a growing delay, up to
  six times. A sign-in or a usage limit is never tried again, because only the owner can fix those.

## One bug from the tracker to a pull request

This sequence follows one bug from your tracker (Jira, for example) through a bug-fixing project. The project's own
decisions say where its branches come from and who may raise a pull request; the owner always completes it.

```mermaid
sequenceDiagram
  participant O as Owner
  participant L as Lead card
  participant T as Theseus
  participant F as Fix card
  participant C as Review and Tests
  Note over O,L: triage reads the bug in the tracker
  L->>T: propose_workstream under the bug's objective, start now
  T->>F: row written, worktrees made, card started
  Note over F,C: start_work with the issue key, bug moved to In Progress
  F->>F: reproduce: failing test, committed alone
  opt The fix needs a rule
    F->>T: rule written, ask_owner
    T->>O: Waits for you: approve the rule
    O->>T: approves on the board
    T->>F: told to carry on
  end
  F->>F: fix: smallest change, fix.md
  F->>T: now_at verify, change ready
  T->>C: makes and starts a pass
  C->>T: record_review, record_tests
  T->>F: checks passed: merge, report
  F->>T: report_back, Delivers line first
  T->>O: Waits for you: confirm the report
  O->>T: confirms
  T->>T: ticks the delivered criteria
  Note over F,C: pushes, comments on the bug, record_work_item
  Note over O,L: reviews and completes the pull request into main
```

Figure 40. One bug from the tracker to a pull request. The owner's touch points are the rule (only if one was needed), the
objective's report, and completing the pull request.

## A project night run

This sequence shows a project left running overnight, unattended, with its queue switched on.

```mermaid
sequenceDiagram
  participant O as Owner
  participant T as Theseus
  participant L as Lead
  participant A as Card A
  participant B as Card B
  participant C as Card C
  O->>T: Start project, unattended, queue on
  T->>L: starts the lead first
  L->>T: start_workstream A, B and C, with instructions
  T->>A: run, inside its budget
  T->>B: run, inside its budget
  T->>C: run, inside its budget
  A->>T: spec written, ask_owner
  Note over A: parked at its gate, the queue leaves it
  B->>T: change ready
  Note over T: runs B's review and tests, pass clean
  B->>T: report_back, then ends
  C->>T: idle 30 minutes, work not done
  T->>C: overnight queue: carry on
  C->>T: three runs, no commit and no record
  T->>T: breaker trips, C paused
  Note over O,T: Morning
  T->>O: Waits for you: A's spec, B's report, C's breaker
  O->>T: accepts A's spec, confirms B's report, resets C
  T->>A: Your spec was accepted: carry on to the plan
  T->>L: B's report confirmed, criteria ticked
```

Figure 41. A night run. By morning the owner's decisions are gathered in one list, each with the action to take.

## What is built and what is proposed

| Area | State |
|---|---|
| The `agentic-factory` plugin: rules at session start, stage skills, commands, trunk and holdout guards | <span class="status built">Built</span> |
| The board, cards, start and stop with handover, resume tomorrow | <span class="status built">Built</span> |
| Projects, project card, lead card, project view, rounds, Waits for you | <span class="status built">Built</span> |
| Links, hand-overs, reports, proposals, sessions acting on cards | <span class="status built">Built</span> |
| The spec gate recorded on the board | <span class="status built">Built</span> |
| Reports that tick the criteria their Delivers line names | <span class="status built">Built</span> |
| Review and tests on every coding step, pass by pass, with a throwaway worktree for the Tests card | <span class="status built">Built</span> |
| Verifier cards on demand, scenario writers, the holdout guard | <span class="status built">Built</span> |
| Diagrams checked in specs and reports | <span class="status built">Built</span> |
| The project's overview report, as Markdown and PDF | <span class="status built">Built</span> |
| Locks by resource, with the Locks panel | <span class="status built">Built</span> |
| Worktrees per repository made at start | <span class="status built">Built</span> |
| Headless runs, budgets, circuit breakers | <span class="status built">Built</span> |
| Duties and the overnight queue | <span class="status built">Built</span>; the queue is off until switched on per project |
| Unattended projects | <span class="status built">Built</span> |
| Pull request and CI status on cards | <span class="status built">Built</span> |
| Decide, record, or park, and the branch conventions | <span class="status built">In the method</span> files for `method-v0.3`; not released as a tag |
| L1 and L2 definitions in the method | <span class="status proposed">Proposed</span> |
| A shaping pipeline (discovery, research, specification, objectives) | <span class="status proposed">Proposed</span> |
| A Method screen in the app, methods versioned per folder | <span class="status proposed">Proposed</span> |
| A glossary on hover in the app, from the same text as these docs | <span class="status proposed">Proposed</span> |
| The evidence check and holdouts running in CI | <span class="status proposed">Proposed</span> |
| Shared state for several users | <span class="status proposed">Proposed</span> |
| Theseus on macOS and Linux | Not built: use the plugin |

# Reference

## Glossary

| Term | Definition |
|---|---|
| **Acceptance criterion** | An observable fact that means an objective is met. Ticked on evidence |
| **Agentic factory** | The approach as a whole: agents do the stages of software work, through fixed stations, with records and gates |
| **Artefacts**, **records** | The files a workstream writes under `work/<slug>/`: research, spec, plan, implementation, evidence, review, lessons, report |
| **Autonomy level** | How much runs without a person: L0 Assist, L1 Prepared, L2 Unattended to PR, L3 Gated merge. Set per repository |
| **Board** | Theseus's main window: a grid of cards |
| **Breaker** | A circuit breaker that stops a card failing in a loop; only the owner's Reset clears it |
| **Budget** | A limit on a headless run's cost, tokens or time, or a card's or project's cost per day; off until set |
| **Card** | A workstream on the board |
| **Chain** | Workstreams joined by hand-over links |
| **Coding rules** | The rules in `method/coding-rules.md` that every change keeps and every review checks |
| **Compound** | The last stage of a pipeline: lessons for the method, proposals only |
| **Decide and record** | The ladder's middle rung: a session takes its recommended, reversible option and records it for the owner's review |
| **Delivers line** | A report's first line, naming the criteria it met; accepting the report ticks them |
| **Derived objective** | An objective inside a phase, with its own criteria |
| **Duty** | An instruction Theseus gives a card on a cadence |
| **Evidence** | Measured results; the evidence block is its machine-readable form |
| **Evidence block** | A `theseus-evidence` JSON block in `evidence.md`; the last one is current |
| **Exit gate** | Who decides a phase is done, on what evidence |
| **Freeform** | The one-stage pipeline for ad hoc work |
| **Gate** | What has to be true for work to pass a stage: human, evidence or none |
| **Handoff**, **handover notes** | What a session writes when stopped, so the next session can carry on |
| **Hand-over link** | A link by which a parent hands its work to a child. Not the same as a handoff: a handoff is a session's own notes; a hand-over is work passed between cards |
| **Headless** | A session with no tab, run and read by Theseus |
| **Holdout scenario** | A check the builder never sees, run by an independent session |
| **Holdout guard** | The hook that refuses holdout access to sessions without the right role |
| **Lead card** | A project's coordinating card, started first; it plans objectives that have no workstream |
| **Lock** | A shared resource granted to one session at a time, such as the SQL test containers, the dev stack or the local model server |
| **Method**, **kit** | The versioned files that say how work is run |
| **Objective-Driven Agentic Development** | The methodology: work planned from objectives with acceptance criteria |
| **Overnight queue** | A duty that wakes idle cards with unfinished work |
| **Overview report** | One document about a project, made from its records for a reader new to it |
| **Owner** | The human the factory works for; "the user" in Theseus's help pages |
| **Park** | Record a question for the owner, report, free the slot, and carry on with what does not depend on it |
| **Pass** | One round of review and tests over a coding step |
| **Phase** | A step of a project, with derived objectives and one exit gate |
| **Pipeline** | The ordered stages of a kind of work |
| **Plugin** | `agentic-factory`: the method's rules, skills, commands and guards for plain Claude Code on any OS |
| **Primary branch** | A project's long-lived branch off main; one pull request takes it into main |
| **Project** | A home folder with `project.md` and `work/` |
| **Proposal** | A session's request for a new workstream, with a brief |
| **Report** | A workstream's result, `REPORT.md`; a claim until it is accepted |
| **Report back** | A link by which a child files its report to its parent |
| **Review card** | A card Theseus makes to review a coding step's diff, a pass at a time |
| **Round** | A pass through the requirements: begins when the owner changes them |
| **Rubric** | A repository's reviewer checklist, drawn from its dated decisions |
| **Scenario writer** | The one card allowed to write holdout scenarios |
| **Session** | One Claude Code conversation |
| **Slug** | A piece of work's short name: its records folder and its branch |
| **Spec** | What a change must do, as decidable criteria; the owner's gate |
| **Tests card** | A card Theseus makes to run a coding step's full suite and the holdout scenarios that name it, a pass at a time |
| **Unattended project** | A project set to run with nobody at the desk: questions are parked, finished cards end, failed turns are retried |
| **Verifier card** | A fresh session that runs holdout scenarios and reports only a verdict |
| **Waits for you** | The project view's list of everything waiting on the owner |
| **Workstream** | A piece of ongoing work, shown as a card |
| **Worktree** | A git working folder for one branch, one per repository per workstream |

## How to start on a new machine

This section sets up Theseus, on Windows. On macOS or Linux, or to run the method without Theseus, follow
[Getting started with the agentic factory](getting-started.md): the `agentic-factory` plugin carries the method's rules,
its stage skills and its guards to plain Claude Code.

For Theseus you need Windows 10 1809 or later, the .NET 11 Desktop Runtime, Windows Terminal, Claude Code 2.1.295 or
later, Node and git.

```mermaid
flowchart TB
  A["Install Theseus.msi<br/>from the latest release"] --> B["Set up Theseus opens:<br/>folders, the stop hook,<br/>the guards, folder trust, the tools"]
  B --> C["Install the<br/>agentic-factory plugin"]
  C --> D["Tools, Options, Guards:<br/>auto mode's environment"]
  D --> F["File, New project:<br/>title, objective,<br/>primary branch"]
  F --> G["Start the project:<br/>its lead card starts first"]
```

Figure 42. First steps on a new machine.

1. **Install Theseus** with `Theseus.msi` from the newest release on GitHub (github.com/nigelbasel/Theseus). Each
   release has a `SHA256SUMS.txt` beside it. Once installed, Theseus offers newer releases itself.
2. **Let the setup run.** The first time Theseus opens with no projects folder, **Set up Theseus** opens and shows only
   what is still missing: a projects folder (and a worktrees and a clones folder, so Theseus makes each workstream's
   worktrees), the stop hook, the holdout, trunk and tests-lock guards, the base folders kept trusted, and the tools.
   Theseus changes your Claude Code settings only when you agree. **Tools > Set up Theseus…** opens it again. Keep the
   projects folder in a local git repository with no remote, so you keep every version of every spec.
3. **Install the plugin**, as Getting started shows. Sessions Theseus starts read the same Claude Code configuration,
   so they get the same rules, skills and guards.
4. **Write auto mode's environment** in **Tools > Options > Guards** from your source-control hosts, internal domains
   and production words, so auto mode treats pushing your own branches as routine. Keep each project's scenarios in a
   private repository of your own, cloned beside the project's home repository as `<repo>-holdout`.
5. **Make a project** with **File > New project…**, or convert an existing card with **Convert to project…**. Start it:
   the lead card starts first.

[Getting started](getting-started.md#windows-theseus-and-the-plugin) gives each step in full, including how to do it
by hand.

## The name Theseus

In Greek myth Theseus went into the Labyrinth to face the Minotaur, and found his way back out by the thread Ariadne
gave him. Theseus's own README gives that as the reason for the name: "the point of the app is holding the thread back
to yesterday's work". A session's handover notes are that thread: the next session picks it up where the last one left
off.

The name has a second ancestor. In 1950, at Bell Telephone
Laboratories, Claude Shannon (the founder of information theory) built a maze-solving mouse and named it **Theseus**.
The mouse was a small wooden body with wheels and copper-wire whiskers, moved by a magnet under the floor of a tabletop
maze of 25 squares whose partitions could be rearranged. Its "brain" was a bank of telephone relays beneath the maze.
On its first run it explored by trial and error; on later runs it used the switch settings it had left behind to go
straight to the goal, and when the maze changed it learned again. It is often cited as one of the first demonstrations
of machine learning. Shannon's interest was practical as well as playful: finding a route through a maze resembles
routing a call through a telephone exchange.

```mermaid
flowchart LR
  subgraph M["Shannon's Theseus, 1950"]
    m1["Explores the maze<br/>by trial and error"] --> m2["Leaves relay settings<br/>behind: a memory"]
    m2 --> m3["Next run: goes<br/>straight to the goal"]
  end
  subgraph S["Theseus, the factory"]
    s1["Sessions work through<br/>a project's stages"] --> s2["Leave records and<br/>handovers behind"]
    s2 --> s3["Next session: carries on,<br/>the method learns from lessons"]
  end
  M -.the same idea.-> S
```

Figure 43. Why the name fits twice over: a thread back out of the maze, and a machine that remembers its way through it.

The parallel is close. Shannon's mouse did not carry its memory; the maze did, in the relays it left set. Theseus's
sessions do not carry theirs either: it is in the records, the handovers and the method they leave behind, which is
what lets the next session, and the next project, find the way faster.

**How this account was checked.** The Labyrinth reason is the one stated in Theseus's README. The facts about
Shannon's mouse are from the MIT Museum, which holds the original maze, from MIT Technology Review, and from Time's
contemporary report ("Mouse with a Memory").

## References

| Reference | Where |
|---|---|
| The method kit | `method/` in github.com/nigelbasel/Theseus, on the branch or tag your project follows |
| The plugin | `plugin/` in the same repository, installed as `agentic-factory@theseus` |
| Getting started | [Getting started with the agentic factory](getting-started.md): the `agentic-factory` plugin, on any operating system |
| How Theseus works | [How Theseus works](how-theseus-works.md): the app's pieces, and what Theseus does and what the agents do |
| Theseus help pages | `docs/` in the same repository; press F1 in Theseus |
| Theseus source | github.com/nigelbasel/Theseus, MIT licence |
| Shannon's Theseus | MIT Museum collection; MIT Technology Review, "Mighty mouse" (2018); Time, "Science: Mouse with a Memory" |
| Holdout sets in machine learning | Any introduction to train, validation and test splits |
