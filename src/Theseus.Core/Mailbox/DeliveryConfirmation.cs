using System.Text.RegularExpressions;
using Theseus.Core.Transcripts;

namespace Theseus.Core.Mailbox;

/// <summary>
/// Marks a delivered message as seen when its token turns up in the session's transcript, which is
/// the only evidence that what the hook handed over reached the conversation. A line read twice
/// confirms nothing twice: the mailbox keeps the first time a message was seen.
/// </summary>
public sealed partial class DeliveryConfirmation : ITranscriptObserver
{
    private const string TokenStart = "[board:";

    private readonly ISessionMailbox _mailbox;
    private readonly Func<DateTimeOffset> _now;

    public DeliveryConfirmation(ISessionMailbox mailbox, Func<DateTimeOffset> now)
    {
        ArgumentNullException.ThrowIfNull(mailbox);
        ArgumentNullException.ThrowIfNull(now);

        _mailbox = mailbox;
        _now = now;
    }

    public void OnLines(TranscriptSource source, IReadOnlyList<TranscriptLine> lines)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(lines);

        // A sub-agent is never delivered to, so a token in its transcript is a quotation.
        if (source.IsSubAgent)
        {
            return;
        }

        foreach (TranscriptLine line in lines)
        {
            if (!line.Text.Contains(TokenStart, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match token in Token().Matches(line.Text))
            {
                _mailbox.Confirm(token.Groups[1].Value, line.TimestampUtc ?? _now());
            }
        }
    }

    [GeneratedRegex(@"\[board:([A-Za-z0-9][A-Za-z0-9-]{0,63})\]")]
    private static partial Regex Token();
}
