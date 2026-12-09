using System.Globalization;
using Theseus.Core.Mailbox;
using Theseus.Core.Sessions;

namespace Theseus.Core.Lineage;

/// <summary>
/// Every text this feature puts in front of a session or the owner. Each one states facts and, where
/// there is one, a path; none says what to do about them.
/// </summary>
public static class LineageText
{
    public const string TidyKind = "lineage.tidy";

    public const string SinceForkKind = "lineage.since-fork";

    public const string RoleVariable = "THESEUS_ROLE";

    public const int TitleLength = 80;

    public const int RoleNameLength = 64;

    /// <summary>What a message remembers so the sender can tell which checkpoint it was about.</summary>
    public const string CheckpointAttribute = "lineage.checkpoint";

    public const string TidyFact = "The owner asked for a tidy of this card.";

    public static readonly MessageKindInfo Tidy = new(TidyKind, MessageUrgency.Normal, DeliverMidTurn: true);

    public static readonly MessageKindInfo SinceFork = new(SinceForkKind, MessageUrgency.Normal, DeliverMidTurn: true);

    public static IReadOnlyList<MessageKindInfo> Kinds { get; } = [Tidy, SinceFork];

    public static string TidyRequest(string? guidePath) =>
        string.IsNullOrWhiteSpace(guidePath) ? TidyFact : $"{TidyFact} Guide: {guidePath}.";

    /// <summary>The first thing a fork is told: who it is now, what it was forked from and when, then the owner's own role line.</summary>
    public static string ForkOpening(string childTitle, string childKey, string parentTitle, string parentKey, DateTimeOffset forkedUtc, string role) =>
        $"You are now card \"{Short(childTitle)}\" ({childKey}), a fork of card \"{Short(parentTitle)}\" ({parentKey}) made at {Time(forkedUtc)}. {role.Trim()}";

    public static string SinceYouForked(string parentTitle, string parentKey, Checkpoint checkpoint, int turnsSinceFork, string? pointerLabel, string? pointerPath)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);

        string fact = $"Parent card \"{Short(parentTitle)}\" ({parentKey}) recorded checkpoint \"{Short(checkpoint.Name)}\" at {Time(checkpoint.AtUtc)}, "
                      + $"{Turns(turnsSinceFork)} after this card was forked from it.";

        return pointerPath is null ? fact : $"{fact} {pointerLabel}: {pointerPath}.";
    }

    public static string CompactionName(string? trigger, DateTimeOffset atUtc) =>
        $"Compaction ({(string.IsNullOrWhiteSpace(trigger) ? "trigger not given" : trigger)}) {Time(atUtc)}";

    public static string Time(DateTimeOffset moment) =>
        moment.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";

    public static string Turns(int count) => count == 1 ? "1 turn" : $"{count} turns";

    public static string Short(string? text, int length = TitleLength)
    {
        string single = string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return single.Length <= length ? single : single[..(length - 3)].TrimEnd() + "...";
    }

    /// <summary>A value fit for an environment variable: one line, bounded.</summary>
    public static string RoleName(string title) => Short(title, RoleNameLength);

    /// <summary>Tokens, with a share of the window only when the settings give the window's size.</summary>
    public static string Context(long? tokens, long? windowTokens)
    {
        if (tokens is not { } count)
        {
            return string.Empty;
        }

        string size = $"{TokenCount.Format(count)} tokens";

        return windowTokens is { } window
            ? $"{size} ({Math.Round(100d * count / window, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture)}%)"
            : size;
    }
}
