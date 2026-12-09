using Theseus.Core.Cards;
using Theseus.Core.Inbox;

namespace Theseus.Tests.Inbox;

[TestFixture]
public class CardInboxTests
{
    private InboxBed _bed = null!;

    private CardInbox Inbox => _bed.Inbox;

    [SetUp]
    public void SetUp() => _bed = new InboxBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Add_RoundTripsEveryFieldThroughANewInstance()
    {
        InboxRequest request = _bed.Request("Which port?") with { Options = ["8080", "9090"] };
        InboxAdded added = await Inbox.AddAsync(request, CancellationToken.None);

        InboxItem? read = await new CardInbox(new CardDataStore(_bed.CardsRoot))
            .FindAsync(InboxBed.Card, added.Item.Id, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(added.AlreadyOpen, Is.False);
            Assert.That(read, Is.Not.Null);
            Assert.That(read! with { Options = [] }, Is.EqualTo(added.Item with { Options = [] }));
            Assert.That(read.Options, Is.EqualTo(new[] { "8080", "9090" }));
            Assert.That((read.State, read.AskedCount, read.SessionId, read.Kind),
                Is.EqualTo((InboxItemState.Open, 1, InboxBed.Session, InboxItemKind.Question)));
        });
    }

    [Test]
    public async Task Add_StoresTextLongerThanAMessageInFull()
    {
        string text = "First line of a long question\n" + new string('x', 5_000);

        InboxAdded added = await Inbox.AddAsync(_bed.Request(text), CancellationToken.None);

        Assert.That((await Inbox.FindAsync(InboxBed.Card, added.Item.Id, CancellationToken.None))!.Text, Is.EqualTo(text));
    }

    [Test]
    public void Add_RefusesTextOverTheLimit()
    {
        Assert.ThrowsAsync<ArgumentException>(() =>
            Inbox.AddAsync(_bed.Request(new string('x', InboxText.MaxTextLength + 1)), CancellationToken.None));
    }

    [Test]
    public async Task Add_OfTheSameQuestionWhileOpenReturnsTheSameItemAndCountsIt()
    {
        InboxAdded first = await Inbox.AddAsync(_bed.Request("Which port should the stack use?"), CancellationToken.None);
        _bed.Clock.Advance(TimeSpan.FromMinutes(5));

        InboxAdded again = await Inbox.AddAsync(_bed.Request("  which PORT should\n the stack   use? "), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(again.AlreadyOpen, Is.True);
            Assert.That(again.Item.Id, Is.EqualTo(first.Item.Id));
            Assert.That(again.Item.AskedCount, Is.EqualTo(2));
            Assert.That(again.Item.LastAskedUtc, Is.EqualTo(_bed.Clock.UtcNow));
            Assert.That(again.Item.Text, Is.EqualTo("Which port should the stack use?"), "the first wording is kept");
        });
    }

    [Test]
    public async Task Add_OfTheSameQuestionOnAnotherCardIsANewItem()
    {
        InboxAdded first = await Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None);
        InboxAdded other = await Inbox.AddAsync(_bed.Request("Which port?", card: InboxBed.OtherCard), CancellationToken.None);

        Assert.That((other.AlreadyOpen, other.Item.Id == first.Item.Id), Is.EqualTo((false, false)));
    }

    [Test]
    public async Task Add_OfAQuestionAlreadyAnsweredIsANewItem()
    {
        InboxAdded first = await Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None);
        await Inbox.AnswerAsync(InboxBed.Card, first.Item.Id, "8080", _bed.Clock.UtcNow, CancellationToken.None);

        InboxAdded again = await Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None);

        Assert.That((again.AlreadyOpen, again.Item.Id == first.Item.Id), Is.EqualTo((false, false)));
    }

    [Test]
    public async Task Add_OfAStepWithTheTextOfAnOpenQuestionIsANewItem()
    {
        InboxAdded question = await Inbox.AddAsync(_bed.Request("Log in to the registry"), CancellationToken.None);
        InboxAdded step = await Inbox.AddAsync(_bed.Request("Log in to the registry", InboxItemKind.Step), CancellationToken.None);

        Assert.That(step.Item.Id, Is.Not.EqualTo(question.Item.Id));
    }

    [Test]
    public async Task ListOpen_ReturnsOpenItemsOfEveryCardOldestFirst()
    {
        InboxAdded second = await Inbox.AddAsync(_bed.Request("Second", card: InboxBed.OtherCard) with { AtUtc = _bed.Clock.UtcNow.AddMinutes(2) }, CancellationToken.None);
        InboxAdded first = await Inbox.AddAsync(_bed.Request("First") with { AtUtc = _bed.Clock.UtcNow.AddMinutes(1) }, CancellationToken.None);
        InboxAdded closed = await Inbox.AddAsync(_bed.Request("Closed"), CancellationToken.None);
        await Inbox.DropAsync(InboxBed.Card, closed.Item.Id, _bed.Clock.UtcNow, CancellationToken.None);

        IReadOnlyList<InboxItem> open = await Inbox.ListOpenAsync(CancellationToken.None);

        Assert.That(open.Select(item => item.Id), Is.EqualTo(new[] { first.Item.Id, second.Item.Id }));
    }

    [Test]
    public async Task ListForCard_IncludesClosedItems()
    {
        InboxAdded open = await Inbox.AddAsync(_bed.Request("Open"), CancellationToken.None);
        InboxAdded closed = await Inbox.AddAsync(_bed.Request("Closed"), CancellationToken.None);
        await Inbox.AnswerAsync(InboxBed.Card, closed.Item.Id, "yes", _bed.Clock.UtcNow, CancellationToken.None);

        IReadOnlyList<InboxItem> items = await Inbox.ListForCardAsync(InboxBed.Card, CancellationToken.None);

        Assert.That(items.Select(item => (item.Id, item.State)), Is.EquivalentTo(new[]
        {
            (open.Item.Id, InboxItemState.Open), (closed.Item.Id, InboxItemState.Answered),
        }));
    }

    [Test]
    public async Task Close_KeepsOnlyTheMostRecentClosedItems()
    {
        for (int index = 0; index < CardInbox.ClosedKept + 3; index++)
        {
            InboxAdded added = await Inbox.AddAsync(_bed.Request($"Question {index}"), CancellationToken.None);
            _bed.Clock.Advance(TimeSpan.FromMinutes(1));
            await Inbox.DropAsync(InboxBed.Card, added.Item.Id, _bed.Clock.UtcNow, CancellationToken.None);
        }

        IReadOnlyList<InboxItem> items = await Inbox.ListForCardAsync(InboxBed.Card, CancellationToken.None);

        Assert.That(items, Has.Count.EqualTo(CardInbox.ClosedKept));
        Assert.That(items.Select(item => item.Text), Does.Not.Contain("Question 0"));
    }

    [Test]
    public async Task Answer_ClosesAnOpenQuestionWithTheAnswerAndTime()
    {
        InboxAdded added = await Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None);
        DateTimeOffset at = _bed.Clock.UtcNow.AddMinutes(3);

        InboxOutcome outcome = await Inbox.AnswerAsync(InboxBed.Card, added.Item.Id, " 8080 ", at, CancellationToken.None);

        Assert.That(outcome.Succeeded, Is.True);
        Assert.That((outcome.Item!.State, outcome.Item.Answer, outcome.Item.ClosedUtc, outcome.Item.ClosedBy),
            Is.EqualTo((InboxItemState.Answered, "8080", (DateTimeOffset?)at, (InboxClosedBy?)InboxClosedBy.Owner)));
    }

    [Test]
    public async Task Answer_OfAClosedItemIsARefusal()
    {
        InboxAdded added = await Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None);
        await Inbox.AnswerAsync(InboxBed.Card, added.Item.Id, "8080", _bed.Clock.UtcNow, CancellationToken.None);

        InboxOutcome outcome = await Inbox.AnswerAsync(InboxBed.Card, added.Item.Id, "9090", _bed.Clock.UtcNow, CancellationToken.None);

        Assert.That(outcome.Refusal, Is.EqualTo($"Inbox item {added.Item.Id} is already answered."));
        Assert.That((await Inbox.FindAsync(InboxBed.Card, added.Item.Id, CancellationToken.None))!.Answer, Is.EqualTo("8080"));
    }

    [Test]
    public async Task Answer_OfAStepIsARefusal()
    {
        InboxAdded step = await Inbox.AddAsync(_bed.Request("Deploy it", InboxItemKind.Step), CancellationToken.None);

        InboxOutcome outcome = await Inbox.AnswerAsync(InboxBed.Card, step.Item.Id, "ok", _bed.Clock.UtcNow, CancellationToken.None);

        Assert.That(outcome.Refusal, Does.Contain("is a step"));
    }

    [Test]
    public async Task Answer_ThatIsEmptyIsARefusal()
    {
        InboxAdded added = await Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None);

        InboxOutcome outcome = await Inbox.AnswerAsync(InboxBed.Card, added.Item.Id, "  ", _bed.Clock.UtcNow, CancellationToken.None);

        Assert.That(outcome.Refusal, Is.EqualTo("The answer is empty."));
    }

    [Test]
    public async Task Answer_OfAnItemNotOnTheCardIsARefusal()
    {
        InboxOutcome outcome = await Inbox.AnswerAsync(InboxBed.Card, "nosuchid", "8080", _bed.Clock.UtcNow, CancellationToken.None);

        Assert.That(outcome.Refusal, Is.EqualTo($"There is no inbox item nosuchid on card {InboxBed.Card}."));
    }

    [Test]
    public async Task MarkDone_ClosesAStepWithTheNote()
    {
        InboxAdded step = await Inbox.AddAsync(_bed.Request("Deploy it", InboxItemKind.Step), CancellationToken.None);

        InboxOutcome outcome = await Inbox.MarkDoneAsync(InboxBed.Card, step.Item.Id, "deployed at noon", _bed.Clock.UtcNow, CancellationToken.None);

        Assert.That((outcome.Item!.State, outcome.Item.Answer), Is.EqualTo((InboxItemState.Done, "deployed at noon")));
    }

    [Test]
    public async Task MarkDone_WithoutANoteLeavesTheAnswerEmpty()
    {
        InboxAdded step = await Inbox.AddAsync(_bed.Request("Deploy it", InboxItemKind.Step), CancellationToken.None);

        InboxOutcome outcome = await Inbox.MarkDoneAsync(InboxBed.Card, step.Item.Id, " ", _bed.Clock.UtcNow, CancellationToken.None);

        Assert.That((outcome.Item!.State, outcome.Item.Answer), Is.EqualTo((InboxItemState.Done, (string?)null)));
    }

    [Test]
    public async Task MarkDone_OfAQuestionIsARefusal()
    {
        InboxAdded question = await Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None);

        InboxOutcome outcome = await Inbox.MarkDoneAsync(InboxBed.Card, question.Item.Id, null, _bed.Clock.UtcNow, CancellationToken.None);

        Assert.That(outcome.Refusal, Does.Contain("is a question"));
    }

    [Test]
    public async Task Drop_ClosesAnOpenItemWithoutAnAnswerByTheOwner()
    {
        InboxAdded added = await Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None);

        InboxOutcome outcome = await Inbox.DropAsync(InboxBed.Card, added.Item.Id, _bed.Clock.UtcNow, CancellationToken.None);

        Assert.That((outcome.Item!.State, outcome.Item.Answer, outcome.Item.ClosedBy),
            Is.EqualTo((InboxItemState.Dropped, (string?)null, (InboxClosedBy?)InboxClosedBy.Owner)));
    }

    [Test]
    public async Task Drop_OfADroppedItemIsARefusal()
    {
        InboxAdded added = await Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None);
        await Inbox.DropAsync(InboxBed.Card, added.Item.Id, _bed.Clock.UtcNow, CancellationToken.None);

        InboxOutcome outcome = await Inbox.DropAsync(InboxBed.Card, added.Item.Id, _bed.Clock.UtcNow, CancellationToken.None);

        Assert.That(outcome.Refusal, Is.EqualTo($"Inbox item {added.Item.Id} is already dropped."));
    }

    [Test]
    public async Task Withdraw_ClosesTheItemAsWithdrawnByTheSession()
    {
        InboxAdded added = await Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None);

        InboxOutcome outcome = await Inbox.WithdrawAsync(InboxBed.Card, added.Item.Id, _bed.Clock.UtcNow, CancellationToken.None);

        Assert.That((outcome.Item!.State, outcome.Item.ClosedBy), Is.EqualTo((InboxItemState.Dropped, (InboxClosedBy?)InboxClosedBy.Session)));
    }

    [Test]
    public async Task Withdraw_FromAnotherCardIsARefusalAndLeavesTheItemOpen()
    {
        InboxAdded added = await Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None);

        InboxOutcome outcome = await Inbox.WithdrawAsync(InboxBed.OtherCard, added.Item.Id, _bed.Clock.UtcNow, CancellationToken.None);

        Assert.That(outcome.Succeeded, Is.False);
        Assert.That((await Inbox.FindAsync(InboxBed.Card, added.Item.Id, CancellationToken.None))!.IsOpen, Is.True);
    }

    [Test]
    public async Task Add_FromManyThreadsWhileAnAnswerIsGivenLosesNothing()
    {
        InboxAdded answered = await Inbox.AddAsync(_bed.Request("Answered while others arrive"), CancellationToken.None);

        Task<InboxAdded>[] adds = [.. Enumerable.Range(0, 40).Select(index => Task.Run(() =>
            Inbox.AddAsync(_bed.Request($"Question {index}", card: index % 2 == 0 ? InboxBed.Card : InboxBed.OtherCard),
                CancellationToken.None)))];
        Task<InboxOutcome> answer = Task.Run(() =>
            Inbox.AnswerAsync(InboxBed.Card, answered.Item.Id, "yes", _bed.Clock.UtcNow, CancellationToken.None));

        await Task.WhenAll(adds);
        await answer;

        IReadOnlyList<InboxItem> open = await Inbox.ListOpenAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(open, Has.Count.EqualTo(40));
            Assert.That(open.Select(item => item.Id).Distinct().Count(), Is.EqualTo(40));
            Assert.That(answer.Result.Succeeded, Is.True);
            Assert.That(open.Select(item => item.Id), Does.Not.Contain(answered.Item.Id));
        });
    }

    [Test]
    public async Task Add_OfTheSameQuestionFromManyThreadsMakesOneItem()
    {
        InboxAdded[] adds = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() =>
            Inbox.AddAsync(_bed.Request("Which port?"), CancellationToken.None))));

        Assert.That(adds.Select(added => added.Item.Id).Distinct().Count(), Is.EqualTo(1));
        Assert.That((await Inbox.ListOpenAsync(CancellationToken.None)).Single().AskedCount, Is.EqualTo(12));
    }
}
