using System.Text;
using Theseus.Model.Questions;
using Theseus.Model.Status;
using Theseus.Model.Stopping;

namespace Theseus.Hook;

/// <summary>
/// One run of the hook: one event from one Claude Code session.
///
/// It runs on every turn of every Claude Code session on the machine, including sessions that have nothing to do with
/// Theseus. It must be quick, and it must be silent about everything except a request genuinely waiting: a session
/// should never learn from its own hooks that Theseus is installed, let alone installed badly. Every failure is
/// therefore reported to the session as nothing to say, and recorded in the failure log instead. Delivering is the one
/// case that speaks, and on a Stop event speaking means exiting 2: the session is refused its ending, and reads standard
/// error as what to do instead.
/// </summary>
public sealed class HookRun
{
    private readonly HookFolders _folders;
    private readonly HookFailureLog _failures;
    private readonly Func<DateTimeOffset> _now;

    /// <summary>Creates a run over the given folders, recording failures in the given log.</summary>
    public HookRun(HookFolders folders, HookFailureLog failures, Func<DateTimeOffset> now)
    {
        _folders = folders;
        _failures = failures;
        _now = now;
    }

    /// <summary>Opens standard input, reads the event from it, answers it, and returns the exit code.</summary>
    public int Run(IReadOnlyList<string> args, Func<Stream> openInput, TextWriter standardOutput, TextWriter standardError)
    {
        try
        {
            using Stream standardInput = openInput();

            return Answer(args, standardInput, standardOutput, standardError);
        }
        catch (Exception exception)
        {
            _failures.Record(exception, "The hook", _now());

            return 0;
        }
    }

    private int Answer(IReadOnlyList<string> args, Stream standardInput, TextWriter standardOutput, TextWriter standardError)
    {
        // Decode the bytes as UTF-8 and drop any preamble, rather than taking Console.In, whose decoding
        // follows the console's code page: a byte-order mark arrives as three mojibake characters that
        // way, which no amount of trimming for the one character it should have been will remove.
        using MemoryStream received = new();

        standardInput.CopyTo(received);

        ReadOnlySpan<byte> bytes = new(received.GetBuffer(), 0, (int)received.Length);
        ReadOnlySpan<byte> preamble = Encoding.UTF8.Preamble;

        if (bytes.StartsWith(preamble))
        {
            bytes = bytes[preamble.Length..];
        }

        string text = Encoding.UTF8.GetString(bytes);
        StopHookInput? input = StopHookInput.Parse(text);

        if (input?.SessionId is not { } sessionId)
        {
            return 0;
        }

        // Registered with this argument only in an unattended card's own settings, on the question tool and on Stop.
        // The user's own Stop hook runs beside it and does everything else, so this does nothing else; a turn that is being
        // asked to stop is left to that.
        if (args.Contains(UnattendedHook.Argument))
        {
            if (input.HookEventName == "PreToolUse")
            {
                if (UnattendedHook.PreToolUseReply(StatusHook.ToolName(text)) is { } refused)
                {
                    standardOutput.Write(refused);
                }

                return 0;
            }

            StopRequestStore stops = new(_folders.StopRequests);

            if (stops.Waiting(sessionId) is null && stops.Delivered(sessionId) is null
                && new StopRequestStore(_folders.Tells).Waiting(sessionId) is null
                && UnattendedHook.StopRefusal(input, TranscriptTail.Read) is { } refusal)
            {
                standardError.Write(refusal);

                return 2;
            }

            return 0;
        }

        // Registered only for the sessions Theseus launches, and only on its own tools: a call made while
        // Theseus is down is answered with why, rather than failing to connect with nothing said.
        if (input.HookEventName == "PreToolUse")
        {
            if (StatusHook.PreToolUseReply(StatusHook.ToolName(text), TheseusStatusFile.Read(_folders.StatusFile), TheseusStatusFile.IsRunning,
                    TimeZoneInfo.Local) is { } refusal)
            {
                standardOutput.Write(refusal);
            }

            return 0;
        }

        // Registered only for the sessions Theseus launches, on the prompts that stop one: what is asked, for the board.
        if (input.HookEventName == "Notification")
        {
            HookPrompt.OnEvent(input, new HookPromptView(Sink()), _now());

            return 0;
        }

        // A stop request first, else something the owner's board action tells it, each decided before it is
        // claimed: claiming first and then declining, on a subagent's turn or one a stop hook already extended, would
        // consume it and leave the session that was meant to have it none the wiser.
        StopRequestStore tells = new(_folders.Tells);
        PendingStopRequest? request = HookTurn.Deliver(input, new StopRequestStore(_folders.StopRequests), tells, _now());

        // The owner typing answers the tab's open question; a turn ending on a question asked only in prose leaves a guess
        // for the board. Kept apart so nothing it does can stop a delivery.
        try
        {
            HookQuestion.OnEvent(input, new HookQuestionView(new OwnerQuestionStore(_folders.OwnerQuestions), Sink()), TranscriptTail.Read,
                _now(), delivered: request is not null, tellWaiting: id => tells.Waiting(id) is not null);
        }
        catch (Exception exception)
        {
            _failures.Record(exception, "Recording the session's question", _now());
        }

        try
        {
            HookPrompt.OnEvent(input, new HookPromptView(Sink()), _now());
        }
        catch (Exception exception)
        {
            _failures.Record(exception, "Recording the session's prompt", _now());
        }

        if (request is null)
        {
            // A session Theseus launched is told, once, if Theseus has stopped or
            // restarted since it last looked: it cannot be told by Theseus itself once Theseus is gone.
            if (input.HookEventName == "UserPromptSubmit"
                && StatusHook.PromptReply(sessionId, new StatusSeenStore(_folders.StatusSeen), TheseusStatusFile.Read(_folders.StatusFile),
                    TheseusStatusFile.IsRunning, TimeZoneInfo.Local) is { } notice)
            {
                standardOutput.Write(notice);
            }

            return 0;
        }

        StopHookDelivery delivery = StopHookDelivery.For(input.HookEventName, request.Text);

        standardOutput.Write(delivery.StandardOutput);
        standardError.Write(delivery.StandardError);

        return delivery.ExitCode;
    }

    private HookFactSink Sink() => new(new HookInbox(_folders.OwnerQuestions), _now());
}
