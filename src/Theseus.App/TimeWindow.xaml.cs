using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Win32;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Reporting.Time;

namespace Theseus.App;

/// <summary>
/// The Time window. The Summary's figure columns are built here
/// from the model's chosen measures, because a list view's columns are not in its visual tree and cannot be bound; the
/// column chooser is the column headings' right-click menu, and the Columns button opens the same menu from the keyboard.
/// </summary>
public partial class TimeWindow : Window
{
    private const int FixedColumns = 2;
    private TimeViewModel? _model;
    private string? _sortedBy;
    private ListSortDirection _sortDirection;

    /// <summary>Creates the window.</summary>
    public TimeWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Height = Math.Min(Height, SystemParameters.WorkArea.Height - 80);
        DataContextChanged += (_, _) => Attach(DataContext as TimeViewModel);
        Loaded += (_, _) =>
        {
            FocusFirstRow();
            NameGrippers();
        };
        DetailList.IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(NameGrippers, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // The column headers' resize grips come from the list view's own template, unnamed; a screen reader says "thumb".
    private void NameGrippers()
    {
        foreach (ListView? list in new[] { SummaryList, DetailList })
        {
            foreach (Thumb? gripper in Descendants(list).OfType<Thumb>().Where(thumb => thumb.Name == "PART_HeaderGripper"))
            {
                string? heading = (gripper.TemplatedParent as GridViewColumnHeader)?.Column?.Header switch
                {
                    string text => text,
                    TextBlock block => block.Text,
                    _ => null,
                };
                System.Windows.Automation.AutomationProperties.SetName(gripper,
                    string.IsNullOrEmpty(heading) ? "Resize the column" : $"Resize the {heading} column");
            }
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(parent, index);
            yield return child;

            foreach (DependencyObject below in Descendants(child))
            {
                yield return below;
            }
        }
    }

    private void Attach(TimeViewModel? model)
    {
        if (_model is not null)
        {
            _model.MeasuresChanged -= OnMeasuresChanged;
        }

        _model = model;

        if (model is null)
        {
            return;
        }

        model.MeasuresChanged += OnMeasuresChanged;
        model.AskSavePath ??= AskSavePath;
        model.SetClipboard ??= text => Clipboard.SetText(text);
        BuildColumns();
    }

    private string? AskSavePath(string name, string filter)
    {
        SaveFileDialog dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = name,
            Filter = filter,
            InitialDirectory = DayReportFile.Folder,
            OverwritePrompt = true,
        };

        System.IO.Directory.CreateDirectory(DayReportFile.Folder);

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void OnMeasuresChanged(object? sender, EventArgs e) => BuildColumns();

    private void BuildColumns()
    {
        if (_model is null)
        {
            return;
        }

        while (SummaryGrid.Columns.Count > FixedColumns)
        {
            SummaryGrid.Columns.RemoveAt(FixedColumns);
        }

        foreach (TimeMeasure measure in _model.Measures)
        {
            FrameworkElementFactory text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding($"[{measure}]"));
            text.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Right);

            SummaryGrid.Columns.Add(new GridViewColumn
            {
                Header = new TextBlock { Text = TimeMeasures.Heading(measure), ToolTip = TimeMeasures.Definition(measure) },
                Width = 110,
                CellTemplate = new DataTemplate { VisualTree = text },
            });
        }

        SummaryGrid.ColumnHeaderContextMenu = ChooserMenu();

        if (IsLoaded)
        {
            Dispatcher.BeginInvoke(NameGrippers, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private ContextMenu ChooserMenu()
    {
        ContextMenu menu = new ContextMenu();

        foreach (TimeMeasure measure in TimeMeasures.All)
        {
            menu.Items.Add(new MenuItem
            {
                Header = TimeMeasures.Heading(measure),
                IsCheckable = false,
                IsChecked = _model?.Measures.Contains(measure) ?? false,
                ToolTip = TimeMeasures.Definition(measure),
                Command = _model?.ToggleMeasureCommand,
                CommandParameter = measure,
            });
        }

        return menu;
    }

    private void OnOpenMenu(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.DataContext = DataContext;
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private void OnOpenColumns(object sender, RoutedEventArgs e)
    {
        ContextMenu menu = ChooserMenu();
        menu.PlacementTarget = (UIElement)sender;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void OnSummaryDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SummaryList.SelectedItem is TimeRowViewModel row)
        {
            _model?.DrillInto(row);
        }
    }

    private void OnSummaryKeyDown(object sender, KeyEventArgs e)
    {
        if (SummaryList.SelectedItem is not TimeRowViewModel row)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            _model?.DrillInto(row);
            e.Handled = true;
        }
        else if (e.Key == Key.Space && row.IsTickable)
        {
            row.IsTicked = !row.IsTicked;
            e.Handled = true;
        }
    }

    private void OnDetailKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && DetailList.SelectedItem is TimeDetailRowViewModel row)
        {
            row.IsTicked = !row.IsTicked;
            e.Handled = true;
        }
    }

    // Sorts by the clicked column; a second click on the same column reverses it.
    private void OnDetailHeaderClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader { Column.Header: string heading } || PropertyFor(heading) is not { } property)
        {
            return;
        }

        _sortDirection = _sortedBy == property && _sortDirection == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        _sortedBy = property;
        ICollectionView view = CollectionViewSource.GetDefaultView(DetailList.ItemsSource);
        view.SortDescriptions.Clear();
        view.SortDescriptions.Add(new SortDescription(property, _sortDirection));
    }

    private static string? PropertyFor(string heading) => heading switch
    {
        "Start" => nameof(TimeDetailRowViewModel.Start),
        "End" => nameof(TimeDetailRowViewModel.End),
        "Minutes" => nameof(TimeDetailRowViewModel.Minutes),
        "Clock" => nameof(TimeDetailRowViewModel.Clock),
        "Project" => nameof(TimeDetailRowViewModel.Project),
        "Card" => nameof(TimeDetailRowViewModel.Card),
        "Work item" => nameof(TimeDetailRowViewModel.WorkItem),
        "Stage" => nameof(TimeDetailRowViewModel.Stage),
        "Jira issue" => nameof(TimeDetailRowViewModel.Issue),
        "Filed" => nameof(TimeDetailRowViewModel.Filed),
        _ => null,
    };

    private void FocusFirstRow()
    {
        if (SummaryList.Items.Count == 0)
        {
            SummaryList.Focus();

            return;
        }

        SummaryList.SelectedIndex = 0;
        SummaryList.UpdateLayout();

        if (SummaryList.ItemContainerGenerator.ContainerFromIndex(0) is ListViewItem first)
        {
            first.Focus();
        }
    }
}
