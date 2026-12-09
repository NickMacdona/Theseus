using Theseus.Core.Abstractions;
using Theseus.Core.Pack;

namespace Theseus.Core.AgentTime;

public enum TimePostKind
{
    Posted,
    Refused,
    UnexpectedOutput,
    NonZeroExit,
    TimedOut,
    CouldNotStart,
    AlreadyPosted,
    NothingToPost,
    UnknownExport,
}

/// <summary>How a post ended, in words for the owner. Only <see cref="TimePostKind.Posted"/> marks the export as posted.</summary>
public sealed record TimePostOutcome(TimePostKind Kind, string Text, string? Url);

/// <summary>
/// Hands an export document to the pack's <c>time.post</c> action, when the loaded pack declares
/// one. What the action does with it is the pack's business; nothing here knows of any tracker.
/// </summary>
public sealed class TimePoster
{
    public const string ActionName = "time.post";

    private readonly PackAction? _action;
    private readonly IPackActionRunner _runner;
    private readonly TimeExportLedger _ledger;
    private readonly ISystemClock _clock;

    public TimePoster(PackBinding pack, IPackActionRunner runner, TimeExportLedger ledger, ISystemClock clock)
    {
        ArgumentNullException.ThrowIfNull(pack);

        _runner = runner;
        _ledger = ledger;
        _clock = clock;

        (_action, Availability) = pack switch
        {
            PackBinding.Loaded loaded when loaded.Manifest.Actions.FirstOrDefault(action => action.Name == ActionName) is { } action =>
                (action, $"Post runs the action {ActionName} of the pack {loaded.Manifest.Name}."),
            PackBinding.Loaded loaded =>
                ((PackAction?)null, $"Posting is not configured: the pack {loaded.Manifest.Name} declares no action named {ActionName}."),
            PackBinding.Invalid invalid =>
                (null, $"Posting is unavailable: the pack at {invalid.Directory} is invalid."),
            _ => (null, $"Posting is not configured: no pack is loaded. A pack offers it by declaring an action named {ActionName}."),
        };
    }

    public bool IsAvailable => _action is not null;

    /// <summary>One line saying what Post does, or why there is no Post.</summary>
    public string Availability { get; }

    /// <exception cref="InvalidOperationException">No <c>time.post</c> action is available.</exception>
    public async Task<TimePostOutcome> PostAsync(string exportId, CancellationToken cancellationToken)
    {
        if (_action is not { } action)
        {
            throw new InvalidOperationException(Availability);
        }

        ExportLedgerData ledger = await _ledger.ReadAsync(cancellationToken).ConfigureAwait(false);

        if (ledger.Exports.FirstOrDefault(export => export.Id == exportId) is not { } record)
        {
            return new TimePostOutcome(TimePostKind.UnknownExport, $"There is no export {exportId} to post.", null);
        }

        if (record.Posted is { } posted)
        {
            return new TimePostOutcome(TimePostKind.AlreadyPosted,
                $"Export {exportId} was already posted at {posted.AtUtc:u}: {posted.Message}", posted.Url);
        }

        if (record.Entries == 0)
        {
            return new TimePostOutcome(TimePostKind.NothingToPost, $"Export {exportId} has no entries to post.", null);
        }

        string document = await File.ReadAllTextAsync(record.File, cancellationToken).ConfigureAwait(false);
        PackActionResult result = await _runner.RunAsync(action, document, cancellationToken).ConfigureAwait(false);
        TimePostOutcome outcome = Describe(result);
        DateTimeOffset now = _clock.UtcNow;

        await _ledger.ChangeAsync((data, _) =>
        {
            int index = data.Exports.FindIndex(export => export.Id == exportId);

            if (index >= 0)
            {
                data.Exports[index] = data.Exports[index] with
                {
                    Posted = outcome.Kind == TimePostKind.Posted ? new ExportPosted(now, outcome.Text, outcome.Url) : null,
                    LastPostOutcome = outcome.Text,
                };
            }

            return Task.FromResult(index);
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    private static TimePostOutcome Describe(PackActionResult result) => result switch
    {
        PackActionResult.Ok ok => new TimePostOutcome(TimePostKind.Posted, $"Posted: {ok.Message}", ok.Url),
        PackActionResult.NotOk notOk => new TimePostOutcome(TimePostKind.Refused, $"Not posted, the action said: {notOk.Message}", notOk.Url),
        PackActionResult.UnexpectedOutput unexpected => new TimePostOutcome(TimePostKind.UnexpectedOutput,
            $"Not marked as posted: the action's output was not understood. {unexpected.Reason}", null),
        PackActionResult.NonZeroExit exit => new TimePostOutcome(TimePostKind.NonZeroExit,
            $"Not posted: the action exited with code {exit.ExitCode}. {LastLine(exit.StandardError)}".TrimEnd(), null),
        PackActionResult.TimedOut timedOut => new TimePostOutcome(TimePostKind.TimedOut,
            $"Not marked as posted: the action was stopped after {timedOut.Timeout.TotalSeconds:0} seconds without finishing.", null),
        PackActionResult.CouldNotStart couldNotStart => new TimePostOutcome(TimePostKind.CouldNotStart,
            $"Not posted: the action could not be started. {couldNotStart.Reason}", null),
        _ => throw new InvalidOperationException($"An action ended in a way this build does not know: {result.GetType().Name}."),
    };

    private static string LastLine(string text) =>
        text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? string.Empty;
}
