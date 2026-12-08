using Theseus.Core.Pack;

namespace Theseus.App.Services;

/// <summary>
/// What the outcome of loading the pack means for the board. A configured pack that failed
/// validation blocks every launch and says why; it is never treated as no pack at all.
/// </summary>
internal static class PackReport
{
    public static string Describe(PackBinding pack) => pack switch
    {
        PackBinding.None => "No pack is configured: pack features are inert and sessions start directly.",
        PackBinding.Loaded loaded => $"Loaded the pack '{loaded.Manifest.Name}' from {loaded.Manifest.Root}.",
        PackBinding.Invalid invalid => Blocking(invalid)!,
        _ => throw new InvalidOperationException($"Unknown pack outcome {pack.GetType().Name}."),
    };

    /// <summary>Why nothing may be launched, listing every error, or null when the pack does not stand in the way.</summary>
    public static string? Blocking(PackBinding pack) => pack is PackBinding.Invalid invalid
        ? $"The pack at {invalid.Directory} is not valid, so nothing can be started until it is fixed or removed in settings. "
          + string.Join(" ", invalid.Errors.Select(error => $"[{error.JsonPath}] {error.Message}"))
        : null;
}
