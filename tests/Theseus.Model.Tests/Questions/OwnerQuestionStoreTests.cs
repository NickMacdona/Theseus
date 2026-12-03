using Theseus.Model.Questions;

namespace Theseus.Tests.Questions;

[TestFixture]
public class OwnerQuestionStoreTests
{
    private const string SessionId = "11111111-2222-3333-4444-555555555555";
    private const string Other = "66666666-7777-8888-9999-000000000000";
    private static readonly DateTimeOffset Nine = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);

    private string _root = string.Empty;
    private OwnerQuestionStore _store = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-questions-{Guid.NewGuid():N}");
        _store = new OwnerQuestionStore(_root);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public void Ask_KeepsTheQuestionWithItsOptionsAndWhy()
    {
        _store.Ask(new OwnerQuestion(SessionId, "Push now?", IsGuess: false, Nine) { Options = ["Yes", "Later"], Why = "CI is idle" });

        OwnerQuestion read = _store.Read(SessionId)!;

        Assert.That((read.Text, read.IsGuess, read.Why), Is.EqualTo(("Push now?", false, "CI is idle")));
        Assert.That(read.Options, Is.EqualTo(new[] { "Yes", "Later" }));
    }

    [Test]
    public void AGuess_NeverReplacesAQuestionTheSessionAsked()
    {
        _store.Ask(new OwnerQuestion(SessionId, "Push now?", IsGuess: false, Nine));
        _store.Guess(new OwnerQuestion(SessionId, "Shall I?", IsGuess: true, Nine));

        Assert.That(_store.Read(SessionId)!.Text, Is.EqualTo("Push now?"));
    }

    [Test]
    public void AnAskedQuestion_ReplacesAGuess()
    {
        _store.Guess(new OwnerQuestion(SessionId, "Shall I?", IsGuess: true, Nine));
        _store.Ask(new OwnerQuestion(SessionId, "Push now?", IsGuess: true, Nine));

        OwnerQuestion read = _store.Read(SessionId)!;

        Assert.That((read.Text, read.IsGuess), Is.EqualTo(("Push now?", false)), "Ask records an asked question, whatever it is given");
    }

    [Test]
    public void ClearGuess_LeavesAnAskedQuestion_AndClearsAGuess()
    {
        _store.Ask(new OwnerQuestion(SessionId, "Push now?", IsGuess: false, Nine));
        _store.Guess(new OwnerQuestion(Other, "Shall I?", IsGuess: true, Nine));

        _store.ClearGuess(SessionId);
        _store.ClearGuess(Other);

        Assert.That(_store.Read(SessionId), Is.Not.Null);
        Assert.That(_store.Read(Other), Is.Null);
    }

    [Test]
    public void Clear_RemovesWhateverWasOpen()
    {
        _store.Ask(new OwnerQuestion(SessionId, "Push now?", IsGuess: false, Nine));

        _store.Clear(SessionId);

        Assert.That(_store.Read(SessionId), Is.Null);
    }

    [Test]
    public void AnIdentifierThatIsNotASessionId_NeverBecomesAPath()
    {
        bool written = _store.Ask(new OwnerQuestion(@"..\..\escape", "Push now?", IsGuess: false, Nine));

        Assert.That(written, Is.False, "the session must not be told the owner can see a question that was never written");
        Assert.That(Directory.Exists(_root), Is.False, "the identifier arrives from outside, so it must never become a path unchecked");
        Assert.That(_store.Read(@"..\..\escape"), Is.Null);
    }

    [Test]
    public void RemoveExcept_RemovesQuestionsOfSessionsMissingFromThreeSweepsInARow_AndKeepsTheRest()
    {
        _store.Ask(new OwnerQuestion(SessionId, "Push now?", IsGuess: false, Nine));
        _store.Guess(new OwnerQuestion(Other, "Shall I?", IsGuess: true, Nine));
        DateTimeOffset later = DateTimeOffset.UtcNow.AddMinutes(1);

        _store.RemoveExcept([SessionId.ToUpperInvariant()], later);
        _store.RemoveExcept([SessionId], later);

        Assert.That(_store.Read(Other), Is.Not.Null, "two sweeps are not yet enough");

        _store.RemoveExcept([SessionId], later);

        Assert.That(_store.Read(SessionId), Is.Not.Null, "a running session's question stays, whatever the case of its id");
        Assert.That(_store.Read(Other), Is.Null);
    }

    [Test]
    public void RemoveExcept_KeepsAQuestionWhoseSessionCameBackBetweenSweeps()
    {
        _store.Ask(new OwnerQuestion(SessionId, "Push now?", IsGuess: false, Nine));
        DateTimeOffset later = DateTimeOffset.UtcNow.AddMinutes(1);

        _store.RemoveExcept([], later);
        _store.RemoveExcept([], later);
        _store.RemoveExcept([SessionId], later);
        _store.RemoveExcept([], later);
        _store.RemoveExcept([], later);

        Assert.That(_store.Read(SessionId), Is.Not.Null, "one registry read that comes back short must not lose an open question");
    }

    [Test]
    public void RemoveExcept_KeepsAQuestionJustWritten_EvenForASessionNotSeenRunning()
    {
        _store.Ask(new OwnerQuestion(SessionId, "Push now?", IsGuess: false, Nine));

        for (int sweep = 0; sweep < OwnerQuestionStore.SweepsMissing + 1; sweep++)
        {
            _store.RemoveExcept([], DateTimeOffset.UtcNow.AddMinutes(-10));
        }

        Assert.That(_store.Read(SessionId), Is.Not.Null, "a session not in the registry yet must not lose a question just asked");
    }

    [Test]
    public void RemoveExcept_KeepsAnAskedQuestionOfACardsLastSession_ThatIsNotRunning()
    {
        _store.Ask(new OwnerQuestion(SessionId, "Push now?", IsGuess: false, Nine));
        _store.Guess(new OwnerQuestion(Other, "Shall I?", IsGuess: true, Nine));

        for (int sweep = 0; sweep < OwnerQuestionStore.SweepsMissing; sweep++)
        {
            _store.RemoveExcept([], DateTimeOffset.UtcNow.AddMinutes(1), keepAsked: [SessionId, Other]);
        }

        Assert.That(_store.Read(SessionId), Is.Not.Null, "a headless session between runs, or a stopped one, can still be answered on the board");
        Assert.That(_store.Read(Other), Is.Null, "a guess is only ever of a running session");
    }

    [Test]
    public void RemoveExcept_KeepsAnAnswerWaitingToBeDelivered()
    {
        // Answered now, not on the fixed date the others use: an answer is kept only for AnswerKept, and the sweep runs at now.
        DateTimeOffset answered = DateTimeOffset.UtcNow;
        _store.Ask(new OwnerQuestion(SessionId, "Push now?", IsGuess: false, answered));
        _store.RecordAnswer(SessionId, "Yes", answered);

        for (int sweep = 0; sweep < OwnerQuestionStore.SweepsMissing; sweep++)
        {
            _store.RemoveExcept([], answered.AddMinutes(1));
        }

        Assert.That(_store.Read(SessionId)!.Answer, Is.EqualTo("Yes"));
    }

    [Test]
    public void ClearAnswered_LeavesAQuestionStillOpen()
    {
        _store.Ask(new OwnerQuestion(SessionId, "Push now?", IsGuess: false, Nine));
        _store.ClearAnswered(SessionId);

        Assert.That(_store.Read(SessionId), Is.Not.Null);

        _store.RecordAnswer(SessionId, "Yes", Nine);
        _store.ClearAnswered(SessionId);

        Assert.That(_store.Read(SessionId), Is.Null);
    }

    [Test]
    public void AnUnreadableFile_ReadsAsNoQuestion()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, $"{SessionId}.json"), "{ not json");

        Assert.That(_store.Read(SessionId), Is.Null);
    }
}
