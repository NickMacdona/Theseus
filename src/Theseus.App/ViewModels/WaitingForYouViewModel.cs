using System.Collections.ObjectModel;

namespace Theseus.App.ViewModels;

/// <summary>
/// The Waiting for you tab of the Chains panel: everything a session waits on the owner for, in one list. Reports to
/// confirm and proposed workstreams are the Chains panel's own lists; this adds the questions sessions have asked and
/// the projects whose items wait for him.
/// </summary>
public sealed class WaitingForYouViewModel : ObservableObject
{
    private int _reports;
    private int _proposals;

    /// <summary>Questions sessions have asked the owner, oldest first.</summary>
    public ObservableCollection<WaitingQuestionRow> Questions { get; } = [];

    /// <summary>Projects with items waiting for the owner.</summary>
    public ObservableCollection<WaitingProjectRow> Projects { get; } = [];

    /// <summary>Cards whose start was refused, each with why and what corrects it.</summary>
    public ObservableCollection<WaitingStartRefusalRow> StartRefusals { get; } = [];

    /// <summary>How many things wait for the owner, all told.</summary>
    public int Count => _reports + _proposals + Questions.Count + Projects.Sum(project => project.Count) + StartRefusals.Count;

    /// <summary>Whether nothing waits.</summary>
    public bool IsEmpty => Count == 0;

    /// <summary>The tab's header: "Waiting for you (3)".</summary>
    public string TabText => $"Waiting for you ({Count})";

    /// <summary>What a question's buttons do; without it, a question shows with no answers.</summary>
    public WaitingQuestionActions? Actions { get; set; }

    /// <summary>Takes the questions open on the cards, and the projects with items waiting, from their tabs.</summary>
    public void Show(IEnumerable<WorkstreamCardViewModel> cards, IEnumerable<ProjectTabViewModel> tabs)
    {
        SetQuestions(cards
            .Where(card => card.Question is { IsOpen: true })
            .Select(card => Actions?.Row(card.Key, card.Title, card.Question!, card.Prompt)
                            ?? new WaitingQuestionRow(card.Key, card.Title, card.Question!.Text, card.Question.AskedUtc, null)));
        SetProjects(tabs
            .Where(tab => !tab.IsAllProjects && tab.HasWaiting)
            .Select(tab => new WaitingProjectRow(tab.Name, tab.Title, tab.WaitingCount, tab.OpenCommand)));
    }

    /// <summary>Takes the cards' open questions, in the order they were asked.</summary>
    public void SetQuestions(IEnumerable<WaitingQuestionRow> questions)
    {
        List<WaitingQuestionRow> next = [.. questions.OrderBy(question => question.AskedUtc)];

        if (next.Select(question => question.Shape).SequenceEqual(Questions.Select(question => question.Shape)))
        {
            return;
        }

        Questions.Clear();

        foreach (WaitingQuestionRow question in next)
        {
            Questions.Add(question);
        }

        RaiseCount();
    }

    /// <summary>Takes the projects with items waiting.</summary>
    public void SetProjects(IEnumerable<WaitingProjectRow> projects)
    {
        List<WaitingProjectRow> next = [.. projects.Where(project => project.Count > 0)];

        if (next.Select(Shape).SequenceEqual(Projects.Select(Shape)))
        {
            return;
        }

        Projects.Clear();

        foreach (WaitingProjectRow project in next)
        {
            Projects.Add(project);
        }

        RaiseCount();
    }

    /// <summary>Takes the cards whose start was refused.</summary>
    public void SetStartRefusals(IEnumerable<WaitingStartRefusalRow> refusals)
    {
        List<WaitingStartRefusalRow> next = [.. refusals];

        if (next.Select(row => (row.Key, row.Reason)).SequenceEqual(StartRefusals.Select(row => (row.Key, row.Reason))))
        {
            return;
        }

        StartRefusals.Clear();

        foreach (WaitingStartRefusalRow row in next)
        {
            StartRefusals.Add(row);
        }

        RaiseCount();
    }

    /// <summary>Takes how many reports and proposals wait, which the Chains panel lists.</summary>
    public void SetCounts(int reports, int proposals)
    {
        if (reports == _reports && proposals == _proposals)
        {
            return;
        }

        _reports = reports;
        _proposals = proposals;
        RaiseCount();
    }

    /// <summary>Raised when the count changes.</summary>
    public event EventHandler? CountChanged;

    private static (string, int) Shape(WaitingProjectRow project) => (project.Name, project.Count);

    private void RaiseCount()
    {
        Raise(nameof(Count));
        Raise(nameof(IsEmpty));
        Raise(nameof(TabText));
        CountChanged?.Invoke(this, EventArgs.Empty);
    }
}
