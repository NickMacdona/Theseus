using System.Collections;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Theseus.StandIn;

internal sealed class SessionExit(int code, string reason, bool leaveRegistry = false) : Exception($"exit {code}")
{
    public int Code { get; } = code;

    public string Reason { get; } = reason;

    public bool LeaveRegistry { get; } = leaveRegistry;
}

internal sealed class TurnInterrupted : Exception;

internal abstract record TurnAction;

internal sealed record ToolAction(ScenarioTool Tool) : TurnAction;

internal sealed record ServerAction(string? Server, string Name, JsonObject Arguments) : TurnAction;

internal sealed record SubAgentAction(ScenarioStep Step) : TurnAction;

internal sealed record ToolOutcome(string Result, bool IsError, JsonNode Response);

internal sealed class Session
{
    private const string Effort = "default";

    private readonly StandInPaths _paths;
    private readonly CommandLine _command;
    private readonly Scenario _scenario;
    private readonly string _sessionId;
    private readonly string _source;
    private readonly string _model;
    private readonly TranscriptWriter _transcript;
    private readonly Registry _registry;
    private readonly Recorder _recorder;
    private readonly HookRunner _hooks;
    private readonly ControlInput _control;
    private readonly ToolServerClient _toolServer;
    private readonly Queue<string> _prompts = new();
    private int _releases;
    private string _promptId = Guid.NewGuid().ToString("D");
    private string _lastAssistantMessage = string.Empty;

    public Session(StandInPaths paths, CommandLine command, Scenario scenario, string sessionId, string source)
    {
        _paths = paths;
        _command = command;
        _scenario = scenario;
        _sessionId = sessionId;
        _source = source;
        _model = command.Model ?? "standin-model";
        _transcript = new TranscriptWriter(paths.Transcript(sessionId), sessionId, paths.WorkingDirectory, _model);
        _registry = new Registry(paths, sessionId, command.Name, command.Print);
        _recorder = new Recorder(paths.Received(sessionId), paths.Hooks(sessionId));
        _hooks = new HookRunner(HookRunner.Load(paths.UserSettingsFile, command.Settings), paths.WorkingDirectory, scenario.HookTimeoutMs, _recorder);
        _control = new ControlInput(paths.Input(sessionId));
        _toolServer = new ToolServerClient(command.McpConfigs);
    }

    public int Run()
    {
        bool leaveRegistry = false;
        _registry.Write();
        try
        {
            RecordLaunch();
            Deliver("SessionStart", _hooks.Run("SessionStart", Payload("SessionStart", new JsonObject { ["source"] = _source }), _source), _transcript);

            if (_command.Prompt is not null)
            {
                _prompts.Enqueue(_command.Prompt);
            }

            foreach (ScenarioStep step in _scenario.Steps)
            {
                Execute(step);
            }

            while (true)
            {
                if (_command.Print)
                {
                    throw new SessionExit(0, "other");
                }

                RunTurn([new ToolAction(DefaultTool())], null, null);
            }
        }
        catch (SessionExit exit)
        {
            leaveRegistry = exit.LeaveRegistry;
            _hooks.Run("SessionEnd", Payload("SessionEnd", new JsonObject { ["reason"] = exit.Reason }), exit.Reason);
            if (_command.Print)
            {
                Console.Out.WriteLine(_lastAssistantMessage);
            }

            return exit.Code;
        }
        catch (ScenarioException exception)
        {
            Console.Error.WriteLine($"stand-in scenario error: {exception.Message}");

            return 3;
        }
        finally
        {
            if (!leaveRegistry)
            {
                _registry.Remove();
            }
        }
    }

    private void Execute(ScenarioStep step)
    {
        switch (step.Type)
        {
            case "turn":
                List<TurnAction> tools = step.Tools is null
                    ? [new ToolAction(DefaultTool())]
                    : [.. step.Tools.Select(tool => (TurnAction)new ToolAction(tool))];
                RunTurn(tools, step.Text, step.AfterStopBlock);
                break;
            case "call-tool-server":
                RunTurn([new ServerAction(step.Server, step.Name!, step.Arguments ?? [])], step.Text, step.AfterStopBlock);
                break;
            case "sub-agent":
                RunTurn([new SubAgentAction(step)], step.Text, step.AfterStopBlock);
                break;
            case "wait-idle":
                WaitForInput("idle");
                break;
            case "wait-user":
                WaitForInput("waiting");
                break;
            case "compact":
                Compact(step.Trigger ?? "manual");
                break;
            case "exit":
                throw new SessionExit(step.Code, "other", step.LeaveRegistry);
        }
    }

    private ScenarioTool DefaultTool() => new()
    {
        Name = "Read",
        Input = new JsonObject { ["file_path"] = Path.Combine(_paths.WorkingDirectory, "README.md") },
        Result = "(stand-in file contents)",
    };

    private void RecordLaunch()
    {
        List<KeyValuePair<string, string>> variables = [];
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string name && name.StartsWith("THESEUS_", StringComparison.OrdinalIgnoreCase))
            {
                variables.Add(new KeyValuePair<string, string>(name, entry.Value as string ?? string.Empty));
            }
        }

        _recorder.Received("launch", new JsonObject
        {
            ["sessionId"] = _sessionId,
            ["source"] = _source,
            ["cwd"] = _paths.WorkingDirectory,
            ["name"] = _command.Name,
            ["model"] = _model,
            ["permissionMode"] = _command.PermissionMode,
            ["print"] = _command.Print,
            ["resume"] = _command.Resume,
            ["forkSession"] = _command.ForkSession,
            ["addDirectories"] = new JsonArray([.. _command.AddDirectories.Select(value => (JsonNode)value)]),
            ["allowedTools"] = new JsonArray([.. _command.AllowedTools.Select(value => (JsonNode)value)]),
            ["mcpServers"] = new JsonArray([.. _toolServer.HttpServers.Select(value => (JsonNode)value)]),
            ["appendSystemPrompt"] = _command.AppendSystemPrompt,
        });

        foreach (KeyValuePair<string, string> variable in variables.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            _recorder.Received("environment", new JsonObject { ["name"] = variable.Key, ["value"] = variable.Value });
        }
    }

    private void RunTurn(IReadOnlyList<TurnAction> actions, string? text, IReadOnlyList<ScenarioTool>? afterStopBlock)
    {
        if (_prompts.Count == 0)
        {
            WaitForInput("idle");
        }

        string prompt = _prompts.Dequeue();
        _registry.SetStatus("busy");
        Stopwatch clock = Stopwatch.StartNew();
        int before = _transcript.Written;
        _promptId = Guid.NewGuid().ToString("D");

        IReadOnlyList<HookOutcome> submitted = _hooks.Run("UserPromptSubmit", Payload("UserPromptSubmit", new JsonObject
        {
            ["permission_mode"] = _command.PermissionMode,
            ["prompt"] = prompt,
            ["prompt_id"] = _promptId,
        }), null);

        _recorder.Received("prompt", new JsonObject { ["text"] = prompt });
        _transcript.UserPrompt(prompt, _promptId);
        Deliver("UserPromptSubmit", submitted, _transcript);

        try
        {
            foreach (TurnAction action in actions)
            {
                Perform(action, _transcript, null);
            }

            Finish(text ?? "Done.", afterStopBlock ?? []);
            _transcript.TurnDuration(clock.ElapsedMilliseconds, _transcript.Written - before);
        }
        catch (TurnInterrupted)
        {
            _transcript.UserMeta("[Request interrupted by user]");
            _recorder.Received("interrupt", []);
        }

        _registry.SetStatus("idle");
    }

    private void Finish(string text, IReadOnlyList<ScenarioTool> afterStopBlock)
    {
        Say(text);
        bool active = false;

        for (int blocks = 0; ; blocks++)
        {
            IReadOnlyList<HookOutcome> outcomes = _hooks.Run("Stop", Payload("Stop", StopFields(active)), null);
            if (BlockText(outcomes) is not { } block || blocks >= _scenario.MaxStopBlocks)
            {
                return;
            }

            active = true;
            _recorder.Received("stop-block", new JsonObject { ["text"] = block });
            _transcript.UserMeta("Stop hook feedback:\n" + block);

            foreach (ScenarioTool tool in blocks == 0 ? afterStopBlock : [])
            {
                Perform(new ToolAction(tool), _transcript, null);
            }

            Say("Done.");
        }
    }

    private void Say(string text)
    {
        _transcript.AssistantText(text);
        _lastAssistantMessage = text;
    }

    private JsonObject StopFields(bool active) => new()
    {
        ["background_tasks"] = new JsonArray(),
        ["effort"] = Effort,
        ["last_assistant_message"] = _lastAssistantMessage,
        ["permission_mode"] = _command.PermissionMode,
        ["prompt_id"] = _promptId,
        ["session_crons"] = new JsonArray(),
        ["stop_hook_active"] = active,
    };

    private void Perform(TurnAction action, TranscriptWriter writer, (string Id, string Type)? agent)
    {
        (string name, JsonObject input) = action switch
        {
            ToolAction tool => (tool.Tool.Name, tool.Tool.Input ?? []),
            ServerAction server => ($"mcp__{_toolServer.Resolve(server.Server)}__{server.Name}", server.Arguments),
            SubAgentAction sub => ("Task", new JsonObject
            {
                ["description"] = sub.Step.Description ?? "Stand-in sub-agent",
                ["prompt"] = sub.Step.Text ?? sub.Step.Description ?? "Stand-in sub-agent",
                ["subagent_type"] = sub.Step.AgentType,
            }),
            _ => throw new UnreachableException(),
        };

        string toolUseId = "toolu_standin_" + Jsonl.NewHex(24);
        writer.ToolUse(toolUseId, name, input);

        JsonObject toolFields = new()
        {
            ["effort"] = Effort,
            ["permission_mode"] = _command.PermissionMode,
            ["prompt_id"] = _promptId,
            ["tool_input"] = input.DeepClone(),
            ["tool_name"] = name,
            ["tool_use_id"] = toolUseId,
        };

        if (agent is { } owner)
        {
            toolFields["agent_id"] = owner.Id;
            toolFields["agent_type"] = owner.Type;
        }

        IReadOnlyList<HookOutcome> pre = _hooks.Run("PreToolUse", Payload("PreToolUse", toolFields.DeepClone().AsObject()), name);
        Deliver("PreToolUse", pre, writer);

        if (DenyReason(pre) is { } reason)
        {
            _recorder.Received("tool-denied", new JsonObject { ["tool"] = name, ["toolUseId"] = toolUseId, ["reason"] = reason });
            writer.ToolResult(toolUseId, reason, isError: true);

            return;
        }

        Stopwatch clock = Stopwatch.StartNew();
        ToolOutcome outcome = action switch
        {
            ToolAction tool => RunTool(tool.Tool),
            ServerAction server => CallServer(server),
            SubAgentAction sub => RunSubAgent(sub.Step, toolUseId),
            _ => throw new UnreachableException(),
        };

        writer.ToolResult(toolUseId, outcome.Result, outcome.IsError);

        toolFields["duration_ms"] = clock.ElapsedMilliseconds;
        toolFields["tool_response"] = outcome.Response;
        Deliver("PostToolUse", _hooks.Run("PostToolUse", Payload("PostToolUse", toolFields), name), writer);
    }

    private ToolOutcome RunTool(ScenarioTool tool)
    {
        Pause(tool.DurationMs ?? _scenario.ToolMs, tool.HoldUntilRelease);
        string result = tool.Result ?? $"{tool.Name} finished.";

        return new ToolOutcome(result, tool.IsError, new JsonObject { ["content"] = result });
    }

    private ToolOutcome CallServer(ServerAction action)
    {
        string server = _toolServer.Resolve(action.Server);
        ToolServerReply reply = _toolServer.Call(server, action.Name, action.Arguments, TimeSpan.FromMilliseconds(_scenario.HookTimeoutMs));

        if (reply.Error is { } error)
        {
            _recorder.Received("tool-server-error", new JsonObject { ["server"] = server, ["tool"] = action.Name, ["error"] = error });

            return new ToolOutcome(error, true, new JsonObject { ["error"] = error });
        }

        _recorder.Received("tool-server-result", new JsonObject { ["server"] = server, ["tool"] = action.Name, ["result"] = reply.Result?.DeepClone() });
        string text = reply.Result?.ToJsonString(Jsonl.Compact) ?? "null";
        bool isError = reply.Result?["isError"] is JsonValue flag && flag.TryGetValue(out bool value) && value;

        return new ToolOutcome(text, isError, reply.Result?.DeepClone() ?? new JsonObject());
    }

    private ToolOutcome RunSubAgent(ScenarioStep step, string toolUseId)
    {
        string agentId = Jsonl.NewHex(17);
        string agentType = step.AgentType!;
        string directory = _paths.SubAgentsDirectory(_sessionId);
        string transcriptPath = Path.Combine(directory, $"agent-{agentId}.jsonl");
        string metaPath = Path.Combine(directory, $"agent-{agentId}.meta.json");
        string description = step.Description ?? "Stand-in sub-agent";

        JsonObject meta = new()
        {
            ["agentType"] = agentType,
            ["description"] = description,
            ["toolUseId"] = toolUseId,
            ["isBuiltIn"] = false,
            ["spawnDepth"] = 1,
        };
        Jsonl.WriteAtomically(metaPath, meta.ToJsonString(Jsonl.Compact));

        TranscriptWriter writer = new(transcriptPath, _sessionId, _paths.WorkingDirectory, _model, agentId);
        writer.UserPrompt(step.Text ?? description, _promptId);

        List<ScenarioTool> tools = [.. step.Tools ?? []];
        if (step.WritesFiles)
        {
            string file = Path.Combine(_paths.WorkingDirectory, $"standin-{agentId}.txt");
            tools.Add(new ScenarioTool
            {
                Name = "Write",
                Input = new JsonObject { ["file_path"] = file, ["content"] = "stand-in output" },
                Result = $"File created successfully at: {file}",
            });
        }

        foreach (ScenarioTool tool in tools)
        {
            Perform(new ToolAction(tool), writer, (agentId, agentType));
        }

        const string Summary = "Sub-agent done.";
        writer.AssistantText(Summary);

        JsonObject stopFields = StopFields(active: false);
        stopFields["agent_id"] = agentId;
        stopFields["agent_type"] = agentType;
        stopFields["agent_transcript_path"] = transcriptPath;
        stopFields["last_assistant_message"] = Summary;

        if (BlockText(_hooks.Run("SubagentStop", Payload("SubagentStop", stopFields), agentType)) is { } block)
        {
            _recorder.Received("subagent-stop-block", new JsonObject { ["agentId"] = agentId, ["text"] = block });
        }

        meta["finished"] = true;
        Jsonl.WriteAtomically(metaPath, meta.ToJsonString(Jsonl.Compact));
        _recorder.Received("sub-agent", new JsonObject { ["agentId"] = agentId, ["agentType"] = agentType, ["transcript"] = transcriptPath });

        return new ToolOutcome(Summary, false, new JsonObject { ["content"] = Summary, ["agentId"] = agentId });
    }

    private void Compact(string trigger)
    {
        _transcript.Compact(trigger, 150_000, 9_000, "Summary of the conversation so far.");
        _recorder.Received("compact", new JsonObject { ["trigger"] = trigger });
        Deliver("SessionStart", _hooks.Run("SessionStart", Payload("SessionStart", new JsonObject { ["source"] = "compact" }), "compact"), _transcript);
    }

    private void Pause(int durationMs, bool hold)
    {
        Stopwatch clock = Stopwatch.StartNew();
        while (true)
        {
            if (_control.Next() is { } line)
            {
                switch (line.Kind)
                {
                    case ControlKind.Prompt:
                        _prompts.Enqueue(line.Text!);
                        break;
                    case ControlKind.Exit:
                        throw new SessionExit(0, "prompt_input_exit");
                    case ControlKind.Interrupt:
                        throw new TurnInterrupted();
                    case ControlKind.Release:
                        _releases++;
                        break;
                }

                continue;
            }

            long remaining = durationMs - clock.ElapsedMilliseconds;
            if (remaining <= 0 && (!hold || _releases > 0))
            {
                if (hold)
                {
                    _releases--;
                }

                return;
            }

            Thread.Sleep((int)Math.Clamp(remaining, 1, _scenario.PollMs));
        }
    }

    private void WaitForInput(string status)
    {
        if (_prompts.Count > 0)
        {
            return;
        }

        if (_command.Print)
        {
            throw new SessionExit(0, "other");
        }

        _registry.SetStatus(status);
        while (true)
        {
            switch (_control.Next())
            {
                case { Kind: ControlKind.Prompt } line:
                    _prompts.Enqueue(line.Text!);
                    _registry.SetStatus("idle");

                    return;
                case { Kind: ControlKind.Exit }:
                    throw new SessionExit(0, "prompt_input_exit");
                case { Kind: ControlKind.Release }:
                    _releases++;
                    break;
                case { Kind: ControlKind.Interrupt }:
                    break;
                case null:
                    Thread.Sleep(_scenario.PollMs);
                    break;
            }
        }
    }

    private void Deliver(string hookEvent, IReadOnlyList<HookOutcome> outcomes, TranscriptWriter writer)
    {
        foreach (HookOutcome outcome in outcomes)
        {
            if (outcome.ExitCode != 0 || ContextOf(hookEvent, outcome.StandardOutput) is not { } context)
            {
                continue;
            }

            _recorder.Received("hook-context", new JsonObject { ["event"] = hookEvent, ["text"] = context });
            writer.HookContext(hookEvent, context);
        }
    }

    private static string? ContextOf(string hookEvent, string standardOutput)
    {
        string trimmed = standardOutput.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (ParseObject(trimmed) is { } reply)
        {
            return reply["hookSpecificOutput"]?["additionalContext"] is JsonValue value && value.TryGetValue(out string? text)
                ? text
                : null;
        }

        return hookEvent is "SessionStart" or "UserPromptSubmit" ? trimmed : null;
    }

    private static string? DenyReason(IReadOnlyList<HookOutcome> outcomes)
    {
        foreach (HookOutcome outcome in outcomes)
        {
            if (outcome.ExitCode == 2)
            {
                return Blank(outcome.StandardError) ?? "Blocked by a PreToolUse hook.";
            }

            if (outcome.ExitCode == 0 && ParseObject(outcome.StandardOutput.Trim()) is { } reply)
            {
                if (StringAt(reply["hookSpecificOutput"]?["permissionDecision"]) == "deny")
                {
                    return StringAt(reply["hookSpecificOutput"]?["permissionDecisionReason"]) ?? "Denied by a PreToolUse hook.";
                }

                if (StringAt(reply["decision"]) == "block")
                {
                    return StringAt(reply["reason"]) ?? "Blocked by a PreToolUse hook.";
                }
            }
        }

        return null;
    }

    private static string? BlockText(IReadOnlyList<HookOutcome> outcomes)
    {
        foreach (HookOutcome outcome in outcomes)
        {
            if (outcome.ExitCode == 2)
            {
                return Blank(outcome.StandardError) ?? "Blocked by a Stop hook.";
            }

            if (outcome.ExitCode == 0
                && ParseObject(outcome.StandardOutput.Trim()) is { } reply
                && StringAt(reply["decision"]) == "block")
            {
                return StringAt(reply["reason"]) ?? "Blocked by a Stop hook.";
            }
        }

        return null;
    }

    private static string? Blank(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string? StringAt(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static JsonObject? ParseObject(string text)
    {
        if (!text.StartsWith('{'))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private JsonObject Payload(string hookEvent, JsonObject fields)
    {
        JsonObject payload = new()
        {
            ["session_id"] = _sessionId,
            ["transcript_path"] = _transcript.Path,
            ["cwd"] = _paths.WorkingDirectory,
            ["hook_event_name"] = hookEvent,
        };

        foreach (KeyValuePair<string, JsonNode?> field in fields)
        {
            payload[field.Key] = field.Value?.DeepClone();
        }

        return payload;
    }
}
