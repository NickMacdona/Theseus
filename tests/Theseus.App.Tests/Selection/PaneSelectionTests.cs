using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Theseus.App.Controls.Selection;
using Theseus.ViewModels.Primitives;

namespace Theseus.Tests.Selection;

/// <summary>A pane's selection, as in a document: across its lines, by letter, never pressing what it passes over.</summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class PaneSelectionTests
{
    internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

            if (child is T found)
            {
                yield return found;
            }

            foreach (T inner in Descendants<T>(child))
            {
                yield return inner;
            }
        }
    }

    private static readonly Style CommandStyle = new(typeof(Button));

    // A button in the shared command style, whose words are not copied.
    private static Button CommandButton(string words) => new() { Content = words, Style = new Style(typeof(Button), CommandStyle) };

    private static TextBox Read(string text) => new() { Text = text, IsReadOnly = true, BorderThickness = new Thickness(0), TextWrapping = TextWrapping.Wrap };

    private static (Window Window, StackPanel Pane, PaneSelection Selection) Pane(params UIElement[] children)
    {
        StackPanel pane = new() { Background = Brushes.White };
        pane.Resources["CommandButton"] = CommandStyle;

        foreach (UIElement child in children)
        {
            pane.Children.Add(child);
        }

        PaneSelection.SetIsPane(pane, true);
        Window window = new()
        {
            Content = pane, Width = 500, SizeToContent = SizeToContent.Height, Left = -30000, Top = 0, ShowActivated = false,
            ShowInTaskbar = false, WindowStyle = WindowStyle.None,
        };
        window.Show();
        window.UpdateLayout();

        return (window, pane, (PaneSelection)pane.GetValue(PaneSelection.SelectionProperty));
    }

    private static MouseButtonEventArgs Press(RoutedEvent routed) =>
        new(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = routed };

    [Test]
    public void SelectAll_CopiesEveryLine_InReadingOrder()
    {
        (Window window, _, PaneSelection selection) = Pane(new TextBlock { Text = "Objective 4.16" }, Read("[ ] A criterion"), new TextBlock { Text = "A paragraph." });

        try
        {
            selection.SelectAll();

            Assert.That(selection.SelectedText(), Is.EqualTo(string.Join(Environment.NewLine, "Objective 4.16", "[ ] A criterion", "A paragraph.")));
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void ADragFromALetterInOneLine_ToALetterInAnother_CopiesJustTheTextBetween()
    {
        TextBlock first = new() { Text = "Objective 4.16", FontSize = 14 };
        TextBox second = Read("A criterion");
        (Window window, StackPanel pane, PaneSelection selection) = Pane(first, second);

        try
        {
            Point from = first.TransformToAncestor(pane).Transform(new Point(30, first.ActualHeight / 2));
            Point to = second.TransformToAncestor(pane).Transform(new Point(30, second.ActualHeight / 2));

            selection.SelectBetween(from, to);
            string copied = selection.SelectedText();

            Assert.Multiple(() =>
            {
                Assert.That(copied, Does.Not.StartWith("Objective").And.Contain("ve 4.16" + Environment.NewLine));
                Assert.That(copied, Does.Not.EndWith("A criterion").And.StartWith(copied.Split(Environment.NewLine)[0]));
                Assert.That(copied.Split(Environment.NewLine)[1], Is.Not.Empty.And.Length.LessThan("A criterion".Length));
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void ACommandButtonsWords_AndAnEditableBox_AreNotCopied()
    {
        Button button = CommandButton("Open report");
        (Window window, _, PaneSelection selection) = Pane(new TextBlock { Text = "Shown" }, button, new TextBox { Text = "typed" });

        try
        {
            selection.SelectAll();

            Assert.That(selection.SelectedText(), Is.EqualTo("Shown"));
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void ATickedBoxDrawnInTheIconFont_IsCopiedAsX()
    {
        TextBox tick = Read("\uE73A");
        (Window window, _, PaneSelection selection) = Pane(tick);

        try
        {
            selection.SelectAll();

            Assert.That(selection.SelectedText(), Is.EqualTo("[x]"));
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void APressOnReadOnlyText_IsThePanes_SoTheBoxStartsNoSelectionOfItsOwn()
    {
        TextBox text = Read("Waiting for you");
        (Window window, _, _) = Pane(text);

        try
        {
            MouseButtonEventArgs press = Press(Mouse.PreviewMouseDownEvent);
            text.RaiseEvent(press);

            Assert.That(press.Handled, Is.True);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void AHeadingsClick_RunsOnTheRelease_NotOnThePress()
    {
        int runs = 0;
        TextBlock title = new() { Text = "Objective 4.16" };
        Border heading = new() { Child = title, Background = Brushes.Transparent };
        heading.InputBindings.Add(new MouseBinding(new Command(_ => runs++), new MouseGesture(MouseAction.LeftClick)));
        (Window window, _, _) = Pane(heading);

        try
        {
            // As the input manager does: the press tunnels, then the same press bubbles, handled if the tunnel handled it.
            MouseButtonEventArgs press = Press(Mouse.PreviewMouseDownEvent);
            title.RaiseEvent(press);
            press.RoutedEvent = Mouse.MouseDownEvent;
            title.RaiseEvent(press);
            int onThePress = runs;
            title.RaiseEvent(Press(Mouse.PreviewMouseUpEvent));

            Assert.That((onThePress, runs), Is.EqualTo((0, 1)));
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void AHeadingsClick_DoesNotRun_WhenThePressStartedOnSomethingElse()
    {
        int runs = 0;
        TextBlock title = new() { Text = "Objective 4.16" };
        Border heading = new() { Child = title, Background = Brushes.Transparent };
        heading.InputBindings.Add(new MouseBinding(new Command(_ => runs++), new MouseGesture(MouseAction.LeftClick)));
        TextBlock other = new() { Text = "Elsewhere" };
        (Window window, _, _) = Pane(other, heading);

        try
        {
            other.RaiseEvent(Press(Mouse.PreviewMouseDownEvent));
            title.RaiseEvent(Press(Mouse.PreviewMouseUpEvent));

            Assert.That(runs, Is.Zero);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void APressOnAButton_IsLeftToTheButton()
    {
        Button button = new() { Content = "Open report" };
        (Window window, _, PaneSelection selection) = Pane(new TextBlock { Text = "Shown" }, button);

        try
        {
            selection.SelectAll();
            MouseButtonEventArgs press = Press(Mouse.PreviewMouseDownEvent);
            button.RaiseEvent(press);

            Assert.Multiple(() =>
            {
                Assert.That(press.Handled, Is.False);
                Assert.That(selection.HasSelection, Is.True, "a press on a button leaves the selection as it was");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void SelectAllAndCopy_AreThePanes_WhenFocusIsOnAButtonInIt()
    {
        Button button = CommandButton("Open report");
        (Window window, _, PaneSelection selection) = Pane(new TextBlock { Text = "Shown" }, button);

        try
        {
            Assert.That(ApplicationCommands.Copy.CanExecute(null, button), Is.False, "nothing to copy yet");

            ApplicationCommands.SelectAll.Execute(null, button);

            Assert.Multiple(() =>
            {
                Assert.That(selection.SelectedText(), Is.EqualTo("Shown"));
                Assert.That(ApplicationCommands.Copy.CanExecute(null, button), Is.True);
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void SelectAll_InABoxAPersonTypesIn_StaysThatBoxs()
    {
        TextBox typed = new() { Text = "my reason" };
        (Window window, _, PaneSelection selection) = Pane(new TextBlock { Text = "Shown" }, typed);

        try
        {
            ApplicationCommands.SelectAll.Execute(null, typed);

            Assert.Multiple(() =>
            {
                Assert.That(typed.SelectedText, Is.EqualTo("my reason"));
                Assert.That(selection.HasSelection, Is.False);
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Escape_ClearsTheSelection()
    {
        (Window window, StackPanel pane, PaneSelection selection) = Pane(new TextBlock { Text = "Shown" });

        try
        {
            selection.SelectAll();
            KeyEventArgs escape = new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(pane)!, Environment.TickCount, Key.Escape)
            {
                RoutedEvent = UIElement.PreviewKeyDownEvent,
            };
            pane.RaiseEvent(escape);

            Assert.That(selection.HasSelection, Is.False);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void TheSelection_OutlivesALayout_AndClearsWhenItsTextGoes()
    {
        TextBlock last = new() { Text = "Goes" };
        (Window window, _, PaneSelection selection) = Pane(new TextBlock { Text = "Stays" }, last);

        try
        {
            selection.SelectAll();
            window.Width = 480;
            window.UpdateLayout();

            Assert.That(selection.HasSelection, Is.True, "a layout alone keeps it");

            last.Visibility = Visibility.Collapsed;
            window.UpdateLayout();

            Assert.That(selection.HasSelection, Is.False);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void ALineARefreshTakesOutOfThePane_DrawsNoHighlight_AndDoesNotThrow()
    {
        TextBlock goes = new() { Text = "Objective 4.16" };
        (Window window, StackPanel pane, PaneSelection _) = Pane(new TextBlock { Text = "Stays" }, goes);

        try
        {
            TextPiece line = new PaneLines(pane).Lines.Single(piece => ReferenceEquals(piece.Element, goes));
            pane.Children.Remove(goes);

            Assert.That(line.DrawnIn(pane, 2, 6).ToList(), Is.Empty);
            Assert.That(line.DrawnIn(pane, 0, goes.Text.Length).ToList(), Is.Empty);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void SelectingAndCopyingTwoThousandLines_TakesUnderHalfASecond()
    {
        StackPanel lines = new();

        for (int line = 0; line < 2000; line++)
        {
            lines.Children.Add(Read($"Criterion {line}: a line long enough to wrap across the pane as a real criterion does."));
        }

        ScrollViewer scroller = new() { Content = lines, Height = 600 };
        PaneSelection.SetIsPane(lines, true);
        Window window = new()
        {
            Content = scroller, Width = 500, SizeToContent = SizeToContent.Height, Left = -30000, Top = 0, ShowActivated = false,
            ShowInTaskbar = false, WindowStyle = WindowStyle.None,
        };
        window.Show();
        window.UpdateLayout();

        try
        {
            PaneSelection selection = (PaneSelection)lines.GetValue(PaneSelection.SelectionProperty);
            selection.SelectAll();
            Stopwatch timed = Stopwatch.StartNew();
            selection.SelectAll();
            string copied = selection.SelectedText();
            timed.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(copied.Split(Environment.NewLine), Has.Length.EqualTo(2000));
                Assert.That(timed.ElapsedMilliseconds, Is.LessThan(500));
            });
        }
        finally
        {
            window.Close();
        }
    }
}
