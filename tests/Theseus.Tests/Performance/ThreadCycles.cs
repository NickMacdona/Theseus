using System.Runtime.InteropServices;

namespace Theseus.Tests.Performance;

/// <summary>
/// The CPU cycles the calling thread has run. Unlike the wall clock, it does not count the time the thread waited while
/// other processes ran, which on a machine shared by many sessions moved a measure by half from one run to the next.
/// </summary>
internal sealed class ThreadCycles
{
    /// <summary>The cycles the current thread has run so far.</summary>
    public long Now()
    {
        QueryThreadCycleTime(GetCurrentThread(), out ulong cycles);

        return (long)cycles;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();
}
