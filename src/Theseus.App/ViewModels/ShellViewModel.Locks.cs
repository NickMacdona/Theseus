namespace Theseus.App.ViewModels;

public sealed partial class ShellViewModel
{
    /// <summary>The machine's locks, for the strip under the command bar and the status bar.</summary>
    public LocksViewModel? Locks { get; set; }
}
