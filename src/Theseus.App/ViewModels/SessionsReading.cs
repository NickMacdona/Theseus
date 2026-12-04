using Theseus.Model.Sessions;

namespace Theseus.App.ViewModels;

/// <summary>The session registry and each adoptable session's console title, as read off the window's thread.</summary>
/// <param name="Snapshot">The registry.</param>
/// <param name="Titles">Each adoptable session's console title, by process id.</param>
public sealed record SessionsReading(SessionRegistrySnapshot Snapshot, IReadOnlyDictionary<int, string?> Titles);
