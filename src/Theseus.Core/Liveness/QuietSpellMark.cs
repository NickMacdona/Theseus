namespace Theseus.Core.Liveness;

/// <summary>A quiet spell the owner was told about, kept in the card's data so a restart does not tell them again.</summary>
public sealed record QuietSpellMark(
    string SessionId,
    string? AgentId,
    DateTimeOffset SinceUtc,
    string? AgentType,
    string? Description,
    string? LastTool);

/// <summary>The liveness section of a card's data.</summary>
public sealed record LivenessCardData(IReadOnlyList<QuietSpellMark> Spells)
{
    public const string Section = "liveness";

    /// <summary>One spell per session and sub-agent, the newest kept.</summary>
    public const int MaxSpells = 64;

    public LivenessCardData With(QuietSpellMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);

        List<QuietSpellMark> spells =
        [
            .. Spells.Where(known => !(string.Equals(known.SessionId, mark.SessionId, StringComparison.OrdinalIgnoreCase)
                                       && string.Equals(known.AgentId, mark.AgentId, StringComparison.OrdinalIgnoreCase))),
            mark,
        ];

        return new LivenessCardData([.. spells.OrderByDescending(spell => spell.SinceUtc).Take(MaxSpells)]);
    }
}
