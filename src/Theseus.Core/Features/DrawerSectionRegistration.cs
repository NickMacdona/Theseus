namespace Theseus.Core.Features;

/// <summary>
/// A section under the detail drawer's own content. The view model is drawn through a data
/// template looked up by its type, which the contributing feature supplies in a resource dictionary.
/// </summary>
public sealed record DrawerSectionRegistration(string Title, int Order, object ViewModel);
