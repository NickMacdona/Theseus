using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Theseus.Core.Sessions;

namespace Theseus.Tests.StandIn;

/// <summary>
/// A temporary Claude home, data folder and working folder, and the stand-in session run inside
/// them. Everything is torn down on dispose, process tree included, whether or not the test passed.
/// </summary>
internal sealed partial class StandInSession : IDisposable
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(25);

    private readonly StringBuilder _standardOutput = new();
    private readonly StringBuilder _standardError = new();
    private readonly Lock _outputGate = new();
    private Process? _process;

    private StandInSession(string root)
    {
        Root = root;
        ClaudeHome = Path.Combine(root, "claude-home");
        DataDirectory = Path.Combine(root, "data");
        WorkingDirectory = Path.Combine(root, "work", "sample-repo");
        Directory.CreateDirectory(ClaudeHome);
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(WorkingDirectory);
    }

    public static string Executable => Path.Combine(BuildPath("StandInDirectory"), "claude.exe");

    /// <summary>The shipped hook as built, or the copy a test has put somewhere else for the length of that test.</summary>
    public static string HookExecutable => HookExecutableOverride ?? BuildPath("HookExecutable");

    public static string? HookExecutableOverride { get; set; }

    public string Root { get; }

    public string ClaudeHome { get; }

    public string DataDirectory { get; }

    public string WorkingDirectory { get; }

    public string? ScenarioPath { get; private set; }

    public Dictionary<string, string> Environment { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int? ProcessId => _process is { } process ? process.Id : AdoptedProcessId;

    public int? AdoptedProcessId { get; private set; }

    public string SessionsDirectory => Path.Combine(ClaudeHome, "sessions");

    public string ProjectDirectory => Path.Combine(ClaudeHome, "projects", ProjectFolderName(WorkingDirectory));

    public string StandardOutput
    {
        get
        {
            lock (_outputGate)
            {
                return _standardOutput.ToString();
            }
        }
    }

    public string StandardError
    {
        get
        {
            lock (_outputGate)
            {
                return _standardError.ToString();
            }
        }
    }

    public static StandInSession Create() =>
        new(Path.Combine(Path.GetTempPath(), $"theseus-standin-{Guid.NewGuid():N}"));

    /// <summary>Every character that is not an ASCII letter or digit becomes a dash.</summary>
    public static string ProjectFolderName(string workingDirectory) => NotAlphanumeric().Replace(workingDirectory, "-");

    public string TranscriptPath(string sessionId) => Path.Combine(ProjectDirectory, sessionId + ".jsonl");

    public string ReceivedPath(string sessionId) => Path.Combine(ClaudeHome, "standin", sessionId + ".received.jsonl");

    public string HooksPath(string sessionId) => Path.Combine(ClaudeHome, "standin", sessionId + ".hooks.jsonl");

    public string InputPath(string sessionId) => Path.Combine(ClaudeHome, "standin", sessionId + ".input.jsonl");

    public void WriteScenario(string json)
    {
        ScenarioPath = Path.Combine(Root, "scenario.json");
        File.WriteAllText(ScenarioPath, json);
    }

    /// <summary>The variables the stand-in needs, for a launcher that only passes on its own environment.</summary>
    public IReadOnlyDictionary<string, string?> ProcessVariables()
    {
        Dictionary<string, string?> variables = new(StringComparer.OrdinalIgnoreCase)
        {
            ["THESEUS_CLAUDE_HOME"] = ClaudeHome,
            ["THESEUS_DATA"] = DataDirectory,
            ["THESEUS_STANDIN_SCENARIO"] = ScenarioPath,
        };

        foreach (KeyValuePair<string, string> variable in Environment)
        {
            variables[variable.Key] = variable.Value;
        }

        return variables;
    }

    public Process Start(params string[] arguments) => Start(arguments, withHome: true);

    public Process Start(IEnumerable<string> arguments, bool withHome)
    {
        ProcessStartInfo start = new(Executable)
        {
            WorkingDirectory = WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (KeyValuePair<string, string?> variable in ProcessVariables())
        {
            start.Environment.Remove(variable.Key);
            if (variable.Value is not null && (withHome || variable.Key != "THESEUS_CLAUDE_HOME"))
            {
                start.Environment[variable.Key] = variable.Value;
            }
        }

        Process process = new() { StartInfo = start };
        process.OutputDataReceived += (_, line) => Append(_standardOutput, line.Data);
        process.ErrorDataReceived += (_, line) => Append(_standardError, line.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.StandardInput.Close();
        _process = process;

        return process;
    }

    /// <summary>Runs the stand-in to completion and returns its exit code.</summary>
    public async Task<int> RunAsync(params string[] arguments)
    {
        Start(arguments);

        return await WaitForExitAsync();
    }

    /// <summary>Takes charge of a stand-in started elsewhere, so it is killed on dispose.</summary>
    public void Adopt(int processId) => AdoptedProcessId = processId;

    public async Task<int> WaitForExitAsync(TimeSpan? timeout = null)
    {
        Process process = _process ?? throw new InvalidOperationException("No stand-in was started by this helper.");
        using CancellationTokenSource cancel = new(timeout ?? DefaultTimeout);
        try
        {
            await process.WaitForExitAsync(cancel.Token);
        }
        catch (OperationCanceledException)
        {
            Assert.Fail($"The stand-in did not exit within {timeout ?? DefaultTimeout}.{Diagnostics()}");
        }

        return process.ExitCode;
    }

    /// <summary>Lines sent before the session starts are read once it first waits for input.</summary>
    public void Send(string sessionId, JsonObject line)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(InputPath(sessionId))!);
        File.AppendAllText(InputPath(sessionId), line.ToJsonString() + "\n");
    }

    public void SendPrompt(string sessionId, string text) => Send(sessionId, new JsonObject { ["kind"] = "prompt", ["text"] = text });

    public void SendExit(string sessionId) => Send(sessionId, new JsonObject { ["kind"] = "exit" });

    public void SendInterrupt(string sessionId) => Send(sessionId, new JsonObject { ["kind"] = "interrupt" });

    public void SendRelease(string sessionId) => Send(sessionId, new JsonObject { ["kind"] = "release" });

    public IReadOnlyList<JsonObject> Received(string sessionId) => ReadJsonLines(ReceivedPath(sessionId));

    public IReadOnlyList<JsonObject> HookRuns(string sessionId) => ReadJsonLines(HooksPath(sessionId));

    /// <summary>Every hook run of every session started under this home.</summary>
    public IReadOnlyList<JsonObject> AllHookRuns() =>
    [
        .. Directory.Exists(Path.Combine(ClaudeHome, "standin"))
            ? Directory.GetFiles(Path.Combine(ClaudeHome, "standin"), "*.hooks.jsonl").Order(StringComparer.Ordinal).SelectMany(ReadJsonLines)
            : [],
    ];

    public IReadOnlyList<JsonObject> TranscriptLines(string sessionId) => ReadJsonLines(TranscriptPath(sessionId));

    public SessionRegistrySnapshot ReadRegistry() =>
        new SessionRegistryReader(SessionsDirectory, new ProcessProbe()).Read();

    public Task<JsonObject> WaitForReceivedAsync(string sessionId, string description, Func<JsonObject, bool> match, TimeSpan? timeout = null) =>
        WaitForAsync(description, () => Received(sessionId).FirstOrDefault(match), timeout);

    public Task<JsonObject> WaitForHookAsync(string sessionId, string description, Func<JsonObject, bool> match, TimeSpan? timeout = null) =>
        WaitForAsync(description, () => HookRuns(sessionId).FirstOrDefault(match), timeout);

    public Task<LiveSession> WaitForStatusAsync(string sessionId, string status, TimeSpan? timeout = null) =>
        WaitForAsync($"session {sessionId} to be live with status '{status}'",
            () => ReadRegistry().WithSessionId(sessionId).FirstOrDefault(live => live.Status == status), timeout);

    public async Task<T> WaitForAsync<T>(string description, Func<T?> probe, TimeSpan? timeout = null)
        where T : class
    {
        Stopwatch clock = Stopwatch.StartNew();
        TimeSpan limit = timeout ?? DefaultTimeout;

        while (true)
        {
            if (probe() is { } found)
            {
                return found;
            }

            if (_process is { HasExited: true } exited)
            {
                await exited.WaitForExitAsync();
                if (probe() is { } last)
                {
                    return last;
                }

                Assert.Fail($"The stand-in exited with {exited.ExitCode} while waiting for {description}.{Diagnostics()}");
            }

            if (clock.Elapsed > limit)
            {
                Assert.Fail($"Timed out after {limit} waiting for {description}.{Diagnostics()}");
            }

            await Task.Delay(PollInterval);
        }
    }

    public string Diagnostics()
    {
        StringBuilder text = new();
        text.Append($"{System.Environment.NewLine}stderr: {StandardError}");
        string standIn = Path.Combine(ClaudeHome, "standin");
        if (Directory.Exists(standIn))
        {
            foreach (string file in Directory.EnumerateFiles(standIn))
            {
                text.Append($"{System.Environment.NewLine}--- {Path.GetFileName(file)}{System.Environment.NewLine}{ReadShared(file)}");
            }
        }

        return text.ToString();
    }

    public void Dispose()
    {
        if (_process is { } process)
        {
            Kill(process);
            process.Dispose();
        }

        if (AdoptedProcessId is { } adopted)
        {
            try
            {
                using Process found = Process.GetProcessById(adopted);
                Kill(found);
            }
            catch (ArgumentException)
            {
            }
        }

        for (int attempt = 1; Directory.Exists(Root); attempt++)
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception exception) when ((exception is IOException or UnauthorizedAccessException) && attempt < 40)
            {
                Thread.Sleep(50);
            }
        }
    }

    private static void Kill(Process process)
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

    private void Append(StringBuilder builder, string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (_outputGate)
        {
            builder.AppendLine(line);
        }
    }

    public static IReadOnlyList<JsonObject> ReadJsonLines(string path)
    {
        string text = ReadShared(path);
        int complete = text.LastIndexOf('\n') + 1;

        return [.. text[..complete]
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => JsonNode.Parse(line.TrimStart('﻿')))
            .OfType<JsonObject>()];
    }

    private static string ReadShared(string path)
    {
        if (!File.Exists(path))
        {
            return string.Empty;
        }

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using StreamReader reader = new(stream, Encoding.UTF8);

                return reader.ReadToEnd();
            }
            catch (IOException) when (attempt < 20)
            {
                Thread.Sleep(10);
            }
        }
    }

    private static string BuildPath(string key)
    {
        string? value = typeof(StandInSession).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == key)?.Value;

        if (string.IsNullOrEmpty(value))
        {
            throw new InvalidOperationException($"The test assembly carries no '{key}' metadata; check Theseus.Tests.csproj.");
        }

        return Path.GetFullPath(value);
    }

    [GeneratedRegex("[^a-zA-Z0-9]")]
    private static partial Regex NotAlphanumeric();
}
