using Theseus.Core.Abstractions;
using Theseus.Core.Domain;
using Theseus.Core.Messaging;

namespace Theseus.Tests.Messaging;

[TestFixture]
public class RunRecordingLaunchSinkTests
{
    private const string Ticket = "t-1";
    private const string SessionId = "3f2b1c40-9d5e-4a10-8b77-2c9e1d4a55aa";
    private const string MintedId = "99999999-2222-3333-4444-555555555555";

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private RecordingRunLog _runs = null!;
    private RecordingSink _inner = null!;
    private List<(string Ticket, string Workstream, Guid Run)> _changed = null!;
    private RunRecordingLaunchSink _sink = null!;

    [SetUp]
    public void SetUp()
    {
        _runs = new RecordingRunLog();
        _inner = new RecordingSink();
        _changed = [];
        _sink = new RunRecordingLaunchSink(_inner, _runs, new FixedClock(Now),
            (ticket, workstream, run) => _changed.Add((ticket, workstream, run)));
    }

    [Test]
    public void Reminted_RecordsARunUnderTheNewIdentifierSoTheSessionCanBeFound()
    {
        SessionRun launched = Run();
        _sink.Expect(Ticket, launched);

        _sink.Reminted(Ticket, new RemintedPayload(SessionId, MintedId, "Resume exited 1."));

        SessionRun reminted = _runs.Runs.Single();

        Assert.Multiple(() =>
        {
            Assert.That(reminted.ClaudeSessionId, Is.EqualTo(MintedId));
            Assert.That(reminted.Id, Is.Not.EqualTo(launched.Id));
            Assert.That(reminted.LaunchMode, Is.EqualTo(SessionLaunchMode.FirstRun));
            Assert.That(reminted.WorkstreamKey, Is.EqualTo("contact-forms"));
            Assert.That(reminted.StartedUtc, Is.EqualTo(Now));
        });
    }

    [Test]
    public void Reminted_EndsTheRunOfTheAbandonedIdentifier()
    {
        SessionRun launched = Run();
        _sink.Expect(Ticket, launched);

        _sink.Reminted(Ticket, new RemintedPayload(SessionId, MintedId, "Resume exited 1."));

        Assert.That(_runs.Ends.Single(), Is.EqualTo(new RunEnd(launched.Id, Now, null, SessionExitReason.CrashedOrKilled)));
    }

    [Test]
    public void Reminted_TellsWhoeverTracksTheTicketWhichRunItNowBelongsTo()
    {
        _sink.Expect(Ticket, Run());

        _sink.Reminted(Ticket, new RemintedPayload(SessionId, MintedId, "Resume exited 1."));

        Assert.That(_changed.Single(), Is.EqualTo((Ticket, "contact-forms", _runs.Runs.Single().Id)));
    }

    [Test]
    public void Reminted_StillReachesTheInnerSink()
    {
        _sink.Expect(Ticket, Run());

        _sink.Reminted(Ticket, new RemintedPayload(SessionId, MintedId, "Resume exited 1."));

        Assert.That(_inner.Calls, Is.EqualTo(new[] { $"Reminted {Ticket} {MintedId}" }));
    }

    [Test]
    public void Reminted_ForATicketItWasNeverToldAbout_OnlyPassesTheReportOn()
    {
        _sink.Reminted("unknown", new RemintedPayload(SessionId, MintedId, "Resume exited 1."));

        Assert.Multiple(() =>
        {
            Assert.That(_runs.Runs, Is.Empty);
            Assert.That(_runs.Ends, Is.Empty);
            Assert.That(_inner.Calls, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void LaunchFailed_EndsTheRunAsNeverStartedAndPassesTheReasonOn()
    {
        SessionRun launched = Run();
        _sink.Expect(Ticket, launched);

        _sink.LaunchFailed(Ticket, "Could not start the launch wrapper.");

        Assert.Multiple(() =>
        {
            Assert.That(_runs.Ends.Single(), Is.EqualTo(new RunEnd(launched.Id, Now, null, SessionExitReason.NeverStarted)
            {
                Failure = "Could not start the launch wrapper.",
            }));
            Assert.That(_inner.Calls, Is.EqualTo(new[] { $"Refused {Ticket} Could not start the launch wrapper." }),
                "a sink that does not handle a failed launch sees it as a launch that never ran");
        });
    }

    [Test]
    public void Disconnected_ForgetsTheTicket()
    {
        _sink.Expect(Ticket, Run());
        _sink.Disconnected(Ticket);

        _sink.Reminted(Ticket, new RemintedPayload(SessionId, MintedId, "Resume exited 1."));

        Assert.That(_runs.Runs, Is.Empty);
    }

    private static SessionRun Run() =>
        new(Guid.NewGuid(), SessionId, "contact-forms", @"C:\work\repo", null, SessionLaunchMode.Resume, "Carry on.",
            "Contact form validation", "#C0392B", Now.AddMinutes(-1), null, null, null, null, SessionExitReason.Unknown);

    private sealed class FixedClock(DateTimeOffset now) : ISystemClock
    {
        public DateTimeOffset UtcNow { get; } = now;
    }

    private sealed class RecordingRunLog : IRunLog
    {
        public List<SessionRun> Runs { get; } = [];

        public List<RunEnd> Ends { get; } = [];

        public void Append(SessionRun run) => Runs.Add(run);

        public void AppendEnd(RunEnd end) => Ends.Add(end);

        public IReadOnlyList<SessionRun> Read() => Runs;
    }

    private sealed class RecordingSink : ILaunchEventSink
    {
        public List<string> Calls { get; } = [];

        public void ShimConnected(string ticket, int shimProcessId) => Calls.Add($"Connected {ticket}");

        public void TicketRefused(string ticket, string reason) => Calls.Add($"Refused {ticket} {reason}");

        public void TicketLapsed(string ticket, string workstreamKey) => Calls.Add($"Lapsed {ticket}");

        public void Started(string ticket, StartedPayload payload) => Calls.Add($"Started {ticket}");

        public void Reminted(string ticket, RemintedPayload payload) => Calls.Add($"Reminted {ticket} {payload.NewSessionId}");

        public void Exited(string ticket, ExitedPayload payload) => Calls.Add($"Exited {ticket}");

        public void Disconnected(string ticket) => Calls.Add($"Disconnected {ticket}");
    }
}
