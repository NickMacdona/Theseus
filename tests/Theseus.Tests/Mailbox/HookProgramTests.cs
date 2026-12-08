using System.Runtime.CompilerServices;
using System.Text.Json;
using Theseus.Core.Abstractions;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Stopping;

namespace Theseus.Tests.Mailbox;

/// <summary>
/// The hook's whole behaviour, fed the payload Claude Code sends on each event. The fixtures hold the
/// keys each event was seen to carry, with synthetic values.
/// </summary>
[TestFixture]
public class HookProgramTests
{
    private const string Card = "contact-forms";
    private const string SessionId = "11111111-2222-3333-4444-555555555555";
    private const string LaunchId = "0123456789abcdef0123456789abcdef";
    private const string Note = "sample.note";
    private const string MidTurn = "sample.event";

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private string _data = string.Empty;
    private TheseusPaths _paths = null!;
    private FileSessionMailbox _mailbox = null!;
    private Dictionary<string, string> _variables = null!;

    [SetUp]
    public void SetUp()
    {
        _data = Path.Combine(Path.GetTempPath(), $"theseus-hook-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_data);
        _paths = new TheseusPaths(_data, Path.Combine(_data, "claude-home"));

        MessageKinds kinds = new();
        kinds.Register(new MessageKindInfo(Note, MessageUrgency.Normal, DeliverMidTurn: false));
        kinds.Register(new MessageKindInfo(MidTurn, MessageUrgency.Normal, DeliverMidTurn: true));
        _mailbox = new FileSessionMailbox(_paths.MailboxRoot, kinds);

        _variables = new Dictionary<string, string>
        {
            [TheseusPaths.DataVariable] = _data,
            [LaunchComposer.CardVariable] = Card,
            [LaunchComposer.LaunchVariable] = LaunchId,
        };
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_data, recursive: true);

    [Test]
    public async Task Run_OnStop_BlocksTheTurnWithTheStopOnStandardError()
    {
        SessionMessage stop = await EnqueueStop();

        StopHookDelivery delivery = Run("Stop");

        Assert.Multiple(() =>
        {
            Assert.That(delivery.ExitCode, Is.EqualTo(2));
            Assert.That(delivery.StandardError, Is.EqualTo($"[board:{stop.Id}] Write a handoff and stop."));
            Assert.That(delivery.StandardOutput, Is.Empty);
            Assert.That(_mailbox.Delivered(Card).Single().HookEvent, Is.EqualTo("Stop"));
        });
    }

    [Test]
    public async Task Run_OnStop_LeavesAMessageThatMayNotBlockTheEndOfATurn()
    {
        await Enqueue(Note, "A note from another card.");

        Assert.That(Run("Stop"), Is.EqualTo(StopHookDelivery.Silent));
        Assert.That(_mailbox.Pending(Card), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Run_OnStop_DeclinesInsideATurnAStopHookAlreadyExtended()
    {
        await EnqueueStop();

        Assert.That(Run("StopHookActive"), Is.EqualTo(StopHookDelivery.Silent));
        Assert.That(_mailbox.Pending(Card), Has.Count.EqualTo(1), "declining must not consume the request");
    }

    [TestCase("SubagentStop")]
    [TestCase("PostToolUseInSubagent")]
    public async Task Run_NeverDeliversToASubAgent(string fixture)
    {
        await EnqueueStop();
        await Enqueue(MidTurn, "The build finished.");

        Assert.That(Run(fixture), Is.EqualTo(StopHookDelivery.Silent));
        Assert.That(_mailbox.Pending(Card), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Run_OnUserPromptSubmit_DeliversEverythingAsAdditionalContextOldestFirst()
    {
        SessionMessage note = await Enqueue(Note, "A note from another card.", Now);
        SessionMessage stop = await EnqueueStop(Now.AddSeconds(1));

        StopHookDelivery delivery = Run("UserPromptSubmit");

        Assert.Multiple(() =>
        {
            Assert.That(delivery.ExitCode, Is.Zero);
            Assert.That(delivery.StandardError, Is.Empty);
            Assert.That(Context(delivery, "UserPromptSubmit"), Is.EqualTo(
                $"[board:{note.Id}] A note from another card.\n\n[board:{stop.Id}] Write a handoff and stop."));
        });
    }

    [Test]
    public async Task Run_OnPostToolUse_DeliversOnlyKindsAllowedMidTurn()
    {
        await Enqueue(Note, "A note from another card.", Now);
        SessionMessage finished = await Enqueue(MidTurn, "The build finished.", Now.AddSeconds(1));

        StopHookDelivery delivery = Run("PostToolUse");

        Assert.Multiple(() =>
        {
            Assert.That(Context(delivery, "PostToolUse"), Is.EqualTo($"[board:{finished.Id}] The build finished."));
            Assert.That(_mailbox.Pending(Card).Single().Kind, Is.EqualTo(Note));
        });
    }

    [Test]
    public void Run_OnPostToolUse_SaysNothingWhenTheMailboxIsEmpty()
    {
        Assert.That(Run("PostToolUse"), Is.EqualTo(StopHookDelivery.Silent));
    }

    [Test]
    public async Task Run_OnSessionStart_DeliversAndRecordsTheSessionItSaw()
    {
        SessionMessage note = await Enqueue(Note, "A note from another card.");

        StopHookDelivery delivery = Run("SessionStart");

        SessionSeen seen = new SessionsSeen(_paths.SessionsSeenDirectory).Find(LaunchId)!;

        Assert.Multiple(() =>
        {
            Assert.That(Context(delivery, "SessionStart"), Is.EqualTo($"[board:{note.Id}] A note from another card."));
            Assert.That(seen, Is.EqualTo(new SessionSeen(SessionId, "startup", Card, LaunchId, Now)));
        });
    }

    [Test]
    public async Task Run_OnSessionStart_LeavesAStopWaiting()
    {
        await EnqueueStop();

        Assert.That(Run("SessionStart"), Is.EqualTo(StopHookDelivery.Silent));
        Assert.That(_mailbox.Pending(Card), Has.Count.EqualTo(1));
    }

    [Test]
    public void Run_OnSessionStart_FilesTheReceiptUnderTheSessionWhenThereIsNoLaunch()
    {
        _variables.Remove(LaunchComposer.LaunchVariable);

        Run("SessionStart");

        Assert.That(new SessionsSeen(_paths.SessionsSeenDirectory).Find(SessionId)?.LaunchId, Is.Null);
        Assert.That(new SessionsSeen(_paths.SessionsSeenDirectory).Find(SessionId)?.SessionId, Is.EqualTo(SessionId));
    }

    [Test]
    public async Task Run_FindsTheCardInTheSessionIndexWhenTheEnvironmentDoesNotNameIt()
    {
        _variables.Remove(LaunchComposer.CardVariable);
        new SessionIndex(_paths.SessionIndexDirectory).Write(new SessionIndexEntry(SessionId, Card, null, false, Now));
        await EnqueueStop();

        Assert.That(Run("Stop").ExitCode, Is.EqualTo(2));
    }

    [Test]
    public async Task Run_DoesNothingWhenNeitherTheEnvironmentNorTheIndexNamesACard()
    {
        _variables.Remove(LaunchComposer.CardVariable);
        await EnqueueStop();

        Assert.Multiple(() =>
        {
            Assert.That(Run("Stop"), Is.EqualTo(StopHookDelivery.Silent));
            Assert.That(Run("SessionStart"), Is.EqualTo(StopHookDelivery.Silent));
            Assert.That(Directory.Exists(_paths.SessionsSeenDirectory), Is.False);
            Assert.That(_mailbox.Pending(Card), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Run_DoesNothingForACardNameThatCouldLeaveTheMailbox()
    {
        _variables[LaunchComposer.CardVariable] = @"..\contact-forms";
        await EnqueueStop();

        Assert.That(Run("Stop"), Is.EqualTo(StopHookDelivery.Silent));
    }

    [Test]
    public async Task Run_WithNoMode_DeliversSoAHookRegisteredByHandKeepsWorking()
    {
        await EnqueueStop();

        StopHookDelivery delivery = HookProgram.Run([], () => Fixture("Stop"), Variable, Now);

        Assert.That(delivery.ExitCode, Is.EqualTo(2));
    }

    [Test]
    public void Run_InGuardMode_SaysItIsNotImplementedWithoutBlocking()
    {
        StopHookDelivery delivery = HookProgram.Run(["guard", "--lock", "sample"], () => Fixture("Stop"), Variable, Now);

        Assert.Multiple(() =>
        {
            Assert.That(delivery.StandardError, Does.Contain("not implemented"));
            Assert.That(delivery.ExitCode, Is.EqualTo(1), "exit 2 would block the session");
        });
    }

    [Test]
    public void Run_InAnUnknownMode_NamesTheModesWithoutBlocking()
    {
        StopHookDelivery delivery = HookProgram.Run(["sample"], () => Fixture("Stop"), Variable, Now);

        Assert.Multiple(() =>
        {
            Assert.That(delivery.StandardError, Does.Contain("deliver").And.Contain("guard"));
            Assert.That(delivery.ExitCode, Is.EqualTo(1));
        });
    }

    [TestCase("")]
    [TestCase("not json")]
    [TestCase("[]")]
    [TestCase("""{"hook_event_name":"Stop"}""")]
    [TestCase("""{"session_id":"..\\..\\elsewhere","hook_event_name":"Stop"}""")]
    public void Run_SaysNothingForInputItCannotUse(string input)
    {
        Assert.That(HookProgram.Run(["deliver"], () => input, Variable, Now), Is.EqualTo(StopHookDelivery.Silent));
    }

    [Test]
    public void Run_ToleratesAByteOrderMarkAheadOfThePayload()
    {
        Run("SessionStart", prefix: "﻿");

        Assert.That(new SessionsSeen(_paths.SessionsSeenDirectory).Find(LaunchId), Is.Not.Null);
    }

    [Test]
    public void Run_WhenItFails_ExitsZeroAndWritesTheErrorToTheLog()
    {
        File.WriteAllText(_paths.SessionsSeenDirectory, "a file where the receipts folder should be");

        StopHookDelivery delivery = Run("SessionStart");

        Assert.Multiple(() =>
        {
            Assert.That(delivery, Is.EqualTo(StopHookDelivery.Silent));
            Assert.That(File.ReadAllText(_paths.HookErrorLogFile), Does.Contain("Exception"));
        });
    }

    [Test]
    public void Run_WhenTheDataFolderIsNotAPath_StillExitsZero()
    {
        _variables[TheseusPaths.DataVariable] = "relative";

        Assert.That(Run("Stop"), Is.EqualTo(StopHookDelivery.Silent));
    }

    private StopHookDelivery Run(string fixture, string prefix = "") =>
        HookProgram.Run([HookProgram.DeliverMode], () => prefix + Fixture(fixture), Variable, Now);

    private string? Variable(string name) => _variables.GetValueOrDefault(name);

    private Task<SessionMessage> EnqueueStop(DateTimeOffset? created = null) =>
        Enqueue(MessageKinds.Stop, "Write a handoff and stop.", created, SessionId);

    private async Task<SessionMessage> Enqueue(string kind, string text, DateTimeOffset? created = null, string? sessionId = null)
    {
        SessionMessage message = new(SessionMessage.NewId(), Card, sessionId, kind, text, created ?? Now,
            Now.AddHours(4), MessageUrgency.Normal, null);

        await _mailbox.EnqueueAsync(message, CancellationToken.None);

        return message;
    }

    private static string Context(StopHookDelivery delivery, string hookEvent)
    {
        using JsonDocument document = JsonDocument.Parse(delivery.StandardOutput);
        JsonElement output = document.RootElement.GetProperty("hookSpecificOutput");

        Assert.That(output.GetProperty("hookEventName").GetString(), Is.EqualTo(hookEvent));

        return output.GetProperty("additionalContext").GetString()!;
    }

    private static string Fixture(string name, [CallerFilePath] string sourceFile = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(sourceFile)!, "Fixtures", $"{name}.json"));
}
