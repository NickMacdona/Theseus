using Theseus.ViewModels.Method;

namespace Theseus.Tests.Method;

/// <summary>The Method window: what it reads, when, and what its buttons open.</summary>
[TestFixture]
public class MethodViewModelTests
{
    [Test]
    public void Opening_ReadsOffTheWindowsThread_ThenShowsTheOverview()
    {
        MethodWindowFakes fakes = new MethodWindowFakes();

        fakes.Model.OpenCommand.Execute(null);

        Assert.Multiple(() =>
        {
            Assert.That(fakes.Model.IsReading, Is.True);
            Assert.That(fakes.Reads, Is.Zero);
        });

        fakes.RunOffThread();
        fakes.RunQueued();

        Assert.Multiple(() =>
        {
            Assert.That(fakes.Model.IsReading, Is.False);
            Assert.That(fakes.Model.Selected?.Id, Is.EqualTo("overview"));
            Assert.That(fakes.Model.FolderText, Is.EqualTo(@"Method folder: C:\clone"));
            Assert.That(fakes.Watched, Is.EqualTo(@"C:\clone"));
        });
    }

    [Test]
    public void AnEditWhileOpen_IsReadAgain_AndThePartShownStaysShown()
    {
        MethodWindowFakes fakes = new MethodWindowFakes();
        fakes.OpenAndRead();
        fakes.Model.Selected = fakes.Model.Parts.Single(part => part.Id == "pipeline/feature");

        fakes.Files[1] = fakes.Files[1] with { Text = "name: feature\ndescription: Edited.\nstages:\n  - id: spec\n" };
        fakes.Change();
        fakes.RunQueued();
        fakes.RunOffThread();
        fakes.RunQueued();

        Assert.Multiple(() =>
        {
            Assert.That(fakes.Model.Selected?.Id, Is.EqualTo("pipeline/feature"));
            Assert.That(fakes.Model.Selected?.Markdown, Does.Contain("Edited."));
        });
    }

    [Test]
    public void AnEditWhileClosed_IsNotRead()
    {
        MethodWindowFakes fakes = new MethodWindowFakes();
        fakes.OpenAndRead();
        fakes.Model.CloseCommand.Execute(null);

        fakes.Change();
        fakes.RunQueued();

        Assert.That(fakes.RunOffThread(), Is.False);
    }

    [Test]
    public void WithNoMethodFolder_TheWindowSaysSo_AndShowsNothing()
    {
        MethodWindowFakes fakes = new MethodWindowFakes(string.Empty);

        fakes.OpenAndRead();

        Assert.Multiple(() =>
        {
            Assert.That(fakes.Model.HasFolder, Is.False);
            Assert.That(fakes.Model.FolderText, Does.StartWith("Theseus does not know where your method is."));
            Assert.That(fakes.Model.Parts, Is.Empty);
        });
    }

    [Test]
    public void ChoosingAFolder_SavesIt_AndReadsTheMethodThere()
    {
        MethodWindowFakes fakes = new MethodWindowFakes(string.Empty) { Chosen = @"D:\theseus" };
        fakes.OpenAndRead();

        fakes.Model.ChooseFolderCommand.Execute(null);
        fakes.RunOffThread();
        fakes.RunQueued();

        Assert.Multiple(() =>
        {
            Assert.That(fakes.Folder, Is.EqualTo(@"D:\theseus"));
            Assert.That(fakes.Model.Parts, Is.Not.Empty);
        });
    }

    [Test]
    public void OpenInEditor_OpensTheShownPartsFile_ByItsFullPath()
    {
        MethodWindowFakes fakes = new MethodWindowFakes();
        fakes.OpenAndRead();
        fakes.Model.Selected = fakes.Model.Parts.Single(part => part.Id == "pipeline/feature");

        fakes.Model.OpenInEditorCommand.Execute(null);
        fakes.Model.ShowInFolderCommand.Execute(null);

        Assert.That(fakes.Opened, Is.EqualTo(new[]
        {
            Path.Combine(@"C:\clone", "method", "pipelines", "feature.yaml"),
            Path.Combine(@"C:\clone", "method", "pipelines"),
        }));
    }

    [Test]
    public void APartFromTheseusItself_HasNoFileToOpen()
    {
        MethodWindowFakes fakes = new MethodWindowFakes();
        fakes.OpenAndRead();

        fakes.Model.Selected = fakes.Model.Parts.Single(part => part.Id == "enforced");

        Assert.Multiple(() =>
        {
            Assert.That(fakes.Model.OpenInEditorCommand.CanExecute(null), Is.False);
            Assert.That(fakes.Model.Selected!.FromText, Is.EqualTo("From: Theseus itself, not a method file"));
        });
    }

    [Test]
    public void AMethodLink_ShowsItsPage_AndAFileLink_OpensTheFile()
    {
        MethodWindowFakes fakes = new MethodWindowFakes();
        fakes.OpenAndRead();

        bool page = fakes.Model.Follow(new Uri("theseus-method:pipeline/feature"));
        bool file = fakes.Model.Follow(new Uri("theseus-file:method/README.md"));
        bool web = fakes.Model.Follow(new Uri("https://example.com"));

        Assert.Multiple(() =>
        {
            Assert.That((page, file, web), Is.EqualTo((true, true, false)));
            Assert.That(fakes.Model.Selected?.Id, Is.EqualTo("pipeline/feature"));
            Assert.That(fakes.Opened, Is.EqualTo(new[] { Path.Combine(@"C:\clone", "method", "README.md") }));
        });
    }

    [Test]
    public void AFolderWithNoMethodInIt_SaysSo()
    {
        MethodWindowFakes fakes = new MethodWindowFakes();
        fakes.Files.Clear();

        fakes.OpenAndRead();

        Assert.That(fakes.Model.FolderText, Does.Contain("It holds no method"));
    }

    [Test]
    public void AReadThatFails_SaysWhy_AndStopsReading()
    {
        MethodWindowFakes fakes = new MethodWindowFakes { Failure = new IOException("The folder went away.") };

        fakes.OpenAndRead();

        Assert.Multiple(() =>
        {
            Assert.That(fakes.Model.IsReading, Is.False);
            Assert.That(fakes.Model.FolderText,
                Is.EqualTo(@"Method folder: C:\clone. It could not be read: The folder went away. Press F5 to read it again."));
        });
    }
}
