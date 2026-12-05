using System.Windows;
using System.Windows.Controls;
using Theseus.App;
using Theseus.Model.Projects;

namespace Theseus.Tests.Windows;

/// <summary>
/// Convert to project… shows what the card's row will say about its code, read from its worktrees, and asks for it when
/// none was found; New project on its own does not ask.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ConvertToProjectRowTests
{
    [Test]
    public void ACardWithWorktrees_HasItsReposAndBranchFilledIn_AndTheDetailsCarryThem()
    {
        NewProjectWindow dialog = new("mfa", "Mandatory 2FA", new CardRowGuess("host/Team/IdentityServer", "user/mandatory-mfa"));
        Window window = DialogHost.Open(dialog);

        try
        {
            Assert.That(Named<StackPanel>(window, "CardRow").Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(dialog.Details.RowRepos, Is.EqualTo("host/Team/IdentityServer"));
            Assert.That(dialog.Details.RowBranch, Is.EqualTo("user/mandatory-mfa"));
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void ACardWithNoWorktrees_LeavesReposEmpty_AndSaysWhy()
    {
        NewProjectWindow dialog = new("mfa", "Mandatory 2FA", new CardRowGuess(string.Empty, null));
        Window window = DialogHost.Open(dialog);

        try
        {
            Assert.That(Named<TextBox>(window, "RowReposBox").Text, Is.Empty);
            Assert.That(Named<TextBlock>(window, "RowReposHint").Text, Does.StartWith("No repo was found from the card's worktrees"));
            Assert.That(dialog.Details.RowRepos, Is.Empty, "an empty Repos makes the row read-only");
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void NewProjectOnItsOwn_DoesNotAskForARow()
    {
        NewProjectWindow dialog = new();
        Window window = DialogHost.Open(dialog);

        try
        {
            Assert.That(Named<StackPanel>(window, "CardRow").Visibility, Is.EqualTo(Visibility.Collapsed));
            Assert.That(dialog.Details.RowRepos, Is.Null);
            Assert.That(dialog.Details.RowBranch, Is.Null);
        }
        finally
        {
            window.Close();
        }
    }

    private static T Named<T>(Window window, string name) => (T)window.FindName(name);
}
