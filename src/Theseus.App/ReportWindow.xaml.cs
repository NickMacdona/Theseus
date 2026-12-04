using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Theseus.App.Markdown;
using Theseus.App.ViewModels;

namespace Theseus.App;

/// <summary>The Report window: a report drawn, with Accept once its end has been on screen.</summary>
public partial class ReportWindow : Window
{
    private readonly ReportWindowViewModel _model;

    /// <summary>Creates the window on its model.</summary>
    public ReportWindow(ReportWindowViewModel model)
    {
        InitializeComponent();
        _model = model ?? throw new ArgumentNullException(nameof(model));
        DataContext = model;
        ReportView.AddHandler(Hyperlink.RequestNavigateEvent, new RoutedEventHandler((_, e) =>
        {
            if (e is System.Windows.Navigation.RequestNavigateEventArgs navigate)
            {
                MarkdownRenderer.Follow(navigate.Uri);
                e.Handled = true;
            }
        }));
        AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrolled));
        model.PropertyChanged += OnModelChanged;
        Loaded += (_, _) =>
        {
            Draw();
            ReportView.Focus();
        };
    }

    /// <summary>The model it shows.</summary>
    public ReportWindowViewModel Model => _model;

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReportWindowViewModel.Blocks))
        {
            Draw();
        }
    }

    private void Draw()
    {
        if (_model.IsLoaded)
        {
            ReportView.Document = MarkdownRenderer.Render(_model.Blocks);
        }
    }

    // The report's end has been in view; a report that fits reaches here as soon as it is laid out.
    private void OnScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (_model.IsLoaded && e.OriginalSource is ScrollViewer scroller && scroller.IsDescendantOf(ReportView)
            && scroller.ExtentHeight > 0 && scroller.VerticalOffset + scroller.ViewportHeight >= scroller.ExtentHeight - 1)
        {
            _model.HasReadToEnd = true;
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
