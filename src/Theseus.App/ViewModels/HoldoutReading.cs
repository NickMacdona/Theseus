using Theseus.Model.Links;

namespace Theseus.App.ViewModels;

/// <summary>
/// Each project's holdout folder and the work its scenarios name, as read from disk at one refresh: read off the window's
/// thread, then applied to <see cref="HoldoutChecks"/> on it.
/// </summary>
/// <param name="ChosenByProject">The folders chosen per project when it was read.</param>
/// <param name="ByProject">Each project's folder, and whether it holds scenarios.</param>
/// <param name="CheckedWork">The work each project's scenarios name in their Checks lines.</param>
/// <param name="BeingWritten">The folders a scenario-writing card is already writing.</param>
/// <param name="Unread">Projects whose folder could not be read: whether a build is named there is unknown, not "no".</param>
/// <param name="BesideRepo">The <c>&lt;repo&gt;-holdout</c> folder beside each project's home clone, when it has one.</param>
public sealed record HoldoutReading(
    IReadOnlyDictionary<string, string> ChosenByProject,
    IReadOnlyDictionary<string, (HoldoutLocation Location, bool HasScenarios)> ByProject,
    IReadOnlyDictionary<string, IReadOnlySet<string>> CheckedWork,
    IReadOnlySet<string> BeingWritten,
    IReadOnlySet<string> Unread,
    IReadOnlyDictionary<string, string?> BesideRepo)
{
    /// <summary>Nothing read yet.</summary>
    public static HoldoutReading Empty { get; } = new(
        new Dictionary<string, string>(), new Dictionary<string, (HoldoutLocation, bool)>(), new Dictionary<string, IReadOnlySet<string>>(),
        new HashSet<string>(), new HashSet<string>(), new Dictionary<string, string?>());
}
