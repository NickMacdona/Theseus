using System.Windows;

namespace Theseus.App;

/// <summary>The morning standup (1.10). A window of its own, not a dialog, so it can stay open beside the board.</summary>
public partial class StandupWindow : Window
{
    /// <summary>Creates the window.</summary>
    public StandupWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Height = Math.Min(Height, SystemParameters.WorkArea.Height - 80);
        Loaded += (_, _) => CloseButton.Focus();
    }
}
