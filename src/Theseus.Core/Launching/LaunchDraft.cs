using Theseus.Core.Domain;

namespace Theseus.Core.Launching;

/// <summary>
/// A launch while it can still be added to. It starts as the launch the board would make on its own;
/// contributors add to it, and <see cref="LaunchComposer"/> turns the result into what is launched.
/// </summary>
public sealed class LaunchDraft
{
    private readonly Workstream? _workstream;
    private string? _hookExecutablePath;

    /// <param name="workstream">The card being launched, as the board holds it now.</param>
    public LaunchDraft(LaunchSpec spec, Workstream workstream, string launchId)
        : this(spec, (workstream ?? throw new ArgumentNullException(nameof(workstream))).Key, launchId) =>
        _workstream = workstream;

    public LaunchDraft(LaunchSpec spec, string cardKey, string launchId)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(launchId);

        Spec = spec;
        CardKey = cardKey;
        LaunchId = launchId;
        WorkingDirectory = spec.WorkingDirectory;
        ForkFromSessionId = spec.ForkFromSessionId;
        Wrapper = spec.Wrapper;
        AddDirectories = [.. spec.AddDirectories];
        Environment = new Dictionary<string, string>(spec.Environment, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The launch before anything was contributed.</summary>
    public LaunchSpec Spec { get; }

    public string CardKey { get; }

    /// <summary>The card being launched: its lane, prompt, directories and keys, with no need to look it up.</summary>
    /// <exception cref="InvalidOperationException">The draft was made from a card key alone.</exception>
    public Workstream Workstream => _workstream ?? throw new InvalidOperationException(
        $"The launch draft of {CardKey} was made without its workstream. Make it with the constructor that takes one.");

    /// <summary>
    /// The shipped hook executable the board's own registration runs. A contributor that registers a
    /// hook of the board's own uses this path, never one it worked out for itself.
    /// </summary>
    /// <exception cref="InvalidOperationException">Read before the composer has set it.</exception>
    public string HookExecutablePath
    {
        get => _hookExecutablePath ?? throw new InvalidOperationException(
            $"The hook executable of the launch of {CardKey} is known once the launch is being composed, not before.");
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);

            _hookExecutablePath = value;
        }
    }

    public string SessionId => Spec.SessionId;

    public string LaunchId { get; }

    public string WorkingDirectory { get; set; }

    /// <summary>A fork finds its parent only when it starts in the parent's working directory.</summary>
    public string? ForkFromSessionId { get; set; }

    public LaunchWrapper? Wrapper { get; set; }

    public IDictionary<string, string> Environment { get; }

    /// <summary>Hooks registered for this launch, beside the board's own and the user's.</summary>
    public IList<LaunchHook> Hooks { get; } = [];

    public IList<string> AddDirectories { get; }

    /// <summary>Short factual lines appended to what the session is told when it opens.</summary>
    public IList<string> OpeningFacts { get; } = [];
}
