using System.Diagnostics;

namespace Theseus.Model.Abstractions;

/// <summary>
/// Starts a child process that shares the caller's console. No stream is redirected: redirection
/// would replace the child's console with a pipe and Claude Code would lose its interactive terminal.
/// </summary>
public sealed class ProcessLauncher : IProcessRunner
{
    /// <inheritdoc />
    public IProcessHandle Start(ProcessStartRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = request.ExecutablePath,
            WorkingDirectory = request.WorkingDirectory,
            UseShellExecute = false,
        };

        foreach (string argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach ((string? name, string? value) in request.Environment)
        {
            startInfo.Environment[name] = value;
        }

        Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start '{request.ExecutablePath}'.");

        return new ProcessHandle(process);
    }
}
