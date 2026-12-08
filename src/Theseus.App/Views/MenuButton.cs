using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Theseus.App.Views;

internal static class MenuButton
{
    /// <summary>
    /// Drops a button's context menu under it on a left click. A context menu is normally the
    /// right-click gesture; on these buttons it is the whole point of the button.
    /// </summary>
    public static void OpenBelow(object sender)
    {
        if (sender is not Button { ContextMenu: { } menu } button)
        {
            return;
        }

        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
