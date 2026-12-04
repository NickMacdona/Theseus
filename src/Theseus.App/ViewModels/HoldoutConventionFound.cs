using Theseus.Model.Links;

namespace Theseus.App.ViewModels;

/// <summary>A project's holdout convention, and where its home clone was found.</summary>
/// <param name="Convention">The convention.</param>
/// <param name="FoundBy">Where the clone was looked for, for the log; null when the clone found before was kept.</param>
public sealed record HoldoutConventionFound(HoldoutConvention Convention, string? FoundBy);
