using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Theseus.App.ViewModels;

namespace Theseus.App.Views;

public partial class CardTemplate : ResourceDictionary
{
    public CardTemplate() => InitializeComponent();

    /// <summary>
    /// Opens a card in the drawer, unless the click landed on a control of its own. A disabled
    /// button does not swallow the click, so without this a chip that cannot act silently opens the
    /// drawer instead, which reads as the wrong thing happening rather than as nothing happening.
    /// </summary>
    private void OnCardClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: WorkstreamCardViewModel card } element
            || IsWithinAControl(e.OriginalSource as DependencyObject))
        {
            return;
        }

        (Window.GetWindow(element)?.DataContext as ShellViewModel)?.SelectCardCommand.Execute(card);
    }

    private static bool IsWithinAControl(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is ButtonBase)
            {
                return true;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    /// <summary>
    /// Opens one folded card. Handled here rather than bound to a command because it acts on the card
    /// it sits in and nothing else, and a command would have to be given the card to act on.
    /// </summary>
    private void OnExpandCard(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: WorkstreamCardViewModel card })
        {
            card.IsCollapsed = false;
        }

        // The card is inside a click-to-open-the-drawer surface, so the click stops here.
        e.Handled = true;
    }

    private void OnOverflowClick(object sender, RoutedEventArgs e) => MenuButton.OpenBelow(sender);
}
