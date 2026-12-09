using Theseus.Core.Cards;
using Theseus.Core.Inbox;
using Theseus.Core.Mailbox;

namespace Theseus.Tests.Inbox;

[TestFixture]
public class InboxServiceTests
{
    private InboxBed _bed = null!;

    private InboxService Service => _bed.Service;

    [SetUp]
    public void SetUp() => _bed = new InboxBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public void Kinds_AreInterruptsDeliverableMidTurn()
    {
        Assert.That(InboxMessages.Kinds.Select(kind => kind.Kind),
            Is.EquivalentTo(new[] { InboxMessages.AnswerKind, InboxMessages.StepDoneKind, InboxMessages.DroppedKind }));
        Assert.That(InboxMessages.Kinds, Has.All.Matches<MessageKindInfo>(kind =>
            kind.DefaultUrgency == MessageUrgency.Interrupt && kind.DeliverMidTurn && !kind.BlocksTurnEnd));
    }

    [Test]
    public async Task Answer_EnqueuesTheAnswerInItsFrameToTheCardNotTheSession()
    {
        InboxItem item = await _bed.AskAsync("Should the new column be nullable or have a default value?");

        InboxOutcome outcome = await Service.AnswerAsync(InboxBed.Card, item.Id, "Nullable.", CancellationToken.None);

        SessionMessage message = _bed.Mailbox.Pending(InboxBed.Card).Single();
        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.True);
            Assert.That(message.Text, Is.EqualTo(
                $"Answer to inbox item {item.Id} (\"Should the new column be nullable or have...\"): Nullable."));
            Assert.That((message.Kind, message.Urgency, message.SessionId, message.Pointer),
                Is.EqualTo((InboxMessages.AnswerKind, MessageUrgency.Interrupt, (string?)null, (string?)null)));
            Assert.That(message.ExpiresUtc, Is.Null, "an answer is never thrown away unread");
        });
    }

    [Test]
    public async Task Answer_TooLongForAMessageGoesInAPointerFileAndIsNotCut()
    {
        InboxItem item = await _bed.AskAsync("Which plan?");
        string answer = "Use this plan:\n" + new string('p', SessionMessage.MaxTextLength * 2);

        await Service.AnswerAsync(InboxBed.Card, item.Id, answer, CancellationToken.None);

        SessionMessage message = _bed.Mailbox.Pending(InboxBed.Card).Single();
        Assert.Multiple(() =>
        {
            Assert.That(message.Text, Is.EqualTo($"Answer to inbox item {item.Id} (\"Which plan?\") is in the file named below."));
            Assert.That(message.Pointer, Is.EqualTo(Path.Combine(_bed.CardsRoot, InboxBed.Card, InboxService.PointerFolder, item.Id + ".txt")));
            Assert.That(File.ReadAllText(message.Pointer!), Is.EqualTo(answer));
            Assert.That(message.Render(), Does.EndWith($"\nDetail: {message.Pointer}"));
        });
    }

    [Test]
    public async Task MarkDone_EnqueuesTheDoneFrameWithTheNote()
    {
        InboxItem step = await _bed.StepAsync("Run the write script on the staging database");

        await Service.MarkDoneAsync(InboxBed.Card, step.Id, "Ran it, 12 rows.", CancellationToken.None);

        SessionMessage message = _bed.Mailbox.Pending(InboxBed.Card).Single();
        Assert.That((message.Kind, message.Text), Is.EqualTo((InboxMessages.StepDoneKind,
            $"Inbox item {step.Id} (\"Run the write script on the staging database\") is done. Note: Ran it, 12 rows.")));
    }

    [Test]
    public async Task MarkDone_WithoutANoteSaysOnlyThatItIsDone()
    {
        InboxItem step = await _bed.StepAsync("Log in to the registry");

        await Service.MarkDoneAsync(InboxBed.Card, step.Id, null, CancellationToken.None);

        Assert.That(_bed.Mailbox.Pending(InboxBed.Card).Single().Text,
            Is.EqualTo($"Inbox item {step.Id} (\"Log in to the registry\") is done."));
    }

    [Test]
    public async Task Drop_TellsTheCardItWasDroppedWithoutAnAnswer()
    {
        InboxItem item = await _bed.AskAsync("Which port?");

        await Service.DropAsync(InboxBed.Card, item.Id, CancellationToken.None);

        SessionMessage message = _bed.Mailbox.Pending(InboxBed.Card).Single();
        Assert.That((message.Kind, message.Text), Is.EqualTo((InboxMessages.DroppedKind,
            $"Inbox item {item.Id} (\"Which port?\") was dropped without an answer.")));
    }

    [Test]
    public async Task Withdraw_SendsNothing()
    {
        InboxItem item = await _bed.AskAsync("Which port?");

        InboxOutcome outcome = await Service.WithdrawAsync(InboxBed.Card, item.Id, CancellationToken.None);

        Assert.That(outcome.Succeeded, Is.True);
        Assert.That(_bed.Mailbox.Pending(InboxBed.Card), Is.Empty);
    }

    [Test]
    public async Task Answer_OfAClosedItemIsRefusedAndSendsNothing()
    {
        InboxItem item = await _bed.AskAsync("Which port?");
        await Service.AnswerAsync(InboxBed.Card, item.Id, "8080", CancellationToken.None);
        SessionMessage first = _bed.Mailbox.Pending(InboxBed.Card).Single();

        InboxOutcome again = await Service.AnswerAsync(InboxBed.Card, item.Id, "9090", CancellationToken.None);

        Assert.That(again.Refusal, Is.EqualTo($"Inbox item {item.Id} is already answered."));
        Assert.That(_bed.Mailbox.Pending(InboxBed.Card).Select(message => message.Id), Is.EqualTo(new[] { first.Id }));
    }

    [Test]
    public async Task Answer_RefusedByTheStoreTakesItsMessageBack()
    {
        InboxItem item = await _bed.AskAsync("Which port?");
        InboxService racing = new(new ClosesFirst(_bed.Inbox), _bed.Log, _bed.Mailbox, _bed.Kinds, _bed.Clock, _bed.CardsRoot);

        InboxOutcome outcome = await racing.AnswerAsync(InboxBed.Card, item.Id, "8080", CancellationToken.None);

        Assert.That(outcome.Succeeded, Is.False);
        Assert.That(_bed.Mailbox.Pending(InboxBed.Card), Is.Empty, "a message for an answer that was never recorded is taken back");
    }

    [Test]
    public async Task Ask_IsRefusedWithoutAQuestion()
    {
        (InboxAdded? added, string? refusal) = await Service.AskAsync(InboxBed.Card, InboxBed.Session, null, [], CancellationToken.None);

        Assert.That((added, refusal), Is.EqualTo(((InboxAdded?)null, "The question is empty.")));
    }

    [Test]
    public async Task Log_RecordsAskedAskedAgainAnsweredDoneAndDropped()
    {
        InboxItem question = await _bed.AskAsync("Which port?");
        await _bed.AskAsync("which port?");
        InboxItem step = await _bed.StepAsync("Deploy it");
        InboxItem dropped = await _bed.AskAsync("Rename it?");
        InboxItem withdrawn = await _bed.AskAsync("Split it?");

        await Service.AnswerAsync(InboxBed.Card, question.Id, "8080", CancellationToken.None);
        await Service.MarkDoneAsync(InboxBed.Card, step.Id, null, CancellationToken.None);
        await Service.DropAsync(InboxBed.Card, dropped.Id, CancellationToken.None);
        await Service.WithdrawAsync(InboxBed.Card, withdrawn.Id, CancellationToken.None);

        IReadOnlyList<CardLogEntry> log = await _bed.LogAsync();

        Assert.That(log.Select(entry => (entry.Kind, entry.Reference)), Is.EqualTo(new (string, string?)[]
        {
            ("inbox.asked", question.Id),
            ("inbox.asked-again", question.Id),
            ("inbox.step", step.Id),
            ("inbox.asked", dropped.Id),
            ("inbox.asked", withdrawn.Id),
            ("inbox.answered", question.Id),
            ("inbox.done", step.Id),
            ("inbox.dropped", dropped.Id),
            ("inbox.withdrawn", withdrawn.Id),
        }));
        Assert.That(log[5].Text, Is.EqualTo("Answered \"Which port?\": 8080"));
        Assert.That(log[1].Text, Is.EqualTo("Asked again (2 times): \"Which port?\""));
    }

    /// <summary>Another hand closes the item between the service's look and its close.</summary>
    private sealed class ClosesFirst(IInbox inner) : IInbox
    {
        public Task<InboxAdded> AddAsync(InboxRequest request, CancellationToken cancellationToken) => inner.AddAsync(request, cancellationToken);

        public Task<IReadOnlyList<InboxItem>> ListOpenAsync(CancellationToken cancellationToken) => inner.ListOpenAsync(cancellationToken);

        public Task<IReadOnlyList<InboxItem>> ListForCardAsync(string cardKey, CancellationToken cancellationToken) =>
            inner.ListForCardAsync(cardKey, cancellationToken);

        public Task<InboxItem?> FindAsync(string cardKey, string id, CancellationToken cancellationToken) =>
            inner.FindAsync(cardKey, id, cancellationToken);

        public async Task<InboxOutcome> AnswerAsync(string cardKey, string id, string answer, DateTimeOffset atUtc, CancellationToken cancellationToken)
        {
            await inner.DropAsync(cardKey, id, atUtc, cancellationToken);

            return await inner.AnswerAsync(cardKey, id, answer, atUtc, cancellationToken);
        }

        public Task<InboxOutcome> MarkDoneAsync(string cardKey, string id, string? note, DateTimeOffset atUtc, CancellationToken cancellationToken) =>
            inner.MarkDoneAsync(cardKey, id, note, atUtc, cancellationToken);

        public Task<InboxOutcome> DropAsync(string cardKey, string id, DateTimeOffset atUtc, CancellationToken cancellationToken) =>
            inner.DropAsync(cardKey, id, atUtc, cancellationToken);

        public Task<InboxOutcome> WithdrawAsync(string cardKey, string id, DateTimeOffset atUtc, CancellationToken cancellationToken) =>
            inner.WithdrawAsync(cardKey, id, atUtc, cancellationToken);
    }
}
