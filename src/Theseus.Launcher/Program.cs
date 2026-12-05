using Theseus.Model.Abstractions;
using Theseus.Model.Launching;

namespace Theseus.Launcher;

internal sealed class Program
{
    private static int Main(string[] args)
    {
        LauncherOptions? options = LauncherOptions.Parse(args);
        if (options is null)
        {
            Console.Error.WriteLine("Usage: Theseus.Launcher --pipe <name> --ticket <id>");
            return 2;
        }

        using LauncherPipeClient client = LauncherPipeClient.Connect(options.PipeName, TimeSpan.FromSeconds(30));

        LaunchSpec? spec = client.Redeem(options.Ticket, Environment.ProcessId);
        if (spec is null)
        {
            Hold("Theseus could not supply a launch specification for this tab.");
            return 3;
        }

        ClaudeProcessRunner runner = new ClaudeProcessRunner(new ProcessLauncher(), new SessionIdFactory(), new SystemClock());
        ClaudeRunResult result = runner.Run(spec, client);

        foreach (string line in ExitBanner.Build(result))
        {
            Console.WriteLine(line);
        }

        if (result.HoldTab)
        {
            WaitForEnter();
        }

        return result.ExitCode;
    }

    private static void Hold(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine($"This tab is held open for {LauncherHold.Limit.TotalMinutes:F0} minutes so this can be read. Press Enter to close it now.");
        WaitForEnter();
    }

    // A held tab nobody reads must not keep its launcher running for ever.
    private static void WaitForEnter() => Task.Run(Console.ReadLine).Wait(LauncherHold.Limit);
}
