using System.Text.Json;
using System.Text.Json.Serialization;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Persistence;

namespace Theseus.Core.Features;

/// <summary>Feature settings as <c>&lt;features directory&gt;/&lt;feature&gt;.json</c>.</summary>
public sealed class FeatureSettings : IFeatureSettings
{
    // A property the record does not have is refused, so a mistyped name cannot fall back to a default unnoticed.
    private static readonly JsonSerializerOptions Strict = new(TheseusJson.Readable)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private readonly string _directory;
    private readonly HashSet<string> _reportedMissing = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    /// <exception cref="ArgumentException">The directory is not a full path.</exception>
    public FeatureSettings(string featuresDirectory)
    {
        if (!Path.IsPathFullyQualified(featuresDirectory))
        {
            throw new ArgumentException(
                $"The feature settings directory '{featuresDirectory}' is not a full path.", nameof(featuresDirectory));
        }

        _directory = Path.GetFullPath(featuresDirectory);
    }

    /// <inheritdoc />
    public string PathFor(string feature) =>
        Path.Combine(_directory, CardPaths.Checked(feature, "feature name") + ".json");

    /// <inheritdoc />
    public T Read<T>(string feature)
        where T : class, new()
    {
        string path = PathFor(feature);
        string text;

        try
        {
            text = AtomicFile.ReadAllText(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            ReportMissing(feature, path);

            return new T();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new FeatureSettingsException(path,
                $"The settings file {path} could not be read: {exception.Message}", exception);
        }

        try
        {
            return JsonSerializer.Deserialize<T>(text, Strict)
                   ?? throw new FeatureSettingsException(path, $"The settings file {path} holds null, not settings.");
        }
        catch (JsonException exception)
        {
            throw new FeatureSettingsException(path,
                $"The settings file {path} is not valid for {typeof(T).Name}: {exception.Message}", exception);
        }
    }

    /// <inheritdoc />
    public async Task WriteAsync<T>(string feature, T value, CancellationToken cancellationToken)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(value);

        string path = PathFor(feature);
        string text = JsonSerializer.Serialize(value, TheseusJson.Readable);

        using IDisposable gate = await CardFileGate.EnterAsync(path, cancellationToken).ConfigureAwait(false);

        try
        {
            await Task.Run(() => AtomicFile.WriteAllText(path, text), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The atomic write leaves its temporary file behind when the final move is refused.
            File.Delete(path + ".tmp");

            throw;
        }
    }

    private void ReportMissing(string feature, string path)
    {
        lock (_gate)
        {
            if (!_reportedMissing.Add(feature))
            {
                return;
            }
        }

        TheseusLog.Information("No settings file for the feature {Feature}, so it runs on defaults. To change them, create {Path}",
            feature, path);
    }
}
