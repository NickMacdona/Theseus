namespace Theseus.Core.Abstractions;

/// <summary>Everything needed to start a child process that inherits the caller's console.</summary>
/// <param name="ExecutablePath">The executable to start.</param>
/// <param name="Arguments">
/// The argument vector, passed through <c>ProcessStartInfo.ArgumentList</c> so the runtime owns quoting.
/// </param>
/// <param name="WorkingDirectory">The directory the child starts in.</param>
public sealed record ProcessStartRequest(
    string ExecutablePath,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory)
{
    /// <summary>Variables set on the child in addition to the ones it inherits.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>());
}
