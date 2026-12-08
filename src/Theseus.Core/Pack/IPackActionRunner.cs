namespace Theseus.Core.Pack;

/// <summary>
/// Runs a pack action: the payload goes to stdin, one JSON object
/// <c>{"ok": bool, "message": string, "url": string|null}</c> is expected on stdout. A caller
/// cancellation kills the process tree and throws <see cref="OperationCanceledException"/>.
/// </summary>
public interface IPackActionRunner
{
    Task<PackActionResult> RunAsync(PackAction action, string jsonPayload, CancellationToken cancellationToken);
}

/// <summary>Exactly one of the ways an action can end; none is folded into another.</summary>
public abstract record PackActionResult
{
    private PackActionResult()
    {
    }

    public sealed record Ok(string Message, string? Url) : PackActionResult;

    public sealed record NotOk(string Message, string? Url) : PackActionResult;

    /// <summary>Exited 0 but stdout was not the expected JSON object.</summary>
    public sealed record UnexpectedOutput(string Reason, string StandardOutput, string StandardError) : PackActionResult;

    public sealed record NonZeroExit(int ExitCode, string StandardOutput, string StandardError) : PackActionResult;

    /// <summary>Ran past its timeout; the process tree was killed.</summary>
    public sealed record TimedOut(TimeSpan Timeout, string StandardOutput, string StandardError) : PackActionResult;

    public sealed record CouldNotStart(string Reason) : PackActionResult;
}
