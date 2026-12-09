namespace Theseus.Core.Features;

/// <summary>
/// Machine-level settings a feature keeps for itself, one file per feature. A feature owns exactly
/// one settings record, named after itself, and reads it once at startup in its module's
/// <c>Register</c>; nothing here is for per-refresh reads or for sharing between features.
/// </summary>
public interface IFeatureSettings
{
    /// <summary>The feature's settings, or defaults when it has no file.</summary>
    /// <exception cref="FeatureSettingsException">
    /// The file exists but is not valid for <typeparamref name="T"/>, or names a property it does not have.
    /// </exception>
    T Read<T>(string feature)
        where T : class, new();

    Task WriteAsync<T>(string feature, T value, CancellationToken cancellationToken)
        where T : class;

    string PathFor(string feature);
}
