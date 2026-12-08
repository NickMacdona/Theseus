using Theseus.Core.Features;

namespace Theseus.App.Features.Liveness;

internal sealed class LivenessModule : IFeatureModule
{
    public string Name => "Liveness";

    public void Register(FeatureRegistry registry)
    {
    }
}
