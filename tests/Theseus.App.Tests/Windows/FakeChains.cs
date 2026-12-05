using System.Collections.ObjectModel;
using Theseus.App.ViewModels;

namespace Theseus.Tests.Windows;

/// <summary>The Chains panel's members as MainWindow binds them: open or closed, its toggle, its tabs, and the tree's rows.</summary>
internal sealed class FakeChains
{
    /// <summary>Whether the panel is open.</summary>
    public bool IsOpen { get; set; }

    /// <summary>Opens or closes the panel.</summary>
    public RecordingCommand ToggleCommand { get; } = new();

    /// <summary>The tree's top rows; none unless a test adds them.</summary>
    public ObservableCollection<ChainNodeViewModel> Roots { get; } = [];

    /// <summary>The chains tab's header.</summary>
    public string ChainsTabText => $"Chains ({Roots.Count})";

    /// <summary>Whether the chains tab shows.</summary>
    public bool IsChainsTabShown { get; set; } = true;

    /// <summary>Whether the Waiting for you tab shows.</summary>
    public bool IsWaitingTabShown => !IsChainsTabShown;

    /// <summary>What waits for the owner.</summary>
    public WaitingForYouViewModel WaitingForYou { get; } = new();

    /// <summary>Shows the chains.</summary>
    public RecordingCommand ShowChainsTabCommand { get; } = new();

    /// <summary>Shows what waits for the owner.</summary>
    public RecordingCommand ShowWaitingTabCommand { get; } = new();
}
