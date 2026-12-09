using System.Diagnostics;
using System.Windows;
using Theseus.App;
using Theseus.App.Features.Delivery;
using Theseus.App.Features.Notes;
using Theseus.App.Views;
using Theseus.Core.Cards;
using Theseus.Core.Mailbox;
using Theseus.Core.Notes;
using Theseus.Tests.Features;
using Theseus.Tests.Views;

namespace Theseus.Tests.Notes;

/// <summary>
/// The Notes and Delivery templates, loaded on the shared STA thread over a shell built on a temp
/// folder and laid out without being shown.
/// </summary>
[TestFixture]
[NonParallelizable]
public class NotesViewLoadingTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    [Test]
    public void Resources_LoadATemplateForEveryViewModelTheModulesDraw()
    {
        WpfHost.Run(() =>
        {
            NotesResources notes = new();
            DeliveryResources delivery = new();

            Assert.Multiple(() =>
            {
                Assert.That(notes[new DataTemplateKey(typeof(NotesSectionViewModel))], Is.InstanceOf<DataTemplate>());
                Assert.That(delivery[new DataTemplateKey(typeof(DeliverySectionViewModel))], Is.InstanceOf<DataTemplate>());
                Assert.That(delivery[new DataTemplateKey(typeof(UndeliveredBadge))], Is.InstanceOf<DataTemplate>());
            });
        });
    }

    [Test]
    public async Task Drawer_ShowsTheNotesAndDeliverySectionsForTheCardOnShow()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));
        IReadOnlyList<string> errors = [];
        List<ResourceDictionary> added = [];
        FrameworkElement root = null!;

        try
        {
            WpfHost.Run(() =>
            {
                errors = WpfHost.WatchBindingErrors();
                root = Open(fixture, added);
            });

            MessageKinds kinds = fixture.Registry.Service<MessageKinds>();
            kinds.Register(NoteMessages.Info);
            await new NoteSender(fixture.Mailbox, kinds, fixture.Registry.Service<ICardLog>(), fixture.Paths.CardsRoot,
                    () => new DateTimeOffset(2030, 1, 2, 8, 0, 0, TimeSpan.Zero))
                .SendAsync(null, NoteFixtures.Card("card-one", "Card one"), "Check the migration first.", CancellationToken.None);

            WpfHost.Run(() => fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-one")));

            IReadOnlyList<string> text = await WaitForAsync(root, shown => shown.Contains("From the owner") && shown.Contains("Deliver now"));

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Contain("Notes").And.Contain("Delivery"));
                Assert.That(text, Does.Contain("Check the migration first."));
                Assert.That(text, Does.Contain("queued"));
                Assert.That(text, Does.Contain("Note from the owner: Check the migration first."));
                Assert.That(text, Does.Contain("Queued"));
                Assert.That(text, Does.Contain("Send note").And.Contain("Withdraw"));
                Assert.That(text, Does.Contain("No live session: queued messages are handed over when a session starts on this card."));
                Assert.That(errors, Is.Empty);
            });
        }
        finally
        {
            WpfHost.Run(() => added.ForEach(dictionary => Application.Current.Resources.MergedDictionaries.Remove(dictionary)));
        }
    }

    [Test]
    public async Task Card_DrawsTheUndeliveredBadge()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));
        List<ResourceDictionary> added = [];

        try
        {
            WpfHost.Run(() =>
            {
                IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
                FrameworkElement root = Open(fixture, added);

                fixture.Facets.Set("card-one", CardFacet.Badge(DeliveryViewParticipant.Slot, DeliveryViewParticipant.BadgeOrder, new UndeliveredBadge(2)));
                fixture.Presenter.Sync("card-one");
                WpfHost.Layout(root);

                Assert.That(WpfHost.VisibleText(root), Does.Contain("2 undelivered"));
                Assert.That(errors, Is.Empty);
            });
        }
        finally
        {
            WpfHost.Run(() => added.ForEach(dictionary => Application.Current.Resources.MergedDictionaries.Remove(dictionary)));
        }
    }

    private static FrameworkElement Open(ShellFixture fixture, List<ResourceDictionary> added)
    {
        fixture.Run(new DeliveryModule(), new NotesModule());

        foreach (ResourceDictionary dictionary in fixture.Registry.Contributions<ResourceDictionary>())
        {
            Application.Current.Resources.MergedDictionaries.Add(dictionary);
            added.Add(dictionary);
        }

        fixture.Shell.Refresh();

        MainWindow window = new() { DataContext = fixture.Shell };
        FrameworkElement root = (FrameworkElement)window.Content;

        WpfHost.Layout(root);

        return root;
    }

    /// <summary>
    /// The sections read off the UI thread and post their results back, so the dispatcher has to be
    /// let go between looks for those results to land.
    /// </summary>
    private static async Task<IReadOnlyList<string>> WaitForAsync(FrameworkElement root, Func<IReadOnlyList<string>, bool> ready)
    {
        Stopwatch clock = Stopwatch.StartNew();

        while (true)
        {
            IReadOnlyList<string> text = WpfHost.Run(() =>
            {
                WpfHost.Layout(root);

                return WpfHost.VisibleText(WpfHost.Descendants<DetailDrawer>(root).Single());
            });

            if (ready(text) || clock.Elapsed > Patience)
            {
                return text;
            }

            await Task.Delay(50);
        }
    }
}
