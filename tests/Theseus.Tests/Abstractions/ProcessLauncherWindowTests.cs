using System.Diagnostics;
using System.Runtime.InteropServices;
using Theseus.Core.Abstractions;

namespace Theseus.Tests.Abstractions;

[TestFixture]
public class ProcessLauncherWindowTests
{
    [Test]
    public void NoWindow_IsOffUnlessAskedForSoARealLaunchSharesItsTerminalsConsole()
    {
        Assert.That(new ProcessStartRequest("claude.exe", [], @"C:\work").NoWindow, Is.False);
    }

    [Test]
    public void Start_WithNoWindow_GivesTheChildNoConsoleWindow()
    {
        using IProcessHandle handle = new ProcessLauncher().Start(
            new ProcessStartRequest("cmd.exe", ["/d", "/c", "ping -n 4 127.0.0.1 >nul"], Path.GetTempPath()) { NoWindow = true });
        using Process? child = OwnedProcess.Open(handle.ProcessId);

        List<string> windows = [];
        Stopwatch watch = Stopwatch.StartNew();

        while (watch.Elapsed < TimeSpan.FromSeconds(1))
        {
            windows.AddRange(VisibleWindowsOf(handle.ProcessId));
            Thread.Sleep(20);
        }

        if (child is not null)
        {
            OwnedProcess.KillTree(child);
        }

        Assert.That(windows, Is.Empty, "a child started for a test must not put a window on the desktop");
    }

    private static List<string> VisibleWindowsOf(int processId)
    {
        List<string> found = [];

        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out uint owner);

            if (owner == processId && IsWindowVisible(window))
            {
                found.Add($"0x{window:X}");
            }

            return true;
        }, 0);

        return found;
    }

    private delegate bool WindowCallback(nint window, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(WindowCallback callback, nint parameter);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);
}
