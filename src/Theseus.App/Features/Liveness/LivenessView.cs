using Theseus.Core.Liveness;

namespace Theseus.App.Features.Liveness;

/// <summary>The row under a card's title while its session is live. A record, so an unchanged line leaves the card alone.</summary>
internal sealed record LivenessLine(string Text, bool NeedsAttention)
{
    public string ToolTip => "What the session is doing, from its transcript. Times are awake time: the machine's sleep is not counted.";
}

internal sealed record ActivityAgentRow(string Heading, string State, string Detail, bool NeedsAttention);

/// <summary>What the drawer's Activity section shows for one card.</summary>
internal sealed record ActivityDetail(string Summary, string Tool, IReadOnlyList<ActivityAgentRow> Agents)
{
    public bool Equals(ActivityDetail? other) =>
        other is not null && Summary == other.Summary && Tool == other.Tool && Agents.SequenceEqual(other.Agents);

    public override int GetHashCode() => HashCode.Combine(Summary, Tool, Agents.Count);
}

/// <summary>Words for what the liveness rules found. Durations are whole minutes, so nothing here changes more than once a minute.</summary>
internal static class LivenessView
{
    public const int MaxRows = 100;

    public static LivenessLine Line(CardLiveness card)
    {
        ArgumentNullException.ThrowIfNull(card);

        string running = $"{card.Running} sub-agent{(card.Running == 1 ? string.Empty : "s")}"
                         + (card.QuietSubAgents > 0 ? $" ({card.QuietSubAgents} quiet)" : string.Empty);
        string text = card.IsProbablyDead ? $"nothing for {LivenessText.Duration(card.SinceActivity)}, probably dead"
            : card.IsQuiet ? $"quiet for {LivenessText.Duration(card.SinceActivity)}"
            : card.WaitingOnSubAgents ? $"waiting on {running}, last wrote {LivenessText.Ago(card.SinceActivity)}"
            : card.OpenTool is { } open ? $"{open.Name} for {LivenessText.Duration(card.OpenFor ?? TimeSpan.Zero)}"
            : $"last activity {LivenessText.Ago(card.SinceActivity)}";

        if (card.Running > 0 && !card.WaitingOnSubAgents)
        {
            text += $", {running}";
        }

        if (card.DeadSubAgents > 0)
        {
            text += $", {card.DeadSubAgents} probably dead";
        }

        return new LivenessLine(text, card.NeedsAttention);
    }

    public static ActivityDetail Detail(CardLiveness card)
    {
        ArgumentNullException.ThrowIfNull(card);

        string summary = (card.IsBusy ? "Working" : "Not working")
                         + (card.WaitingOnSubAgents ? $", waiting on {card.Running} sub-agent{(card.Running == 1 ? string.Empty : "s")}" : string.Empty)
                         + $"; last activity {LivenessText.Ago(card.SinceActivity)}"
                         + (card.IsProbablyDead ? $", nothing for {LivenessText.Duration(card.SinceActivity)}: probably dead."
                             : card.IsQuiet ? $", quiet for {LivenessText.Duration(card.SinceActivity)}."
                             : ".");
        string tool = card.OpenTool is { } open ? $"Open tool call: {open.Name}, running for {LivenessText.Duration(card.OpenFor ?? TimeSpan.Zero)}."
            : card.LastTool is { } last ? $"No tool call open; the last was {last.Name}."
            : "No tool call yet.";

        return new ActivityDetail(summary, tool, [.. card.SubAgents.Take(MaxRows).Select(Row)]);
    }

    private static ActivityAgentRow Row(SubAgentLiveness agent)
    {
        string state = agent.State switch
        {
            SubAgentState.Running => "running",
            SubAgentState.Quiet => "QUIET",
            SubAgentState.ProbablyDead => "PROBABLY DEAD",
            _ => "finished",
        };
        string tool = agent.OpenTool is { } open ? $"{open.Name} running for {LivenessText.Duration(agent.OpenFor ?? TimeSpan.Zero)}"
            : agent.LastTool is { } last ? $"last tool {last.Name}"
            : "no tool call yet";

        return new ActivityAgentRow(agent.Label, state, $"Last activity {LivenessText.Ago(agent.SinceActivity)}; {tool}.",
            agent.State is SubAgentState.Quiet or SubAgentState.ProbablyDead);
    }
}
