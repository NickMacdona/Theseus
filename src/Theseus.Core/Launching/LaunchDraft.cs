namespace Theseus.Core.Launching;

/// <summary>
/// A launch while it can still be added to. It starts as the launch the board would make on its own;
/// contributors add to it, and <see cref="LaunchComposer"/> turns the result into what is launched.
/// </summary>
public sealed class LaunchDraft
{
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
