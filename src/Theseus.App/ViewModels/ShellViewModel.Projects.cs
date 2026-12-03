using Theseus.Model.Board;
using Theseus.Model.Duties;
using System.IO;
using Theseus.App.Services;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Launching;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;
using Theseus.Model.Running;
using Theseus.Model.Settings;
using Theseus.Model.Terminal;

namespace Theseus.App.ViewModels;

public sealed partial class ShellViewModel
{
    private IReadOnlyDictionary<string, CardEvent> _handIns = new Dictionary<string, CardEvent>();
    private IReadOnlyDictionary<string, DateTimeOffset> _runStarts = new Dictionary<string, DateTimeOffset>();
    private string? _lastOpenedProject;
    private ProjectViewModel? _projectView;

    // Set when an edit was refused because the view is older than the file, so the next wiring draws it again even
    // though its Signature, which holds no line numbers, has not changed (1.1d PR 4 review, finding 1).
    private bool _redrawProjectView;
    private ProjectViewActions? _projectActions;
    private ProjectRun? _runner;
    private bool _projectStartSaid;
    private string _grantSaid = string.Empty;
    private readonly ProjectViewHost _viewHost;
    private IReadOnlyList<ProjectChoice> _openProjectChoices = [];
    private IReadOnlyList<ProjectChoice> _openSpecChoices = [];
    private IReadOnlyList<ProjectChoice> _acceptSpecChoices = [];
    private Theseus.Model.Terminal.ProjectWindowTarget _projectWindow = new(null, "Open a project first");
    private string _projectSummary = string.Empty;

    /// <summary>Ctrl+1 to Ctrl+9: opens the project tab of that number, Ctrl+9 the last (W27).</summary>
    public Command SelectProjectTabCommand { get; }

    /// <summary>Ctrl+Tab: opens the next project tab, while a project is open.</summary>
    public Command NextProjectTabCommand { get; }

    /// <summary>Ctrl+Shift+Tab: opens the previous project tab, while a project is open.</summary>
    public Command PreviousProjectTabCommand { get; }

    // The tabs' order: the readable projects, as ProjectTabViewModel.For lists them.
    private List<string> TabNames() => [.. _projectReads.Current.Where(reading => reading.IsReadable).Select(reading => reading.Name)];

    private int? OpenTabIndex()
    {
        if (!IsProjectOpen)
        {
            return null;
        }

        int index = TabNames().FindIndex(name => string.Equals(name, _openProjectName, StringComparison.OrdinalIgnoreCase));

        return index < 0 ? null : index;
    }

    private void OpenTab(int? index)
    {
        List<string> names = TabNames();

        if (index is { } at && at < names.Count && at != OpenTabIndex())
        {
            OpenProject(names[at]);
        }
    }

    /// <summary>Independent check's tooltip, on the Workstream menu: what it does, or why not for a project.</summary>
    public string VerifySelectedToolTip => Chosen() is [var only] && WhyCannotVerify(only) is { } why ? why : ProjectSelection.ToolTip(Board,
        "Create a verifier card for the one ticked card: it runs the holdout scenarios its spec names, and reports only a verdict back. Needs one card ticked and the holdout scenarios folder set in Tools > Options; not offered for a verifier card or an archived one");

    /// <summary>
    /// Why Independent check… on the Workstream menu cannot run for the one ticked card, or null: the item's dimmer second
    /// line under its fixed label.
    /// </summary>
    public string? VerifySelectedOffReason => Chosen() is [WorkstreamCardViewModel only] ? WhyCannotVerify(only) : null;

    /// <summary>Shows a project's properties; true when OK was pressed (1.1d AC 40). Unset, nothing changes.</summary>
    public Func<ProjectPropertiesViewModel, bool>? AskProjectProperties { get; set; }

    /// <summary>
    /// Starts and stops whole projects with the board's own Start and Stop (1.1e AC 8, 9). What a project's Start skipped
    /// is added to what the start itself said, or said alone (review of PR 2, finding 7).
    /// </summary>
    private ProjectRun Runner => _runner ??= new ProjectRun(Board.OnBoard, _settings,
        workstreams =>
        {
            string before = Notice;
            StartMany(workstreams, trigger: "StartProject");
            _projectStartSaid = !string.Equals(before, Notice, StringComparison.Ordinal);
        },
        keys => BeginStop(StepsFor(Board.CardsOf(keys))),
        text =>
        {
            Extend(_projectStartSaid && !string.IsNullOrWhiteSpace(Notice) ? $"{Notice} {text}" : text);
            _projectStartSaid = false;
        },
        Refresh,
        project =>
        {
            if (Readable(project.Name) is { File: { } file, Folder: { } home })
            {
                StartLead(project.Name, file.Title, home);
            }
            else
            {
                Warn($"{project.Title} does not read, so its lead card cannot be made.");
            }
        })
    {
        Resuming = name => Stopper.Resume(name),
    };

    /// <summary>
    /// The primary branch a card may work from under its project's branch rules, or null (1.1e AC 12b): only while the
    /// owner's grant is in the settings and the project file, as read now, names a primary branch.
    /// </summary>
    private string? PrimaryBranchOf(string project) => Readable(project)?.File?.PrimaryBranch;

    /// <summary>
    /// When a card's project was granted branch rules, while they apply, or null; from the grants read once per refresh
    /// (review of PR 2c, finding 7).
    /// </summary>
    private DateTimeOffset? BranchRulesSince(Workstream workstream) =>
        ProjectBranchRules.GrantedPrimary(workstream.Project, _branchGrants, PrimaryBranchOf) is not null
            ? ProjectBranchRules.GrantOf(workstream.Project, _branchGrants)!.Since
            : null;

    /// <summary>A project's title from its file, for "resumes with &lt;project&gt;" (review of PR 2, finding 10).</summary>
    public string ProjectTitle(string name) =>
        _projectReads.Current.FirstOrDefault(reading => string.Equals(reading.Name, name, StringComparison.OrdinalIgnoreCase))?.File?.Title
        ?? name;

    private string ProjectsSkipped() => ProjectSelection.Skipped(Board);

    /// <summary>Adds to the status bar that a command for one workstream passed over the selected projects.</summary>
    private void SaySkipped()
    {
        if (ProjectsSkipped() is { Length: > 0 } skipped)
        {
            Extend(string.IsNullOrWhiteSpace(Notice) ? skipped.Trim() : $"{Notice}{skipped}");
        }
    }

    /// <summary>
    /// Project properties…: the project's title, colour, tags, lead, branch rules and holdout folder (1.1d AC 40;
    /// options-made-clear item 1), opened at the tab named, or the first.
    /// </summary>
    private void ShowProjectProperties(ProjectCardViewModel card, string? openAt = null)
    {
        IReadOnlyDictionary<string, string> chosenHoldouts = _settings.Read().ProjectHoldoutFolders;
        string chosenHoldout = chosenHoldouts.FirstOrDefault(pair => string.Equals(pair.Key, card.Name, StringComparison.OrdinalIgnoreCase)).Value;
        Dictionary<string, string> others = Board.ProjectCards
            .Where(other => !string.Equals(other.Name, card.Name, StringComparison.OrdinalIgnoreCase))
            .GroupBy(other => other.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().ColourHex, StringComparer.CurrentCultureIgnoreCase);
        string? primary = PrimaryBranchOf(card.Name);
        ProjectBranchGrant? grant = ProjectBranchRules.GrantOf(card.Name, _settings.Read().ProjectBranchRules);
        bool granted = grant is not null;
        ProjectFile? file = Readable(card.Name)?.File;
        string? lead = file is null ? null : ProjectLead.KeyOf(file, _settings.Read().ProjectLeads);
        TagEditorViewModel tags = new TagEditorViewModel(() => [.. Board.Tags.InUse().Select(use => use.Tag)], () => { });
        tags.Load(card.Tags);
        ProjectPropertiesViewModel properties = new ProjectPropertiesViewModel(card.Name, card.Title, card.ColourHex, card.ProjectFile, others)
        {
            TagEditor = tags,
            Leads = file is null
                ? []
                : [.. file.Workstreams.Select(row => row.Workstream).Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(key => new KeyValuePair<string, string>(key, $"{Board.Card(key)?.Title ?? key} ({key})"))],
            Lead = lead,
            Problem = card.Problem,
            PrimaryBranch = primary,
            GrantsBranchRules = granted,
            GrantsItemBranches = grant?.Kind == BranchGrantKind.ItemBranches,
            GrantedPrimary = grant?.Primary,
            IsUnattended = UnattendedProjects.IsOn(card.Name, _settings.Read().UnattendedProjects),
            RunsHeadless = _settings.Read().ProjectRunModes.TryGetValue(card.Name, out RunMode projectMode) && projectMode == RunMode.Headless,
            ResumesIdleCards = _settings.Read().Duties.QueueIsOn(card.Name),
            OpenAt = openAt,
            Holdout = _holdouts.LocationOfProject(card.Name),
            HoldoutByConvention = HoldoutLocation.Find(card.Name, null, HoldoutConventionOf(card.Name)),
            ChosenHoldout = chosenHoldout,
            // The title is written at OK, and a refusal is shown in the dialog (1.1e AC 12a).
            WriteTitle = title => EditProject(card.Name, text => ProjectFileEditor.SetTitle(text, card.Title, title),
                $"{card.Title} is now called {title}.")
                ? null
                : Notice,
        };

        if (AskProjectProperties?.Invoke(properties) != true)
        {
            return;
        }

        if (properties.HoldoutChanged)
        {
            TheseusSettings current = _settings.Read();
            Dictionary<string, string> holdouts = new Dictionary<string, string>(current.ProjectHoldoutFolders, StringComparer.OrdinalIgnoreCase);
            holdouts.Remove(card.Name);

            if (properties.HoldoutChoice is { } folder)
            {
                holdouts[card.Name] = folder;
            }

            _settings.Write(current with { ProjectHoldoutFolders = holdouts });
            RefreshHoldouts([.. Board.Cards.Select(each => each.Workstream)]);
            Notice = properties.HoldoutChoice is { } chosenFolder
                ? $"{card.Title}'s holdout folder is now {chosenFolder}."
                : _holdouts.LocationOfProject(card.Name) is { Folder.Length: > 0 } found
                    ? $"{card.Title}'s holdout folder is found by convention again: {found.Folder}."
                    : $"{card.Title}'s holdout folder is found by convention again, but its recorded repository is not found.";
        }

        if (properties.ResumesIdleCards != _settings.Read().Duties.QueueIsOn(card.Name))
        {
            TheseusSettings current = _settings.Read();
            IReadOnlyList<string> queued = properties.ResumesIdleCards
                ? [.. current.Duties.QueueProjects, card.Name]
                : [.. current.Duties.QueueProjects.Where(name => !string.Equals(name, card.Name, StringComparison.OrdinalIgnoreCase))];
            _settings.Write(current with { Duties = current.Duties with { QueueProjects = queued } });
            TheseusLog.Information("Overnight queue switched {State} for {Project} by the owner", properties.ResumesIdleCards ? "on" : "off", card.Name);
            Notice = $"The overnight queue is {(properties.ResumesIdleCards ? "on" : "off")} for {card.Title}.";
        }

        tags.AddPending();
        IReadOnlyList<string> merged = tags.MergeInto(card.Tags);

        if (!merged.SequenceEqual(card.Tags))
        {
            Board.Tags.SetProject(card.Name, merged);
        }

        if (properties.Lead is { } chosen && !string.Equals(chosen, lead, StringComparison.OrdinalIgnoreCase))
        {
            TheseusSettings current = _settings.Read();
            _settings.Write(current with
            {
                ProjectLeads = new Dictionary<string, string>(current.ProjectLeads, StringComparer.OrdinalIgnoreCase) { [card.Name] = chosen },
            });
            Notice = $"{card.Title}'s lead is now {Board.Card(chosen)?.Title ?? chosen}.";
            WireProjectChoices();
        }

        IReadOnlyDictionary<string, RunMode> modes = _settings.Read().ProjectRunModes;

        if (properties.RunsHeadless != (modes.TryGetValue(card.Name, out RunMode before) && before == RunMode.Headless))
        {
            Dictionary<string, RunMode> changed = modes.Where(pair => !string.Equals(pair.Key, card.Name, StringComparison.OrdinalIgnoreCase))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);

            if (properties.RunsHeadless)
            {
                changed[card.Name] = RunMode.Headless;
            }

            _settings.Write(_settings.Read() with { ProjectRunModes = changed });
            Notice = properties.RunsHeadless
                ? $"{card.Title}'s cards run headless from their next start, unless a card says otherwise."
                : $"{card.Title}'s cards run as their roles say from their next start: verifiers headless, the rest in a tab.";
        }

        // OK with the box ticked over a grant for another primary branch grants it for the one the file names now.
        BranchGrantKind kind = properties.GrantsItemBranches ? BranchGrantKind.ItemBranches : BranchGrantKind.MergeIntoPrimary;

        if (properties.GrantsBranchRules != granted
            || (granted && properties.GrantsBranchRules && !string.Equals(grant!.Primary, primary?.Trim(), StringComparison.Ordinal))
            || (granted && properties.GrantsBranchRules && grant!.Kind != kind))
        {
            GrantBranchRules(card, properties.GrantsBranchRules ? primary : null, kind);
        }

        if (properties.IsUnattended != UnattendedProjects.IsOn(card.Name, _settings.Read().UnattendedProjects))
        {
            TheseusSettings current = _settings.Read();
            _settings.Write(current with { UnattendedProjects = UnattendedProjects.Set(current.UnattendedProjects, card.Name, properties.IsUnattended) });
            TheseusLog.Information("{Project} switched {State} by the owner", card.Name, properties.IsUnattended ? "to unattended" : "back to attended");
            Notice = properties.IsUnattended
                ? $"{card.Title} runs unattended from each card's next start: questions are parked, finished cards end, and network errors are retried."
                : $"{card.Title}'s cards may ask you again from their next start.";
        }

        if (string.Equals(properties.ColourHex, card.ColourHex, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        TheseusSettings settings = _settings.Read();
        Dictionary<string, string> colours = new Dictionary<string, string>(settings.ProjectColours, StringComparer.OrdinalIgnoreCase)
        {
            [card.Name] = properties.ColourHex,
        };

        _settings.Write(settings with { ProjectColours = colours });
        WireProjectChoices();
        Extend(string.IsNullOrWhiteSpace(Notice) || !properties.TitleChanged
            ? $"{properties.Title.Trim()} has a new colour."
            : $"{Notice} It has a new colour.");
    }

    private static string ProblemOf(ProjectFileReading reading) => ProjectUpdate.ProblemOf(reading);

    /// <summary>
    /// The updater card of a project, if one has been made and is not archived: in its folder, with its role (review of PR
    /// 4, finding 3).
    /// </summary>
    private WorkstreamCardViewModel? UpdaterOf(ProjectFileReading reading) =>
        Board.Cards.FirstOrDefault(card => card.Workstream is { Role: ProjectUpdaterCard.Role, IsArchived: false }
                                           && reading.Folder is { } folder
                                           && string.Equals(Path.TrimEndingDirectorySeparator(card.Workstream.WorkingDirectory),
                                               Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Update on a project card whose file does not read (1.1e AC 19): starts its updater card, made on first use, unless
    /// one of the project's own cards is running or the updater already is.
    /// </summary>
    private void UpdateProjectFile(string name)
    {
        if (_projectReads.Current.FirstOrDefault(reading => string.Equals(reading.Name, name, StringComparison.OrdinalIgnoreCase)) is not
            { IsReadable: false, Folder: { } folder } reading)
        {
            return;
        }

        // A card is the project's when its file has ever named it, which the reads remember after the file stops reading,
        // or when it works in the project's folder (review of PR 4, finding 1).
        IReadOnlySet<string> known = _projectReads.History.CardsOf(name);
        IEnumerable<(string Title, bool IsLive, string? Member)> cards = Board.Cards
            .Where(card => card.Workstream.Role != ProjectUpdaterCard.Role)
            .Select(card => (card.Title, card.IsLive,
                Member: ProjectUpdate.IsMember(card.Key, card.Workstream.WorkingDirectory, known, folder) ? name : null));

        if (ProjectUpdate.Refusal(name, cards, UpdaterOf(reading) is { IsLive: true }) is { } refusal)
        {
            Warn(refusal);

            return;
        }

        string problem = ProblemOf(reading);
        ProjectUpdaterCard updater = ProjectUpdaterCard.For(name, folder, problem, ProjectStarter.ShapeText());
        WorkstreamCardViewModel? earlier = UpdaterOf(reading);
        string key = earlier?.Key ?? WorkstreamKey.Unique(updater.Title, [.. _plans.Keys(), .. Chains?.TakenKeys ?? []]);

        // Its prompt is written afresh each time, with the problem and shape of now (review of PR 4, finding 4).
        _plans.Write(key, _plans.TryRead(key) is { } plan
            ? plan with { Prompt = updater.Prompt }
            : new SessionPlan(_plans.Keys().Count + 1, updater.Title, ProjectCardViewModel.NoColour, updater.WorkingDirectory, [],
                null, _clock.UtcNow.ToLocalTime().ToString("s"), updater.Prompt));
        Refresh();

        if (Board.Card(key) is not { } card)
        {
            return;
        }

        if (card.Workstream.Role != ProjectUpdaterCard.Role)
        {
            card.Workstream = card.Workstream with { Role = ProjectUpdaterCard.Role };
            Board.Persist(card);
            TheseusLog.Information("Created {Updater} to update the project file of {Project}", key, name);
        }

        // A start again resumes its conversation, which never sees the rewritten prompt, so it is told the problem of now.
        Workstream start = card.Workstream with
        {
            Prompt = updater.Prompt,
            StartInstruction = earlier is null ? null : $"{updater.Prompt.Split(Environment.NewLine)[0]} Bring it into the shape your opening prompt gave, as before.",
        };

        if (StartForSession([start], "UpdateProjectFile") is { } notStarted)
        {
            Warn(notStarted);

            return;
        }

        // That it ran, so the card says Still needs updating until the file reads, and the file it started on, so it is asked
        // to stop once the file has changed and its turn has ended; kept in settings, across a restart (review of PR 4).
        TheseusSettings settings = _settings.Read();
        _settings.Write(settings with
        {
            ProjectUpdaterRuns = new Dictionary<string, string>(settings.ProjectUpdaterRuns, StringComparer.OrdinalIgnoreCase)
            {
                [name] = ProjectUpdate.Fingerprint(reading.Text),
            },
        });
        WireProjectChoices();
    }

    /// <summary>
    /// Asks a running updater to write its handover and exit once its project's file has changed since it started and its
    /// turn has ended (review of PR 4, finding 2 and its re-check): a session cannot leave by itself. It uses the stop
    /// request alone, as a session's stop does, so the owner's Stop all queue is untouched. A project that reads, with no
    /// updater running, leaves the list, so a later break starts from Needs updating. Returns whether anything changed.
    /// </summary>
    private bool ReviewUpdaters(IReadOnlyList<ProjectFileReading> readings)
    {
        Dictionary<string, string> runs = new Dictionary<string, string>(_settings.Read().ProjectUpdaterRuns, StringComparer.OrdinalIgnoreCase);
        bool changed = false;

        foreach ((string? name, string? startedOn) in runs.ToList())
        {
            ProjectFileReading? reading = readings.FirstOrDefault(each => string.Equals(each.Name, name, StringComparison.OrdinalIgnoreCase));
            WorkstreamCardViewModel? updater = reading is null ? null : UpdaterOf(reading);

            if (reading is not null && updater is { IsLive: true } && Sessions.Find(updater.Workstream.LastSessionId) is not null
                && ProjectUpdate.IsDone(startedOn, reading, updater.Lifecycle is SessionLifecycle.Idle or SessionLifecycle.NeedsAttention))
            {
                TheseusLog.Information("Asking {Updater} to stop: the project file of {Project} has changed and its turn has ended", updater.Key, name);

                if (StopForSession(updater) is { } cannot)
                {
                    Warn(cannot);
                }

                runs[name] = string.Empty;
                changed = true;
            }

            if (reading is null || (reading.IsReadable && updater is not { IsLive: true }))
            {
                runs.Remove(name);
                changed = true;
            }
        }

        if (changed)
        {
            _settings.Write(_settings.Read() with { ProjectUpdaterRuns = runs });
        }

        return changed;
    }

    /// <summary>Not a project, on a project card whose file does not read (1.1e AC 20): its folder's card is hidden.</summary>
    private void HideProjectFolder(string name)
    {
        TheseusSettings settings = _settings.Read();
        _settings.Write(settings with { HiddenProjectFolders = [.. settings.HiddenProjectFolders.Append(name).Distinct(StringComparer.OrdinalIgnoreCase)] });
        Notice = $"{name} is no longer shown as a project. Tools > Options lists it, to show it again.";
        if (!Settings.HiddenProjectFolders.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            Settings.HiddenProjectFolders.Add(name);
        }
        WireProjectChoices();
    }

    /// <summary>
    /// Grants or withdraws a project's branch rules, the owner's act in Project properties (1.1e AC 12b), kept in the
    /// settings with the date; its cards are told from their next start on.
    /// </summary>
    /// <param name="card">The project's card.</param>
    /// <param name="primary">The primary branch to grant, as the file names it now, or null to withdraw.</param>
    /// <param name="kind">Which rules are granted.</param>
    private void GrantBranchRules(ProjectCardViewModel card, string? primary, BranchGrantKind kind = BranchGrantKind.MergeIntoPrimary)
    {
        TheseusSettings settings = _settings.Read();
        Dictionary<string, ProjectBranchGrant> rules = new Dictionary<string, ProjectBranchGrant>(settings.ProjectBranchRules, StringComparer.OrdinalIgnoreCase);
        bool grant = primary is not null && ProjectBranchRules.HasPrimary(primary);

        if (grant)
        {
            rules[card.Name] = new ProjectBranchGrant(_clock.UtcNow.ToLocalTime(), primary!.Trim()) { Kind = kind };
        }
        else
        {
            rules.Remove(card.Name);
        }

        _settings.Write(settings with { ProjectBranchRules = rules });
        TheseusLog.Information("Branch rules for {Project} {Change} by the owner", card.Name, grant ? "granted" : "withdrawn");
        Notice = grant
            ? kind == BranchGrantKind.ItemBranches
                ? $"{card.Title}'s cards may now branch each item off its repository's trunk, push and raise a pull request without asking, from their next start."
                : $"{card.Title}'s cards may now branch, push and merge into {primary!.Trim()} without asking, from their next start."
            : $"{card.Title}'s cards ask again before any branch or push, from their next start.";
        Refresh();
    }

    /// <summary>
    /// Every project card's colour from the project palette, given to any project that has none yet, and saved (1.1d AC
    /// 40; decision 7).
    /// </summary>
    private IReadOnlyDictionary<string, string> ProjectColoursFor(IReadOnlyList<string> names)
    {
        IReadOnlyDictionary<string, string> saved = _settings.Read().ProjectColours;
        IReadOnlyDictionary<string, string> assigned = ProjectColours.Assign(saved, names);

        if (!ReferenceEquals(assigned, saved))
        {
            _settings.Write(_settings.Read() with { ProjectColours = assigned });
        }

        return assigned;
    }

    /// <summary>Creates a verifier card for the one ticked card (verifier-card AC 9).</summary>
    public Command VerifySelectedWithHoldoutsCommand { get; }

    private bool CanVerify(WorkstreamCardViewModel card) => WhyCannotVerify(card) is null;

    /// <summary>The card menu's Verify tooltip when it can run.</summary>
    private const string VerifyToolTipWhenItCan =
        "Create a verifier card that runs the holdout scenarios against this card's change and reports only a verdict";

    /// <summary>A card's holdout folder: the one chosen in Options, else its project's default (1.1e AC 6c).</summary>
    private HoldoutLocation HoldoutOf(WorkstreamCardViewModel card) => _holdouts.LocationOf(card.Workstream);

    /// <summary>Why Independent check cannot run for a card, or null (1.1e AC 6a, 6c), from the folders as last refreshed.</summary>
    private string? WhyCannotVerify(WorkstreamCardViewModel card) =>
        card.Workstream is { IsArchived: false, Role: WorkstreamRole.None } && PendingVerifiersOf(card) is [_, ..] verifiers
            ? _standingVerifiers.GetValueOrDefault(card.Key, []).FirstOrDefault(VerifierCards.NeedsAStart) is { } idle
                ? $"{idle.Title} is already made to check it, but is not running: Start it again from the Waits line"
                : VerifierCards.WhyAlreadyChecked(verifiers)
            : _holdouts.WhyCannotVerify(card.Workstream, card.Title);

    /// <summary>
    /// The standing verifier cards made for a card, by title: it gets no second. Read from the map made
    /// at each refresh, since this is asked by CanExecute on every requery (review, finding 3).
    /// </summary>
    private List<string> PendingVerifiersOf(WorkstreamCardViewModel card) =>
        [.. _standingVerifiers.GetValueOrDefault(card.Key, []).Select(verifier => verifier.Title)];

    /// <summary>Works out again which verifier cards stand, by the card each checks, and each card's Verify texts.</summary>
    private void RefreshStandingVerifiers()
    {
        _standingVerifiers = VerifierCards.BySubject(
            Board.Cards.Where(card => card.Workstream.Role == WorkstreamRole.Verifier).Select(card =>
                new PieceCard(card.Key, card.Title, card.ColorHex, card.Lifecycle, Role: WorkstreamRole.Verifier)
                {
                    IsArchived = card.Workstream.IsArchived,
                    HasRun = HasRun(card),
                    StartFailure = _verifierStartFailures.GetValueOrDefault(card.Key),
                    IsStarting = _launcher.InFlight.IsInFlight(card.Key),
                    IsHeadless = Headless?.Holds(card.Key) == true,
                    IsObsolete = IsObsolete(card),
                }),
            Chains?.AllLinks ?? []);
    }

    private static bool HasRun(WorkstreamCardViewModel card) => card.LastStartedUtc is not null || card.Workstream.LastSessionId is not null;

    private void SetVerifyTexts(WorkstreamCardViewModel card)
    {
        string? why = WhyCannotVerify(card);
        card.VerifyToolTip = why ?? VerifyToolTipWhenItCan;
        card.VerifyOffReason = why;
    }

    /// <summary>
    /// The way on from a disabled view button, offered beside it (1.1e AC 6a, 6c) as a button, since it acts: a link only
    /// navigates (baseline W15, finding A10).
    /// </summary>
    private PieceActionViewModel? WayOn(WorkstreamCardViewModel card, StageAction action) =>
        action != StageAction.VerifyWithHoldouts || PendingVerifiersOf(card).Count > 0
            ? null
            : _holdouts.WayOn(card.Workstream) switch
            {
                HoldoutWayOn.SetFolder => new PieceActionViewModel("Set the holdout folder…",
                    () => OpenProjectHoldouts(card.Workstream.Project ?? string.Empty),
                    toolTip: "Open the project's Project properties at its holdout folder."),
                HoldoutWayOn.WriteScenarios => new PieceActionViewModel("Write scenarios…", () => WriteScenarios(card),
                    toolTip: $"Create a card that writes the holdout scenarios in {HoldoutOf(card).Folder}; it starts when you start it."),
                _ => null,
            };

    /// <summary>Why a view button for a card cannot run now, or null (1.1e AC 6a): its tooltip while it is disabled.</summary>
    private string? WhyNot(WorkstreamCardViewModel card, StageAction action) => action switch
    {
        StageAction.VerifyWithHoldouts => WhyCannotVerify(card),
        StageAction.Start when !CanStartCard(card) => _launcher.Impediment
                                                      ?? (card.IsArchived ? $"{card.Title} is archived" : card.IsLive
                                                          ? $"{card.Title} is already running"
                                                          : $"{card.Title} cannot be started from the board: it has no prompt"),
        StageAction.Stop when CardSteps(card).Count == 0 => $"{card.Title} has no session to stop",
        StageAction.Focus when !CanFocusCard(card) => $"{card.Title} has no terminal to bring forward",
        _ => null,
    };

    /// <summary>
    /// Finds each project's holdout folder (1.1e AC 6e) and writes those in force to holdout-folders.json, which the
    /// holdout guard reads, so the board and the guard always agree.
    /// </summary>
    private void RefreshHoldouts(IReadOnlyList<Workstream> cards)
    {
        _holdouts.Refresh(_settings.Read().ProjectHoldoutFolders, HoldoutConventionOf, cards);

        if (HoldoutFolderFile.Write(HoldoutFolderFile.PathIn(), _holdouts.GuardedEntries))
        {
            TheseusLog.Information("Wrote the holdout folders in force: {Folders}",
                string.Join("; ", _holdouts.Entries.Select(entry => $"{entry.Project}: {entry.Folder} ({entry.HowFound})")));
        }

        if (Settings is not null)
        {
            Settings.HoldoutEntries = _holdouts.Entries;
        }
    }

    /// <summary>
    /// What a project's holdout folder is found from: the clone of its home code repo (the first in its Repos table, found
    /// among the folders its cards work in, the worktrees folder, then the paths its records name), and the holdout
    /// repository its project.md records. A clone once found is kept, so the records are read again only if it goes.
    /// </summary>
    private HoldoutConvention HoldoutConventionOf(string project)
    {
        ProjectFileReading? reading = _projectReads.Current.FirstOrDefault(each => string.Equals(each.Name, project, StringComparison.OrdinalIgnoreCase));
        IReadOnlySet<string> members = _projectReads.History.CardsOf(project);
        // Only cards that build: a verifier, scenario writer or updater works in or beside a holdout (review of PR 7, 4).
        IEnumerable<string> folders = Board.Cards
            .Where(card => card.Workstream.Role == WorkstreamRole.None
                           && (members.Contains(card.Key) || string.Equals(card.Workstream.Project, project, StringComparison.OrdinalIgnoreCase)))
            .SelectMany(card => new[] { card.Workstream.WorkingDirectory }.Concat(card.Workstream.AddDirectories));

        if (_homeClones.TryGetValue(project, out string? known) && Directory.Exists(known)
            && string.Equals(Path.GetFileName(known), HomeRepo.NameIn(reading?.Text), StringComparison.OrdinalIgnoreCase))
        {
            return new HoldoutConvention(known, HomeRepo.RecordedHoldoutIn(reading?.Text));
        }

        string worktrees = _settings.Read().WorktreesFolder;
        HoldoutConvention convention = HoldoutConvention.For(reading?.Text, folders, worktrees, () => RecordTexts(reading?.Folder), out string? foundBy);
        string line = convention.HomeClone ?? "none";

        if (!_homeCloneLines.TryGetValue(project, out string? said) || said != line)
        {
            _homeCloneLines[project] = line;
            TheseusLog.Information("Holdout convention for {Project}: home clone {Clone} found via {FoundBy} (worktrees folder '{Worktrees}', recorded {Recorded})",
                project, convention.HomeClone ?? "none", foundBy, worktrees, convention.Recorded is null ? "none" : convention.Recorded.Name ?? "<repo>-holdout");
        }

        if (convention.HomeClone is { } clone)
        {
            _homeClones[project] = clone;
        }

        return convention;
    }

    private readonly Dictionary<string, string> _homeClones = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _homeCloneLines = new(StringComparer.OrdinalIgnoreCase);

    // The project's records beside project.md: the Markdown files in each piece's folder under work.
    private static IEnumerable<string> RecordTexts(string? projectFolder)
    {
        string? work = projectFolder is null ? null : Path.Combine(projectFolder, "work");

        if (work is null || !Directory.Exists(work))
        {
            yield break;
        }

        foreach (string? file in Directory.EnumerateDirectories(work).SelectMany(piece => Directory.EnumerateFiles(piece, "*.md")))
        {
            string text;

            try
            {
                text = File.ReadAllText(file);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            yield return text;
        }
    }

    /// <summary>Opens a project's Project properties at its Holdouts tab (options-made-clear item 1), by folder name.</summary>
    private void OpenProjectHoldouts(string project)
    {
        if (Board.ProjectCards.FirstOrDefault(each => string.Equals(each.Name, project, StringComparison.OrdinalIgnoreCase)) is { } card)
        {
            ShowProjectProperties(card, ProjectPropertiesViewModel.HoldoutsTab);
        }
    }

    /// <summary>
    /// Write scenarios… (1.1e AC 6c): creates a scenario-writing card for the card's project, in its holdout folder, made on
    /// first use. It starts nothing.
    /// </summary>
    /// <param name="card">The build whose project needs scenarios.</param>
    /// <param name="quietly">Whether Theseus is doing it itself, so a refused start opens no dialog nobody asked for.</param>
    private void WriteScenarios(WorkstreamCardViewModel card, bool quietly = false)
    {
        HoldoutLocation holdout = HoldoutOf(card);

        if (holdout.IsDefault && !holdout.Ensure())
        {
            Warn($"{holdout.Folder} could not be made a git repository (is git installed?); the scenarios there will have no history.");
        }
        string? project = card.Workstream.Project;
        ScenarioWriterCard writer = WriterFor(project, card.Title, holdout.Folder);
        string key = WorkstreamKey.Unique(writer.Title, [.. _plans.Keys(), .. Chains?.TakenKeys ?? []]);

        _plans.Write(key, new SessionPlan(_plans.Keys().Count + 1, writer.Title, card.Workstream.ColorHex,
            writer.WorkingDirectory, writer.AddDirectories, null, _clock.UtcNow.ToLocalTime().ToString("s"), writer.Prompt));

        Refresh();
        Board.Place(key, card.Column, card.Workstream.Area);

        if (Board.Card(key) is not { } created)
        {
            Warn($"{writer.Title} was written but is not on the board; refresh and try again.");

            return;
        }

        // Its project is kept on the card, so each start aims it at the project's holdout folder of that day (item 7b).
        created.Workstream = created.Workstream with { Role = ScenarioWriterCard.Role, Project = project };
        Board.Persist(created);
        TheseusLog.Information("Created {Writer} to write holdout scenarios in {Folder}", key, holdout.Folder);

        // Theseus starts what it makes; nothing is left for the owner to start.
        StartMany([created.Workstream], explain: !quietly);
    }

    /// <summary>
    /// A project's scenario writer, aimed at a holdout folder, given the project's slugs for its Checks lines and the built
    /// work no scenario names yet, which its run is for.
    /// </summary>
    private ScenarioWriterCard WriterFor(string? project, string fallbackTitle, string folder)
    {
        ProjectFileReading? reading = project is null ? null : Readable(project);

        return ScenarioWriterCard.For(reading?.File?.Title ?? fallbackTitle, folder, reading?.Folder,
            reading?.File is { } file ? ScenarioWriterCard.BuildSlugs(file.Workstreams, key => Board.Card(key)?.Workstream.Role) : null,
            project is not null && _unnamedWork.TryGetValue(project, out IReadOnlyList<PieceOfWork>? unnamed) ? [.. unnamed.Select(piece => piece.Name)] : null);
    }

    /// <summary>
    /// A scenario writer's project: the one kept on its card, else the project whose home it has in reach, as older writers
    /// were made with none (git-22, item 7a).
    /// </summary>
    private string? WriterProject(Workstream writer) => RoleProject.Of(writer, _projectReads.Current);

    /// <summary>
    /// Aims a scenario writer at its project's holdout folder, its work and the built work waiting for test cases of today,
    /// before it starts, rewriting its plan when any has changed: a folder saved when the card was made sent old writers to
    /// the wrong place (git-22, item 7b), and a prompt saved then named none of the work built since, so the Theseus
    /// project's writer wrote nothing.
    /// </summary>
    private Workstream AimedWriter(Workstream writer)
    {
        if (writer.Role != WorkstreamRole.ScenarioWriter || WriterProject(writer) is not { } project)
        {
            return writer;
        }

        string folder = _holdouts.LocationOf(writer with { Project = project }).Folder;

        if (string.IsNullOrWhiteSpace(folder))
        {
            return writer;
        }

        ScenarioWriterCard aimed = WriterFor(project, writer.Title, folder);
        bool moved = !SameFolder(writer.WorkingDirectory, folder);

        if (!moved && string.Equals(writer.Prompt, aimed.Prompt, StringComparison.Ordinal))
        {
            return writer;
        }

        if (!moved && !ScenarioWriterCard.IsTheseusOwn(writer.Prompt, aimed.Prompt))
        {
            TheseusLog.Information("Kept {Writer}'s own prompt, edited since Theseus wrote it: it is not told which built work waits for test cases", writer.Key);

            return writer;
        }

        if (_plans.TryRead(writer.Key) is { } plan)
        {
            _plans.Write(writer.Key, plan with { Cwd = aimed.WorkingDirectory, AddDirs = aimed.AddDirectories, Prompt = aimed.Prompt });
        }

        Workstream updated = writer with { WorkingDirectory = aimed.WorkingDirectory, AddDirectories = aimed.AddDirectories, Prompt = aimed.Prompt, Project = project };

        if (Board.Card(writer.Key) is { } card)
        {
            card.Workstream = updated;
            Board.Persist(card);
        }

        if (moved)
        {
            TheseusLog.Information("Aimed {Writer} at {Folder}, its project's holdout folder now, before starting it", writer.Key, folder);
        }

        TheseusLog.Information("Told {Writer} before starting it which built work waits for test cases: {Work}", writer.Key,
            string.Join(", ", UnnamedWorkFor(updated)) is { Length: > 0 } work ? work : "none");

        return updated;
    }

    /// <summary>Independent check…: makes this card's verifier and starts it.</summary>
    private void VerifyWithHoldouts(WorkstreamCardViewModel card)
    {
        if (MakeVerifier(card) is { } made)
        {
            StartVerifier(made);
        }
    }

    /// <summary>
    /// Makes a verifier card for this card, or says why not: a follow-on in the checked card's folder with the holdout clone
    /// in reach, role verifier, linked both ways, with its fixed brief (verifier-card AC 7, 9 and 10). It starts nothing.
    /// </summary>
    /// <param name="card">The build.</param>
    /// <param name="quietly">Whether a refusal is only logged: Theseus making one itself opens no dialog nobody asked for.</param>
    private WorkstreamCardViewModel? MakeVerifier(WorkstreamCardViewModel card, bool quietly = false)
    {
        // Worked out at the press, not taken from the last refresh, so a second press never makes a second verifier for the
        // same build.
        RefreshStandingVerifiers();

        if (WhyCannotVerify(card) is { } reason)
        {
            if (quietly)
            {
                TheseusLog.Information("Made no verifier for {Workstream} itself: {Reason}", card.Key, reason);
            }
            else
            {
                Refuse($"Can't make a verifier for {card.Title} yet", $"{reason}.");
            }

            return null;
        }

        string holdout = HoldoutOf(card).Folder;

        VerifierCard verifier = VerifierCard.For(card.Workstream, holdout, _clock.UtcNow.ToLocalTime(), RecordsFolder(card.Workstream));
        string key = WorkstreamKey.Unique(verifier.Title, [.. _plans.Keys(), .. Chains?.TakenKeys ?? []]);

        _plans.Write(key, new SessionPlan(_plans.Keys().Count + 1, verifier.Title, card.Workstream.ColorHex,
            verifier.WorkingDirectory, verifier.AddDirectories, null, _clock.UtcNow.ToLocalTime().ToString("s"), verifier.Prompt));

        Refresh();
        Board.Place(key, card.Column, card.Workstream.Area);

        // Without the card there is no role to give it, and a card with no role must not be linked as a verifier
        // (verifier-card attempt 1, C10).
        if (Board.Card(key) is not { } created)
        {
            Warn($"{verifier.Title} was written but is not on the board, so it was not made a verifier; refresh and try again.");
            TheseusLog.Warning("Created {Verifier} but could not find its card to make it a verifier", key);

            return null;
        }

        created.Workstream = verifier.Apply(created.Workstream);
        Board.Persist(created);

        Chains?.FollowedOn(card.Key, key, verifier.ReportPath);
        RefreshStandingVerifiers();
        SetVerifyTexts(card);
        WriteVerifierRow(card, created);

        WireProjectChoices();

        TheseusLog.Information("Created {Verifier} to verify {Workstream} with the holdout scenarios", key, card.Key);

        return created;
    }

    /// <summary>
    /// Starts a verifier Theseus has just made, since the owner no longer presses Start for one. A start
    /// that fails is remembered with its reason, which the project view shows with Start again.
    /// </summary>
    private void StartVerifier(WorkstreamCardViewModel verifier) => StartVerifiers([verifier]);

    /// <summary>
    /// Starts verifiers Theseus has made, in one go, so they give one notice for them all. A start that
    /// fails is remembered with its reason for the Waits line's Start again; one that fails later, in its tab, shows there
    /// too, since a standing verifier neither running nor starting always does.
    /// </summary>
    /// <param name="verifiers">The verifiers to start together.</param>
    /// <param name="quietly">Whether Theseus is starting them itself, so a refusal opens no dialog nobody asked for.</param>
    private void StartVerifiers(IReadOnlyList<WorkstreamCardViewModel> verifiers, bool quietly = false)
    {
        Dictionary<string, string?> before = verifiers.ToDictionary(verifier => verifier.Key, verifier => verifier.Workstream.LastSessionId, StringComparer.OrdinalIgnoreCase);

        foreach (WorkstreamCardViewModel verifier in verifiers)
        {
            _verifierStartFailures.Remove(verifier.Key);
        }

        StartMany([.. verifiers.Select(verifier => verifier.Workstream)], explain: !quietly);

        List<WorkstreamCardViewModel> unstarted = verifiers.Where(verifier => Board.Card(verifier.Key) is not { } after || after.Workstream.LastSessionId == before[verifier.Key]).ToList();

        if (unstarted.Count == 0)
        {
            return;
        }

        string why = _launcher.Impediment ?? _launcher.LastRefusal ?? "it could not be started";

        foreach (WorkstreamCardViewModel? verifier in unstarted)
        {
            _verifierStartFailures[verifier.Key] = why;
            TheseusLog.Warning("Made {Verifier} but could not start it: {Why}", verifier.Key, why);
        }

        RefreshStandingVerifiers();
        WireProjectChoices();
    }

    /// <summary>
    /// Independent check… for several builds, as Theseus starts them itself: each verifier is made, then all are started
    /// together, so their notices do not overwrite one another.
    /// </summary>

    private void VerifyManyWithHoldouts(IReadOnlyList<string> keys, bool quietly)
    {
        List<WorkstreamCardViewModel> made = keys.Select(Board.Card).OfType<WorkstreamCardViewModel>()
            .Select(card => MakeVerifier(card, quietly)).OfType<WorkstreamCardViewModel>().ToList();

        if (made.Count > 0)
        {
            StartVerifiers(made, quietly);
        }
    }

    /// <summary>A project workstream's records folder in its project home, as last read; null for any other card.</summary>
    private string? RecordsFolder(Workstream workstream) =>
        workstream is { Project: { } project, Slug: { } slug }
        && _projectReads.Current.FirstOrDefault(reading =>
            reading.IsReadable && string.Equals(reading.Name, project, StringComparison.OrdinalIgnoreCase)) is { Folder: { } home }
            ? Path.Combine(home, WorkstreamArtefacts.WorkFolder, slug)
            : null;

    /// <summary>Whether a projects folder is set, so New project… shows in the File menu and on the toolbar (1.1c AC 6).</summary>
    public bool HasProjectsFolder => _hasProjectsFolder;

    /// <summary>The first-run setup: at startup while no projects folder is set, from Tools › Set up Theseus…, and from New project.</summary>
    public FirstRunViewModel FirstRun { get; }

    /// <summary>New project…: a project home from the starter, with what the owner gives (1.1b AC 7; 1.1c AC 6).</summary>
    public Command NewProjectCommand { get; }

    /// <summary>Asks for a new project's details, starting from a name and title; null when cancelled. Set by the app.</summary>
    public Func<string, string, NewProjectDetails?>? AskNewProject { get; set; }

    /// <summary>Asks for a new objective. Set by the app.</summary>
    public Func<NewObjective?>? AskObjective { get; set; }

    /// <summary>
    /// Asks which project, objective and slug a card joins, from the readable projects, with one project chosen first
    /// when asked from its view (1.1e AC 6). Set by the app.
    /// </summary>
    public Func<IReadOnlyList<ProjectOption>, string, string?, AddToProjectChoice?>? AskAddToProject { get; set; }

    private void NewProject()
    {
        if (AskNewProject?.Invoke(string.Empty, string.Empty) is { } details && StartProject(details) is { } home)
        {
            StartLead(details.Name, details.Title, home);
            SayGrant();
        }
    }

    // Theseus starts what it makes: a project made empty has no card for its Start to start.
    private void StartLead(string project, string title, string home)
    {
        ProjectLeadCard lead = ProjectLeadCard.For(title.Length > 0 ? title : project, home);
        string key = WorkstreamKey.Unique(lead.Title, [.. _plans.Keys(), .. Chains?.TakenKeys ?? []]);

        _plans.Write(key, new SessionPlan(_plans.Keys().Count + 1, lead.Title, ProjectCardViewModel.NoColour, lead.WorkingDirectory, [],
            null, _clock.UtcNow.ToLocalTime().ToString("s"), lead.Prompt));
        Refresh();

        if (Board.Card(key) is not { } card)
        {
            Warn($"Project {project} was started, but its lead card {lead.Title} is not on the board; refresh and try again.");

            return;
        }

        try
        {
            AddFirstRow(home, project, card);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ProjectEditRefusedException)
        {
            Fail($"Project {project} was started, but {lead.Title} could not be added to it: {exception.Message}");

            return;
        }

        TheseusLog.Information("Created {Lead} to lead project {Project}", key, project);
        Notice = $"Started project {project} in {home}, with {lead.Title} as its lead, starting now.";
        StartMany([card.Workstream]);
    }

    /// <summary>Adds a card as the first row of a new project's first objective, and returns its records folder.</summary>
    private string AddFirstRow(string home, string project, WorkstreamCardViewModel card)
    {
        string text = File.ReadAllText(Path.Combine(home, ProjectFile.FileName));
        ProjectFile file = ProjectFileReader.Read(project, text).File
                   ?? throw new ProjectEditRefusedException("the new project.md does not read");
        ProjectObjective first = file.Objectives.FirstOrDefault()
                    ?? throw new ProjectEditRefusedException("the new project.md has no objective");
        ProjectWorkstreamRow row = new ProjectWorkstreamRow(card.Key, project, BranchFor(file, project), ReposOf(card), 0);
        ProjectFileReading reading = ProjectFileReading.Read(file) with { Folder = home, Text = text };

        _stores.Projects.Apply(reading, current => ProjectFileEditor.AddRow(current, first.Number, row));

        string records = Path.Combine(home, WorkstreamArtefacts.WorkFolder, project);
        Directory.CreateDirectory(records);
        _projectReads.MarkStale(project);
        WireProjects();

        return records;
    }

    /// <summary>Starts a project from the starter and returns its reading-to-be's folder, or null with a notice.</summary>
    private string? StartProject(NewProjectDetails details)
    {
        string folder = ProjectsFolderPath.Normalize(_settings.Read().ProjectsFolder);

        if (ProjectStarter.Refusal(folder, details.Name) is { } refusal)
        {
            Warn(refusal);

            return null;
        }

        try
        {
            string home = ProjectStarter.Start(folder, details);
            TheseusLog.Information("Started project {Project} in {Folder}", details.Name, home);
            Notice = $"Started project {details.Name} in {home}. Its project card is on the board.";
            _grantSaid = GrantAtStart(details);
            _projectReads.MarkStale(details.Name);
            WireProjects();

            return home;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Fail($"Project {details.Name} could not be started: {exception.Message}");

            return null;
        }
    }

    // Written before the lead card starts, so the lead is told the rules at its first start; what it says is added to the
    // notice once the project's start has said its own.
    private string GrantAtStart(NewProjectDetails details)
    {
        if (!details.GrantBranchRules)
        {
            return string.Empty;
        }

        if (!NewProjectDefaults.GrantsBranchRules(details))
        {
            return "Branch rules were not granted: it names no primary branch they can cover. Grant them in Project properties once it does.";
        }

        string primary = details.PrimaryBranch.Trim();

        try
        {
            TheseusSettings settings = _settings.Read();
            Dictionary<string, ProjectBranchGrant> rules = new Dictionary<string, ProjectBranchGrant>(settings.ProjectBranchRules, StringComparer.OrdinalIgnoreCase)
            {
                [details.Name] = new ProjectBranchGrant(_clock.UtcNow.ToLocalTime(), primary),
            };

            _settings.Write(settings with { ProjectBranchRules = rules });
            TheseusLog.Information("Branch rules for {Project} granted by the owner in New project", details.Name);

            return $"Its workstreams may branch, push and merge into {primary} without asking.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"Its branch rules could not be saved ({exception.Message}): grant them in Project properties.";
        }
    }

    private void SayGrant()
    {
        if (_grantSaid.Length > 0)
        {
            Extend(string.IsNullOrWhiteSpace(Notice) ? _grantSaid : $"{Notice} {_grantSaid}");
            _grantSaid = string.Empty;
        }
    }

    /// <summary>The project as last read, by name, when it reads.</summary>
    private ProjectFileReading? Readable(string project) =>
        _projectReads.Current.FirstOrDefault(reading =>
            reading.IsReadable && string.Equals(reading.Name, project, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Writes an owner's edit to a project's file (1.1c AC 9) and reads the projects again; a refusal, such as the file
    /// having changed since it was read, is the notice. Returns whether it was written.
    /// </summary>
    /// <summary>
    /// Applies a project tool's edit to a project's file on the UI thread, as the owner's own edits are made, so the two
    /// are one at a time and a second edit is checked against the file as just written (1.1g review of PR 2, finding 2).
    /// Throws <see cref="ProjectEditRefusedException"/> when it is refused.
    /// </summary>
    public string WriteProjectFile(string project, Func<string, string> edit) =>
        Write(Readable(project) ?? throw new ProjectEditRefusedException($"{project} does not read"), edit);

    private string Write(ProjectFileReading reading, Func<string, string> edit)
    {
        string written = _stores.Projects.Apply(reading, edit);
        _projectReads.MarkStale(reading.Name);
        _projectReads.Replace(ProjectFileReader.Read(reading.Name, written) with
        {
            Folder = reading.Folder,
            Text = written,
            Artefacts = reading.Artefacts,
        });

        return written;
    }

    private bool EditProject(string project, Func<string, string> edit, string done)
    {
        if (Readable(project) is not { } reading)
        {
            Warn($"{project} does not read, so Theseus cannot edit it; open its project.md instead.");

            return false;
        }

        try
        {
            Write(reading, edit);
            TheseusLog.Information("Edited the project file of {Project}: {Edit}", project, done);
            Notice = done;

            return true;
        }
        catch (ProjectEditRefusedException refused)
        {
            Warn($"{project}: {refused.Message}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Fail($"{project}: project.md could not be written: {exception.Message}");
        }

        return false;
    }

    /// <summary>A branch for a slug, named as the project's primary branch is: its owner's prefix, then the slug.</summary>
    private static string BranchFor(ProjectFile file, string slug) => AddToProjectFlow.BranchFor(file, slug);

    /// <summary>The Repos cell for a card's row: its folders' names, which a session corrects as it works.</summary>
    private static string ReposOf(WorkstreamCardViewModel card) =>
        string.Join(", ", new[] { card.Workstream.WorkingDirectory }.Concat(card.Workstream.AddDirectories)
            .Select(folder => Path.GetFileName(folder.TrimEnd('\\', '/')))
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)) is { Length: > 0 } names ? names : "[to be recorded]";

    /// <summary>
    /// Add to project… on a card (1.1c AC 7), or on a box of a project's view with that project chosen (1.1e AC 6): adds
    /// its row to the chosen objective's table.
    /// </summary>
    private void AddToProject(WorkstreamCardViewModel card, string? project = null)
    {
        ProjectRowAddition? addition = AddToProjectFlow.Ask(_projectReads.Current, card.Key, card.Title, ReposOf(card), project, AskAddToProject,
            out string? notice);

        if (notice is not null)
        {
            Notice = notice;
        }

        if (addition is not null)
        {
            EditProject(addition.Project, text => ProjectFileEditor.AddRow(text, addition.Objective, addition.Row), addition.Done);
        }
    }

    /// <summary>
    /// A card made from a proposal by a card in a project joins that project (1.1e AC 31): its row goes under the objective
    /// the proposal names, with its records folder name, branch and repos (none named: branch none, repos read-only),
    /// written as Add to project… writes it and refused if the file changed underneath. A proposal from an ad hoc card
    /// makes an ad hoc card.
    /// </summary>
    private string? JoinProposersProject(WorkstreamCardViewModel card, Theseus.Model.Proposals.WorkstreamProposal proposal)
    {
        if (Board.Card(proposal.RequesterKey) is not { Workstream.Project: { } project } || Readable(project)?.File is not { } file)
        {
            return null;
        }

        if (Theseus.Model.Proposals.ProposalRow.For(file, proposal.Request, card.Key) is not { } placed)
        {
            return $"Created {card.Title}, not in {project}: "
                   + (Theseus.Model.Proposals.ProposalRow.WhyNot(file, proposal.Request) ?? "it has no records folder name; add it with Add to project….");
        }

        if (!EditProject(project, text => ProjectFileEditor.AddRow(text, placed.Objective, placed.Row),
                $"Created {card.Title}, in {project} as {placed.Row.Slug} under objective {placed.Objective}."))
        {
            return $"Created {card.Title}, not in {project}: {Notice}";
        }

        // In the project now, not when the read lands, so a Start now opens it in the project's window.
        card.Workstream = card.Workstream with { Project = project, Slug = placed.Row.Slug };

        return Notice;
    }

    /// <summary>
    /// A verifier's row (1.1e AC 31): under the checked card's objective, its records folder verify-&lt;slug&gt;, branch none
    /// and repos read-only.
    /// </summary>
    private void WriteVerifierRow(WorkstreamCardViewModel checkedCard, WorkstreamCardViewModel verifier)
    {
        if (checkedCard.Workstream is not { Project: { } project, Slug: { } slug }
            || Readable(project)?.File is not { } file
            || file.ObjectiveOf(slug) is not { } objective)
        {
            return;
        }

        ProjectWorkstreamRow row = Theseus.Model.Proposals.ProposalRow.ForVerifier(file, slug, verifier.Key);
        string name = row.Slug;

        if (EditProject(project, text => ProjectFileEditor.AddRow(text, objective.Number, row),
                $"Created {verifier.Title}, in {project} as {name} under objective {objective.Number}. Start it when you are ready."))
        {
            verifier.Workstream = verifier.Workstream with { Project = project, Slug = name };
            Board.Persist(verifier);
        }
    }

    /// <summary>Remove from project on a card (1.1c AC 7): removes its rows; its records stay.</summary>
    private void RemoveFromProject(WorkstreamCardViewModel card)
    {
        if (card.Workstream.Project is not { } project)
        {
            return;
        }

        EditProject(project, text => ProjectFileEditor.RemoveRows(text, card.Key),
            $"{card.Title} is no longer in {project}. Its records in the project's work folder are kept.");
    }

    /// <summary>
    /// Convert to project… on a card (1.1c AC 7): a new project named after the card, the card as the first row of its
    /// first objective, and its handoff copied in as the project's first record.
    /// </summary>
    private void ConvertToProject(WorkstreamCardViewModel card)
    {
        string name = ProjectMembership.IsSlug(card.Key) ? card.Key : string.Empty;

        if (AskNewProject?.Invoke(name, card.Title) is not { } details || StartProject(details) is not { } home)
        {
            return;
        }

        try
        {
            string records = AddFirstRow(home, details.Name, card);
            string copied = string.Empty;

            if (card.Workstream.StatusDocumentPath is { } handoff && File.Exists(handoff))
            {
                try
                {
                    File.Copy(handoff, Path.Combine(records, "handoff.md"), overwrite: false);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    copied = $" Its handoff could not be copied in: {exception.Message}";
                }
            }

            Notice = $"{card.Title} is now project {details.Name}, as its first workstream. Fill in its project.md.{copied}";
            SayGrant();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ProjectEditRefusedException)
        {
            Fail($"Project {details.Name} was started, but {card.Title} could not be added to it: {exception.Message}");
        }
    }

    /// <summary>Add objective… on a project card (1.1c AC 8), adding to a phase as a phase heading's does (1.1d AC 49).</summary>
    private void AddObjective(string project, int phase) => EditsOf(project).AddObjective?.Invoke(phase);

    /// <summary>
    /// The project view's edits on a project's file: ticks, Rename objective… and Add objective…, each asking as it must and
    /// written by <see cref="EditProject"/>.
    /// </summary>
    private ProjectViewEdits EditsOf(string project) =>
        ProjectViewFileEdits.For(project, EditProject, () => AskObjective?.Invoke(),
            (title, prompt, current) => AskText?.Invoke(title, prompt, current),
            () =>
            {
                _redrawProjectView = true;
                WireProjectChoices();
            },
            (objective, index, ticked) => PieceEvents?.Criterion(project, objective, index, ticked, byCard: null));

    /// <summary>
    /// Reads the projects in the projects folder; the cards they name are put in them when the read lands. With no folder
    /// set nothing runs and nothing on the board changes (project-view AC 22; 1.1b AC 1 and 13; 1.1c AC 1).
    /// </summary>
    private void WireProjects()
    {
        string folder = ProjectsFolderPath.Normalize(_settings.Read().ProjectsFolder);

        if (_hasProjectsFolder != !string.IsNullOrWhiteSpace(folder))
        {
            _hasProjectsFolder = !_hasProjectsFolder;
            Raise(nameof(HasProjectsFolder));
        }

        // The watcher asks for a read when a file changes. A folder it has only just started watching is read, since
        // nothing told it of changes while unwatched; one it cannot watch (not there, or gone) is read on every refresh,
        // so it shows as unreadable and is found again when it comes back.
        ProjectFolderWatch watch = _stores.ProjectFolder.Watch(folder);

        if (watch == ProjectFolderWatch.Started || (watch == ProjectFolderWatch.NotWatching && !string.IsNullOrWhiteSpace(folder)))
        {
            _projectReads.MarkStale();
        }

        // The read runs off this thread and WireProjectChoices follows when it lands.
        _projectReads.Request(folder);
        WireProjectChoices();
    }

    /// <summary>
    /// Puts each card in the project whose file names it, as last read (1.1c AC 1 and 2), then lays out the project cards.
    /// Run after every refresh, since a card rebuilt from its files knows no project.
    /// </summary>
    private void WireProjectChoices()
    {
        IReadOnlyList<ProjectFileReading> readings = _projectReads.Current;

        // Logged when what is read changes, not on every refresh, so an unreadable project is in the log once.
        string summary = string.Join("; ", readings.Select(reading => reading.Describe));

        if (!string.Equals(summary, _projectSummary, StringComparison.Ordinal))
        {
            _projectSummary = summary;

            foreach (ProjectFileReading? reading in readings.Where(reading => !reading.IsReadable))
            {
                TheseusLog.Warning("Project {Project} in {Folder} is {Reading}", reading.Name, reading.Folder, reading.Describe);
            }
        }

        Func<WorkstreamCardViewModel, ProjectMember?> memberOf = ApplyMembership(_projectReads.Members);

        // Before this run's first read lands there is no project card, so nothing may leave the grid: remembered members
        // only choose the window a start opens in (1.1c review, item 2).
        WireProjectBoard(readings, memberOf, _projectReads.HasLanded && _projectReads.Members.ByCard.Count > 0);
    }

    /// <summary>
    /// A card's current piece of work, as the project files last read say, for the hand-over a link records (1.1f D15).
    /// Read from any thread: the members are replaced whole, never changed in place.
    /// </summary>
    public string? CurrentPieceOf(string cardKey) => _projectReads.Members.Of(cardKey)?.Slug;

    /// <summary>A card's project and current piece, as the project files last read say; null when no project names it.</summary>
    public ProjectMember? MemberOf(string cardKey) => _projectReads.Members.Of(cardKey);

    /// <summary>A project as last read, by name, for the tools that write its file (1.1f B9); null when there is none.</summary>
    public ProjectFileReading? ProjectReadingOf(string name) =>
        _projectReads.Current.FirstOrDefault(reading => string.Equals(reading.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>What sessions said about their stages through now_at (1.1f E24); none until the app sets it.</summary>
    public StageReports StageReports { get; set; } = StageReports.None;

    /// <summary>
    /// Sets each card's project and slug from the members. A verifier no table names takes its subject's, its subject
    /// being the card it reports back to (1.1c plan, departure 1). Only a card whose place changed is touched.
    /// </summary>
    private Func<WorkstreamCardViewModel, ProjectMember?> ApplyMembership(ProjectMembers members)
    {
        Dictionary<string, string> subjects = (Chains?.AllLinks ?? [])
            .Where(link => link.Kind == LinkKind.ReportsBack)
            .GroupBy(link => link.From, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last().To, StringComparer.OrdinalIgnoreCase);

        ProjectMember? MemberOf(WorkstreamCardViewModel card) =>
            members.Of(card.Key)
            ?? (card.Workstream.Role == WorkstreamRole.Verifier && subjects.TryGetValue(card.Key, out string? subject)
                ? members.Of(subject)
                : null);

        foreach (WorkstreamCardViewModel card in Board.Cards)
        {
            ProjectMember? member = MemberOf(card);

            if (!string.Equals(card.Workstream.Project, member?.Project, StringComparison.Ordinal)
                || !string.Equals(card.Workstream.Slug, member?.Slug, StringComparison.Ordinal))
            {
                card.Workstream = card.Workstream with { Project = member?.Project, Slug = member?.Slug };
            }
        }

        return MemberOf;
    }

    /// <summary>
    /// The project cards on the board and the open project view (project-view AC 12 to 16). A readable project's cards
    /// leave the grid; an unreadable or unlisted project's come back to it (AC 13). With no readable project the board is
    /// exactly as before (AC 22).
    /// </summary>
    private void WireProjectBoard(IReadOnlyList<ProjectFileReading> readings, Func<WorkstreamCardViewModel, ProjectMember?> memberOf,
        bool anyMembers)
    {
        List<ProjectFileReading> readable = readings.Where(reading => reading.IsReadable).ToList();
        HashSet<string> names = readable.Select(reading => reading.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<WorkstreamCardViewModel> cards = Board.Cards.ToList();

        foreach (WorkstreamCardViewModel? card in cards.Where(card => card.Workstream.Project is not { } project || !names.Contains(project)))
        {
            card.ProjectSource = string.Empty;
        }

        foreach (WorkstreamCardViewModel? card in cards)
        {
            card.ProjectOfRole = card.Workstream.Role == WorkstreamRole.ScenarioWriter ? WriterProject(card.Workstream) : null;
        }

        Board.KeepOutOfGrid = ProjectGridRule.KeepOutOfGrid(memberOf, anyMembers);

        // Membership has just been read, so the holdout folders are looked at again by project (1.1e AC 6c).
        RefreshHoldouts([.. cards.Select(card => card.Workstream)]);
        RefreshStandingVerifiers();

        foreach (WorkstreamCardViewModel? card in cards)
        {
            SetVerifyTexts(card);
            card.BranchRulesSince = BranchRulesSince(card.Workstream);
        }

        List<ProjectCardViewModel> projectCards = new List<ProjectCardViewModel>();
        List<QueueCandidate> queueCandidates = new List<QueueCandidate>();
        TheseusSettings queueSettings = _settings.Read();
        ProjectViewModel? openView = null;

        // Read once per wiring, not once per project.
        IReadOnlyList<SpecAcceptance> acceptances = readable.Count == 0 ? [] : _stores.Acceptances.Load();
        IReadOnlyList<ReportedAcceptance> reportedAcceptances = readable.Count == 0 ? [] : _stores.Reported.Load();
        _handIns = readable.Count == 0 ? new Dictionary<string, CardEvent>() : _stores.CardEvents.LatestHandIns();
        _runStarts = readable.Count == 0
            ? new Dictionary<string, DateTimeOffset>()
            : _runs.Read().GroupBy(run => run.WorkstreamKey, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Max(run => run.StartedUtc), StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<PieceCard> pieceCards = readable.Count == 0 ? [] : [.. cards.Select(PieceCardOf)];
        IReadOnlyList<Link> links = Chains?.AllLinks ?? [];
        List<ProjectFileReading> dimmed = readings.Where(reading =>
                !reading.IsReadable && reading.Folder is { } home && File.Exists(Path.Combine(home, ProjectFile.FileName)))
            .ToList();
        IReadOnlyDictionary<string, string> colours = ProjectColoursFor([.. readable.Concat(dimmed).Select(reading => reading.Name)]);
        // The tabs carry each project's waits (board-small-changes item 2), so they are made, with the open view, once
        // every project's overview is read.
        Dictionary<string, int> waitsByProject = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        (ProjectFileReading Reading, IReadOnlyList<PieceOfWork> Pieces, ProjectOverview Overview, string? Lead)? open = null;
        List<KanbanProjectRead> kanbanReads = new List<KanbanProjectRead>();

        ForgetStandupStages();

        foreach (ProjectFileReading? reading in readable)
        {
            IReadOnlyList<PieceOfWork> pieces = PiecesOfWork.Build(reading, slug => acceptances.LastOrDefault(acceptance =>
                    string.Equals(acceptance.Project, reading.Name, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(acceptance.Slug, slug, StringComparison.OrdinalIgnoreCase)),
                pieceCards, links, _projectReads.Members, StageReports);
            pieces = PiecesOfWork.WithReports(pieces, reading, reportedAcceptances);
            RememberStandupStages(pieces);
            HashSet<string> working = pieces.Where(piece => piece.IsCurrentPiece && piece.Card is not null)
                .Select(piece => piece.CardKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
            IReadOnlyList<PieceCard> others = [.. cards
                .Where(card => string.Equals(card.Workstream.Project, reading.Name, StringComparison.OrdinalIgnoreCase) && !working.Contains(card.Key))
                .Select(PieceCardOf)];
            CheckPlan checkPlan = CheckPlanOf(reading, pieces);
            ProjectOverview overview = ProjectOverview.For(reading.File!, pieces, links, Chains?.Proposals?.Pending.Select(row => row.Proposal) ?? [],
                acceptances.Count(acceptance => string.Equals(acceptance.Project, reading.Name, StringComparison.OrdinalIgnoreCase)),
                StartRequests.Pending, key => Board.Card(key)?.Title ?? key, WrongVerifiersOf(reading.Name), ClearUpNoticeOf(reading),
                checkPlan.Underway, others,
                WaitsOnTheChecks(reading, pieces, checkPlan, cards),
                OwnerAccount.Names);
            // A closed project's checks wait for it to be reopened, as its other starts do.
            if (!IsProjectClosed(reading.Name))
            {
                TakeCheckSteps(reading, pieces, checkPlan);
            }
            ProjectFile file = reading.File!;

            foreach (PieceOfWork? piece in pieces.Where(piece => piece.IsCurrentPiece && piece.Card is not null))
            {
                if (Board.Card(piece.CardKey) is { } card && reading.Artefacts.GetValueOrDefault(piece.Name) is { } artefacts)
                {
                    card.ProjectSource = artefacts.Source.Describe;
                }
            }
            ProjectCardViewModel projectCard = Board.ProjectCards.FirstOrDefault(existing =>
                                  string.Equals(existing.Name, reading.Name, StringComparison.OrdinalIgnoreCase) && !existing.IsDimmed)
                              ?? new ProjectCardViewModel(reading.Name, file.Title);

            // A renamed project keeps its card, its selection and its focus, and shows the new title (1.1e AC 12a).
            projectCard.Title = file.Title;
            string name = reading.Name;

            projectCard.OpenCommand ??= new Command(_ => OpenProject(name));
            projectCard.Warning = _projectReads.Members.Clashes.Contains(name, StringComparer.OrdinalIgnoreCase)
                ? $"A card this project names is also named by another project ({string.Join(", ", _projectReads.Members.Clashes.Where(other => !string.Equals(other, name, StringComparison.OrdinalIgnoreCase)))}); it shows in the first by name."
                : null;
            projectCard.OpenFileCommand ??= new Command(_ => OpenFile(Path.Combine(reading.Folder!, ProjectFile.FileName)));
            projectCard.AddObjectiveCommand ??= new Command(_ =>
                AddObjective(name, Readable(name)?.File?.CurrentPhase?.Number ?? Readable(name)?.File?.Phases.LastOrDefault()?.Number ?? 0));
            projectCard.PhaseText = file.CurrentPhase is { } phase ? $"Phase {phase.Number}: {phase.Name}" : "Every objective done";
            projectCard.ObjectivesText = $"{file.ObjectivesDone} of {file.Objectives.Count} objectives met";
            WireProjectCard(projectCard, reading, colours);
            string? lead = ProjectLead.KeyOf(file, _settings.Read().ProjectLeads);
            WorkstreamCardViewModel? leadCard = lead is null ? null : Board.Card(lead);
            projectCard.FocusLeadToolTip = leadCard is null
                ? "This project has no lead card on the board"
                : FocusCardCommand.CanExecute(leadCard) ? $"Bring {leadCard.Title}'s terminal forward" : $"{leadCard.Title} has no session: start it first";
            projectCard.FocusLeadCommand = _commands.Track(new Command(_ => FocusCardCommand.Execute(leadCard), _ => leadCard is not null && FocusCardCommand.CanExecute(leadCard), projectCard));

            if (ProjectCardFace.Fill(projectCard, pieces, _settings.Read().ProjectRunStates.GetValueOrDefault(name),
                    _settings.Read().CardsStoppedByOwner, overview, lead, others))
            {
                _commands.RaiseAll();
            }

            WireStopping(projectCard, () => _launcher.CanLaunch);

            kanbanReads.Add(new KanbanProjectRead(reading, pieces, overview, lead));

            // A closed or archived project is shown only under Archived, with Reopen: no tab, no waits, no queue.
            if (WireClosure(projectCard, name))
            {
                projectCards.Add(projectCard);

                continue;
            }

            // The badge counts what the summary sentence counts: one source (walkthrough row 6).
            IReadOnlyList<string> waiting = [.. overview.Waits.Select(wait => wait.Text)];

            if (!waiting.SequenceEqual(projectCard.Waiting))
            {
                projectCard.Waiting = waiting;
            }

            projectCards.Add(projectCard);
            waitsByProject[name] = overview.Waits.Count;

            if (string.Equals(name, _openProjectName, StringComparison.OrdinalIgnoreCase))
            {
                open = (reading, pieces, overview, lead);
            }

            GatherQueueCandidates(name, pieces, queueSettings, queueCandidates);
        }

        RefreshKanban([.. kanbanReads, .. dimmed
            .Where(reading => !_settings.Read().HiddenProjectFolders.Contains(reading.Name, StringComparer.OrdinalIgnoreCase))
            .Select(reading => new KanbanProjectRead(reading, null, null, null))]);

        IReadOnlyList<ProjectTabViewModel> tabs = ProjectTabViewModel.For(readable.Where(reading => !IsProjectClosed(reading.Name)), _openProjectName,
            name => new Command(_ => OpenProject(name)),
            name => ProjectColours.Of(colours, name), name => waitsByProject.GetValueOrDefault(name),
            name => new Command(_ => PutProjectAway(name, ProjectClosureKind.Closed)),
            name => new Command(_ => PutProjectAway(name, ProjectClosureKind.Archived)),
            name => projectCards.FirstOrDefault(card => string.Equals(card.Name, name, StringComparison.OrdinalIgnoreCase))?.StartCommand,
            name => projectCards.FirstOrDefault(card => string.Equals(card.Name, name, StringComparison.OrdinalIgnoreCase))?.StopCommand);
        SetProjectTabs(tabs);

        if (open is { } openOne)
        {
            openView = BuildView(openOne.Reading, openOne.Pieces, tabs, openOne.Overview, openOne.Lead, ProjectView);
        }

        _queueCandidates = queueCandidates;
        List<ProjectCardViewModel> openable = projectCards.Where(card => !card.IsPutAway).ToList();

        // A project whose file does not read still gets its card, dimmed and saying why (1.1c AC 5), with its mark and
        // colour but no Start or Stop (1.1d AC 44).
        // It says only that it needs updating, and Update, its double-click and Enter start a card that updates the file;
        // the reason is for that session, in the tooltip and Project properties (1.1e AC 18, 19). A folder the owner said
        // is not a project is not shown (AC 20); once it reads, it is a project again and leaves that list (review of PR
        // 4, finding 7).
        ReviewUpdaters(readings);
        IReadOnlyList<string> hidden = ProjectUpdate.StillHidden(_settings.Read().HiddenProjectFolders, names);

        if (hidden.Count != _settings.Read().HiddenProjectFolders.Count)
        {
            _settings.Write(_settings.Read() with { HiddenProjectFolders = hidden });

            foreach (string? shown in Settings.HiddenProjectFolders.Where(name => !hidden.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList())
            {
                Settings.HiddenProjectFolders.Remove(shown);
            }
        }

        foreach (ProjectFileReading? reading in dimmed.Where(reading => !hidden.Contains(reading.Name, StringComparer.OrdinalIgnoreCase)))
        {
            ProjectCardViewModel projectCard = Board.ProjectCards.FirstOrDefault(existing =>
                                  string.Equals(existing.Name, reading.Name, StringComparison.OrdinalIgnoreCase) && existing.IsDimmed)
                              ?? new ProjectCardViewModel(reading.Name, reading.Name) { IsDimmed = true };
            WorkstreamCardViewModel? updater = UpdaterOf(reading);
            string name = reading.Name;
            string problem = ProblemOf(reading);

            projectCard.OpenCommand ??= new Command(_ => UpdateProjectFile(name));
            projectCard.OpenFileCommand = null;
            projectCard.HideCommand ??= new Command(_ => HideProjectFolder(name));
            projectCard.Problem = problem;
            projectCard.PhaseText = ProjectUpdaterCard.Face(updater is { IsLive: true }, _settings.Read().ProjectUpdaterRuns.ContainsKey(name));
            projectCard.ObjectivesText = string.Empty;
            WireProjectCard(projectCard, reading, colours);
            ProjectCardFace.Dim(projectCard);

            if (projectCard.Waiting.Count > 0)
            {
                projectCard.Waiting = [];
            }

            projectCards.Add(projectCard);
        }

        Board.ShowProjects(projectCards);
        ArchiveDueCards(projectCards);
        RefreshStopping(projectCards);

        List<ProjectChoice> openChoices = openable
            .Select(card => new ProjectChoice(card.Name.Replace("_", "__", StringComparison.Ordinal), false, card.OpenCommand,
                [], $"Open {card.Title} in the main area") { ShowsTick = false })
            .ToList();

        if (!openChoices.SequenceEqual(OpenProjectChoices))
        {
            OpenProjectChoices = openChoices;
        }

        if (_openProjectName is { } shut && IsProjectClosed(shut))
        {
            CloseProject();
        }

        if (_openProjectName is not null && openView is null)
        {
            Warn($"{_openProjectName} can no longer be read, so its cards are back on the board.");
            CloseProject();

            return;
        }

        if (openView is not null && (_redrawProjectView || openView.Signature != ProjectView?.Signature))
        {
            ProjectView = openView;
        }

        _redrawProjectView = false;

        WireSpecChoices();
        WireProjectWindow(cards);
    }

    /// <summary>What every project card has, read or dimmed: its colour, its file, its properties and its selection.</summary>
    private void WireProjectCard(ProjectCardViewModel card, ProjectFileReading reading, IReadOnlyDictionary<string, string> colours)
    {
        card.ColourHex = ProjectColours.Of(colours, reading.Name) ?? ProjectCardViewModel.NoColour;
        card.ProjectFile = Path.Combine(reading.Folder ?? string.Empty, ProjectFile.FileName);
        card.PropertiesCommand ??= new Command(_ => ShowProjectProperties(card));
        card.SelectionChanged = SelectionMoved;
    }

    /// <summary>
    /// Which live session can bring the open project's window forward, or why none can (AC 21); asked each refresh, as
    /// sessions start and stop.
    /// </summary>
    private void WireProjectWindow(IReadOnlyList<WorkstreamCardViewModel> cards)
    {
        ProjectWindowTarget target = _openProjectName is { } name
                     && Theseus.Model.Terminal.WindowGroupName.ForProject(_settings.Read().TerminalWindowName, name) is { } window
            ? Theseus.Model.Terminal.ProjectWindowTarget.For(name, window,
                [.. cards
                    .Where(card => string.Equals(card.Workstream.Project, name, StringComparison.OrdinalIgnoreCase))
                    .Select(card => (card.Key, card.Workstream.LastSessionId, card.IsLive))],
                RefreshRuns())
            : new Theseus.Model.Terminal.ProjectWindowTarget(null, "Open a project first");

        if (target != _projectWindow)
        {
            _projectWindow = target;
            Raise(nameof(ProjectWindowTooltip));
            _commands.RaiseAll();
        }
    }

    /// <summary>Brings the open project's terminal window forward, through one of its live sessions (AC 21).</summary>
    public Command BringProjectWindowForwardCommand { get; }

    /// <summary>What Bring the window forward does, or why it cannot, for its tooltip.</summary>
    public string ProjectWindowTooltip => _projectWindow.Reason;

    private void BringProjectWindowForward()
    {
        if (Sessions.Find(_projectWindow.SessionId) is not { } session)
        {
            Warn("The session that would bring the project's window forward is no longer running.");

            return;
        }

        SayFocus(TerminalFocus.FocusSession(session.Pid, session.Name), session.Name);
    }

    /// <summary>
    /// A project's view, on the model's pieces of work (1.1d PR 1): the open project's, or one of the kanban's. The view it
    /// replaces, when given, passes on its selection, so a refresh that changes what is drawn keeps what the owner was
    /// looking at (AC 36).
    /// </summary>
    private ProjectViewModel BuildView(ProjectFileReading reading, IReadOnlyList<PieceOfWork> pieces,
        IReadOnlyList<ProjectTabViewModel> tabs, ProjectOverview overview, string? lead, ProjectViewModel? previous) =>
        ProjectViewModel.Build(reading, pieces, Chains?.Status ?? new LinkStatus([], []), tabs, _settings,
            _projectActions ??= ProjectViewCommands.For(Board.Card, FocusCardCommand, StartCardCommand, StopCardCommand, OpenSpec,
                AcceptSpec, OpenFile, text => Notice = text, (card, project) => AddToProject(card, project), WhyNot, WayOn, Refuse, place => { GoTo(place); Jumped(place.Selection); }) with
            {
                ShowRecords = ShowRecordsWindow is { } show ? (piece, stage) => show(new RecordsViewModel(piece, stage, OpenFile)) : null,
                OpenLinks = key => ShowCardLinksCommand.Execute(Board.Card(key)),
                CardActions = CardActionsOf,
                Jumped = Jumped,
                GoBack = GoBackCommand,
                GoForward = GoForwardCommand,
                ReviewProposal = ReviewProposal,
                TellCard = (key, text) => Tell(Board.Card(key), text),
                AnswerStartRequest = (request, allow) => AnswerStartRequest(request, allow),
                AnswerQuestion = AnswerQuestion,
                LeavePaused = LeavePaused,
                UnpauseAndStart = UnpauseAndStart,
                StartProject = () => ProjectStartCommand.Execute(null),
                ClearVerifiers = ClearUpVerifiers,
                ResetBreaker = key => ResetBreakers([key]),
                ResetBreakerAndStart = ResetBreakerAndStart,
                CheckNow = CheckItNow,
                RunWriterAgain = RunWriterAgain,
                OpenCard = key => ShowCard(Board.Card(key), DrawerTab.Overview),
                OpenOptions = () => Settings.OpenCommand.Execute(null),
                StartVerifier = key =>
                {
                    if (Board.Card(key) is { } verifier)
                    {
                        StartVerifier(verifier);
                    }
                },
                UndoClearVerifiers = UndoClearUp,
                DismissClearUp = DismissClearUp,
                CloseProject = name => PutProjectAway(name, ProjectClosureKind.Closed),
                ArchiveProject = name => PutProjectAway(name, ProjectClosureKind.Archived),
                WhoStarts = WhoStartsCard,
                ReportOpened = _stores.ReportsOpened.HasOpened,
                OpenReport = (link, at, document) =>
                {
                    OpenFile(document);
                    _stores.ReportsOpened.Open(link, at);
                    Refresh();
                },
                ProposalsOf = key => [.. Chains?.Proposals?.Pending.Where(row =>
                    string.Equals(row.Proposal.RequesterKey, key, StringComparison.OrdinalIgnoreCase)) ?? []],
            },
            CloseProjectCommand,
            EditsOf(reading.Name),
            previous,
            overview,
            lead);

    // F31's who-acts line for a card of a running project, from the same test the Start question uses (item 5).
    private ProjectRunStart? WhoStartsCard(string key)
    {
        if (Board.Card(key) is not { } card
            || card.Workstream.Role == WorkstreamRole.Verifier
            || ProjectCardGuard.RunningProjectOf(card, Board.ProjectCards) is not { } project)
        {
            return null;
        }

        string? lead = project.LeadKey is { } leadKey && Board.Card(leadKey) is { IsLive: true } live ? live.Title : null;
        // A done card is not held: a project's sessions restart done cards (1.1e item 17).
        bool heldByOwner = card.IsBlocked || card.IsPaused || card.StopReason?.Kind is WhyStoppedKind.PausedBy or WhyStoppedKind.StoppedByYou;
        IReadOnlyList<string> waitsOn = Chains?.Waiting([card.Workstream]).Count > 0
            ? [.. Chains.AllLinks.Where(link => link.IsActive && link.Kind == LinkKind.HandsOver
                                                && string.Equals(link.To, key, StringComparison.OrdinalIgnoreCase) && link.SatisfiedUtc is null)
                .Select(link => Board.Card(link.From)?.Title ?? link.From).Distinct()]
            : [];

        return new ProjectRunStart(Theseus.Model.Projects.WhoStarts.Line(project.Title, lead, heldByOwner, waitsOn));
    }

    /// <summary>What the project view knows of a board card (1.1d AC 1): its session, marks, role and whether Start would start it.</summary>
    private PieceCard PieceCardOf(WorkstreamCardViewModel card) =>
        new(card.Key, card.Title, card.ColorHex, card.Lifecycle, card.IsBlocked, card.Workstream.Role,
            StartSelection.IsEligible(card.Workstream, Sessions.Snapshot))
        {
            StopLine = card.StopReason?.Line,
            Question = card.Question,
            Prompt = card.Prompt,
            PausedBy = card.Workstream.PausedBy is { } by ? Board.Card(by)?.Title ?? by : null,
            BranchRulesSince = BranchRulesSince(card.Workstream),
            IsArchived = card.Workstream.IsArchived,
            HasRun = HasRun(card),
            StartFailure = _verifierStartFailures.GetValueOrDefault(card.Key),
            IsStarting = _launcher.InFlight.IsInFlight(card.Key),
            IsHeadless = Headless?.Holds(card.Key) == true,
            IsObsolete = IsObsolete(card),
            HandIn = HandInOf(card),
            LastRunStartedUtc = _runStarts.TryGetValue(card.Key, out DateTimeOffset started) ? started : null,
        };

    // Read once per wiring (_handIns, _runStarts). Only work given by another card of the same project is a hand-in.
    private HandIn? HandInOf(WorkstreamCardViewModel card) =>
        _handIns.GetValueOrDefault(card.Key) is { By: { } by, Instruction: { } instruction } given
        && Board.Card(by) is { } from && card.Workstream.Project is { } project
        && string.Equals(from.Workstream.Project, project, StringComparison.OrdinalIgnoreCase)
            ? new HandIn(given.AtUtc, by, from.Title, instruction)
            : null;

    /// <summary>View spec and Accept spec on the menu bar, for the open project's waiting specs (R16).</summary>
    private void WireSpecChoices()
    {
        IReadOnlyList<SpecAtGate> specs = ProjectView?.WaitingSpecs ?? [];
        List<ProjectChoice> open = specs.Select(spec => new ProjectChoice(spec.Slug, false, new Command(_ => OpenSpec(spec)), [],
            $"View the spec of {spec.Slug}, drawn, in its window; Accept spec… or Reject… there decides on the version on screen") { ShowsTick = false }).ToList();
        List<ProjectChoice> accept = specs.Select(spec => new ProjectChoice(spec.Slug, false, new Command(_ => AcceptSpec(spec)), [],
            $"Accept the spec of {spec.Slug}, version {spec.ShortVersion}, after a confirmation") { ShowsTick = false }).ToList();

        if (!open.SequenceEqual(OpenSpecChoices))
        {
            OpenSpecChoices = open;
        }

        if (!accept.SequenceEqual(AcceptSpecChoices))
        {
            AcceptSpecChoices = accept;
        }
    }

    /// <summary>◀ Back, Alt+Left and the mouse's back button: where the owner was before; from a project's first view, the board.</summary>
    /// <summary>
    /// Focus lead session, on the Workstream menu and Ctrl+L: brings the open project's lead terminal forward, as the
    /// header's Focus does. Disabled with no project open or no lead session.
    /// </summary>
    public System.Windows.Input.ICommand FocusLeadCommand => _focusLead ??= _commands.Track(new Command(
        _ => ProjectView?.FocusLeadCommand?.Execute(null), _ => ProjectView?.FocusLeadCommand?.CanExecute(null) == true, this));

    /// <summary>The menu item's tooltip: what it would focus, or why it cannot.</summary>
    public string FocusLeadToolTip => ProjectView is { } view
        ? view.FocusLeadToolTip.Length == 0 ? "This project has no lead card" : view.FocusLeadToolTip
        : "Open a project to focus its lead session";

    private System.Windows.Input.ICommand? _focusLead;

    /// <summary>Replaces the board with a project's view (AC 14). The drawer, side panels and status bar stay.</summary>
    public void OpenProject(string name)
    {
        using BusyScope busy = BusyLine.Show($"Opening {ProjectTitle(name)}…");
        LeaveAllProjects(forProject: true);
        _openProjectName = name;
        ProjectView = null;
        WireProjectChoices();

        if (ProjectView is null)
        {
            _openProjectName = null;
            Warn(IsProjectClosed(name) ? $"{name} is closed: reopen it from Archived on the board." : $"{name} cannot be read just now.");

            return;
        }

        _viewHost.Opened();
        _lastOpenedProject = name;

        if (Board.Search.IsOn)
        {
            ProjectView.RevealSearch();
        }

        SelectionMoved();
        Jumped(null);
        ContextChanged();
    }

    /// <summary>Back to the board, from ← Board, Alt+Left or View › Back to the board (1.1d AC 16).</summary>
    public void CloseProject()
    {
        if (!_goingTo && _openProjectName is not null)
        {
            History.Jump(ViewPlace.Board);
        }

        using BusyScope busy = BusyLine.Show("Back to the board…");
        _openProjectName = null;
        LeaveAllProjects(forProject: false);
        ProjectView = null;
        _viewHost.Closed();
        SelectionMoved();
        WireSpecChoices();
        WireProjectChoices();
        ContextChanged();
    }

    /// <summary>The open project's view, or null while the board shows.</summary>
    public ProjectViewModel? ProjectView
    {
        get => _projectView;
        private set
        {
            if (Set(ref _projectView, value))
            {
                CarrySearch(value);
                Raise(nameof(FocusLeadToolTip));
                Raise(nameof(IsProjectOpen));
                Raise(nameof(IsBoardShown));
            }
        }
    }

    /// <summary>Whether a project view fills the main area.</summary>
    public bool IsProjectOpen => _openProjectName is not null && _projectView is not null;

    /// <summary>Back to the board (AC 14).</summary>
    public Command CloseProjectCommand { get; }


    /// <summary>View › Open project: one item per readable project.</summary>
    public IReadOnlyList<ProjectChoice> OpenProjectChoices
    {
        get => _openProjectChoices;
        private set
        {
            if (Set(ref _openProjectChoices, value))
            {
                Raise(nameof(HasOpenProjectChoices));
            }
        }
    }

    /// <summary>Whether View shows Open project.</summary>
    public bool HasOpenProjectChoices => _openProjectChoices.Count > 0;

    /// <summary>Workstream › View spec, for the open project's waiting specs.</summary>
    public IReadOnlyList<ProjectChoice> OpenSpecChoices
    {
        get => _openSpecChoices;
        private set
        {
            if (Set(ref _openSpecChoices, value))
            {
                Raise(nameof(HasSpecChoices));
            }
        }
    }

    /// <summary>Workstream › Accept spec, likewise.</summary>
    public IReadOnlyList<ProjectChoice> AcceptSpecChoices
    {
        get => _acceptSpecChoices;
        private set => Set(ref _acceptSpecChoices, value);
    }

    /// <summary>Whether the Workstream menu shows View spec and Accept spec.</summary>
    public bool HasSpecChoices => _openSpecChoices.Count > 0;

    /// <summary>Asks the owner to accept a spec; true to accept. Set by the App to a message box.</summary>
    public Func<string, bool>? ConfirmAcceptSpec { get; set; }

    /// <summary>
    /// Accepts a spec on the board after a confirmation naming the slug and the commit, recording it in Theseus's own
    /// store and never in a file a session can write (AC 7, 15).
    /// </summary>
    public void AcceptSpec(SpecAtGate spec) => AcceptSpecConfirmed(spec);

    /// <summary>Accepts a spec after its confirmation; whether it was accepted.</summary>
    private bool AcceptSpecConfirmed(SpecAtGate spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        // The question names the card it reaches and, when its session reported the owner's words, quotes them; the record
        // says who and how (1.1e AC 27 to 29).
        WorkstreamCardViewModel? card = CardOfPiece(spec.Project, spec.Slug);
        ReportedAcceptance? report = _stores.Reported.For(spec.Project, spec.Slug) is { } said && string.Equals(said.ContentHash, spec.ContentHash, StringComparison.Ordinal)
            ? said
            : null;
        string how = report is null ? SpecAcceptance.OnTheBoard : SpecAcceptance.SaidIn(report.CardTitle);

        if (!_stores.Acceptances.AcceptIfConfirmed(spec, ConfirmAcceptSpec, _clock.UtcNow, spec.QuestionFor(card?.Title, report, card?.IsLive ?? true),
                Environment.UserName, how))
        {
            return false;
        }

        _stores.Reported.Remove(spec.Project, spec.Slug);
        PieceEvents?.SpecAccepted(spec.Project, spec.Slug);
        TheseusLog.Information("Accepted the spec of {Slug} in {Project}, version {Version}, {How}", spec.Slug, spec.Project, spec.ContentHash, how);
        string accepted = $"Accepted the {(spec.IsRule ? "rule" : "spec")} of {spec.Slug}, version {spec.ShortVersion}.";
        Notice = accepted;
        string told = TellAccepted(card, spec);
        Extend(string.Equals(Notice, accepted, StringComparison.Ordinal) ? $"{accepted} {told}" : $"{accepted} {told} {Notice}");
        WireProjectChoices();

        return true;
    }

    /// <summary>
    /// Tells the card of an accepted spec (1.1e AC 27): a running one with its next turn, as a stop request is told; a
    /// stopped one is started with the text. What was done, for the notice.
    /// </summary>
    private string TellAccepted(WorkstreamCardViewModel? card, SpecAtGate spec)
    {
        if (card is null)
        {
            return "No card works it, so no session was told.";
        }

        if (Tell(card, AcceptedTell.Text(spec)))
        {
            return $"{card.Title} is told with its next turn.";
        }

        StartMany([card.Workstream with { StartInstruction = AcceptedTell.Text(spec) }], trigger: "SpecAccepted");

        return $"Starting {card.Title}, told to carry on to the plan.";
    }

    /// <summary>The Branch cell of a card's row in its project file, or null.</summary>
    private string? RowBranchOf(Workstream workstream) =>
        workstream is { Project: { } project, Slug: { } slug }
            ? Readable(project)?.File?.Workstreams.LastOrDefault(row => string.Equals(row.Slug, slug, StringComparison.OrdinalIgnoreCase))?.Branch
            : null;

    /// <summary>The card that works a piece of work: its last row in the project file.</summary>
    private WorkstreamCardViewModel? CardOfPiece(string project, string slug) =>
        Readable(project)?.File?.Workstreams.LastOrDefault(row => string.Equals(row.Slug, slug, StringComparison.OrdinalIgnoreCase)) is { } row
            ? Board.Card(row.Workstream)
            : null;

    /// <summary>gates() (1.1e AC 28): the calling card's gate, for the version on disk now.</summary>
    public string GatesFor(string callerKey)
    {
        if (Board.Card(callerKey) is { Workstream.Role: not WorkstreamRole.None })
        {
            return SpecGates.NoGateForRole;
        }

        if (Board.Card(callerKey) is not { Workstream: { Project: { } project, Slug: { } slug } })
        {
            return "This workstream is not in a project's workstreams table, so it has no owner's gate: work as the owner asks in this tab.";
        }

        if (Readable(project) is not { } reading)
        {
            return $"{project}'s project.md does not read now, so its gates cannot be read. Ask the owner.";
        }

        OwnerGate gate = SpecGates.State(SpecGates.SpecOf(reading, slug), _stores.Acceptances.Latest(project, slug), _stores.Reported.For(project, slug));

        return SpecGates.Describe(gate, project, slug, TimeZoneInfo.Local);
    }

    /// <summary>
    /// accept_spec (1.1e AC 28): keeps the owner's words for him to confirm on the board, or says why not. It accepts
    /// nothing.
    /// </summary>
    public string? ReportAcceptance(string callerKey, string slug, string version, string ownerWords)
    {
        if (Board.Card(callerKey) is not { } card)
        {
            return "This workstream is not on the board.";
        }

        string? project = card.Workstream.Project;
        ProjectFileReading? reading = project is null ? null : Readable(project);
        SpecAtGate? spec = reading is null ? null : SpecGates.SpecOf(reading, slug);

        if (SpecGates.WhoMayReport(project, card.Workstream.Slug, card.Workstream.Role, slug,
                spec is not null && _stores.Acceptances.WhyNotAccept(spec) is not null, spec?.ShortVersion) is { } cannot)
        {
            return cannot;
        }

        if (reading is null)
        {
            return $"{project}'s project.md does not read now, so its spec cannot be checked. Ask the owner.";
        }

        (ReportedAcceptance? report, string? refusal) = SpecGates.Report(spec, version, card.Key, card.Title, ownerWords, _clock.UtcNow);

        if (refusal is not null || report is null)
        {
            return refusal;
        }

        _stores.Reported.Report(report);
        TheseusLog.Information("{Card} reports the owner accepted the spec of {Slug}, version {Version}, in its tab", card.Key, slug, report.ContentHash);
        Notice = $"{card.Title}'s session reports you accepted the spec of {slug} in its tab: confirm it on the board, in {project}'s view.";
        WireProjectChoices();

        return null;
    }

    /// <summary>The session tools on its gate, for the MCP server.</summary>
    public Theseus.Model.Mcp.ISpecGates SpecGatesOnBoard => new SpecGatesOnBoard(GatesFor, ReportAcceptance);

    /// <summary>Shows a spec window. Set by the App; one window per piece of work, brought forward if open already.</summary>
    public Action<SpecWindowViewModel>? ShowSpec { get; set; }

    /// <summary>Shows a piece's Records window; set by the app, null in tests, where Open records opens the folder.</summary>
    public Action<RecordsViewModel>? ShowRecordsWindow { get; set; }

    /// <summary>The spec window's model for a spec as read (1.1e AC 24a).</summary>
    public SpecWindowViewModel SpecWindowFor(SpecAtGate spec) =>
        new(spec, shown => shown.ReadAgain(), WhyNotAcceptSpec, AcceptSpecConfirmed, shown =>
        {
            if (shown.FilePath is { } path)
            {
                OpenFile(path);
            }
        }, RejectSpec);

    /// <summary>
    /// Reject… in the spec window (board-small-changes item 4): nothing is recorded as decided, so the gate still waits, and the
    /// card is told so it writes a new version: a running one with its next turn, a stopped one through events() once it is
    /// started. Nothing is started (R3). What was done, for the window.
    /// </summary>
    private string RejectSpec(SpecAtGate spec, string? note)
    {
        WorkstreamCardViewModel? card = CardOfPiece(spec.Project, spec.Slug);
        string text = RejectedTell.Text(spec, note);
        TheseusLog.Information("Rejected the {Noun} of {Slug} in {Project}, version {Version}", spec.IsRule ? "rule" : "spec", spec.Slug,
            spec.Project, spec.ContentHash);
        string told;

        if (card is null)
        {
            told = "No card works it, so no session was told.";
        }
        else
        {
            // Never started: only Accept's question, which says so, may start a card (R3).
            told = Tell(card, text)
                ? $"{card.Title} is told with its next turn."
                : $"{card.Title} has no session; it is told when it next starts and asks what it missed.";
        }

        Notice = $"Rejected the {(spec.IsRule ? "rule" : "spec")} of {spec.Slug}, version {spec.ShortVersion}. {told}";

        return told;
    }

    /// <summary>
    /// Why Accept spec… cannot run for a version, or null (1.1e AC 24a): it is accepted already at that version, so its gate
    /// is passed until the spec changes.
    /// </summary>
    private string? WhyNotAcceptSpec(SpecAtGate spec) => _stores.Acceptances.WhyNotAccept(spec);

    /// <summary>
    /// View spec, wherever it appears (view, board, menus): the spec window, not the editor.
    /// </summary>
    private void OpenSpec(SpecAtGate spec)
    {
        if (ShowSpec is { } show)
        {
            show(SpecWindowFor(spec));
        }
    }
}
