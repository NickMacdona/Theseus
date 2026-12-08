namespace Theseus.Core.Features;

/// <summary>
/// One feature's registration. A module reads the shared services it needs from the registry and
/// adds its own services and contributions; it is listed once, in the application's module list.
/// </summary>
public interface IFeatureModule
{
    string Name { get; }

    void Register(FeatureRegistry registry);
}
