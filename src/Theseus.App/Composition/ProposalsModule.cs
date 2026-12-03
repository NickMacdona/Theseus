using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Persistence;

namespace Theseus.App.Composition;

/// <summary>Proposals: the book of proposed workstreams and the panel where the owner reviews them.</summary>
public sealed class ProposalsModule(StartupState startup)
{
    /// <summary>Registers the proposals' objects.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton(provider => new Theseus.Model.Proposals.ProposalBook(
            new Theseus.Model.Proposals.ProposalStateStore(
                Path.Combine(startup.DataDirectory, "proposals.json"), provider.GetRequiredService<StoreHealth>()),
            new SystemClock()));
        services.AddSingleton(provider =>
        {
            ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();

            return new ProposalsViewModel(provider.GetRequiredService<Theseus.Model.Proposals.ProposalBook>(), () => [.. shell.Board.Cards],
                shell.ReviewProposal)
            {
                Arrived = shell.Say,
                Rejected = shell.ProposalRejected,
                ShowBrief = brief => new RecordsWindow(new RecordsViewModel($"Brief: {Path.GetFileName(Path.GetDirectoryName(brief))}",
                    new Theseus.Model.Projects.RecordEntry("Brief", "What the proposing session asks the new workstream to do",
                        Theseus.Model.Projects.StageNodeState.Done, brief) { StateText = "written" },
                    path => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })))
                {
                    Owner = startup.MainWindow,
                }.Show(),
            };
        });
    }

    /// <summary>Puts the proposals in the chains panel, and updates them when the book changes.</summary>
    public void Wire(IServiceProvider services)
    {
        Theseus.Model.Proposals.ProposalBook proposals = services.GetRequiredService<Theseus.Model.Proposals.ProposalBook>();
        ProposalsViewModel proposed = services.GetRequiredService<ProposalsViewModel>();

        services.GetRequiredService<ChainsViewModel>().Proposals = proposed;
        proposals.Changed += (_, _) => startup.Dispatcher.BeginInvoke(proposed.Update);
    }
}
