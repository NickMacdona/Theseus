using Theseus.Core.Pack;

namespace Theseus.Core.Launching;

/// <summary>Starts every session through the pack's launcher, when the pack declares one.</summary>
public sealed class PackLauncherContributor : ILaunchContributor
{
    private readonly PackLauncher _launcher;

    public PackLauncherContributor(PackLauncher launcher)
    {
        ArgumentNullException.ThrowIfNull(launcher);

        _launcher = launcher;
    }

    public void Contribute(LaunchDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        draft.Wrapper = new LaunchWrapper(_launcher.Command, _launcher.Arguments);
    }
}
