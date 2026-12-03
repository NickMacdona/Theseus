namespace Theseus.Model.Links;

/// <summary>
/// The one line a card gives its links, in words. Readiness comes first, then the flow, because
/// whether a card can be started is what a glance at the board is for. Exact detail goes in the
/// tooltip. The lifecycle glyph is never touched: link state has its own line.
/// </summary>
public static class LinkLine
{
    private const int NamesShown = 2;

    /// <summary>What a card's link line says.</summary>
    public static LinkLineText For(string key, LinkStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);

        IReadOnlyList<Link> links = status.For(key);

        if (links.Count == 0)
        {
            return LinkLineText.None;
        }

        List<string> parts = new List<string>();
        CardReadiness readiness = status.ReadinessOf(key);

        if (readiness == CardReadiness.Ready)
        {
            parts.Add("Ready");
        }
        else if (readiness == CardReadiness.Waiting)
        {
            parts.Add($"⧗ waits on {Names(status.WaitingOn(key), status)}");
        }

        List<LinkState> inputStates = links.Where(link => Same(link.To, key)).Select(status.StateOf).ToList();
        int toConfirm = inputStates.Count(state => state == LinkState.Reported);

        if (toConfirm > 0)
        {
            parts.Add($"? {toConfirm} to confirm");
        }

        if (inputStates.Contains(LinkState.ReportLost))
        {
            parts.Add("! report lost");
        }

        Link? parent = status.ParentLink(key);
        List<Link> children = links.Where(link => link.Kind == LinkKind.HandsOver && Same(link.From, key)).ToList();
        Link? reportsTo = links.FirstOrDefault(link => link.Kind == LinkKind.ReportsBack && Same(link.From, key));

        if (parent is not null)
        {
            parts.Add($"↑ from {Title(parent.From, status)}");
        }

        if (readiness != CardReadiness.Waiting && children.Count > 0)
        {
            parts.Add($"→ {Names([.. children.Select(link => link.To)], status)}");
        }

        if (reportsTo is not null)
        {
            parts.Add($"↩ reports back to {Title(reportsTo.To, status)}");
        }

        List<LinkState> outputStates = links.Where(link => Same(link.From, key)).Select(status.StateOf).ToList();

        if (outputStates.Contains(LinkState.Reported))
        {
            parts.Add("reported");
        }
        else if (outputStates.Any(state => state is LinkState.NoReportYet or LinkState.ReportLost))
        {
            parts.Add("no report yet");
        }

        if (links.Any(link => status.StateOf(link) == LinkState.CardMissing))
        {
            parts.Add("linked card missing");
        }

        return new LinkLineText(string.Join(" · ", parts), Tooltip(key, links, status),
            readiness == CardReadiness.Ready);
    }

    private static string Tooltip(string key, IReadOnlyList<Link> links, LinkStatus status) =>
        string.Join(Environment.NewLine, links.Select(link => Describe(key, link, status)));

    private static string Describe(string key, Link link, LinkStatus status)
    {
        LinkState state = status.StateOf(link);
        string missing = state == LinkState.CardMissing ? " (card missing)" : string.Empty;

        string accepted = state switch
        {
            LinkState.Lineage => string.Empty,
            LinkState.Satisfied => ": accepted",
            LinkState.Reported => $": reported{Verdict(link)}, not confirmed yet",
            LinkState.NoReportYet => ": ran since, no report yet",
            LinkState.ReportLost => ": report lost",
            LinkState.Rejected => ": report rejected",
            _ => ": not accepted yet",
        };

        return (link.Kind, Same(link.From, key)) switch
        {
            (LinkKind.HandsOver, true) => $"Hands over to {Title(link.To, status)}{accepted}{missing}",
            (LinkKind.HandsOver, false) => $"Takes over from {Title(link.From, status)}{accepted}{missing}",
            (_, true) => $"Reports back to {Title(link.To, status)}{accepted}{missing}",
            _ => $"{Title(link.From, status)} reports back to this card{accepted}{missing}",
        };
    }

    private static string Verdict(Link link) =>
        link.LatestReport?.Verdict is { } verdict ? $" ({verdict})" : string.Empty;

    private static string Names(IReadOnlyList<string> keys, LinkStatus status)
    {
        string shown = string.Join(", ", keys.Take(NamesShown).Select(key => Title(key, status)));

        return keys.Count > NamesShown ? $"{shown} +{keys.Count - NamesShown}" : shown;
    }

    private static string Title(string key, LinkStatus status) => status.Card(key)?.Title ?? key;

    private static bool Same(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
