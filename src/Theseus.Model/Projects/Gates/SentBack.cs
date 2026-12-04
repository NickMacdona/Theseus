namespace Theseus.Model.Projects;

/// <summary>
/// The user sent a card's report or spec back with a reason: the card is told to rework it, and shows the reason until it
/// reports again.
/// </summary>
/// <param name="CardKey">The card it went back to.</param>
/// <param name="What">What went back: "report", "spec" or "rule".</param>
/// <param name="Reason">Why, in the user's words.</param>
/// <param name="AtUtc">When.</param>
public sealed record SentBack(string CardKey, string What, string Reason, DateTimeOffset AtUtc)
{
    /// <summary>What the card shows until it reports again.</summary>
    public string CardLine => $"Sent back: {Reason}";

    /// <summary>The card's next instruction.</summary>
    public string Instruction => What == "report"
        ? $"The user sent your report back: {Reason}. Rework the step as they say, then write the report again and call report_back."
        : $"The user sent your {What} back: {Reason}. Rework it as they say, then ask them to accept it again.";

    /// <summary>What another card concerned with it, such as the lead, reads in events().</summary>
    public string Notice(string cardTitle) => $"The user sent {cardTitle}'s {What} back: {Reason}";
}
