using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Persistence;

namespace Theseus.App.Composition;

/// <summary>Duties: the instructions given to cards on a schedule, kept so they survive a restart of Theseus or the machine.</summary>
public sealed class DutiesModule(StartupState startup)
{
    /// <summary>Registers the duties' objects.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton(provider => new Theseus.Model.Duties.DutyBook(
            new Theseus.Model.Duties.DutyStore(Path.Combine(startup.DataDirectory, "duties.json"),
                provider.GetRequiredService<StoreHealth>()),
            provider.GetRequiredService<SystemClock>()));
    }

    /// <summary>Gives the shell the duties and the windows it asks about them in.</summary>
    public void Wire(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();

        shell.Duties = services.GetRequiredService<Theseus.Model.Duties.DutyBook>();
        shell.ShowDutiesWindow = model =>
            new DutiesWindow(model) { Owner = startup.ActiveWindow }.ShowDialog();
        shell.AskDuty = model =>
            new DutyEditWindow(model) { Owner = startup.ActiveWindow }.ShowDialog() == true;
        shell.ConfirmDutyDelete = text =>
            new QuestionWindow("Delete duties?", text, "_Delete") { Owner = startup.ActiveWindow }.Ask() == true;
    }
}
