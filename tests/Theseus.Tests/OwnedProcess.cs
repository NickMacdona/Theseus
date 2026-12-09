using System.Diagnostics;
using Theseus.Core.Resources;

namespace Theseus.Tests;

/// <summary>
/// A process a test started, held by its handle. A process id outlives its process: Windows hands
/// it to the next process started anywhere on the machine, so killing or awaiting an id looked up
/// later reaches whatever holds it now, another test run's git or shell, and kills that one's
/// whole tree with exit code -1. An open handle keeps the id from being handed on.
/// </summary>
internal static class OwnedProcess
{
    /// <summary>Opens the process while its id is still the one the test was given; null if it has already gone.</summary>
    public static Process? Open(int processId)
    {
        try
        {
            return Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// For an id learned only after the fact: the process with it if this test host started it at or
    /// after <paramref name="sinceUtc"/>, otherwise null, because anything else with the id is not ours.
    /// </summary>
    public static Process? OpenChild(int processId, DateTime sinceUtc)
    {
        if (Open(processId) is not { } process)
        {
            return null;
        }

        bool ours;

        try
        {
            ours = process.StartTime.ToUniversalTime() >= sinceUtc
                   && SystemProcessTable.Capture().Processes.Any(
                       entry => entry.ProcessId == processId && entry.ParentProcessId == Environment.ProcessId);
        }
        catch (InvalidOperationException)
        {
            ours = false;
        }

        if (ours)
        {
            return process;
        }

        process.Dispose();

        return null;
    }

    /// <summary>Kills the process and everything it started, if it is still running, and waits for it.</summary>
    public static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(10_000);
            }
        }
        catch (InvalidOperationException)
        {
        }
    }
}
