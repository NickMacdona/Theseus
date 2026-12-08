using System.Diagnostics;

namespace Theseus.Core.Abstractions;

/// <summary>
/// Starts a child process that shares the caller's console. No stream is redirected: redirection
/// would replace the child's console with a pipe and Claude Code would lose its interactive terminal.
/// </summary>
public sealed class ProcessLauncher : IProcessLauncher
{
    /// <inheritdoc />
    public IProcessHandle Start(ProcessStartRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var startInfo = new ProcessStartInfo
        {
            FileName = request.ExecutablePath,
            WorkingDirectory = request.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = request.NoWindow,
        };

        foreach (var argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (KeyValuePair<string, string> variable in request.Environment)
        {
            startInfo.Environment[variable.Key] = variable.Value;
        }

        var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start '{request.ExecutablePath}'.");

        return new ProcessHandle(process);
    }
}
