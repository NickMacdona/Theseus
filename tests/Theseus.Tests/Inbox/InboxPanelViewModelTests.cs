using System.Collections.Specialized;
using Theseus.App.Features.Inbox;
using Theseus.Core.Inbox;
using Theseus.Core.Refresh;

namespace Theseus.Tests.Inbox;

[TestFixture]
public class InboxPanelViewModelTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    private ScriptedOwner _owner = null!;
    private CountingRefresh _refresh = null!;
    private List<string> _opened = null!;
    private InboxPanelViewModel _panel = null!;

    [SetUp]
    public void SetUp()
    {
        _owner = new ScriptedOwner();
        _refresh = new CountingRefresh();
        _opened = [];
        _panel = new InboxPanelViewModel(_owner, _refresh, _opened.Add);
    }

    [Test]
    public void Show_ListsItemsInTheOrderGivenWithTheirCardTitleAgeAndAskedCount()
    {
        _panel.Show([Item("a", minutesAgo: 90, askedCount: 3), Item("b", minutesAgo: 2, card: "card-two")], Title, Now);

        Assert.Multiple(() =>
        {
            Assert.That(_panel.Items.Select(row => row.Id), Is.EqualTo(new[] { "a", "b" }));
            Assert.That(_panel.Items.Select(row => row.CardTitle), Is.EqualTo(new[] { "Title of card-one", "Title of card-two" }));
            Assert.That(_panel.Items.Select(row => row.Age), Is.EqualTo(new[] { "1h", "2m" }));
            Assert.That(_panel.Items.Select(row => row.AskedAgain), Is.EqualTo(new[] { "asked 3 times", string.Empty }));
            Assert.That(_panel.Items[0].FirstLine, Is.EqualTo("Question a"));
            Assert.That((_panel.OpenCount, _panel.Summary), Is.EqualTo((2, "2 items waiting on you")));
        });
    }

    [Test]
    public void Show_UpdatesRowsInPlaceAndKeepsTheSelection()
    {
        _panel.Show([Item("a", minutesAgo: 5), Item("b", minutesAgo: 1)], Title, Now);
        InboxRowViewModel a = _panel.Items[0];
        _panel.Selected = _panel.Items[1];
        _panel.AnswerText = "half typed";
        List<NotifyCollectionChangedAction> changes = [];
        _panel.Items.CollectionChanged += (_, change) => changes.Add(change.Action);

        _panel.Show([Item("a", minutesAgo: 5, askedCount: 2), Item("b", minutesAgo: 1)], Title, Now.AddMinutes(10));

        Assert.Multiple(() =>
        {
            Assert.That(changes, Is.Empty, "nothing was added, removed or moved");
            Assert.That(_panel.Items[0], Is.SameAs(a));
            Assert.That(a.Age, Is.EqualTo("15m"));
            Assert.That(a.AskedAgain, Is.EqualTo("asked 2 times"));
            Assert.That(_panel.Selected, Is.SameAs(_panel.Items[1]));
            Assert.That(_panel.AnswerText, Is.EqualTo("half typed"));
        });
    }

    [Test]
    public void Show_AddsNewItemsInOrderAndRemovesClosedOnes()
    {
        _panel.Show([Item("a", minutesAgo: 5), Item("b", minutesAgo: 1)], Title, Now);

        _panel.Show([Item("b", minutesAgo: 1), Item("c", minutesAgo: 0)], Title, Now);

        Assert.That(_panel.Items.Select(row => row.Id), Is.EqualTo(new[] { "b", "c" }));
    }

    [Test]
    public void Selecting_AQuestionOffersOneButtonPerOption()
    {
        _panel.Show([Item("a", options: ["Yes", "No"])], Title, Now);

        _panel.Selected = _panel.Items[0];

        Assert.Multiple(() =>
        {
            Assert.That((_panel.IsQuestionSelected, _panel.IsStepSelected), Is.EqualTo((true, false)));
            Assert.That(_panel.Selected.Options, Is.EqualTo(new[] { "Yes", "No" }));
            Assert.That(_panel.AnswerOptionCommand.CanExecute("Yes"), Is.True);
            Assert.That(_panel.AnswerOptionCommand.CanExecute("Maybe"), Is.False);
            Assert.That(_panel.DoneCommand.CanExecute(null), Is.False);
            Assert.That(_panel.AnswerCommand.CanExecute(null), Is.False, "nothing typed yet");
        });
    }

    [Test]
    public async Task AnswerOption_AnswersWithTheLabelRemovesTheRowAndAsksForARefresh()
    {
        _panel.Show([Item("a", options: ["Yes", "No"]), Item("b")], Title, Now);
        _panel.Selected = _panel.Items[0];

        await _panel.AnswerOptionCommand.ExecuteAsync("No");

        Assert.Multiple(() =>
        {
            Assert.That(_owner.Calls, Is.EqualTo(new[] { "answer card-one/a: No" }));
            Assert.That(_panel.Items.Select(row => row.Id), Is.EqualTo(new[] { "b" }));
            Assert.That(_panel.Selected?.Id, Is.EqualTo("b"));
            Assert.That(_refresh.Count, Is.EqualTo(1));
            Assert.That(_panel.HasFailure, Is.False);
        });
    }

    [Test]
    public async Task Answer_SendsTheTypedText()
    {
        _panel.Show([Item("a")], Title, Now);
        _panel.Selected = _panel.Items[0];
        _panel.AnswerText = "Use 8080.";

        await _panel.AnswerCommand.ExecuteAsync(null);

        Assert.That(_owner.Calls, Is.EqualTo(new[] { "answer card-one/a: Use 8080." }));
    }

    [Test]
    public async Task Done_SendsTheNoteForAStep()
    {
        _panel.Show([Item("s", kind: InboxItemKind.Step)], Title, Now);
        _panel.Selected = _panel.Items[0];
        _panel.Note = "deployed";

        Assert.That(_panel.AnswerCommand.CanExecute(null), Is.False);
        await _panel.DoneCommand.ExecuteAsync(null);

        Assert.That(_owner.Calls, Is.EqualTo(new[] { "done card-one/s: deployed" }));
    }

    [Test]
    public async Task Drop_DropsTheSelectedItem()
    {
        _panel.Show([Item("a")], Title, Now);
        _panel.Selected = _panel.Items[0];

        await _panel.DropCommand.ExecuteAsync(null);

        Assert.That(_owner.Calls, Is.EqualTo(new[] { "drop card-one/a" }));
        Assert.That((_panel.Items.Count, _panel.Selected, _panel.Summary), Is.EqualTo((0, (InboxRowViewModel?)null, "Nothing is waiting on you.")));
    }

    [Test]
    public async Task Action_DisablesEveryActionWhileInFlight()
    {
        _panel.Show([Item("a", options: ["Yes"])], Title, Now);
        _panel.Selected = _panel.Items[0];
        _panel.AnswerText = "typed";
        _owner.Hold = new TaskCompletionSource<InboxOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);

        Task running = _panel.DropCommand.ExecuteAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That((_panel.IsBusy, _panel.CanEdit), Is.EqualTo((true, false)));
            Assert.That(_panel.AnswerOptionCommand.CanExecute("Yes"), Is.False);
            Assert.That(_panel.AnswerCommand.CanExecute(null), Is.False);
            Assert.That(_panel.DropCommand.CanExecute(null), Is.False);
        });

        _owner.Hold.SetResult(InboxOutcome.Refused("held"));
        await running;

        Assert.That((_panel.IsBusy, _panel.DropCommand.CanExecute(null)), Is.EqualTo((false, true)));
    }

    [Test]
    public async Task Action_ThatIsRefusedShowsTheRefusalAndKeepsTheRow()
    {
        _panel.Show([Item("a")], Title, Now);
        _panel.Selected = _panel.Items[0];
        _owner.Next = InboxOutcome.Refused("Inbox item a is already answered.");

        await _panel.DropCommand.ExecuteAsync(null);

        Assert.That((_panel.Failure, _panel.HasFailure, _panel.Items.Count), Is.EqualTo(("Inbox item a is already answered.", true, 1)));
        Assert.That(_refresh.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task Action_ThatThrowsShowsTheFailureInsteadOfCrashing()
    {
        _panel.Show([Item("a")], Title, Now);
        _panel.Selected = _panel.Items[0];
        _owner.Throw = new IOException("the disk is full");

        await _panel.DropCommand.ExecuteAsync(null);

        Assert.That(_panel.Failure, Is.EqualTo("Could not drop item a: the disk is full"));
        Assert.That((_panel.IsBusy, _panel.Items.Count), Is.EqualTo((false, 1)));
    }

    [Test]
    public void OpenCard_ShowsTheCardByKey()
    {
        _panel.Show([Item("a", card: "card-two")], Title, Now);

        _panel.OpenCardCommand.Execute("card-two");

        Assert.That(_opened, Is.EqualTo(new[] { "card-two" }));
    }

    private static string Title(string key) => $"Title of {key}";

    private static InboxItem Item(
        string id,
        int minutesAgo = 0,
        int askedCount = 1,
        string card = "card-one",
        InboxItemKind kind = InboxItemKind.Question,
        string[]? options = null) =>
        new(id, card, "session-1", kind, $"Question {id}\nMore detail.", options ?? [], Now.AddMinutes(-minutesAgo),
            InboxItemState.Open, askedCount, Now, null, null, null);

    private sealed class CountingRefresh : IRefreshRequests
    {
        public int Count { get; private set; }

        public void Request(string reason) => Count++;
    }

    private sealed class ScriptedOwner : IInboxOwner
    {
        public List<string> Calls { get; } = [];

        public InboxOutcome? Next { get; set; }

        public Exception? Throw { get; set; }

        public TaskCompletionSource<InboxOutcome>? Hold { get; set; }

        public Task<InboxOutcome> AnswerAsync(string cardKey, string id, string answer, CancellationToken cancellationToken) =>
            Reply($"answer {cardKey}/{id}: {answer}");

        public Task<InboxOutcome> MarkDoneAsync(string cardKey, string id, string? note, CancellationToken cancellationToken) =>
            Reply($"done {cardKey}/{id}: {note}");

        public Task<InboxOutcome> DropAsync(string cardKey, string id, CancellationToken cancellationToken) =>
            Reply($"drop {cardKey}/{id}");

        private Task<InboxOutcome> Reply(string call)
        {
            Calls.Add(call);

            if (Throw is { } exception)
            {
                return Task.FromException<InboxOutcome>(exception);
            }

            if (Hold is { } hold)
            {
                return hold.Task;
            }

            InboxItem closed = new("x", "card-one", "session-1", InboxItemKind.Question, "x", [], Now,
                InboxItemState.Dropped, 1, Now, null, Now, InboxClosedBy.Owner);

            return Task.FromResult(Next ?? InboxOutcome.Closed(closed));
        }
    }
}
