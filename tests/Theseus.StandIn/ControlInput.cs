using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Theseus.StandIn;

internal enum ControlKind
{
    Prompt,
    Exit,
    Interrupt,
    Release,
}

internal sealed record ControlLine(ControlKind Kind, string? Text);

/// <summary>Reads lines a test appends to the input file, standing in for what a person would type.</summary>
internal sealed class ControlInput(string path)
{
    private readonly Queue<ControlLine> _lines = new();
    private long _offset;

    public ControlLine? Next()
    {
        Poll();

        return _lines.Count > 0 ? _lines.Dequeue() : null;
    }

    private void Poll()
    {
        if (!File.Exists(path))
        {
            return;
        }

        byte[] bytes;
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length <= _offset)
            {
                return;
            }

            stream.Seek(_offset, SeekOrigin.Begin);
            bytes = new byte[stream.Length - _offset];
            stream.ReadExactly(bytes);
        }
        catch (IOException)
        {
            return;
        }

        int complete = Array.LastIndexOf(bytes, (byte)'\n') + 1;
        if (complete == 0)
        {
            return;
        }

        _offset += complete;
        foreach (string raw in Encoding.UTF8.GetString(bytes, 0, complete).Split('\n'))
        {
            string line = raw.Trim().TrimStart('﻿');
            if (line.Length > 0)
            {
                _lines.Enqueue(Parse(line));
            }
        }
    }

    private static ControlLine Parse(string line)
    {
        JsonObject? node;
        try
        {
            node = JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException exception)
        {
            throw new ScenarioException($"The input line '{line}' is not JSON: {exception.Message}");
        }

        string? kind = node?["kind"]?.GetValue<string>();

        return kind switch
        {
            "prompt" => new ControlLine(ControlKind.Prompt,
                node!["text"]?.GetValue<string>() ?? throw new ScenarioException($"The prompt line '{line}' has no text.")),
            "exit" => new ControlLine(ControlKind.Exit, null),
            "interrupt" => new ControlLine(ControlKind.Interrupt, null),
            "release" => new ControlLine(ControlKind.Release, null),
            _ => throw new ScenarioException($"The input line '{line}' has an unknown kind. Use prompt, exit, interrupt or release."),
        };
    }
}
