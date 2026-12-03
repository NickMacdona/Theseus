using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Infrastructure.Persistence.Migrations;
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
            startup.Files.Claim("board.json"), provider.GetRequiredService<StoreHealth>()));
        services.AddSingleton(provider => new BoardViewModel(provider.GetRequiredService<PlanStore>(),
            provider.GetRequiredService<BoardStore>(), provider.GetRequiredService<SettingsStore>()));
        services.AddSingleton<BoardSnapshotSource>();
    }

    /// <summary>
    /// Before the board is built, not after: it reads the settings the migrations may rewrite. The board's split and tidy
    /// are migrations 1 and 2, each safe to run again.
    /// </summary>
    public void Migrate(IServiceProvider services)
    {
        SettingsStore settings = services.GetRequiredService<SettingsStore>();
        startup.Current = settings.Read();

        Directory.CreateDirectory(startup.Current.PlanDirectory);

        PlanStore plans = services.GetRequiredService<PlanStore>();
        BoardStore boardStore = services.GetRequiredService<BoardStore>();

        BoardMigrations board = new(settings, boardStore, plans);
        MigrationRunner migrations = new(
            new JsonDocumentStore<DataVersion>(startup.Files.Claim("schema.json"), "the data folder's version",
                StoreFailureMode.ReadOnly, services.GetRequiredService<StoreHealth>()),
            [
                new DataMigration(1, "split the board into stages and areas", () => board.Split()),
                new DataMigration(2, "tidy the board's columns and rows", () => board.Tidy()),
                new DataMigration(3, "keep card order on the board, not in plan files", () => board.OrderOutOfPlans()),
            ]);
        int reached = migrations.Run(migration =>
            startup.Information("Migrating the data folder to version {Number}: {Name}", migration.Number, migration.Name));

        if (reached > migrations.Latest)
        {
            startup.Warning("The data folder is at version {Version}, newer than this build's {Latest}, so it was not migrated",
                reached, migrations.Latest);
        }

        startup.Steps.Mark("settings and migration", StartupState.StartUp);
    }
}
