using System.Runtime.InteropServices;
using Theseus.Core.Mailbox;
using Theseus.Core.Sessions;

namespace Theseus.App.Services;

/// <summary>
/// Wakes an idle session with the content-free marker, then gives the keyboard back to whatever
/// window had it. Typing has to raise the terminal; nobody asked for the terminal.
/// </summary>
internal static class IdleNudge
{
    public static NudgeOutcome Wake(LiveSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        nint before = GetForegroundWindow();
        NudgeOutcome outcome = TabNudge.Nudge(session.Pid, session.Name, IdleWakePolicy.Marker);

        if (before != 0 && before != GetForegroundWindow())
        {
            SetForegroundWindow(before);
        }

        return outcome;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);
}
