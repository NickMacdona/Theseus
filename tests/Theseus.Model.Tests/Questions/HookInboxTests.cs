using Theseus.Model.Questions;

namespace Theseus.Tests.Questions;

[TestFixture]
public class HookInboxTests
{
    private const string SessionId = "11111111-2222-3333-4444-555555555555";
    private static readonly DateTimeOffset Nine = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);

    private string _root = string.Empty;
    private HookInbox _inbox = null!;
    private OwnerQuestionStore _app = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-hook-inbox-{Guid.NewGuid():N}");
        _inbox = new HookInbox(_root);
        _app = new OwnerQuestionStore(_root, _inbox);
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
    public void AGuessTheHookPosts_IsShownByTheApp_AndTheFactIsThenGone()
    {
        Hook(Nine).Guess(new OwnerQuestion(SessionId, "Shall I merge?", IsGuess: true, Nine));

        Assert.That(_app.Read(SessionId)?.Text, Is.EqualTo("Shall I merge?"));
        Assert.That(_inbox.Waiting(SessionId), Is.Empty);
    }

    [Test]
    public void TheHook_NeverWritesTheAppsRecord()
    {
        Hook(Nine).Guess(new OwnerQuestion(SessionId, "Shall I merge?", IsGuess: true, Nine));

        Assert.That(Directory.GetFiles(_root, "*.json"), Is.Empty);
    }

    [Test]
    public void TheHook_SeesWhatItPosted_BeforeTheAppHasAppliedIt()
    {
        HookQuestionView hook = Hook(Nine);
        hook.Guess(new OwnerQuestion(SessionId, "Shall I merge?", IsGuess: true, Nine));

        Assert.That(hook.Read(SessionId)?.Text, Is.EqualTo("Shall I merge?"));
    }

    [Test]
    public void FactsPostedInOneInstant_AreAppliedInTheOrderPosted()
    {
        HookQuestionView hook = Hook(Nine);
        hook.Guess(new OwnerQuestion(SessionId, "Shall I merge?", IsGuess: true, Nine));
        hook.ClearGuess(SessionId);

        Assert.That(_app.Read(SessionId), Is.Null);
    }

    [Test]
    public void AQuestionAskedAfterTheOwnerTyped_IsNotClearedByThatEarlierTyping()
    {
        Hook(Nine).Clear(SessionId);

        _app.Ask(new OwnerQuestion(SessionId, "Which branch?", IsGuess: false, Nine.AddMinutes(1)));

        Assert.That(_app.Read(SessionId)?.Text, Is.EqualTo("Which branch?"));
    }

    [Test]
    public void AGuess_NeverReplacesAQuestionTheSessionAsked()
    {
        _app.Ask(new OwnerQuestion(SessionId, "Which branch?", IsGuess: false, Nine));

        Hook(Nine.AddMinutes(1)).Guess(new OwnerQuestion(SessionId, "Shall I merge?", IsGuess: true, Nine.AddMinutes(1)));

        Assert.That(_app.Read(SessionId)?.Text, Is.EqualTo("Which branch?"));
    }

    [Test]
    public void APromptTheHookRecords_IsShownByTheApp_UntilTheHookClearsIt()
    {
        string prompts = Path.Combine(_root, "prompts");
        PermissionPromptStore app = new(prompts, _inbox);
        HookPromptView hook = new(new HookFactSink(_inbox, Nine));

        hook.Write(new PermissionPrompt(SessionId, "Claude needs your permission to use Bash", Nine));
        string? shown = app.Read(SessionId)?.Text;
        new HookPromptView(new HookFactSink(_inbox, Nine.AddMinutes(1))).Clear(SessionId);

        Assert.That((shown, app.Read(SessionId)), Is.EqualTo(("Claude needs your permission to use Bash", (PermissionPrompt?)null)));
    }

    [Test]
    public void APromptFact_IsLeftForThePrompts_WhenTheQuestionsAreRead()
    {
        new HookPromptView(new HookFactSink(_inbox, Nine)).Write(new PermissionPrompt(SessionId, "Allow Bash?", Nine));

        _app.Read(SessionId);

        Assert.That(_inbox.Waiting(SessionId), Has.Count.EqualTo(1));
    }

    [Test]
    public void AnUnreadableFact_IsRemovedRatherThanBlockingTheInbox()
    {
        string folder = Path.Combine(_root, "inbox", SessionId);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "0000000000000000001-bad.json"), "{ not json");

        Assert.That((_inbox.Waiting(SessionId).Count, Directory.Exists(folder)), Is.EqualTo((0, false)));
    }

    private HookQuestionView Hook(DateTimeOffset now) => new(new OwnerQuestionStore(_root), new HookFactSink(_inbox, now));
}
