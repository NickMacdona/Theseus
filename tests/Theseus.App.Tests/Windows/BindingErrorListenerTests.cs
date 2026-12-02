using System.Windows.Controls;
using System.Windows.Data;

namespace Theseus.Tests.Windows;

/// <summary>The listener behind <see cref="FailOnBindingErrorsAttribute"/> hears a broken binding and nothing else.</summary>
[Apartment(ApartmentState.STA)]
public sealed class BindingErrorListenerTests
{
    [Test]
    public void ABindingToAMissingProperty_IsHeard()
    {
        TextBlock text = new() { DataContext = new { Present = "here" } };

        text.SetBinding(TextBlock.TextProperty, new Binding("Missing"));

        IReadOnlyList<string> errors = FailOnBindingErrorsAttribute.Listener.Take();

        Assert.That(errors, Has.Some.Contains("Missing"));
    }

    [Test]
    public void ABindingThatResolves_IsNotHeard()
    {
        TextBlock text = new() { DataContext = new { Present = "here" } };

        text.SetBinding(TextBlock.TextProperty, new Binding("Present"));

        Assert.Multiple(() =>
        {
            Assert.That(text.Text, Is.EqualTo("here"));
            Assert.That(FailOnBindingErrorsAttribute.Listener.Take(), Is.Empty);
        });
    }

    [Test]
    public void AKnownError_IsKeyedWithoutItsHashCodes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(KnownBindingErrors.KeyOf("BindingExpression path error: 'Usage' property not found on 'object' ''FakeShell' (HashCode=1)'. BindingExpression:Path=Usage.Age; DataItem='FakeShell' (HashCode=1); target element is 'TextBlock' (Name=''); target property is 'Text' (type 'String')"),
                Is.EqualTo("missing | FakeShell.Usage"));
            Assert.That(KnownBindingErrors.KeyOf("Cannot find source for binding with reference 'RelativeSource FindAncestor, AncestorType='System.Windows.Controls.ItemsControl', AncestorLevel='1''. BindingExpression:Path=HorizontalContentAlignment; DataItem=null; target element is 'MenuItem' (Name=''); target property is 'HorizontalContentAlignment' (type 'HorizontalAlignment')"),
                Is.EqualTo("no source | MenuItem.HorizontalContentAlignment"));
            Assert.That(KnownBindingErrors.KeyOf("Value produced by BindingExpression is not valid for target property. null BindingExpression:Path=LinkText; DataItem='StandupRow' (HashCode=2); target element is 'Hyperlink' (HashCode=3); target property is 'Name' (type 'String')"),
                Is.EqualTo("invalid value | StandupRow.LinkText -> Name"));
        });
    }

    [Test]
    public void TheKnownList_HoldsTodaysErrors_ButNotANewOne()
    {
        KnownBindingErrors known = new(Path.Combine(new Architecture.SourceTree().TestProject("Theseus.App.Tests"), "Windows", "KnownBindingErrors.txt"));

        Assert.Multiple(() =>
        {
            Assert.That(known.Entries, Does.Contain("missing | FakeShell.Usage"));
            Assert.That(known.Contains("BindingExpression path error: 'Missing' property not found on 'object' ''ShellViewModel' (HashCode=1)'."), Is.False);
        });
    }
}
