namespace Theseus.StandIn;

internal sealed class CommandLineException(string message) : Exception(message);

internal sealed class CommandLine
{
    private static readonly HashSet<string> PermissionModes =
        new(StringComparer.Ordinal) { "default", "acceptEdits", "plan", "bypassPermissions", "dontAsk", "auto" };

    public string? SessionId { get; private set; }

    public string? Resume { get; private set; }

    public bool ForkSession { get; private set; }

    public string? Name { get; private set; }

    public string? Prompt { get; private set; }

    public List<string> AddDirectories { get; } = [];

    public List<string> AllowedTools { get; } = [];

    public List<string> McpConfigs { get; } = [];

    public string? Settings { get; private set; }

    public string PermissionMode { get; private set; } = "default";

    public string? AppendSystemPrompt { get; private set; }

    public string? Model { get; private set; }

    public bool Print { get; private set; }

    public bool Version { get; private set; }

    public bool Help { get; private set; }

    public static CommandLine Parse(IReadOnlyList<string> arguments)
    {
        CommandLine line = new();
        int index = 0;

        while (index < arguments.Count)
        {
            string argument = arguments[index++];

            if (argument == "--")
            {
                while (index < arguments.Count)
                {
                    line.SetPrompt(arguments[index++]);
                }

                break;
            }

            if (argument.Length < 2 || argument[0] != '-')
            {
                line.SetPrompt(argument);
                continue;
            }

            string flag = argument;
            string? inline = null;
            int equals = argument.IndexOf('=');
            if (argument.StartsWith("--", StringComparison.Ordinal) && equals > 0)
            {
                flag = argument[..equals];
                inline = argument[(equals + 1)..];
            }

            string Single()
            {
                if (inline is not null)
                {
                    return inline;
                }

                if (index >= arguments.Count)
                {
                    throw new CommandLineException($"error: option '{flag}' argument missing");
                }

                return arguments[index++];
            }

            List<string> Variadic()
            {
                List<string> values = [];
                if (inline is not null)
                {
                    values.Add(inline);
                }

                while (index < arguments.Count && !arguments[index].StartsWith('-'))
                {
                    values.Add(arguments[index++]);
                }

                if (values.Count == 0)
                {
                    throw new CommandLineException($"error: option '{flag}' argument missing");
                }

                return values;
            }

            switch (flag)
            {
                case "--session-id":
                    line.SessionId = Single();
                    break;
                case "--resume":
                case "-r":
                    if (inline is null && (index >= arguments.Count || arguments[index].StartsWith('-')))
                    {
                        throw new CommandLineException("error: the stand-in needs a session id after --resume; the interactive picker is not emulated");
                    }

                    line.Resume = Single();
                    break;
                case "--fork-session":
                    line.ForkSession = true;
                    break;
                case "--name":
                case "-n":
                    line.Name = Single();
                    break;
                case "--add-dir":
                    line.AddDirectories.AddRange(Variadic());
                    break;
                case "--allowedTools":
                case "--allowed-tools":
                    line.AllowedTools.AddRange(Variadic());
                    break;
                case "--mcp-config":
                    line.McpConfigs.AddRange(Variadic());
                    break;
                case "--settings":
                    line.Settings = Single();
                    break;
                case "--permission-mode":
                    line.PermissionMode = Single();
                    if (!PermissionModes.Contains(line.PermissionMode))
                    {
                        throw new CommandLineException(
                            $"error: option '--permission-mode <mode>' argument '{line.PermissionMode}' is invalid. Allowed choices are {string.Join(", ", PermissionModes)}.");
                    }

                    break;
                case "--append-system-prompt":
                    line.AppendSystemPrompt = Single();
                    break;
                case "--model":
                    line.Model = Single();
                    break;
                case "--print":
                case "-p":
                    line.Print = true;
                    break;
                case "--version":
                case "-v":
                    line.Version = true;
                    break;
                case "--help":
                case "-h":
                    line.Help = true;
                    break;
                default:
                    throw new CommandLineException($"error: unknown option '{flag}'");
            }
        }

        line.Validate();

        return line;
    }

    private void SetPrompt(string value)
    {
        if (Prompt is not null)
        {
            throw new CommandLineException($"error: too many arguments. Expected 1 argument but got a second: '{value}'");
        }

        Prompt = value;
    }

    private void Validate()
    {
        if (SessionId is not null && !Guid.TryParseExact(SessionId, "D", out _))
        {
            throw new CommandLineException($"error: invalid session id '{SessionId}'; it must be a UUID");
        }

        if (SessionId is not null && Resume is not null && !ForkSession)
        {
            throw new CommandLineException("error: --session-id can only be used with --resume if --fork-session is also specified");
        }

        if (ForkSession && Resume is null)
        {
            throw new CommandLineException("error: --fork-session can only be used with --resume");
        }
    }
}
