using System.Windows;
using System.Windows.Navigation;

namespace Theseus.App;

/// <summary>Help, About Theseus: the version, where it is installed and keeps its data, and its links.</summary>
public partial class AboutWindow : Window
{
    /// <summary>Creates the window.</summary>
    public AboutWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => CloseButton.Focus();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnLink(object sender, RequestNavigateEventArgs e)
    {
        Theseus.App.Markdown.MarkdownRenderer.Follow(e.Uri);
        e.Handled = true;
    }
}
