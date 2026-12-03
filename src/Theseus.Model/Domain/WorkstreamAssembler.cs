using System.Globalization;

namespace Theseus.Model.Domain;

/// <summary>Joins what the sessions write to what the board remembers, one card at a time through <see cref="CardDocument"/>.</summary>
public static class WorkstreamAssembler
{
    /// <summary>Builds the board from the plans on disk and whatever sidecars exist for them.</summary>
    public static IReadOnlyList<Workstream> Assemble(
        IReadOnlyDictionary<string, SessionPlan> plans,
        IReadOnlyList<WorkstreamSidecar> sidecars)
    {
        ArgumentNullException.ThrowIfNull(plans);
        ArgumentNullException.ThrowIfNull(sidecars);

        Dictionary<string, WorkstreamSidecar> byKey = sidecars.ToDictionary(sidecar => sidecar.Key, StringComparer.OrdinalIgnoreCase);
        CardDocument documents = new CardDocument();

        return plans
            .Select(entry => documents.Read(entry.Key, entry.Value, byKey.GetValueOrDefault(entry.Key)))
            .OrderBy(workstream => workstream.BoardOrder)
            .ThenBy(workstream => workstream.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Reads a plan's <c>writtenAt</c>, which the writing session formats without an offset.</summary>
    public static DateTimeOffset ParseWrittenAt(string? writtenAt)
    {
        if (DateTime.TryParse(writtenAt, CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces, out DateTime parsed))
        {
            return new DateTimeOffset(DateTime.SpecifyKind(parsed, DateTimeKind.Local));
        }

        return DateTimeOffset.MinValue;
    }
}
