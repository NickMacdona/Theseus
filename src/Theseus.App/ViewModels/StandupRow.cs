namespace Theseus.App.ViewModels;

/// <summary>One row of the standup window: its text, and the record it came from as its tooltip (1.10, criterion 16).</summary>
/// <param name="Kind">How it is drawn.</param>
/// <param name="Text">What it says; for a linked heading, what follows the link.</param>
/// <param name="Source">The record it came from.</param>
/// <param name="Url">Where its link goes, or null.</param>
/// <param name="LinkText">The link's text, the key or "PR 12", or null.</param>
public sealed record StandupRow(StandupRowKind Kind, string Text, string Source, string? Url = null, string? LinkText = null)
{
    /// <summary>What a screen reader says for it: the link's text and the rest.</summary>
    public string Spoken => $"{LinkText}{Text}";

    /// <summary>Whether it starts with a link.</summary>
    public bool HasLink => Url is not null;
}
