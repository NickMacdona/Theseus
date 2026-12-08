namespace Theseus.StandIn;

internal static class Program
{
    public const string Version = "0.0.0-standin";

    public const string VersionLine = Version + " (Theseus stand-in)";

    private const string Usage = """
        Usage: claude [options] [prompt]

        Theseus stand-in: behaves on disk and on the wire like a Claude Code session, driven by a
        scenario file. See the README beside the project for the formats.

        Options:
          --session-id <uuid>            -r, --resume <id>            --fork-session
          -n, --name <name>              --add-dir <dirs...>          --allowedTools <tools...>
          --mcp-config <configs...>      --settings <file-or-json>    --permission-mode <mode>
          --append-system-prompt <text>  --model <name>               -p, --print
          -v, --version                  -h, --help
        """;

    public static int Main(string[] arguments)
    {
        CommandLine command;
        try
        {
            command = CommandLine.Parse(arguments);
        }
        catch (CommandLineException exception)
        {
            Console.Error.WriteLine(exception.Message);

            return 1;
        }

        if (command.Version)
        {
            Console.Out.WriteLine(VersionLine);

            return 0;
        }

        if (command.Help)
        {
            Console.Out.WriteLine(Usage);

            return 0;
        }

        try
        {
            StandInPaths paths = new(StandInPaths.HomeFromEnvironment(), Path.GetFullPath(Environment.CurrentDirectory));
            Scenario scenario = Scenario.FromEnvironment();

            if (command.Print && command.Prompt is null)
            {
                throw new CommandLineException("error: input must be provided as a prompt argument when using --print");
            }

            (string sessionId, string source) = Identify(command, paths);

            return new Session(paths, command, scenario, sessionId, source).Run();
        }
        catch (CommandLineException exception)
        {
            Console.Error.WriteLine(exception.Message);

            return 1;
        }
        catch (ScenarioException exception)
        {
            Console.Error.WriteLine($"stand-in scenario error: {exception.Message}");

            return 3;
        }
    }

    private static (string SessionId, string Source) Identify(CommandLine command, StandInPaths paths)
    {
        if (command.Resume is not { } parent)
        {
            string fresh = command.SessionId ?? Guid.NewGuid().ToString("D");
            RefuseInUse(paths, fresh);

            return (fresh, "startup");
        }

        string parentTranscript = paths.Transcript(parent);
        if (!Guid.TryParseExact(parent, "D", out _) || !File.Exists(parentTranscript))
        {
            throw new CommandLineException($"No conversation found with session ID: {parent}");
        }

        if (!command.ForkSession)
        {
            return (parent, "resume");
        }

        string child = command.SessionId ?? Guid.NewGuid().ToString("D");
        RefuseInUse(paths, child);
        TranscriptWriter.Fork(parentTranscript, paths.Transcript(child), child);

        return (child, "resume");
    }

    private static void RefuseInUse(StandInPaths paths, string sessionId)
    {
        if (File.Exists(paths.Transcript(sessionId)))
        {
            throw new CommandLineException($"Error: Session ID {sessionId} is already in use.");
        }
    }
}
