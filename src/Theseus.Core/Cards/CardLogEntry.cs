namespace Theseus.Core.Cards;

public sealed record CardLogEntry(
    DateTimeOffset AtUtc,
    string Kind,
    string Text,
    string? RelatedCardKey,
    string? Reference);
