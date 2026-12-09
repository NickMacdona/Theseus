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

    public TimeSpan EchoWindow => TimeSpan.FromHours(EchoWindowHours);

    public TimeSpan ClosedRetention => TimeSpan.FromDays(ClosedRetentionDays);

    /// <exception cref="InvalidOperationException">A value is not usable; the message names it.</exception>
    public ReviewDeliverFrom Validate(string path)
    {
        if (EchoWindowHours <= 0 || EchoMaxFingerprints <= 0 || ClosedRetentionDays <= 0)
        {
            throw new InvalidOperationException(
                $"{path}: echoWindowHours, echoMaxFingerprints and closedRetentionDays must be positive.");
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
