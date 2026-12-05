using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.Infrastructure.Persistence.Projects;
using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Persistence;

namespace Theseus.App.Composition;

/// <summary>Projects: the stages sessions report, and every card's time and events kept against the piece of work it serves.</summary>
public sealed class ProjectsModule(StartupState startup)
{
    /// <summary>Registers the projects' objects.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton<Theseus.Model.Projects.IProjectRepository, ProjectFileRepository>();
        services.AddSingleton<Theseus.Model.Projects.IProjectFolderEvents>(_ =>
            new ProjectFolderWatcher(TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1.5)));
        services.AddSingleton(provider => new Theseus.Model.Projects.StageReportBook(
            startup.Files.Claim("stage-skips.json"), provider.GetRequiredService<StoreHealth>()));
        services.AddSingleton(provider =>
        {
            ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();

            return new Theseus.Model.Projects.PieceEvents(
                new JsonLinesLog<Theseus.Model.Projects.PieceEvent>(startup.Files.Claim("piece-events.jsonl")),
                shell.PieceIds, shell.MemberOf, cardKey => PieceOf(provider, cardKey), () => DateTimeOffset.UtcNow);
        });
    }

    /// <summary>
    /// 7.3: every card's time goes to the piece it was spent on. A card's piece is found from the board as it stands;
    /// what the owner and sessions do to a piece is kept with its time and who did it.
    /// </summary>
    public string? PieceOf(IServiceProvider services, string cardKey)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();

        return services.GetRequiredService<BoardSnapshotSource>().Current.Card(cardKey)?.Workstream is { } card
            ? shell.PieceIds.IdOf(card, shell.MemberOf, services.GetRequiredService<LinkBook>().Active)
            : null;
    }

    /// <summary>Gives the shell the stage reports and piece events, and forgets a card's stage when it is launched.</summary>
    public void Wire(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();
        Theseus.Model.Projects.StageReportBook stageReports = services.GetRequiredService<Theseus.Model.Projects.StageReportBook>();

        shell.StageReports = stageReports.Reports;
        stageReports.Changed += (_, _) => startup.Dispatcher.BeginInvoke(shell.RefreshInBackground);

        shell.PieceEvents = services.GetRequiredService<Theseus.Model.Projects.PieceEvents>();

        if (startup.Launcher is not null)
        {
            startup.Launcher.LaunchedCard = stageReports.Forget;
        }
    }
}
