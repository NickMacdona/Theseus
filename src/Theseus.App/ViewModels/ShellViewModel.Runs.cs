using Theseus.Model.Domain;

namespace Theseus.App.ViewModels;

public sealed partial class ShellViewModel
{
    /// <summary>
    /// The run log as this refresh read it: runs.jsonl grows without bound, so a refresh reads it once and shares it
    /// (PR 3 review, item 3). Read afresh only before the first refresh has.
    /// </summary>
    private IReadOnlyList<SessionRun> RefreshRuns() => _refreshRuns ??= _runs.Read();
}
