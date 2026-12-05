using System.Collections.Concurrent;

namespace Theseus.Model.Projects;

/// <summary>
/// Every step's check records, one instance per folder, so the reviewer's and the tester's halves of a pass, recorded on
/// the server's threads at the same moment, are taken one at a time.
/// </summary>
public sealed class StepCheckRecordBook
{
    private readonly ConcurrentDictionary<string, StepCheckRecords> _byFolder = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The records in a step's folder.</summary>
    public StepCheckRecords Of(string folder) => _byFolder.GetOrAdd(folder, each => new StepCheckRecords(each));
}
