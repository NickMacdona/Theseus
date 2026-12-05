using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Theseus.App.ViewModels;

namespace Theseus.App.Views;

/// <summary>
/// Sets a TextBlock's text with its objective numbers and W-codes as links into the project view (I42). The view model is
/// the enclosing ProjectView's, found when the TextBlock loads, so templates for rounds and waits need nothing extra.
/// </summary>
public static class LinkedText
{
    /// <summary>The text to show, with links.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(LinkedText), new PropertyMetadata(null, (target, _) => Render(target as TextBlock)));

    /// <summary>Gets the text.</summary>
    public static string? GetText(DependencyObject target) => (string?)target.GetValue(TextProperty);

    /// <summary>Sets the text.</summary>
    public static void SetText(DependencyObject target, string? value) => target.SetValue(TextProperty, value);

    private static void Render(TextBlock? block)
    {
        if (block is null)
        {
            return;
        }

        block.Loaded -= OnLoaded;
        block.Loaded += OnLoaded;
        block.DataContextChanged -= OnDataContextChanged;
        block.DataContextChanged += OnDataContextChanged;
        Fill(block);
    }

    private static void OnLoaded(object sender, RoutedEventArgs e) => Fill((TextBlock)sender);

    // The view keeps one ProjectView and swaps its view model on every rebuild; a link built for the old one would act on
    // a view no longer shown, so links resolve their target again when followed.
    private static void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) => Fill((TextBlock)sender);

    private static void Fill(TextBlock block)
    {
        string? text = GetText(block);
        ProjectViewModel? view = ViewOf(block);
        block.Inlines.Clear();

        if (view is null)
        {
            block.Text = text ?? string.Empty;
            return;
        }

        // A session's question links only to cards of the asking card's project, so its row brings its own rule.
        WaitItemViewModel? question = block.DataContext is WaitItemViewModel { Links: not null } asked ? asked : null;

        foreach (LinkedSpan span in LinkedSpans.Of(text, question?.Links ?? new Func<string, (Action Follow, string ToolTip)?>(view.LinkTarget), question?.LinkTokens))
        {
            if (span.Follow is not null)
            {
                Hyperlink link = new Hyperlink(new Run(span.Text)) { ToolTip = span.ToolTip, Cursor = System.Windows.Input.Cursors.Hand };
                string token = span.Text;
                link.Click += (_, _) => (question?.Links is { } links ? links(token) : ViewOf(block)?.LinkTarget(token))?.Follow();
                // The name is what is on the screen; where the link goes is explanation (baseline W50, E15).
                System.Windows.Automation.AutomationProperties.SetName(link, span.Text);
                System.Windows.Automation.AutomationProperties.SetHelpText(link, span.ToolTip);
                block.Inlines.Add(link);
            }
            else
            {
                block.Inlines.Add(new Run(span.Text));
            }
        }
    }

    private static ProjectViewModel? ViewOf(DependencyObject element)
    {
        for (DependencyObject? at = element; at is not null; at = VisualTreeHelper.GetParent(at) ?? LogicalTreeHelper.GetParent(at))
        {
            if (at is ProjectView { DataContext: ProjectViewModel view })
            {
                return view;
            }
        }

        return null;
    }
}
