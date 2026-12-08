using System.Windows;
using System.Windows.Controls;

namespace Theseus.App.Views;

public partial class SessionsPanel : UserControl
{
    public SessionsPanel() => InitializeComponent();

    private void OnAdoptClicked(object sender, RoutedEventArgs e) => MenuButton.OpenBelow(sender);
}
