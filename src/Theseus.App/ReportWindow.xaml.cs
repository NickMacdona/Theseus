using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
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
            FlowDocument document = MarkdownRenderer.Render(_model.Blocks);
            List<DiagramView> diagrams = DiagramsIn(document);
            _model.DiagramsWaiting = diagrams.Count(diagram => !diagram.IsResolved);

            foreach (DiagramView diagram in diagrams)
            {
                diagram.Resolved += (_, _) =>
                {
                    _model.DiagramsWaiting--;
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(CheckTheEnd));
                };
            }

            ReportView.Document = document;
        }
    }

    private static List<DiagramView> DiagramsIn(FlowDocument document) =>
        [.. document.Blocks.OfType<BlockUIContainer>().Select(container => container.Child).OfType<DiagramView>()];

    // The report's end has been in view; a report that fits reaches here as soon as it is laid out. A diagram drawn moves
    // the end, so the end counts only once every diagram is drawn or shown as code; drawing one lays the report out again.
    private void OnScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is ScrollViewer scroller && scroller.IsDescendantOf(ReportView))
        {
            CheckTheEnd(scroller);
        }
    }

    private void CheckTheEnd()
    {
        if (ReportView.Template?.FindName("PART_ContentHost", ReportView) is ScrollViewer scroller)
        {
            CheckTheEnd(scroller);
        }
    }

    private void CheckTheEnd(ScrollViewer scroller)
    {
        if (_model.IsLoaded && _model.DiagramsWaiting == 0 && scroller.ExtentHeight > 0
            && scroller.VerticalOffset + scroller.ViewportHeight >= scroller.ExtentHeight - 1)
        {
            _model.HasReadToEnd = true;
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
