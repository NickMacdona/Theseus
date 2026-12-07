using System.Windows;
using System.Windows.Controls;
using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.App;

/// <summary>
/// New project (1.1c AC 6), and Convert to project… with its name and title filled in from the card (AC 7). Create
/// stays off until the name has a slug's shape. The name follows the title until it is changed by hand, and follows it
/// again once it is cleared.
/// </summary>
public partial class NewProjectWindow : Window
{
    private bool _nameFollowsTitle = true;
    private bool _primaryFollowsName = true;

    private readonly bool _asksForTheCardsRow;

    /// <summary>Creates the window, optionally filled in, and for a card made into a project, with what its row says about its code.</summary>
    public NewProjectWindow(string name = "", string title = "", CardRowGuess? row = null)
    {
        InitializeComponent();
        TitleBox.Text = title;
        NameBox.Text = name.Length == 0 ? ProjectMembership.SlugFrom(title) : name;
        PrimaryBox.Text = Suggested();
        _asksForTheCardsRow = row is not null;
        if (row is not null)
        {
            ShowTheCardsRow(row);
        }

        Loaded += (_, _) =>
        {
            TitleBox.Focus();
            TitleBox.SelectAll();
        };
    }

    /// <summary>What was given, once Create was pressed.</summary>
    public NewProjectDetails Details =>
        new(NameBox.Text.Trim(), TitleBox.Text.Trim(), ObjectiveBox.Text.Trim(), PrimaryBox.Text.Trim())
        {
            GrantBranchRules = GrantBox.IsChecked == true,
            RowRepos = _asksForTheCardsRow ? RowReposBox.Text.Trim() : null,
            RowBranch = _asksForTheCardsRow ? RowBranchBox.Text.Trim() : null,
        };

    private void ShowTheCardsRow(CardRowGuess row)
    {
        CardRow.Visibility = Visibility.Visible;
        RowReposBox.Text = row.Repos;
        RowBranchBox.Text = row.Branch ?? string.Empty;
        RowReposHint.Text = row.FoundNone
            ? "No repo was found from the card's worktrees, so none is filled in. Name each repo it changes, as host/owner/repo, "
              + "separated by commas. Left empty, its row is read-only and its start makes no worktree."
            : "Read from the card's worktrees: each repo as its place in the clones folder. Change it if you like.";
        RowReposHint.SetResourceReference(TextBlock.ForegroundProperty, row.FoundNone ? "CautionTextBrush" : "TextFillColorSecondaryBrush");
        RowBranchHint.Text = row.Branch is null
            ? "Left empty, it is named as the project's other workstream branches are."
            : "The branch the card's worktrees are on now. Left empty, it is named as the project's other workstream branches are.";
    }

    private string Suggested() => NewProjectDefaults.SuggestedPrimary(Environment.UserName, NameBox.Text);

    private void OnPrimaryChanged(object sender, TextChangedEventArgs e)
    {
        string primary = PrimaryBox.Text.Trim();
        _primaryFollowsName = primary.Length == 0 || primary == Suggested();
    }

    // A disabled Create says why on hover (W13), and the hint under a name that cannot be used turns critical (A15). An
    // empty name is not yet wrong, so its hint stays as it was.
    private void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        string name = NameBox.Text.Trim();
        _nameFollowsTitle = name.Length == 0 || name == ProjectMembership.SlugFrom(TitleBox.Text);
        if (_primaryFollowsName && PrimaryBox is not null)
        {
            PrimaryBox.Text = Suggested();
        }
        CreateButton.IsEnabled = ProjectMembership.IsSlug(name);
        CreateButton.ToolTip = CreateButton.IsEnabled ? null
            : name.Length == 0 ? "Give the project a title or a name first."
            : "Use only lower-case letters, digits and hyphens in the name.";
        NameHint.SetResourceReference(TextBlock.ForegroundProperty,
            CreateButton.IsEnabled || name.Length == 0 ? "TextFillColorSecondaryBrush" : "CriticalTextBrush");
    }

    private void OnTitleChanged(object sender, TextChangedEventArgs e)
    {
        if (_nameFollowsTitle)
        {
            NameBox.Text = ProjectMembership.SlugFrom(TitleBox.Text);
        }
    }

    private void OnCreate(object sender, RoutedEventArgs e) => DialogResult = true;
}
