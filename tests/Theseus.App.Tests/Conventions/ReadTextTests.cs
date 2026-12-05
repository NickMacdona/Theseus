using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Xml.Linq;
using Theseus.ViewModels.Primitives;

namespace Theseus.Tests.Conventions;

/// <summary>
/// Text that is there to be read can be selected and copied: drawn in the ReadText style, which Tab passes by, and whose
/// mouse press selects text rather than setting off the row or box it sits in. The count of data-bound text still drawn
/// as a TextBlock is a ratchet, file by file: it may only go down, so new text cannot skip the style.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class ReadTextTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    /// <summary>
    /// What is still a TextBlock, by file, and why REPORT.md gives: words on buttons, menus, tabs, headers, check boxes
    /// and labels are not counted at all; these are the board's and kanban's card faces (drag, click and double-click
    /// targets), titles trimmed to one line, text a test or code-behind finds by type, and windows of settings.
    /// </summary>
    private static readonly Dictionary<string, int> StillUnselectable = new()
    {
        ["ArrangeWindow.xaml"] = 4,
        ["DayReportWindow.xaml"] = 2,
        ["DutiesWindow.xaml"] = 2,
        ["DutyEditWindow.xaml"] = 1,
        ["FirstRunWindow.xaml"] = 8,
        ["InstructionsWindow.xaml"] = 2,
        ["MainWindow.xaml"] = 80,
        ["NewWorkstreamWindow.xaml"] = 3,
        ["ProjectPropertiesWindow.xaml"] = 3,
        ["ProposalWindow.xaml"] = 3,
        ["RecordsWindow.xaml"] = 5,
        ["SettingsWindow.xaml"] = 12,
        ["SetupWindow.xaml"] = 4,
        ["StandupWindow.xaml"] = 2,
        ["Themes/Interactive.xaml"] = 1,
        ["TimeWindow.xaml"] = 4,
        ["Views/KanbanView.xaml"] = 17,
        ["Views/ProjectTabStrip.xaml"] = 1,
        ["Views/ProjectView.xaml"] = 42,
        ["WaitsWindow.xaml"] = 2,
    };

    private static readonly string[] Controls =
        ["Button", "ToggleButton", "RadioButton", "CheckBox", "MenuItem", "ContextMenu", "ComboBox", "ComboBoxItem", "Label", "Hyperlink"];

    [Test]
    public void DataBoundTextDrawnAsATextBlock_OnlyGoesDown_FileByFile()
    {
        foreach ((string file, XDocument document) in AppXaml())
        {
            int count = document.Descendants(Presentation + "TextBlock").Count(IsReadOnlyData);

            Assert.That(count, Is.LessThanOrEqualTo(StillUnselectable.GetValueOrDefault(file)),
                $"{file}: text that shows data is a ReadText box, so it can be selected and copied; lower the count here when it goes down");
        }
    }

    [Test]
    public void ReadText_IsSelectableText_ThatTabPassesBy()
    {
        ResourceDictionary shared = SelectableTextTests.Shared();
        Style read = (Style)shared["ReadText"];
        TextBox box = new() { Style = read, Text = "A criterion to copy." };

        Assert.Multiple(() =>
        {
            Assert.That(read.BasedOn, Is.SameAs(shared["SelectableText"]));
            Assert.That(box.IsReadOnly, Is.True);
            Assert.That(box.IsTabStop, Is.False);
            Assert.That(box.ContextMenu, Is.Not.Null, "Copy and Select all on the right-click");
        });
    }

    [Test]
    public void PressingOnReadText_DoesNotRunTheRowsClickOrDoubleClick()
    {
        int clicked = 0;
        TextBox text = new() { Style = (Style)SelectableTextTests.Shared()["ReadText"], Text = "Waiting for you: accept the spec." };
        Border row = new() { Child = text, Background = System.Windows.Media.Brushes.Transparent };
        row.InputBindings.Add(new MouseBinding(new Command(_ => clicked++), new MouseGesture(MouseAction.LeftClick)));
        row.InputBindings.Add(new MouseBinding(new Command(_ => clicked++), new MouseGesture(MouseAction.LeftDoubleClick)));
        Window window = SelectableTextTests.Host(row, SelectableTextTests.Shared(), 400);

        try
        {
            MouseButtonEventArgs press = new(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent };
            text.RaiseEvent(press);

            Assert.That(clicked, Is.Zero, "a press on the text selects it and goes no further");
        }
        finally
        {
            window.Close();
        }
    }

    private static bool IsReadOnlyData(XElement block) =>
        block.Attributes().Any(attribute => (attribute.Name.LocalName == "Text" || attribute.Name.LocalName.EndsWith("LinkedText.Text", StringComparison.Ordinal))
                                            && attribute.Value.StartsWith("{Binding", StringComparison.Ordinal))
        && !block.Ancestors().Any(ancestor => Controls.Contains(ancestor.Name.LocalName)
                                             || ancestor.Name.LocalName.EndsWith(".Header", StringComparison.Ordinal)
                                             || ancestor.Name.LocalName.EndsWith(".ToolTip", StringComparison.Ordinal));

    private static IEnumerable<(string File, XDocument Document)> AppXaml()
    {
        string root = LooseXaml.SourceFile();

        return Directory.EnumerateFiles(root, "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                           && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(path => (Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'), XDocument.Load(path)));
    }
}
