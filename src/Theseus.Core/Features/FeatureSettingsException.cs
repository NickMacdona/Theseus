namespace Theseus.Core.Features;

/// <summary>A feature's settings file exists but cannot be used. The message names the file.</summary>
public sealed class FeatureSettingsException : Exception
{
    public FeatureSettingsException(string path, string message, Exception? innerException = null)
        : base(message, innerException) => Path = path;

    public string Path { get; }
}
