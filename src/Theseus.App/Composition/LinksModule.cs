using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Persistence;
using Theseus.Model.Projects;
using Theseus.Model.Settings;

namespace Theseus.App.Composition;

/// <summary>Links: the book of links between cards and the chains panel that shows them.</summary>
public sealed class LinksModule(StartupState startup)
{
    /// <summary>Registers the links' objects.</summary>
    public void Register(IServiceCollection services)
    {
        // Sessions report on links from the MCP server's threads, so a change made off the UI thread
        // redraws the board. The board's own changes already refresh it.
        services.AddSingleton(provider => new LinkBook(
            new LinkStateStore(startup.Files.Claim("links.json"),
                provider.GetRequiredService<StoreHealth>()),
            new SystemClock())
        {
            CurrentPieceOf = provider.GetRequiredService<ShellViewModel>().CurrentPieceOf,
        });
        services.AddSingleton(provider =>
        {
            ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
            SettingsStore settings = provider.GetRequiredService<SettingsStore>();

            return new ChainsViewModel(
                provider.GetRequiredService<LinkBook>(),
                () => [.. shell.Board.Cards],
                () => settings.Read().BriefFolderName,
                shell.Refresh,
                key => shell.ShowCardLinksCommand.Execute(shell.Board.Card(key)));
        });
    }

    /// <summary>Gives the shell its chains panel, its store notice and its snapshots, and the chains what they ask of the shell.</summary>
    public void Wire(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();
        services.GetRequiredService<LinkBook>();
        BoardSnapshotSource snapshots = services.GetRequiredService<BoardSnapshotSource>();
        ChainsViewModel chains = services.GetRequiredService<ChainsViewModel>();

        shell.Chains = chains;
        services.GetRequiredService<StoreHealthViewModel>();
        shell.Settings.Snapshots = new SnapshotsViewModel(startup.Snapshots!, startup.Confirm, () => startup.Restart(shell));

        if (startup.Restored is not null)
        {
            shell.Warn(startup.Restored);
        }

        shell.Snapshots = snapshots;
        chains.ReportArrived = shell.Say;
        chains.FocusCard = key => shell.FocusCardCommand.Execute(shell.Board.Card(key));
        chains.WaitingForYou.Actions = new WaitingQuestionActions((key, given) => shell.AnswerQuestion(key, given),
            key => shell.FocusCardCommand.Execute(shell.Board.Card(key)), key => NotAQuestion(shell, key), key => ShowOnBoard(shell, key));
        chains.ReportConfirmed = shell.ReportConfirmed;
        ReportDesk reports = new(DeskShell(shell, chains, services.GetRequiredService<Theseus.Model.Markdown.DiagramCheck>()),
            new SentBackBook(startup.Files.Claim("sent-back.json"), services.GetRequiredService<StoreHealth>()));
        reports.Show = model => new ReportWindow(model) { Owner = startup.MainWindow }.Show();
        reports.Overviews = OverviewDeskFor(services, shell);
        shell.Reports = reports;
        chains.OpenReport = reports.Open;
        chains.IsOwnersToAccept = reports.IsOwnersToAccept;
        chains.SentBackOf = reports.SentBackLine;
        chains.ProjectTitle = shell.ProjectTitle;
        chains.StartAsked = key => shell.StartRequests.Pending.Any(request => string.Equals(request.CardKey, key, StringComparison.OrdinalIgnoreCase));
        chains.Settings = services.GetRequiredService<SettingsStore>();
    }

    private OverviewDesk OverviewDeskFor(IServiceProvider services, ShellViewModel shell)
    {
        SettingsStore settings = services.GetRequiredService<SettingsStore>();
        Theseus.Infrastructure.Platform.Edge.EdgePdfPrinting printing = new(Path.Combine(startup.DataDirectory, "pdf"),
            new Theseus.Infrastructure.Platform.Edge.EdgeExecutable().Find, TimeSpan.FromSeconds(120));
        OverviewDesk desk = new(new OverviewReport(new Theseus.Infrastructure.Persistence.Projects.OverviewRecordFiles()),
            new OverviewPdf(services.GetRequiredService<Theseus.Model.Markdown.IDiagramDrawing>(), printing),
            name => settings.Read().ProjectRunStates.ContainsKey(name), () => DateTimeOffset.Now)
        {
            Show = model => new ReportWindow(model) { Owner = startup.MainWindow }.Show(),
            OpenFile = shell.OpenFile,
            Notice = shell.Say,
        };

        return desk;
    }

    private static ReportDeskShell DeskShell(ShellViewModel shell, ChainsViewModel chains, Theseus.Model.Markdown.DiagramCheck diagrams) => new()
    {
        DiagramFaultsIn = text => diagrams.FaultsInAsync(text, CancellationToken.None),
        Links = () => chains.AllLinks,
        OpenFile = shell.OpenFile,
        Notice = shell.Say,
        TitleOf = key => shell.Board.Card(key)?.Title ?? key,
        AcceptBetweenSteps = chains.AcceptBetweenSteps,
        Confirm = chains.Confirm,
        Reject = chains.Reject,
        WriteProjectFile = shell.WriteProjectFile,
        PieceEvents = () => shell.PieceEvents,
        Now = () => DateTimeOffset.UtcNow,
        CardOfPiece = (project, slug) => shell.ProjectReadingOf(project)?.File?.Workstreams
            .LastOrDefault(row => string.Equals(row.Slug, slug, StringComparison.OrdinalIgnoreCase))?.Workstream,
        LogFor = shell.LogFor,
        Deliver = shell.Deliver,
        ChecksSummaryOf = shell.ChecksSummaryOf,
        CheckStepOf = key => shell.Board.Card(key) is { } card ? shell.CheckStepOf(card.Workstream) : null,
        ChecksConverged = key => shell.Board.Card(key) is { } card && shell.CheckStepOf(card.Workstream) is { } step
                                 && shell.CheckRecords.Of(step.RecordsFolder).Read().IsConverged,
        MemberOf = shell.MemberOf,
        ReadingOf = shell.ProjectReadingOf,
    };

    private static void NotAQuestion(ShellViewModel shell, string key)
    {
        if (shell.Board.Card(key)?.Workstream.LastSessionId is { } session)
        {
            shell.Questions.ClearGuess(session);
            shell.RefreshInBackground();
        }
    }

    private static void ShowOnBoard(ShellViewModel shell, string key)
    {
        if (shell.Board.Card(key) is not { } card)
        {
            return;
        }

        if (shell.IsProjectViewShown)
        {
            shell.CloseProject();
        }

        shell.Board.Select(card);
        shell.Reveal(card);
    }
}
