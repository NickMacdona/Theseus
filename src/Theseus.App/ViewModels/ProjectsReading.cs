using Theseus.Model.Running;

namespace Theseus.App.ViewModels;

/// <summary>What the projects step reads from disk at one refresh, so the window's thread only applies it.</summary>
/// <param name="Conventions">Each project's holdout convention, as found.</param>
/// <param name="Holdouts">Each project's holdout folder and the work its scenarios name.</param>
/// <param name="Stores">The stores the project cards and views are drawn from.</param>
/// <param name="Ledger">The run ledger the check plans count a writer's tries from, or null when there is none.</param>
public sealed record ProjectsReading(HoldoutConventionLookup Conventions, HoldoutReading Holdouts, ProjectStoreReading Stores,
    IReadOnlyList<RunRecord>? Ledger);
