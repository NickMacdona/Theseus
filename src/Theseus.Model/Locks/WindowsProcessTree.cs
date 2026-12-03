using System.Runtime.Versioning;
using Theseus.Model.Sessions;

namespace Theseus.Model.Locks;

/// <inheritdoc />
[SupportedOSPlatform("windows")]
public sealed class WindowsProcessTree : IProcessTree
{
    private readonly IProcessProbe _probe;

    /// <summary>Creates a tree reader that dates each process with the probe.</summary>
    public WindowsProcessTree(IProcessProbe probe) => _probe = probe;

    /// <inheritdoc />
    public IReadOnlyList<HeldProcess> TestHostsUnder(int processId)
    {
        if (!long.TryParse(_probe.GetStartFileTime(processId), out long holderStart))
        {
            return [];
        }

        IReadOnlyList<ProcessSnapshotEntry> snapshot = ProcessSnapshot.Capture();
        ILookup<int, ProcessSnapshotEntry> children = snapshot.ToLookup(entry => entry.ParentProcessId);
        List<HeldProcess> found = new List<HeldProcess>();
        HashSet<int> visited = new HashSet<int> { processId };
        Stack<int> pending = new Stack<int>([processId]);

        while (pending.Count > 0)
        {
            foreach (ProcessSnapshotEntry? child in children[pending.Pop()])
            {
                if (!visited.Add(child.ProcessId))
                {
                    continue;
                }

                pending.Push(child.ProcessId);

                if (TestHostRecogniser.IsTestHost(child.Name, ProcessCommandLine.Read(child.ProcessId))
                    && _probe.GetStartFileTime(child.ProcessId) is { } start
                    && long.TryParse(start, out long childStart)
                    && childStart >= holderStart)
                {
                    found.Add(new HeldProcess(child.ProcessId, start, child.Name));
                }
            }
        }

        return found;
    }
}
