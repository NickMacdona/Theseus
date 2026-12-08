using Theseus.Core.Features;

namespace Theseus.App.Features;

/// <summary>Where registered panels and drawer sections reach the window.</summary>
public sealed class ShellRegions
{
    public ShellRegions(IReadOnlyList<PanelRegistration> panels, IReadOnlyList<DrawerSectionRegistration> drawerSections)
    {
        SidePanels = new SidePanelsViewModel(panels);
        DrawerSections = [.. drawerSections.OrderBy(section => section.Order)];
    }

    public static ShellRegions Empty { get; } = new([], []);

    public SidePanelsViewModel SidePanels { get; }

    public IReadOnlyList<DrawerSectionRegistration> DrawerSections { get; }

    public static ShellRegions From(FeatureRegistry registry) =>
        new(registry.Contributions<PanelRegistration>(), registry.Contributions<DrawerSectionRegistration>());
}
