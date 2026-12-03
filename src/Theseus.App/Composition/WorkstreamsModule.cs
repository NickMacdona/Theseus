using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Persistence;

namespace Theseus.App.Composition;

/// <summary>Workstreams: the work items (issues and pull requests) recorded against cards.</summary>
public sealed class WorkstreamsModule(StartupState startup)
{
    /// <summary>Registers the workstreams' objects.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton(provider => new WorkItemBook(
            Path.Combine(startup.DataDirectory, "work-items.json"), provider.GetRequiredService<StoreHealth>()));
    }

    /// <summary>Gives the shell the work items, and reads pull requests again when they change.</summary>
    public void Wire(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();
        WorkItemBook workItems = services.GetRequiredService<WorkItemBook>();

        shell.WorkItems = workItems;
        workItems.Changed += (_, _) => startup.Dispatcher.BeginInvoke(shell.SyncPullRequests);
    }

    /// <summary>
    /// Pull request and CI status on cards, read from GitHub with no token (pr-ci-status). The first poll waits for the
    /// timer's first tick, a minute in, as the update check does, so the board is up first.
    /// </summary>
    public void WireCiStatus(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();

        startup.GitHubStatus = new Theseus.Model.CiStatus.GitHubStatusClient(Theseus.App.Services.AppVersion.Current);
        startup.CiStatus = new CiStatusViewModel(startup.GitHubStatus);
        shell.CiStatus = startup.CiStatus;
        shell.SyncPullRequests();
    }
}
