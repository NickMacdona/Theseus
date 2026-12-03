using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Persistence;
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
            new LinkStateStore(Path.Combine(startup.DataDirectory, "links.json"),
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
        chains.ReportConfirmed = shell.ReportConfirmed;
        chains.ProjectTitle = shell.ProjectTitle;
        chains.StartAsked = key => shell.StartRequests.Pending.Any(request => string.Equals(request.CardKey, key, StringComparison.OrdinalIgnoreCase));
        chains.Settings = services.GetRequiredService<SettingsStore>();
    }
}
