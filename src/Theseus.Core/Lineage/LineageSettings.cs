using Theseus.Core.Features;

namespace Theseus.Core.Lineage;

/// <summary>The lineage feature's machine-level settings, in <c>features/lineage.json</c>.</summary>
public sealed class LineageSettings
{
    public const string FeatureName = "lineage";

    public const int DefaultForkStartTimeoutSeconds = 60;

    /// <summary>A file a session is pointed at when the owner asks for a tidy. Unset sends the fact alone.</summary>
    public string? TidyGuide { get; init; }

    /// <summary>The size of the context window, for showing a percentage beside a token count. Unset shows tokens only.</summary>
    public long? ContextWindowTokens { get; init; }

    /// <summary>How long a split waits for one fork's session start before it moves to the next.</summary>
    public int ForkStartTimeoutSeconds { get; init; } = DefaultForkStartTimeoutSeconds;

    [System.Text.Json.Serialization.JsonIgnore]
    public TimeSpan ForkStartTimeout => TimeSpan.FromSeconds(ForkStartTimeoutSeconds);

    /// <exception cref="FeatureSettingsException">A value cannot be used. The message names the file and the property.</exception>
    public LineageSettings Validated(string settingsPath, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(fileExists);

        if (TidyGuide is not null)
        {
            if (!Path.IsPathFullyQualified(TidyGuide))
            {
                throw new FeatureSettingsException(settingsPath,
                    $"The settings file {settingsPath} sets TidyGuide to '{TidyGuide}', which is not a full path.");
            }

            if (!fileExists(TidyGuide))
            {
                throw new FeatureSettingsException(settingsPath,
                    $"The settings file {settingsPath} sets TidyGuide to {TidyGuide}, which does not exist.");
            }
        }

        if (ContextWindowTokens is <= 0)
        {
            throw new FeatureSettingsException(settingsPath,
                $"The settings file {settingsPath} sets ContextWindowTokens to {ContextWindowTokens}; it must be above zero.");
        }

        if (ForkStartTimeoutSeconds <= 0)
        {
            throw new FeatureSettingsException(settingsPath,
                $"The settings file {settingsPath} sets ForkStartTimeoutSeconds to {ForkStartTimeoutSeconds}; it must be above zero.");
        }

        return this;
    }
}
