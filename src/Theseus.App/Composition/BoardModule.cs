using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Persistence;
using Theseus.Model.Settings;

namespace Theseus.App.Composition;

/// <summary>The board: its plan files and order, the migration that runs before it is built, and the board itself.</summary>
public sealed class BoardModule(StartupState startup)
{
    /// <summary>Registers the board's objects.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton(provider => new PlanStore(startup.Current.PlanDirectory));
        services.AddSingleton(provider => new BoardStore(
            Path.Combine(startup.DataDirectory, "board.json"), provider.GetRequiredService<StoreHealth>()));
        services.AddSingleton(provider => new BoardViewModel(provider.GetRequiredService<PlanStore>(),
            provider.GetRequiredService<BoardStore>(), provider.GetRequiredService<SettingsStore>()));
        services.AddSingleton<BoardSnapshotSource>();
    }

    /// <summary>Before the board is built, not after: it reads the settings this may rewrite.</summary>
    public void Migrate(IServiceProvider services)
    {
        SettingsStore settings = services.GetRequiredService<SettingsStore>();
        startup.Current = settings.Read();

        Directory.CreateDirectory(startup.Current.PlanDirectory);

        PlanStore plans = services.GetRequiredService<PlanStore>();
        BoardStore boardStore = services.GetRequiredService<BoardStore>();

        BoardMigration.Run(settings, boardStore, plans);
        BoardMigration.Tidy(settings, boardStore);
        startup.Steps.Mark("settings and migration", StartupState.StartUp);
    }
}
