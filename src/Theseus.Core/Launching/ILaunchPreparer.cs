using Theseus.Core.Domain;

namespace Theseus.Core.Launching;

/// <summary>Whether a card may be launched once a preparer has done its work.</summary>
/// <param name="Refusal">Why the card is not launched, or null when it may be.</param>
public sealed record LaunchPreparation(string? Refusal)
{
    public static LaunchPreparation Ready { get; } = new((string?)null);

    public bool IsReady => Refusal is null;

    public static LaunchPreparation Refused(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new LaunchPreparation(reason);
    }
}

/// <summary>
/// Work a card needs done before it can be launched, awaited off the UI thread before the launch is
/// composed: <c>registry.Add&lt;ILaunchPreparer&gt;(...)</c>. Preparers run in registration order,
/// and the first refusal stops that card's launch with its reason. Anything slow or failing that a
/// launch depends on belongs here, never in an <see cref="ILaunchContributor"/>, which is
/// synchronous and runs on the UI thread.
/// </summary>
public interface ILaunchPreparer
{
    /// <summary>Names the preparer in the log and in the notice when it throws.</summary>
    string Name { get; }

    Task<LaunchPreparation> PrepareAsync(Workstream workstream, CancellationToken cancellationToken);
}

public static class LaunchPreparers
{
    /// <summary>Runs every preparer for one card, in order, stopping at the first refusal.</summary>
    /// <returns>The refusal, or null when the card may be launched.</returns>
    public static async Task<string?> PrepareAsync(
        IReadOnlyList<ILaunchPreparer> preparers, Workstream workstream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preparers);
        ArgumentNullException.ThrowIfNull(workstream);

        foreach (ILaunchPreparer preparer in preparers)
        {
            LaunchPreparation preparation = await preparer.PrepareAsync(workstream, cancellationToken).ConfigureAwait(false);

            if (!preparation.IsReady)
            {
                return preparation.Refusal;
            }
        }

        return null;
    }
}
