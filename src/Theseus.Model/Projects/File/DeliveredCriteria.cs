using System.Text.RegularExpressions;

namespace Theseus.Model.Projects;

/// <summary>
/// The criteria a report says it delivered, from its <c>Delivers:</c> line, each named by its objective and its place:
/// <c>Delivers: 4.1.1, 4.1.3</c> is criteria 1 and 3 of objective 4.1. A report with no such line delivers nothing.
/// </summary>
public sealed partial class DeliveredCriteria
{
    /// <summary>Reads a report's text.</summary>
    public DeliveredCriteria(string report)
    {
        ArgumentNullException.ThrowIfNull(report);

        string? line = report.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Select(each => each.Trim().Replace("**", string.Empty, StringComparison.Ordinal))
            .FirstOrDefault(each => each.StartsWith("Delivers:", StringComparison.OrdinalIgnoreCase));

        Criteria = line is null
            ? []
            : [.. Named().Matches(line["Delivers:".Length..]).Select(match => new DeliveredCriterion(
                $"{match.Groups[1].Value}.{match.Groups[2].Value}",
                int.Parse(match.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture))).Distinct()];
    }

    /// <summary>Each criterion named, in the order written, once.</summary>
    public IReadOnlyList<DeliveredCriterion> Criteria { get; }

    [GeneratedRegex(@"(?<![\d.])(\d+)\.(\d+)\.(\d+)(?![\d.])")]
    private static partial Regex Named();
}
