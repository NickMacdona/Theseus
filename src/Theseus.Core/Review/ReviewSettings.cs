namespace Theseus.Core.Review;

public enum ReviewDeliverFrom
{
    Owner,
    Everyone,
}

/// <summary>The review feature's machine-level settings, in <c>features/review.json</c>.</summary>
public sealed class ReviewSettings
{
    public const string FeatureName = "review";

    public const string OwnerWord = "owner";

    public const string EveryoneWord = "everyone";

    /// <summary>Whose new comments are handed to sessions: <c>owner</c> or <c>everyone</c>.</summary>
    public string DeliverFrom { get; init; } = OwnerWord;

    /// <summary>How long what a session sent is remembered for telling its own replies apart.</summary>
    public int EchoWindowHours { get; init; } = 24;

    /// <summary>The most fingerprints kept per card; the oldest go first.</summary>
    public int EchoMaxFingerprints { get; init; } = 4000;

    /// <summary>How long the threads of a merged or abandoned pull request are kept once nothing changes on them.</summary>
    public int ClosedRetentionDays { get; init; } = 14;

    /// <summary>A changed file larger than this many bytes is listed in the review of a card's changes, but its diff is not read.</summary>
    public long DiffMaxFileBytes { get; init; } = DiffLimits.DefaultMaxFileBytes;

    /// <summary>The most diff lines shown for one file; the view says when a file has more.</summary>
    public int DiffMaxRenderedLines { get; init; } = DiffLimits.DefaultMaxRenderedLines;

    /// <summary>The trunk's last fetched commit is dated in the view when it is older than this many days.</summary>
    public int DiffTrunkStaleDays { get; init; } = 7;

    public TimeSpan EchoWindow => TimeSpan.FromHours(EchoWindowHours);

    public DiffLimits DiffLimits => new(DiffMaxFileBytes, DiffMaxRenderedLines);

    public TimeSpan DiffTrunkStale => TimeSpan.FromDays(DiffTrunkStaleDays);

    public TimeSpan ClosedRetention => TimeSpan.FromDays(ClosedRetentionDays);

    /// <exception cref="InvalidOperationException">A value is not usable; the message names it.</exception>
    public ReviewDeliverFrom Validate(string path)
    {
        if (EchoWindowHours <= 0 || EchoMaxFingerprints <= 0 || ClosedRetentionDays <= 0)
        {
            throw new InvalidOperationException(
                $"{path}: echoWindowHours, echoMaxFingerprints and closedRetentionDays must be positive.");
        }

        if (DiffMaxFileBytes <= 0 || DiffMaxRenderedLines <= 0 || DiffTrunkStaleDays <= 0)
        {
            throw new InvalidOperationException(
                $"{path}: diffMaxFileBytes, diffMaxRenderedLines and diffTrunkStaleDays must be positive.");
        }

        return DeliverFrom switch
        {
            OwnerWord => ReviewDeliverFrom.Owner,
            EveryoneWord => ReviewDeliverFrom.Everyone,
            _ => throw new InvalidOperationException(
                $"{path}: deliverFrom is '{DeliverFrom}'; it must be '{OwnerWord}' or '{EveryoneWord}'."),
        };
    }
}
