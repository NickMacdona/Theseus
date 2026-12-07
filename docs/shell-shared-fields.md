# The shell's partials and shared fields

[Help home](index.md) · [Architecture](architecture.md)

This page is for anyone changing Theseus. The main window's view model, `ShellViewModel`, is one class in many files:
one partial per feature, each owned by one workstream at a time, and `ShellViewModel.cs`, which holds only the
constructor and the fields more than one feature uses. As each feature moves its code into the model and its own view
models, it empties and deletes its partial, and deletes the shared fields it owns once nothing else uses them.

Tests check what this page says. The tables between the markers are read by `ShellOwnershipTests`: a branch that
changes a partial whose feature it does not own fails, and a branch not listed below may change no partial. A branch
may change `ShellViewModel.cs` only to delete lines, unless it is listed as owning `Shell`.

## Which feature each file belongs to

<!-- partials: read by ShellOwnershipTests -->
| File | Feature |
|---|---|
| ShellViewModel.cs | Shell |
| ShellViewModel.Answers.cs | Questions |
| ShellViewModel.Attention.cs | Time |
| ShellViewModel.Board.cs | Board |
| ShellViewModel.Checks.cs | Time |
| ShellViewModel.ClearUp.cs | Projects |
| ShellViewModel.Closing.cs | Sessions |
| ShellViewModel.Context.cs | Projects |
| ShellViewModel.Duties.cs | Duties |
| ShellViewModel.Endings.cs | Sessions |
| ShellViewModel.Frame.cs | Frame |
| ShellViewModel.Headless.cs | Runs |
| ShellViewModel.Kanban.cs | Projects |
| ShellViewModel.Links.cs | Links |
| ShellViewModel.Locks.cs | Locks |
| ShellViewModel.Projects.cs | Projects |
| ShellViewModel.Proposals.cs | Proposals |
| ShellViewModel.Runs.cs | Runs |
| ShellViewModel.Sessions.cs | Sessions |
| ShellViewModel.Standup.cs | Time |
| ShellViewModel.Stopping.cs | Sessions |
| ShellViewModel.Time.cs | Time |
| ShellViewModel.Workstreams.cs | Workstreams |
| ShellViewModel.Worktrees.cs | Settings |
<!-- /partials -->

## Which branch may change which features

One row per branch working on the shell. A wave of work adds its branches here when they start, and removes them when
they merge. The project's primary branch integrates the others, so it is not checked.

<!-- branches: read by ShellOwnershipTests -->
| Branch | Features |
|---|---|
| nigel/carve-the-shell | Shell, Board, Workstreams, Sessions, Runs, Projects, Links, Questions, Proposals, Locks, Duties, Time, Settings, Frame |
| nigel/the-layers-exist | Shell, Board, Workstreams, Sessions, Runs, Projects, Links, Questions, Proposals, Locks, Duties, Time, Settings, Frame |
| nigel/explicit-types-and-program-classes | Shell, Board, Workstreams, Sessions, Runs, Projects, Links, Questions, Proposals, Locks, Duties, Time, Settings, Frame |
| nigel/board-and-workstreams | Shell, Frame, Board, Workstreams, Sessions, Links, Runs, Questions, Duties, Projects |
| nigel/projects-on-the-layers | Shell, Frame, Projects, Proposals, Sessions |
| nigel/projects-refresh-off-thread | Shell, Frame, Sessions, Projects |
| nigel/project-aggregate | Projects |
| nigel/review-and-tests-every-step | Shell, Time, Runs, Projects, Sessions, Workstreams |
| nigel/text-and-card-to-project | Projects, Sessions, Settings |
| nigel/reports-read-before-accepting | Links, Projects, Frame |
| nigel/project-overview | Projects |
| nigel/verifier-card | Board, Projects, Questions, Proposals, Sessions |
| nigel/no-namespace-cycles | Shell, Projects, Proposals, Questions, Sessions, Settings |
<!-- /branches -->

## The shared fields, and who may delete each

The feature named first owns the field and deletes it once the features after it no longer use it. The stores the
shell used to open itself are given to it in `ShellStores`; each store goes with the feature that owns it.

| Field | Owner | Also used by |
|---|---|---|
| `_folders`, `_clock`, `_dispatcher` | Frame | every feature |
| `_stores` | Frame | every feature; each store's owner is below |
| `_settings` | Frame | every feature |
| `Board` | Board | every feature |
| `Sessions` | Sessions | every feature |
| `_holdouts` | Projects | Time |
| `_verifierStartFailures` | Projects | Sessions |
| `_branchGrants` | Projects | Sessions |
| `_projectReads` | Projects | Duties, Sessions, Time |
| `_hasProjectsFolder` | Projects | Sessions |
| `_openProjectName` | Projects | Frame, Sessions |
| `_standingVerifiers` | Projects | Time |
| `ConfirmProjectCard` | Projects | Sessions, Time |
| `StartRequests` | Sessions | Projects |
| `_launcher` | Sessions | Links, Projects, Runs, Time |
| `_notYetRegistered` | Sessions | Runs |
| `_closed` | Sessions | Frame |
| `FocusCardCommand` | Sessions | Links, Projects |
| `_refreshRuns` | Runs | Sessions |
| `_runs` | Runs | Projects, Sessions |
| `_plans` | Workstreams | Frame, Projects, Runs, Sessions, Time |
| `WorkItems` | Workstreams | Time |
| `Drawer` | Workstreams | Frame |
| `NewWorkstream` | Workstreams | Projects, Proposals |
| `Questions` | Links | Sessions |
| `Chains` | Links | Projects, Proposals, Sessions, Time, Workstreams |
| `PropertiesCommand` | Board | Projects, Sessions |
| `_published` | Board | Frame |
| `Time` | Time | Frame |
| `Settings` | Frame | Duties, Projects, Sessions |
| `AskText` | Frame | Projects, Sessions |
| `History`, `_goingTo` | Frame | Projects |
| `_motionAllowed` | Frame | Sessions |

| Store in `ShellStores` | Owner |
|---|---|
| `CardEvents` | Workstreams |
| `OwnerEvents`, `Tells`, `ReportsOpened` | Links |
| `Questions`, `Prompts` | Questions |
| `StartRequests`, `StopRequests`, `WorkflowActivity`, `WorkflowRuns` | Sessions |
| `RememberedProjects`, `Acceptances`, `Reported`, `PieceIds` | Projects |
| `LeftPaused` | Time |

## The refresh

`Refresh()` runs the `Reconciliation`: named steps in a fixed order, each owned by one feature, each timed, and never
nested (a refresh asked for during one runs once more as soon as it ends). `Rebuild()` runs only the steps that project
what is already read, and reads no file. A feature moves its own steps into the model; it does not reorder another's.
