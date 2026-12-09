using Theseus.Core.Pack;

namespace Theseus.Core.Launching;

/// <summary>
/// Registers every guard of the pack as a hook of every launch, beside the board's own. A guard runs
/// in the session's working directory, not the pack's: its command and path arguments are already
/// full paths, so it finds its own files from anywhere.
/// </summary>
public sealed class GuardHookContributor : ILaunchContributor
{
    private readonly IReadOnlyList<LaunchHook> _hooks;
    private readonly string? _failure;

    public GuardHookContributor(IReadOnlyList<PackGuard> guards)
    {
        ArgumentNullException.ThrowIfNull(guards);

        List<LaunchHook> hooks = [];
        List<string> failures = [];

        foreach (PackGuard guard in guards)
        {
            try
            {
                hooks.Add(new LaunchHook(guard.Event, guard.Matcher, GuardCommandLine.For(guard)));
            }
            catch (InvalidOperationException exception)
            {
                failures.Add(exception.Message);
            }
        }

        _hooks = hooks;
        _failure = failures.Count == 0 ? null : string.Join(" ", failures);
    }

    public IReadOnlyList<LaunchHook> Hooks => _hooks;

    /// <summary>Why no launch can carry the guards, or null when every guard has a command line.</summary>
    public string? Failure => _failure;

    /// <exception cref="InvalidOperationException">A guard has no usable command line, so no session may start without it.</exception>
    public void Contribute(LaunchDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (_failure is not null)
        {
            throw new InvalidOperationException(_failure);
        }

        foreach (LaunchHook hook in _hooks)
        {
            draft.Hooks.Add(hook);
        }
    }
}
