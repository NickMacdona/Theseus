using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Theseus.StandIn;

internal sealed record HookCommand(string Event, string? Matcher, string Command, int? TimeoutSeconds);

/// <param name="Shell">What ran the command: <c>cmd</c>, <c>sh</c> or <c>bash</c>.</param>
internal sealed record HookOutcome(string Command, int ExitCode, string StandardOutput, string StandardError, bool TimedOut, string Shell);

internal sealed class HookRunner
{
    /// <summary>
    /// Which shell runs hook commands on Windows. Unset or <c>cmd</c> is <c>cmd.exe</c>; anything else
    /// is the full path of a bash executable, which is how the real Claude Code runs hooks where it
    /// finds one.
    /// </summary>
    public const string ShellVariable = "THESEUS_STANDIN_HOOK_SHELL";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly List<HookCommand> _commands;
    private readonly string _workingDirectory;
    private readonly int _defaultTimeoutMs;
    private readonly Recorder _recorder;
    private readonly string? _bash;

    public HookRunner(IEnumerable<HookCommand> commands, string workingDirectory, int defaultTimeoutMs, Recorder recorder)
    {
        _bash = Bash(Environment.GetEnvironmentVariable(ShellVariable));
        _commands = [.. commands];
        _workingDirectory = workingDirectory;
        _defaultTimeoutMs = defaultTimeoutMs;
        _recorder = recorder;
    }

    /// <summary>User-level hooks and per-launch hooks both run, as Claude Code merges the two.</summary>
    public static List<HookCommand> Load(string userSettingsFile, string? settingsArgument)
    {
        List<HookCommand> commands = [];

        if (File.Exists(userSettingsFile))
        {
            commands.AddRange(Parse(File.ReadAllText(userSettingsFile), userSettingsFile));
        }

        if (settingsArgument is not null)
        {
            string trimmed = settingsArgument.TrimStart();
            if (trimmed.StartsWith('{'))
            {
                commands.AddRange(Parse(trimmed, "--settings"));
            }
            else if (File.Exists(settingsArgument))
            {
                commands.AddRange(Parse(File.ReadAllText(settingsArgument), settingsArgument));
            }
            else
            {
                throw new CommandLineException($"error: --settings names '{settingsArgument}', which is neither JSON nor an existing file.");
            }
        }

        return commands;
    }

    public IReadOnlyList<HookOutcome> Run(string hookEvent, JsonObject payload, string? matchTarget)
    {
        List<HookOutcome> outcomes = [];
        HashSet<string> seen = new(StringComparer.Ordinal);

        foreach (HookCommand command in _commands)
        {
            if (command.Event != hookEvent || !Matches(command.Matcher, matchTarget) || !seen.Add(command.Command))
            {
                continue;
            }

            HookOutcome outcome = Execute(command, payload);
            _recorder.Hook(hookEvent, payload, outcome);
            outcomes.Add(outcome);
        }

        return outcomes;
    }

    /// <exception cref="CommandLineException">The variable names something that is neither <c>cmd</c> nor an existing file.</exception>
    private static string? Bash(string? shell)
    {
        if (string.IsNullOrWhiteSpace(shell) || string.Equals(shell, "cmd", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return File.Exists(shell)
            ? shell
            : throw new CommandLineException($"error: {ShellVariable} is '{shell}', which is neither 'cmd' nor the full path of a bash executable.");
    }

    private static bool Matches(string? matcher, string? target)
    {
        if (string.IsNullOrEmpty(matcher) || matcher == "*" || target is null)
        {
            return true;
        }

        if (matcher == target)
        {
            return true;
        }

        try
        {
            return Regex.IsMatch(target, $"^(?:{matcher})$");
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private HookOutcome Execute(HookCommand command, JsonObject payload)
    {
        string shell = _bash is not null ? "bash" : OperatingSystem.IsWindows() ? "cmd" : "sh";
        ProcessStartInfo start = shell switch
        {
            "bash" => new ProcessStartInfo(_bash!) { ArgumentList = { "-c", command.Command } },
            "cmd" => new ProcessStartInfo("cmd.exe") { Arguments = $"/d /s /c \"{command.Command}\"" },
            _ => new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", command.Command } },
        };

        start.WorkingDirectory = _workingDirectory;
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.StandardInputEncoding = Utf8;
        start.StandardOutputEncoding = Utf8;
        start.StandardErrorEncoding = Utf8;
        start.Environment["CLAUDE_PROJECT_DIR"] = _workingDirectory;

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("Process.Start returned nothing.");
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return new HookOutcome(command.Command, -1, string.Empty, exception.Message, TimedOut: false, shell);
        }

        using (process)
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();

            try
            {
                process.StandardInput.Write(payload.ToJsonString(Jsonl.Compact));
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // A hook that exits without reading its input closes the pipe first.
            }

            int timeoutMs = command.TimeoutSeconds is { } seconds ? seconds * 1000 : _defaultTimeoutMs;
            if (!process.WaitForExit(timeoutMs))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();

                return new HookOutcome(command.Command, -1, output.Result, error.Result, TimedOut: true, shell);
            }

            process.WaitForExit();

            return new HookOutcome(command.Command, process.ExitCode, output.Result, error.Result, TimedOut: false, shell);
        }
    }

    private static IEnumerable<HookCommand> Parse(string json, string origin)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException exception)
        {
            throw new CommandLineException($"error: the settings in {origin} are not valid JSON: {exception.Message}");
        }

        if (root is not JsonObject settings || settings["hooks"] is not JsonObject hooks)
        {
            yield break;
        }

        foreach (KeyValuePair<string, JsonNode?> hookEvent in hooks)
        {
            if (hookEvent.Value is not JsonArray groups)
            {
                throw new CommandLineException($"error: hooks.{hookEvent.Key} in {origin} must be an array.");
            }

            foreach (JsonNode? group in groups)
            {
                string? matcher = group?["matcher"]?.GetValue<string>();
                if (group?["hooks"] is not JsonArray entries)
                {
                    throw new CommandLineException($"error: a hooks.{hookEvent.Key} entry in {origin} has no hooks array.");
                }

                foreach (JsonNode? entry in entries)
                {
                    if (entry?["type"]?.GetValue<string>() != "command" || entry["command"]?.GetValue<string>() is not { } text)
                    {
                        throw new CommandLineException($"error: a hooks.{hookEvent.Key} entry in {origin} is not a command hook.");
                    }

                    int? timeout = entry["timeout"] is JsonValue value && value.TryGetValue(out int seconds) ? seconds : null;
                    yield return new HookCommand(hookEvent.Key, matcher, text, timeout);
                }
            }
        }
    }
}
