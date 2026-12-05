namespace Theseus.Model.Projects;

/// <summary>
/// A workstreams row's What cell, read for its tag: one beginning "Added &lt;yyyy-MM-dd&gt;" was added to the plan late, and
/// one beginning "Rework of &lt;what&gt;" fixes something already built. The words after the first ": " are the title.
/// </summary>
public sealed class WhatCell
{
    private const string AddedPrefix = "Added ";
    private const string ReworkPrefix = "Rework of ";

    /// <summary>Reads a What cell.</summary>
    public WhatCell(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        string trimmed = text.Trim();
        int colon = trimmed.IndexOf(": ", StringComparison.Ordinal);
        string head = colon < 0 ? trimmed : trimmed[..colon];
        string rest = colon < 0 ? string.Empty : trimmed[(colon + 2)..].Trim();

        if (head.StartsWith(AddedPrefix, StringComparison.Ordinal)
            && DateOnly.TryParseExact(head[AddedPrefix.Length..].Trim(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out DateOnly added))
        {
            Tag = new PlanTag($"Added {added:yyyy-MM-dd}", $"Added to the plan on {added:d MMMM yyyy}, after it was first written");
            Title = rest.Length > 0 ? rest : trimmed;

            return;
        }

        if (trimmed.StartsWith(ReworkPrefix, StringComparison.Ordinal))
        {
            Tag = new PlanTag("Rework", $"{head}: a fix to something already built");
            Title = rest.Length > 0 ? rest : trimmed;

            return;
        }

        Title = trimmed;
    }

    /// <summary>Its tag, or null when it has none.</summary>
    public PlanTag? Tag { get; }

    /// <summary>What the work achieves, without the tag's words.</summary>
    public string Title { get; }
}
