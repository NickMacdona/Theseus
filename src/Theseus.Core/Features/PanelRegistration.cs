namespace Theseus.Core.Features;

/// <summary>
/// A panel in the window's side area. The view model is drawn through a data template looked up
/// by its type, which the contributing feature supplies in a resource dictionary.
/// </summary>
public sealed record PanelRegistration(string Title, int Order, object ViewModel);
