using Theseus.Model.Domain;

namespace Theseus.Tests.Domain;

/// <summary>The one mapping between a card and its plan file and board entry.</summary>
public sealed class CardDocumentTests
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    private readonly CardDocument _documents = new();

    [Test]
    public void ACardWritten_ThenRead_KeepsItsPause()
    {
        SessionPlan plan = new(0, "A card", "#123456", @"C:\work", [], ResumeSessionId: null, "2026-12-03T09:00:00", "Go.");
        Workstream card = _documents.Read("card", plan, null).Pause("lead", "Hold on.").PausedSince(Nine);

        WorkstreamSidecar entry = _documents.Write(card, "In progress", [], stored: null, Nine);

        Assert.That(_documents.Read("card", plan, entry).Hold, Is.EqualTo(card.Hold));
    }

    [Test]
    public void AnEntryNotPaused_ReadsWithNoPause_WhateverPauserItStillNames()
    {
        SessionPlan plan = new(0, "A card", "#123456", @"C:\work", [], ResumeSessionId: null, "2026-12-03T09:00:00", "Go.");
        WorkstreamSidecar stale = new("card", "In progress", false, false, false, true, [], null, null, Nine, Nine)
        {
            PausedBy = "lead",
            PauseReason = "Hold on.",
        };

        Assert.That(_documents.Read("card", plan, stale).PauseReason, Is.Null);
    }

    [Test]
    public void ACardsOrder_IsTheBoards_AndThePlansOnlyUntilTheBoardKeepsOne()
    {
        SessionPlan plan = new(4, "A card", "#123456", @"C:\work", [], ResumeSessionId: null, "2026-12-03T09:00:00", "Go.");
        WorkstreamSidecar entry = new("card", "In progress", false, false, false, true, [], null, null, Nine, Nine);

        Assert.Multiple(() =>
        {
            Assert.That(_documents.Read("card", plan, entry).BoardOrder, Is.EqualTo(4));
            Assert.That(_documents.Read("card", plan, entry with { Order = 2 }).BoardOrder, Is.EqualTo(2));
            Assert.That(_documents.Write(_documents.Read("card", plan, entry) with { BoardOrder = 6 }, "In progress", [], entry, Nine).Order,
                Is.EqualTo(6));
        });
    }
}
