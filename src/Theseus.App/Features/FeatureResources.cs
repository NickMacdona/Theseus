using System.Windows;
using Theseus.Core.Features;

namespace Theseus.App.Features;

internal static class FeatureResources
{
    /// <summary>
    /// Makes every contributed dictionary visible to the whole application, which is where an
    /// implicit data template has to be for a card, a panel or the drawer to find it by type.
    /// </summary>
    public static void Merge(FeatureRegistry registry, ResourceDictionary application)
    {
        foreach (ResourceDictionary dictionary in registry.Contributions<ResourceDictionary>())
        {
            application.MergedDictionaries.Add(dictionary);
        }
    }
}
