namespace Theseus.Core.Pack;

/// <summary>
/// The outcome of loading the configured pack: exactly one of <see cref="None"/>,
/// <see cref="Loaded"/> or <see cref="Invalid"/>. A configured pack that cannot be used is
/// <see cref="Invalid"/>, never <see cref="None"/>: it must be reported, not treated as absent.
/// </summary>
public abstract record PackBinding
{
    private PackBinding()
    {
    }

    public sealed record None : PackBinding
    {
        public static None Instance { get; } = new();
    }

    public sealed record Loaded(PackManifest Manifest) : PackBinding;

    public sealed record Invalid(string Directory, IReadOnlyList<PackError> Errors) : PackBinding;
}
