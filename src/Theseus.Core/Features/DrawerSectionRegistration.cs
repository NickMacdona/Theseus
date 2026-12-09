using System.ComponentModel;

namespace Theseus.Core.Features;

/// <summary>
/// A section under the detail drawer's own content. The view model is drawn through a data
/// template looked up by its type, which the contributing feature supplies in a resource dictionary.
/// The title is fixed text, or a <see cref="ChangingTitle"/> the feature keeps and sets.
/// </summary>
public sealed class DrawerSectionRegistration : INotifyPropertyChanged
{
    private readonly ChangingTitle _title;

    public DrawerSectionRegistration(string title, int order, object viewModel)
        : this(new ChangingTitle(title), order, viewModel)
    {
    }

    public DrawerSectionRegistration(ChangingTitle title, int order, object viewModel)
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
