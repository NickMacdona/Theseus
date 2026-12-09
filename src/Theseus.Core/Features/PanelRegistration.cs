using System.ComponentModel;

namespace Theseus.Core.Features;

/// <summary>
/// A panel in the window's side area. The view model is drawn through a data template looked up
/// by its type, which the contributing feature supplies in a resource dictionary. The title is
/// fixed text, or a <see cref="ChangingTitle"/> the feature keeps and sets.
/// </summary>
public sealed class PanelRegistration : INotifyPropertyChanged
{
    private readonly ChangingTitle _title;

    public PanelRegistration(string title, int order, object viewModel)
        : this(new ChangingTitle(title), order, viewModel)
    {
    }

    public PanelRegistration(ChangingTitle title, int order, object viewModel)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(viewModel);

        _title = title;
        Order = order;
        ViewModel = viewModel;
        _title.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Title => _title.Text;

    public int Order { get; }

    public object ViewModel { get; }
}
