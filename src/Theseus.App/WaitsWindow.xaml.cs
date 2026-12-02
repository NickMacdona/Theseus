using System.Windows;
using System.Windows.Controls;
using Theseus.App.Controls;
using Theseus.App.ViewModels;

namespace Theseus.App;

/// <summary>The Waits window: each question with its answers on its row, then Later, then what waits on others (1.6b).</summary>
public partial class WaitsWindow : Window
{
    /// <summary>Creates the dialog over its model; the keyboard starts on the first question's first answer.</summary>
    public WaitsWindow(WaitsViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        InitializeComponent();
        DataContext = model;
        Loaded += (_, _) =>
        {
            if (!FirstRow.Focus(Today))
            {
                CloseButton.Focus();
            }
        };
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    // The click is raised before the button's command runs, so the command still runs after the dialog closes, and what it
    // opens comes to the front.
    private void OnAnswer(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Button { Name: "AnswerButton" or "OwnWordsLink" })
        {
            Close();
        }
    }
}
