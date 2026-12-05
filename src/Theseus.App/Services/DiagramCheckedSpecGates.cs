using System.IO;
using Theseus.Model.Markdown;
using Theseus.Model.Mcp;

namespace Theseus.App.Services;

/// <summary>
/// gates() with the spec's diagrams checked: the gate's state names any diagram in the spec that does not draw. The user
/// can still accept the spec; the session hears what to fix.
/// </summary>
public sealed class DiagramCheckedSpecGates : ISpecGates
{
    private readonly ISpecGates _inner;
    private readonly Func<string, string?> _specTextOf;
    private readonly DiagramCheck _check;

    /// <summary>Creates the gates over the board's own.</summary>
    /// <param name="inner">The board's gates.</param>
    /// <param name="specTextOf">The text of the spec at the calling card's gate, or null when it has none.</param>
    /// <param name="check">What finds the diagrams that do not draw.</param>
    public DiagramCheckedSpecGates(ISpecGates inner, Func<string, string?> specTextOf, DiagramCheck check)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _specTextOf = specTextOf ?? throw new ArgumentNullException(nameof(specTextOf));
        _check = check ?? throw new ArgumentNullException(nameof(check));
    }

    /// <inheritdoc />
    public string Gates(string callerKey)
    {
        string gates = _inner.Gates(callerKey);

        if (_specTextOf(callerKey) is not { } spec)
        {
            return gates;
        }

        try
        {
            IReadOnlyList<DiagramFault> faults = _check.FaultsInAsync(spec, CancellationToken.None).GetAwaiter().GetResult();

            return faults.Count == 0
                ? gates
                : $"{gates}{Environment.NewLine}In the spec: {string.Join(" ", faults.Select(fault => fault.Sentence))} The user can still accept it.";
        }
        catch (Exception notChecked) when (notChecked is DiagramDrawingUnavailableException or IOException or UnauthorizedAccessException)
        {
            return $"{gates}{Environment.NewLine}The spec's diagrams were not checked: {notChecked.Message}";
        }
    }

    /// <inheritdoc />
    public string? ReportAcceptance(string callerKey, string slug, string version, string ownerWords) =>
        _inner.ReportAcceptance(callerKey, slug, version, ownerWords);
}
