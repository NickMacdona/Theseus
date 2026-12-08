using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace Theseus.Core.Pack;

public sealed class PackActionRunner : IPackActionRunner
{
    private static readonly string[] ResultProperties = ["ok", "message", "url"];

    private readonly IReadOnlyDictionary<string, string>? _environment;

    public PackActionRunner(IReadOnlyDictionary<string, string>? environment = null) => _environment = environment;

    public async Task<PackActionResult> RunAsync(PackAction action, string jsonPayload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(jsonPayload);
        cancellationToken.ThrowIfCancellationRequested();

        using Process process = new()
        {
            StartInfo = PackProcessStartInfo.Create(action.Command, action.Arguments, action.PackRoot, _environment),
        };

        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            return new PackActionResult.CouldNotStart($"Could not start '{action.Command}': {exception.Message}");
        }

        Task<string> standardOutput = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        Task<string> standardError = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using CancellationTokenSource timeout = new(action.Timeout);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            await WritePayloadAsync(process, jsonPayload, linked.Token);
            await process.WaitForExitAsync(linked.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            cancellationToken.ThrowIfCancellationRequested();

            return new PackActionResult.TimedOut(action.Timeout, await standardOutput, await standardError);
        }

        string output = await standardOutput;
        string error = await standardError;

        return process.ExitCode != 0
            ? new PackActionResult.NonZeroExit(process.ExitCode, output, error)
            : Interpret(output, error);
    }

    private static async Task WritePayloadAsync(Process process, string jsonPayload, CancellationToken cancellationToken)
    {
        try
        {
            await process.StandardInput.WriteAsync(jsonPayload.AsMemory(), cancellationToken);
            await process.StandardInput.FlushAsync(cancellationToken);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The action exited without reading its payload; its exit code and output say what happened.
        }
    }

    private static PackActionResult Interpret(string output, string error)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(output);
        }
        catch (JsonException exception)
        {
            return new PackActionResult.UnexpectedOutput($"stdout is not a JSON object: {exception.Message}", output, error);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new PackActionResult.UnexpectedOutput("stdout is JSON but not an object.", output, error);
            }

            foreach (JsonProperty property in root.EnumerateObject())
            {
                if (!ResultProperties.Contains(property.Name, StringComparer.Ordinal))
                {
                    return new PackActionResult.UnexpectedOutput($"Unknown property '{property.Name}'.", output, error);
                }
            }

            if (!root.TryGetProperty("ok", out JsonElement ok) || ok.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return new PackActionResult.UnexpectedOutput("'ok' must be true or false.", output, error);
            }

            if (!root.TryGetProperty("message", out JsonElement message) || message.ValueKind != JsonValueKind.String)
            {
                return new PackActionResult.UnexpectedOutput("'message' must be a string.", output, error);
            }

            string? url = null;
            if (root.TryGetProperty("url", out JsonElement urlElement) && urlElement.ValueKind != JsonValueKind.Null)
            {
                if (urlElement.ValueKind != JsonValueKind.String)
                {
                    return new PackActionResult.UnexpectedOutput("'url' must be a string or null.", output, error);
                }

                url = urlElement.GetString();
            }

            string text = message.GetString()!;

            return ok.GetBoolean()
                ? new PackActionResult.Ok(text, url)
                : new PackActionResult.NotOk(text, url);
        }
    }
}
