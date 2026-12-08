namespace Theseus.App.ViewModels;

/// <summary>A report as the Report window shows it.</summary>
/// <param name="LinkId">The link it was filed on.</param>
/// <param name="CardTitle">The name of the card that wrote it, the window's title.</param>
/// <param name="Document">The report's full path.</param>
/// <param name="Gate">
/// Who decides it: why it cannot be decided here, such as "Accepted on 3 Dec" or "Theseus accepts it once its review and
/// tests converge", or null when the user decides it in this window.
/// </param>
/// <param name="Checks">Each step's review and tests, one line each, shown above an objective's finished report.</param>
public sealed record ReportToRead(string LinkId, string CardTitle, string Document, string? Gate, IReadOnlyList<string> Checks)
{
    /// <summary>Whether accepting it ticks the criteria its <c>Delivers:</c> line names: an objective's finished report.</summary>
    public bool TicksCriteria { get; init; }

    /// <summary>Whether Accept and Send back are offered.</summary>
    public bool IsDecidedHere => Gate is null;
}
