using System.Windows;
using Theseus.App;
using Theseus.App.ViewModels;
using Theseus.Model.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// Send back… in the spec window, beside Accept spec…: it asks for the user's reason, which is required, then sends back
/// the version on screen, never one changed since it was drawn, and says what was done. Accept waits until the end of the
/// version on screen has been in view.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class SpecWindowRejectTests
{
    private string _folder = string.Empty;
    private readonly List<(SpecAtGate Spec, string Reason)> _rejected = [];

    [SetUp]
    public void MakeFolder()
    {
        _folder = Path.Combine(Path.GetTempPath(), $"theseus-spec-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_folder);
        _rejected.Clear();
    }

    [TearDown]
    public void RemoveFolder() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void SendBackDotDotDot_AsksForAReason_AndSendsNothingBackYet()
    {
        SpecWindowViewModel model = Model(Write("v1"));

        model.AskRejectCommand.Execute(null);

        Assert.That((model.IsRejecting, model.AcceptCommand.CanExecute(null), _rejected.Count), Is.EqualTo((true, false, 0)));
    }

    [Test]
    public void SendingItBack_SendsTheVersionOnScreen_WithTheReason_AndSaysWhatWasDone()
    {
        SpecAtGate spec = Write("v1");
        SpecWindowViewModel model = Model(spec);
        model.AskRejectCommand.Execute(null);
        model.Note = "The second criterion cannot be tested.";

        model.RejectCommand.Execute(null);

        Assert.That(_rejected.Single(), Is.EqualTo((spec, "The second criterion cannot be tested.")));
        Assert.That((model.IsRejecting, model.Notice), Is.EqualTo((false, $"Sent back version {spec.ShortVersion}. pr5 is told.")));
    }

    [Test]
    public void WithNoReason_NothingCanBeSentBack()
    {
        SpecWindowViewModel model = Model(Write("v1"));
        model.AskRejectCommand.Execute(null);
        model.Note = "   ";

        Assert.That(model.RejectCommand.CanExecute(null), Is.False);
    }

    [Test]
    public void Accept_WaitsUntilTheEndHasBeenInView_AndAChangedVersionMustBeReadAgain()
    {
        SpecAtGate spec = Write("v1");
        SpecWindowViewModel model = Model(spec);

        Assert.That((model.AcceptCommand.CanExecute(null), model.FootLine), Is.EqualTo((false, "Scroll to the end to accept")));

        model.HasReadToEnd = true;

        Assert.That((model.AcceptCommand.CanExecute(null), model.FootLine), Is.EqualTo((true, string.Empty)));

        File.WriteAllText(spec.FilePath!, "v2");
        model.Refresh();

        Assert.That(model.AcceptCommand.CanExecute(null), Is.False);
    }

    [Test]
    public void ASpecChangedSinceItWasDrawn_IsDrawnAgain_AndNotRejected()
    {
        SpecAtGate spec = Write("v1");
        SpecWindowViewModel model = Model(spec);
        model.AskRejectCommand.Execute(null);
        File.WriteAllText(spec.FilePath!, "v2");

        model.RejectCommand.Execute(null);

        Assert.That((_rejected.Count, model.Text), Is.EqualTo((0, "v2")));
        Assert.That(model.Notice, Does.EndWith("Read it, then decide."));
    }

    [Test]
    public void ASpecAlreadyAcceptedAtThisVersion_CannotBeRejected()
    {
        SpecWindowViewModel model = Model(Write("v1"), whyNot: _ => "Version 1 was accepted.");

        Assert.That(model.AskRejectCommand.CanExecute(null), Is.False);
    }

    [Test]
    public void AVersionSentBack_CannotBeSentBackAgain_UntilItChanges()
    {
        SpecAtGate spec = Write("v1");
        SpecWindowViewModel model = Model(spec);
        model.AskRejectCommand.Execute(null);
        model.Note = "Too broad.";
        model.RejectCommand.Execute(null);

        Assert.That((model.CanReject, model.AskRejectCommand.CanExecute(null)), Is.EqualTo((false, false)));
        Assert.That(model.RejectToolTip, Is.EqualTo($"Version {spec.ShortVersion} was sent back; its card is told to write a new one"));

        File.WriteAllText(spec.FilePath!, "v2");
        model.Refresh();

        Assert.That(model.CanReject, Is.True, "a new version can be decided again");
    }

    [Test]
    public void AVersionAcceptedWhileTheReasonWasOpen_CannotThenBeSentBack()
    {
        string? accepted = null;
        SpecWindowViewModel model = Model(Write("v1"), whyNot: _ => accepted);
        model.AskRejectCommand.Execute(null);
        model.Note = "Too broad.";

        accepted = "Version 1 was accepted.";
        model.Refresh();

        Assert.That(model.RejectCommand.CanExecute(null), Is.False);
    }

    [Test]
    public void Cancel_PutsTheReasonAway_SendsNothingBack_AndAcceptCanRunAgain()
    {
        SpecWindowViewModel model = Model(Write("v1"));
        model.HasReadToEnd = true;
        model.AskRejectCommand.Execute(null);
        model.Note = "half a thought";

        model.CancelRejectCommand.Execute(null);

        Assert.That((model.IsRejecting, model.Note, _rejected.Count, model.AcceptCommand.CanExecute(null)),
            Is.EqualTo((false, string.Empty, 0, true)));
    }

    [Test]
    public void ARulesWindow_SaysRule()
    {
        File.WriteAllText(Path.Combine(_folder, "fix.md"), "## Rule\n\nIt holds.");
        SpecAtGate rule = new SpecAtGate("theseus", "bug1", SpecIdentity.Hash("It holds."), "It holds.", new WorkstreamSource(_folder)) { IsRule = true };
        SpecWindowViewModel model = Model(rule);

        Assert.That(model.RejectToolTip, Is.EqualTo("Send the rule back to its card with your reason, which it is given as its next instruction"));
    }

    [Test]
    public void TheWindow_HasSendBackBesideAccept_AndItsReasonPanelOnlyWhileSendingBack()
    {
        SpecWindow window = (SpecWindow)Theseus.Tests.Windows.DialogHost.Open(new SpecWindow(Model(Write("v1"))));

        try
        {
            Assert.That((window.RejectButton.Content, window.RejectButton.Visibility, window.RejectPanel.Visibility),
                Is.EqualTo(("Send _back…", Visibility.Visible, Visibility.Collapsed)));

            window.Model.AskRejectCommand.Execute(null);

            Assert.That(window.RejectPanel.Visibility, Is.EqualTo(Visibility.Visible));
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void AWindowWithNoSendBack_HasNoSendBackButton()
    {
        SpecAtGate spec = Write("v1");
        SpecWindow window = (SpecWindow)Theseus.Tests.Windows.DialogHost.Open(
            new SpecWindow(new SpecWindowViewModel(spec, shown => shown.ReadAgain(), _ => null, _ => true, _ => { })));

        try
        {
            Assert.That(window.RejectButton.Visibility, Is.EqualTo(Visibility.Collapsed));
        }
        finally
        {
            window.Close();
        }
    }

    private SpecAtGate Write(string text)
    {
        File.WriteAllText(Path.Combine(_folder, "spec.md"), text);

        return new SpecAtGate("theseus", "pr5", SpecIdentity.Hash(text), text, new WorkstreamSource(_folder));
    }

    private SpecWindowViewModel Model(SpecAtGate spec, Func<SpecAtGate, string?>? whyNot = null) =>
        new(spec, shown => shown.ReadAgain(), whyNot ?? (_ => null), _ => true, _ => { }, (shown, reason) =>
        {
            _rejected.Add((shown, reason));

            return $"{shown.Slug} is told.";
        });
}
