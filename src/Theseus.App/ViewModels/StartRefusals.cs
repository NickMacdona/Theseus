using Theseus.Model.Domain;
using Theseus.ViewModels.Primitives;

namespace Theseus.App.ViewModels;

/// <summary>
/// Starts that were refused, kept on Waiting for you with why until the card starts or the owner dismisses the row.
/// </summary>
/// <param name="show">Puts the rows on Waiting for you.</param>
/// <param name="projectFileOf">The project.md a project's rows are corrected in, or null when it cannot be read.</param>
/// <param name="openFile">Opens a file.</param>
/// <param name="startAgain">Starts a card again by its key.</param>
/// <param name="showCard">Selects a card on the board by its key.</param>
public sealed class StartRefusals(
    Action<IReadOnlyList<WaitingStartRefusalRow>> show,
    Func<string, string?> projectFileOf,
    Action<string> openFile,
    Action<string> startAgain,
    Action<string> showCard)
{
    private readonly Dictionary<string, (string Title, string Reason, string? Project)> _refused = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Records that <paramref name="workstream"/> did not start, and why.</summary>
    public void Refused(Workstream workstream, string reason)
    {
        ArgumentNullException.ThrowIfNull(workstream);

        _refused[workstream.Key] = (workstream.Title, reason, workstream.Project);
        Show();
    }

    /// <summary>Takes a card's row away, once it starts or is dismissed.</summary>
    public void Forget(string key)
    {
        if (_refused.Remove(key))
        {
            Show();
        }
    }

    private void Show() => show([.. _refused.Select(entry => Row(entry.Key, entry.Value.Title, entry.Value.Reason, entry.Value.Project))]);

    private WaitingStartRefusalRow Row(string key, string title, string reason, string? project) =>
        new(key, title, reason, new Command(_ => Forget(key)))
        {
            OpenProjectFile = project is not null && projectFileOf(project) is { } file ? new Command(_ => openFile(file)) : null,
            StartAgain = new Command(_ => startAgain(key)),
            Show = new Command(_ => showCard(key)),
        };
}
