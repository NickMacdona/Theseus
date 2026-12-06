using System.IO;
using System.Windows.Documents;
using System.Windows.Input;
using Theseus.App.Method;
using Theseus.ViewModels.Method;

namespace Theseus.Tests.Windows;

/// <summary>
/// The text a reader copies out of the Method window, every part in turn, the way Ctrl+A then Ctrl+C copies the page
/// shown: written into the file <c>THESEUS_METHOD_COPY</c> names, for a reader who has nothing else.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[Explicit("Writes the copied text into the file named by THESEUS_METHOD_COPY")]
public class MethodCopiedTextTests
{
    [Test]
    public void EveryPart_CopiedInTurn()
    {
        string? path = Environment.GetEnvironmentVariable("THESEUS_METHOD_COPY");

        if (string.IsNullOrWhiteSpace(path))
        {
            Assert.Ignore("Set THESEUS_METHOD_COPY to a file.");
        }

        MethodViewModel model = new MethodWindowModel().Model;
        MethodWindow window = (MethodWindow)DialogHost.Open(new MethodWindow(model));
        using StringWriter copied = new StringWriter();

        try
        {
            foreach (MethodPartViewModel part in model.Parts)
            {
                model.Selected = part;
                DialogHost.Pump();
                ApplicationCommands.SelectAll.Execute(null, window.PageView);
                copied.WriteLine($"===== {part.Title} ({part.FromText}) =====");
                copied.WriteLine(window.PageView.Selection.Text);
            }
        }
        finally
        {
            window.Close();
        }

        File.WriteAllText(path, copied.ToString());
        Assert.That(copied.ToString(), Does.Contain("How it hangs together"));
    }
}
