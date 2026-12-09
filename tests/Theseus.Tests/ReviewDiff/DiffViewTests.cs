using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Theseus.App.Features.Events;
using Theseus.App.Features.Review;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Features;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Refresh;
using Theseus.Core.Review;
using Theseus.Core.Streams;
using Theseus.Tests.Events;
using Theseus.Tests.Features;
using Theseus.Tests.Views;

namespace Theseus.Tests.ReviewDiff;

/// <summary>
/// The "Review changes" window and the drawer's board part, loaded on the shared STA host and laid
/// out without being shown, over a real throwaway repository.
/// </summary>
[TestFixture]
[NonParallelizable]
public class DiffViewTests
{
    private const int LongFileLines = 5000;

    private BoardRig _rig = null!;
    private string _clone = null!;

    [SetUp]
    public void SetUp()
    {
        _rig = new BoardRig();
        _clone = _rig.Git.CreateRepo("sample-repo");
        _rig.Git.Git(_clone, "checkout", "-b", "sample/card");
        ReviewDiffRepo.Write(_clone, "src/Long.cs", string.Concat(Enumerable.Range(1, LongFileLines).Select(number => $"line {number} of the long file\n")));
        ReviewDiffRepo.Write(_clone, "src/Short.cs", "alpha\nbeta\ngamma\n");
        _rig.Git.Git(_clone, "add", "-A");
        _rig.Git.Git(_clone, "commit", "-m", "Branch work");
        ReviewDiffRepo.Write(_clone, "notes.txt", "not committed\n");
    }

    [TearDown]
    public void TearDown() => _rig?.Dispose();

    [Test]
    public void DiffResources_HasATemplateForEveryViewModelTheWindowAndTheDrawerShow()
    {
        WpfHost.Run(() =>
        {
            DiffResources dictionary = new();

            foreach (Type shown in new[]
                     {
                         typeof(DiffCommentItem), typeof(BoardThreadItem), typeof(BoardReviewSectionViewModel), typeof(DiffFileRow),
                         typeof(DiffHunkRow), typeof(DiffNoteRow), typeof(DiffLineRow), typeof(DiffCommentBoxRow), typeof(DiffThreadViewModel),
                     })
            {
                Assert.That(dictionary[new DataTemplateKey(shown)], Is.InstanceOf<DataTemplate>(), shown.Name);
            }
        });
    }

    [Test]
    public async Task Window_ListsTheChangedFilesInTheirSetsAndVirtualisesALongDiff()
    {
        DiffReviewViewModel viewModel = WpfHost.Run(() => ViewModel(_clone));
        await WpfHost.Run(() => viewModel.LoadAsync(CancellationToken.None));

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            DiffReviewWindow window = new() { DataContext = viewModel };
            FrameworkElement root = (FrameworkElement)window.Content;

            WpfHost.Layout(root, 1500, 900);

            ListBox lines = WpfHost.Descendants<ListBox>(root).Single(list => list.Name == "Lines");
            int realised = WpfHost.Descendants<ListBoxItem>(lines).Count();
            IReadOnlyList<string> text = WpfHost.VisibleText(root);

            Assert.Multiple(() =>
            {
                Assert.That(window.Title, Is.EqualTo("Review changes - Card one"));
                Assert.That(viewModel.Files.Select(file => (file.GroupHeading, file.Path, file.Status, file.Counts)), Is.EqualTo(new[]
                {
                    ("sample-repo: committed on the branch (2)", "src/Long.cs", "added", $"+{LongFileLines} -0"),
                    (string.Empty, "src/Short.cs", "added", "+3 -0"),
                    ("sample-repo: not committed yet (1)", "notes.txt", "new", string.Empty),
                }));
                Assert.That(viewModel.Rows.OfType<DiffLineRow>().Count(), Is.EqualTo(LongFileLines));
                Assert.That(realised, Is.GreaterThan(10).And.LessThan(300), "only the rows in and near the viewport have containers");
                Assert.That(text, Does.Contain("line 1 of the long file").And.Contain("sample-repo: not committed yet (1)")
                    .And.Contain("sample-repo: src/Long.cs (added)").And.Contain("Threads on this card"));
                Assert.That(text, Does.Not.Contain($"line {LongFileLines} of the long file"));
                Assert.That(text, Has.Some.StartsWith("sample-repo, branch sample/card: compared with origin/main as last fetched"));
                Assert.That(window.InputBindings.OfType<KeyBinding>().Select(binding => (binding.Key, binding.Modifiers)), Is.EquivalentTo(new[]
                {
                    (Key.Down, ModifierKeys.Alt), (Key.Up, ModifierKeys.Alt), (Key.F8, ModifierKeys.None), (Key.F8, ModifierKeys.Shift),
                    (Key.M, ModifierKeys.Control), (Key.F5, ModifierKeys.None),
                }));
                Assert.That(errors, Is.Empty);
            });
        });
    }

    [Test]
    public async Task Window_CommentingOnPickedLinesKeepsAThreadUnderThemThatIsNotSent()
    {
        DiffReviewViewModel viewModel = WpfHost.Run(() => ViewModel(_clone));
        await WpfHost.Run(() => viewModel.LoadAsync(CancellationToken.None));
        (DiffReviewWindow window, FrameworkElement root) = WpfHost.Run(() => Open(viewModel));

        DiffCommentBoxRow box = WpfHost.Run(() =>
        {
            viewModel.Selection = [.. viewModel.Rows.OfType<DiffLineRow>().Where(row => row.Line.NewLine is 3 or 4)];
            viewModel.CommentCommand.Execute(null);
            WpfHost.Layout(root, 1500, 900);

            return viewModel.Rows.OfType<DiffCommentBoxRow>().Single();
        });
        int boxAt = WpfHost.Run(() => viewModel.Rows.IndexOf(box));
        bool couldSaveEmpty = WpfHost.Run(() => box.SaveCommand.CanExecute(null));

        WpfHost.Run(() => box.Text = BoardRig.Ask);
        BoardThread? thread = await WpfHost.Run(() => viewModel.SaveCommentAsync(box, CancellationToken.None));

        WpfHost.Run(() =>
        {
            WpfHost.Layout(root, 1500, 900);

            DiffThreadViewModel shown = viewModel.Threads.Single();
            int threadAt = viewModel.Rows.IndexOf(shown);
            IReadOnlyList<string> text = WpfHost.VisibleText(root);

            Assert.Multiple(() =>
            {
                Assert.That(boxAt, Is.EqualTo(5), "the box sits under the last picked line: one hunk row, then lines 1 to 4");
                Assert.That(couldSaveEmpty, Is.False);
                Assert.That((thread!.Id, thread.StartLine, thread.EndLine, thread.Commit), Is.EqualTo(("B1", 3, 4, _rig.Git.Head(_clone))));
                Assert.That(threadAt, Is.EqualTo(5), "the thread took the box's place under line 4");
                Assert.That(viewModel.Rows.OfType<DiffCommentBoxRow>(), Is.Empty);
                Assert.That(shown.State, Is.EqualTo("open, not sent"));
                Assert.That(text, Does.Contain("B1: src/Long.cs lines 3-4 at " + _rig.Git.Head(_clone)[..7]).And.Contain(BoardRig.Ask)
                    .And.Contain("Send all (1 not sent)").And.Contain("Open in session").And.Contain("Mirror to the pull request"));
                Assert.That(text, Does.Contain("This card watches no active pull request from sample/card in sample-repo."),
                    "the mirror button is disabled and says why");
                Assert.That(shown.MirrorCommand.CanExecute(null), Is.False);
                Assert.That(viewModel.Files[0].ThreadsText, Is.EqualTo("1 thread"));
                Assert.That(_rig.Pending(), Is.Empty, "saving a comment sends nothing");
            });
        });

        GC.KeepAlive(window);
    }

    [Test]
    public async Task Window_ARefreshBringsTheSessionsReplyWithoutLosingTheScrollPositionOrAHalfTypedComment()
    {
        DiffReviewViewModel viewModel = WpfHost.Run(() => ViewModel(_clone));
        await WpfHost.Run(() => viewModel.LoadAsync(CancellationToken.None));
        (DiffReviewWindow window, FrameworkElement root) = WpfHost.Run(() => Open(viewModel));
        BoardThread? thread = await WpfHost.Run(() =>
        {
            viewModel.StartComment([.. viewModel.Rows.OfType<DiffLineRow>().Where(row => row.Line.NewLine is 3000 or 3001)]);
            DiffCommentBoxRow box = viewModel.Rows.OfType<DiffCommentBoxRow>().Single();
            box.Text = BoardRig.Ask;

            return viewModel.SaveCommentAsync(box, CancellationToken.None);
        });
        await WpfHost.Run(() => viewModel.OpenInSessionAsync(viewModel.Threads.Single()));

        (double offset, (object Row, double Top) top, DiffThreadViewModel before) = WpfHost.Run(() =>
        {
            ListBox lines = WpfHost.Descendants<ListBox>(root).Single(list => list.Name == "Lines");
            DiffThreadViewModel shown = viewModel.Threads.Single();

            lines.ScrollIntoView(shown);
            WpfHost.Layout(root, 1500, 900);
            shown.Draft = "half typed, not yet a comm";
            viewModel.StartComment([.. viewModel.Rows.OfType<DiffLineRow>().Where(row => row.Line.NewLine == 3010)]);
            viewModel.Rows.OfType<DiffCommentBoxRow>().Single().Text = "a new thread, half typed";
            WpfHost.Layout(root, 1500, 900);

            return (WpfHost.Descendants<ScrollViewer>(lines).First().VerticalOffset, TopRow(lines), shown);
        });

        await _rig.Service.ReplyAsync(BoardRig.Card, thread!.Id, "It skips the header row.", BoardRig.SessionId, CancellationToken.None);
        DiffThreadsState state = await viewModel.ReadThreadsAsync(CancellationToken.None);

        WpfHost.Run(() =>
        {
            viewModel.Apply(state);
            viewModel.Apply(state);
            WpfHost.Layout(root, 1500, 900);

            ListBox lines = WpfHost.Descendants<ListBox>(root).Single(list => list.Name == "Lines");
            DiffThreadViewModel after = viewModel.Threads.Single();

            Assert.Multiple(() =>
            {
                Assert.That(offset, Is.GreaterThan(1000), "the list was scrolled well down the file");
                Assert.That(TopRow(lines).Row, Is.SameAs(top.Row), "the same line is at the top of the viewport");
                Assert.That(TopRow(lines).Top, Is.EqualTo(top.Top).Within(1.0));
                Assert.That(after, Is.SameAs(before));
                Assert.That(after.Draft, Is.EqualTo("half typed, not yet a comm"));
                Assert.That(viewModel.Rows.OfType<DiffCommentBoxRow>().Single().Text, Is.EqualTo("a new thread, half typed"));
                Assert.That(after.Comments.Cast<DiffCommentItem>().Select(comment => (comment.Text, comment.IsOwner)), Is.EqualTo(new[]
                {
                    (BoardRig.Ask, true), ("It skips the header row.", false),
                }));
                Assert.That(after.State, Is.EqualTo("open, replied"));
                Assert.That(WpfHost.VisibleText(root), Does.Contain("It skips the header row."));
            });
        });

        await ScriptedSource.UntilAsync("the reply on show to be marked read", () =>
            _rig.Store.Held(BoardRig.Card)!.Threads.Single().Comments[^1].Read);
        GC.KeepAlive(window);
    }

    [Test]
    public async Task Window_StepsThroughFilesAndThreadsFromItsCommands()
    {
        DiffReviewViewModel viewModel = WpfHost.Run(() => ViewModel(_clone));
        await WpfHost.Run(() => viewModel.LoadAsync(CancellationToken.None));
        List<object> revealed = [];
        viewModel.RevealRequested += revealed.Add;
        await WpfHost.Run(() =>
        {
            viewModel.SelectedFile = viewModel.Files[1];

            return viewModel.ShowFileAsync(viewModel.Files[1], CancellationToken.None);
        });
        await WpfHost.Run(() =>
        {
            viewModel.StartComment([viewModel.Rows.OfType<DiffLineRow>().First()]);
            DiffCommentBoxRow box = viewModel.Rows.OfType<DiffCommentBoxRow>().Single();
            box.Text = "A thread on the short file, to step to.";

            return viewModel.SaveCommentAsync(box, CancellationToken.None);
        });

        string? next = null;
        string? previous = null;

        WpfHost.Run(() =>
        {
            viewModel.NextFileCommand.Execute(null);
            next = viewModel.SelectedFile?.Path;
            viewModel.PreviousFileCommand.Execute(null);
            viewModel.PreviousFileCommand.Execute(null);
            viewModel.PreviousFileCommand.Execute(null);
            previous = viewModel.SelectedFile?.Path;
            viewModel.NextThreadCommand.Execute(null);
        });
        await ScriptedSource.UntilAsync("the thread's file to be on show", () => WpfHost.Run(() =>
            viewModel.SelectedFile?.Path == "src/Short.cs" && viewModel.Rows.OfType<DiffThreadViewModel>().Any()));

        Assert.Multiple(() =>
        {
            Assert.That(next, Is.EqualTo("notes.txt"));
            Assert.That(previous, Is.EqualTo("src/Long.cs"), "stepping stops at the first file");
            Assert.That(revealed.OfType<DiffThreadViewModel>().Select(thread => thread.Id), Does.Contain("B1"));
        });
    }

    [Test]
    public async Task Window_ShowsAFileNotExpandedWithItsReasonAndACappedOneWithItsCount()
    {
        DiffReader small = new(_rig.Git.Runner, _rig.Data, ["main"], new DiffLimits(MaxFileBytes: 4096, MaxRenderedLines: 2));
        using BoardReviewService service = new(_rig.Store, small, _rig.Mailbox, _rig.Kinds, _rig.Log, _rig.Clock, _rig.CardsRoot, null);
        DiffReviewViewModel viewModel = WpfHost.Run(() => new DiffReviewViewModel(service, BoardRig.Workstream(_clone), _rig.Queue, () => null,
            () => _rig.Clock.UtcNow, TimeSpan.FromDays(7), TimeZoneInfo.Utc));
        await WpfHost.Run(() => viewModel.LoadAsync(CancellationToken.None));
        string[] large = WpfHost.Run(() => viewModel.Rows.OfType<DiffNoteRow>().Select(note => note.Text).ToArray());

        await WpfHost.Run(() => viewModel.ShowFileAsync(viewModel.Files[1], CancellationToken.None));
        string[] capped = WpfHost.Run(() => viewModel.Rows.OfType<DiffNoteRow>().Select(note => note.Text).ToArray());

        Assert.Multiple(() =>
        {
            Assert.That(large.Single(), Does.StartWith("The file is ").And.EndWith("over the limit of 4096 bytes set as diffMaxFileBytes: its diff is not read."));
            Assert.That(capped.Single(), Is.EqualTo("Showing the first 2 of 3 diff lines: the rest is past the limit set as diffMaxRenderedLines."));
        });
    }

    [Test]
    public async Task Window_OfACardWithNothingToDiffSaysWhy()
    {
        DiffReviewViewModel viewModel = WpfHost.Run(() => ViewModel(_rig.Folder));
        await WpfHost.Run(() => viewModel.LoadAsync(CancellationToken.None));

        Assert.Multiple(() =>
        {
            Assert.That(viewModel.Facts, Is.EqualTo(new[] { "This card has no stream, and its working directory is not inside a git repository." }));
            Assert.That(viewModel.Files, Is.Empty);
            Assert.That(viewModel.FileHeading, Is.EqualTo("No file selected."));
        });
    }

    [Test]
    public async Task Window_SaysWhenTheCardHasNoStreamAndDatesATrunkOlderThanTheLimit()
    {
        _rig.Clock.UtcNow = DateTimeOffset.UtcNow.AddDays(30);
        DiffReviewViewModel viewModel = WpfHost.Run(() => ViewModel(_clone));
        await WpfHost.Run(() => viewModel.LoadAsync(CancellationToken.None));

        Assert.Multiple(() =>
        {
            Assert.That(viewModel.Facts[0], Is.EqualTo("This card has no stream: showing the repository its working directory is in."));
            Assert.That(viewModel.Facts[1], Does.StartWith("sample-repo, branch sample/card: compared with origin/main as last fetched; its newest commit is dated ")
                .And.EndWith(", 30 days ago."));
        });
    }

    [Test]
    public async Task Window_OfACardWithAStreamShowsEachOfItsRepositories()
    {
        string other = _rig.Git.CreateRepo("other-repo");
        _rig.Git.Git(other, "checkout", "-b", "sample/card");
        _rig.Git.Commit(other, "other.txt", "other\n");
        await _rig.Data.WriteAsync(BoardRig.Card, CardStream.Section,
            new CardStream("sample/card", [new StreamRepo("sample-repo", null, _clone), new StreamRepo("other-repo", null, other)]), CancellationToken.None);
        DiffReviewViewModel viewModel = WpfHost.Run(() => ViewModel(_rig.Folder));

        await WpfHost.Run(() => viewModel.LoadAsync(CancellationToken.None));

        Assert.Multiple(() =>
        {
            Assert.That(viewModel.Files.Where(file => file.HasGroupHeading).Select(file => file.GroupHeading), Is.EqualTo(new[]
            {
                "sample-repo: committed on the branch (2)", "sample-repo: not committed yet (1)", "other-repo: committed on the branch (1)",
            }));
            Assert.That(viewModel.Facts, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task DrawerPart_DrawsTheWayInTheCardsBoardThreadsAndTheReasonWhenThereIsNothingToDiff()
    {
        await _rig.ThreadAsync();
        BoardCardView view = await _rig.ViewAsync();
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard(BoardRig.Card, "Card one").WithCard("card-two", "Card two"));
        List<string> opened = [];
        BoardReviewSectionViewModel board = WpfHost.Run(() => new BoardReviewSectionViewModel(fixture.Shell.Drawer, opened.Add,
            (_, _) => Task.FromResult("Sent to this card's session as message sample.")));
        ReviewSectionViewModel section = WpfHost.Run(() => new ReviewSectionViewModel(fixture.Shell.Drawer, (_, _, _, _) => Task.FromResult(string.Empty)) { Board = board });

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();
            fixture.Shell.Refresh();
            board.Show(new Dictionary<string, BoardDrawerState>
            {
                [BoardRig.Card] = new(BoardThreadItem.From(view, TimeZoneInfo.Utc), true, string.Empty, view.NotSent),
                ["card-two"] = new([], false, "This card has no stream, and its working directory is not inside a git repository.", 0),
            });

            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-two"));
            FrameworkElement other = Draw(section);
            Button disabled = WpfHost.Descendants<Button>(other).First(button => (button.Content as string) == "Review changes");
            List<string> otherText = [.. WpfHost.VisibleText(other)];
            bool otherEnabled = disabled.Command.CanExecute(null);

            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card(BoardRig.Card));
            FrameworkElement drawn = Draw(section);
            Button open = WpfHost.Descendants<Button>(drawn).First(button => (button.Content as string) == "Review changes");
            open.Command.Execute(null);

            Assert.Multiple(() =>
            {
                Assert.That(otherText, Is.EqualTo(new[]
                {
                    "No review threads on the pull requests this card watches.",
                    "Review changes", "This card has no stream, and its working directory is not inside a git repository.",
                }));
                Assert.That(otherEnabled, Is.False);
                Assert.That(WpfHost.VisibleText(drawn), Is.EqualTo(new[]
                {
                    "No review threads on the pull requests this card watches.",
                    "Review changes",
                    "B1: src/sample/File.cs lines 40-41 at 2222222", "open, not sent",
                    "You, 2 Jan 09:00", "not sent", BoardRig.Ask,
                    "Send 1 comment",
                }));
                Assert.That(opened, Is.EqualTo(new[] { BoardRig.Card }));
                Assert.That(errors, Is.Empty);
            });
        });
    }

    [Test]
    public void Badge_SaysBoardCommentsNotSentApartFromSessionRepliesNotRead()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new ReviewBadge(0, false, 2, 0).Text, Is.EqualTo("2 board comments not sent"));
            Assert.That(new ReviewBadge(0, false, 0, 1).Text, Is.EqualTo("1 session reply not read"));
            Assert.That(new ReviewBadge(3, true, 1, 2).Text, Is.EqualTo("3 open threads, your comment waiting, 1 board comment not sent, 2 session replies not read"));
            Assert.That(new ReviewBadge(3, false).Text, Is.EqualTo("3 open threads"));
            Assert.That(new ReviewBadge(0, false, 1, 0), Is.EqualTo(new ReviewBadge(0, false, 1, 0)));
            Assert.That(new ReviewBadge(0, false, 1, 0), Is.Not.EqualTo(new ReviewBadge(0, false, 0, 1)));
        });
    }

    [Test]
    public async Task GatherAsync_PutsTheBoardCountsOnTheBadgeAndSetsEqualFacetsWhenNothingChanged()
    {
        BoardThread thread = await _rig.ThreadAsync();
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard(BoardRig.Card, "Card one"));
        BoardReviewSectionViewModel section = WpfHost.Run(() => new BoardReviewSectionViewModel(fixture.Shell.Drawer, _ => { }, (_, _) => Task.FromResult(string.Empty)));
        WpfHost.Run(() =>
        {
            fixture.Shell.Refresh();
            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card(BoardRig.Card));
        });
        DiffWindows windows = new(card => ViewModel(card.WorkingDirectory));
        DiffReviewViewModel open = WpfHost.Run(() => ViewModel(_clone));
        using IDisposable tracked = windows.Track(open);
        BoardReviewParticipant participant = new(new BoardReviewPresenter(_rig.Service, _rig.Mailbox, section, windows, () => BoardRig.Card, TimeZoneInfo.Utc));
        BoardSnapshot snapshot = new([BoardRig.Workstream(_clone), BoardRig.Workstream(_clone) with { Key = "card-two" }], [], Pr.T0);
        RecordingSurface first = new();
        RecordingSurface second = new();
        RecordingSurface replied = new();

        Action<IBoardSurface> applyFirst = await participant.GatherAsync(snapshot, CancellationToken.None);
        Action<IBoardSurface> applySecond = await participant.GatherAsync(snapshot, CancellationToken.None);
        WpfHost.Run(() =>
        {
            applyFirst(first);
            applySecond(second);
        });
        await _rig.Service.OpenInSessionAsync(BoardRig.Card, thread.Id, CancellationToken.None);
        await _rig.Service.ReplyAsync(BoardRig.Card, thread.Id, "It skips the header row.", BoardRig.SessionId, CancellationToken.None);
        Action<IBoardSurface> applyReplied = await participant.GatherAsync(snapshot, CancellationToken.None);
        WpfHost.Run(() => applyReplied(replied));

        Assert.Multiple(() =>
        {
            Assert.That(first.Facets[(BoardRig.Card, ReviewParticipant.BadgeSlot)].ViewModel, Is.EqualTo(new ReviewBadge(0, false, 1, 0)));
            Assert.That(first.Cleared, Does.Contain(("card-two", ReviewParticipant.BadgeSlot)));
            Assert.That(second.Facets, Is.EqualTo(first.Facets), "an unchanged board sets equal facets, which the board does not redraw");
            Assert.That(replied.Facets[(BoardRig.Card, ReviewParticipant.BadgeSlot)].ViewModel, Is.EqualTo(new ReviewBadge(0, false, 0, 1)));
            Assert.That(open.Threads.Single().State, Is.EqualTo("open, replied, not known: the worktree is not there or has no commit"),
                "an open window is brought its card's threads by the refresh");
            Assert.That(section.Items.OfType<BoardThreadItem>().Single().NeedsAttention, Is.True);
            Assert.That(section.CanReview, Is.True);
        });
    }

    [Test]
    public async Task GatherAsync_WithHostThreadsTooPutsBothCountsOnTheOneBadge()
    {
        using ReviewService host = new(new ReviewThreadStore(ReviewThreadStore.FolderIn(_rig.Folder)), _rig.Ledger, _rig.Mailbox, _rig.Kinds, _rig.Log,
            _rig.Clock, _rig.CardsRoot, ReviewDeliverFrom.Owner, TimeSpan.FromDays(14), _rig.Feed.FindAsync, _rig.Service.WasMirrored);
        await _rig.ReportPullRequestAsync();
        await _rig.ThreadAsync();
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        BoardReviewSectionViewModel board = WpfHost.Run(() => new BoardReviewSectionViewModel(fixture.Shell.Drawer, _ => { }, (_, _) => Task.FromResult(string.Empty)));
        ReviewSectionViewModel section = WpfHost.Run(() => new ReviewSectionViewModel(fixture.Shell.Drawer, (_, _, _, _) => Task.FromResult(string.Empty)) { Board = board });
        Theseus.Core.Transcripts.TranscriptFollower transcripts = new(Path.Combine(_rig.Folder, "projects"), Path.Combine(_rig.Folder, "offsets.json"),
            path => File.OpenRead(path));
        ReviewParticipant participant = new(_rig.Watches, _rig.Feed, host, transcripts, _rig.Ledger, _rig.Mailbox, section, TimeZoneInfo.Utc,
            new BoardReviewPresenter(_rig.Service, _rig.Mailbox, board, new DiffWindows(card => ViewModel(card.WorkingDirectory)), () => string.Empty, TimeZoneInfo.Utc));
        BoardSnapshot snapshot = new([BoardRig.Workstream(_clone)], [], Pr.T0);
        RecordingSurface boardOnly = new();
        RecordingSurface both = new();

        Action<IBoardSurface> applyBoardOnly = await participant.GatherAsync(snapshot, CancellationToken.None);
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        await host.AcceptAsync(new Theseus.Core.Events.PullRequestThread(
            new Theseus.Core.Events.PullRequestRef(123, Pr.Url, Pr.Title, "refs/heads/" + BoardRig.Branch, "refs/heads/main"), 456,
            Theseus.Core.Events.PullRequestThreadStatus.Open, BoardRig.File, 42, Pr.Head,
            [new Theseus.Core.Events.PullRequestComment(1, "Sample Owner", true, Pr.T0.AddMinutes(5), "A point made on the host, to be delivered.")]), CancellationToken.None);
        Action<IBoardSurface> applyBoth = await participant.GatherAsync(snapshot with { NowUtc = Pr.T0.AddMinutes(5) }, CancellationToken.None);
        WpfHost.Run(() =>
        {
            applyBoardOnly(boardOnly);
            applyBoth(both);
        });

        Assert.Multiple(() =>
        {
            Assert.That(boardOnly.Facets[(BoardRig.Card, ReviewParticipant.BadgeSlot)].ViewModel, Is.EqualTo(new ReviewBadge(0, false, 1, 0)));
            Assert.That(both.Facets[(BoardRig.Card, ReviewParticipant.BadgeSlot)].ViewModel, Is.EqualTo(new ReviewBadge(1, true, 1, 0)));
            Assert.That(((ReviewBadge)both.Facets[(BoardRig.Card, ReviewParticipant.BadgeSlot)].ViewModel).Text,
                Is.EqualTo("1 open thread, your comment waiting, 1 board comment not sent"));
        });
    }

    [Test]
    public async Task Register_WithTheStreamFeatureSetUpAndNoPackRegistersTheBoardsToolsSectionAndParticipant()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        Directory.CreateDirectory(fixture.Paths.FeaturesDirectory);
        await File.WriteAllTextAsync(Path.Combine(fixture.Paths.FeaturesDirectory, "stream.json"),
            System.Text.Json.JsonSerializer.Serialize(new { worktreesDirectory = _rig.Git.Worktrees, clonesDirectory = _rig.Git.Clones }));

        WpfHost.Run(() => fixture.Registry.Run([new EventsModule(), new ReviewModule()]));

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Contributions<IMcpTool>().Select(tool => tool.Name), Is.EquivalentTo(new[]
            {
                BoardReviewTools.ListName, BoardReviewTools.ReplyName, BoardReviewTools.ResolveName,
            }));
            Assert.That(fixture.Registry.Contributions<MessageKindInfo>(), Is.SupersetOf(ReviewService.Kinds));
            Assert.That(fixture.Registry.Contributions<DrawerSectionRegistration>().Select(section => section.Title), Is.EqualTo(new[] { "Review" }));
            Assert.That(((ReviewSectionViewModel)fixture.Registry.Contributions<DrawerSectionRegistration>().Single().ViewModel).Board, Is.Not.Null);
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>().Select(participant => participant.Name), Is.EqualTo(new[] { "board review threads" }));
            Assert.That(fixture.Registry.Contributions<ResourceDictionary>().OfType<DiffResources>(), Has.Exactly(1).Items);
            Assert.That(fixture.Registry.Contributions<ModuleStop>().Select(stop => stop.Name), Does.Contain("Board review"));
        });
    }

    private DiffReviewViewModel ViewModel(string workingDirectory) =>
        new(_rig.Service, BoardRig.Workstream(workingDirectory), _rig.Queue, () => null, () => _rig.Clock.UtcNow, TimeSpan.FromDays(7), TimeZoneInfo.Utc);

    private static (DiffReviewWindow Window, FrameworkElement Root) Open(DiffReviewViewModel viewModel)
    {
        DiffReviewWindow window = new() { DataContext = viewModel };
        FrameworkElement root = (FrameworkElement)window.Content;

        WpfHost.Layout(root, 1500, 900);

        return (window, root);
    }

    /// <summary>The row drawn at the top of the list's viewport, and how far its top edge is from the viewport's.</summary>
    private static (object Row, double Top) TopRow(ListBox lines)
    {
        ScrollViewer viewer = WpfHost.Descendants<ScrollViewer>(lines).First();

        return WpfHost.Descendants<ListBoxItem>(lines)
            .Select(item => (Row: item.DataContext, Top: item.TransformToAncestor(viewer).Transform(new Point(0, 0)).Y, item.ActualHeight))
            .Where(item => item.Top + item.ActualHeight > 0.5)
            .OrderBy(item => item.Top)
            .Select(item => (item.Row, item.Top))
            .First();
    }

    private static IDisposable Templates()
    {
        ResourceDictionary[] dictionaries = [new ReviewResources(), new DiffResources()];

        foreach (ResourceDictionary dictionary in dictionaries)
        {
            Application.Current.Resources.MergedDictionaries.Add(dictionary);
        }

        return new Removal(dictionaries);
    }

    private static FrameworkElement Draw(object viewModel)
    {
        ContentControl host = new() { Content = viewModel };

        WpfHost.Layout(host, 480, 600);

        return host;
    }

    private sealed class Removal(ResourceDictionary[] dictionaries) : IDisposable
    {
        public void Dispose()
        {
            foreach (ResourceDictionary dictionary in dictionaries)
            {
                Application.Current.Resources.MergedDictionaries.Remove(dictionary);
            }
        }
    }

    private sealed class RecordingSurface : IBoardSurface
    {
        public Dictionary<(string Card, string Slot), CardFacet> Facets { get; } = [];

        public List<(string Card, string Slot)> Cleared { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet) => Facets[(cardKey, facet.Slot)] = facet;

        public void ClearFacet(string cardKey, string slot) => Cleared.Add((cardKey, slot));

        public void Notice(string text)
        {
        }
    }
}
