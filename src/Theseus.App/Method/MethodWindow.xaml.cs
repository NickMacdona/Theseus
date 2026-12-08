using System.ComponentModel;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Navigation;
using Theseus.App.Markdown;
using Theseus.App.Services;
using Theseus.Model.Layout;
using Theseus.Model.Markdown;
using Theseus.ViewModels.Method;

namespace Theseus.App.Method;

/// <summary>The Method window: the parts of the method on the left, the chosen part drawn on the right.</summary>
public partial class MethodWindow : Window
{
    private readonly MethodViewModel _model;
    private readonly WindowPlacement? _placement;
    private readonly Action<WindowPlacement>? _remember;

    /// <summary>Creates the window over its model, where it was last placed.</summary>
    public MethodWindow(MethodViewModel model, WindowPlacement? placement = null, Action<WindowPlacement>? remember = null)
    {
        ArgumentNullException.ThrowIfNull(model);

        _model = model;
        _placement = placement;
        _remember = remember;
        InitializeComponent();
        DataContext = model;

        PageView.AddHandler(Hyperlink.RequestNavigateEvent, new RoutedEventHandler((_, e) =>
        {
            if (e is RequestNavigateEventArgs navigate && navigate.Uri is { } address && !_model.Follow(address))
            {
                MarkdownRenderer.Follow(address);
            }

            e.Handled = true;
        }));

        _model.PropertyChanged += OnModelChanged;
        SourceInitialized += (_, _) => Restore();
        Closing += OnClosing;
        Loaded += (_, _) =>
        {
            Draw();
            PartList.Focus();
        };
    }

    /// <summary>Draws the part shown.</summary>
    public void Draw()
    {
        PageView.Document = _model.Selected is { } part
            ? MarkdownRenderer.Render(MarkdownParser.Blocks(part.Markdown))
            : new FlowDocument();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MethodViewModel.Selected))
        {
            Draw();
        }
    }

    private void Restore()
    {
        if (WindowPlacementFit.Onto(_placement, Displays.WorkAreas()) is { } placement)
        {
            OwnWindowPlacement.Apply(new WindowInteropHelper(this).Handle, placement);
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _model.PropertyChanged -= OnModelChanged;

        if (_remember is not null && OwnWindowPlacement.Capture(new WindowInteropHelper(this).Handle) is { } placement)
        {
            _remember(placement);
        }
    }
}
