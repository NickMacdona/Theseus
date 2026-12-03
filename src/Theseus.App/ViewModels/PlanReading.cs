using Theseus.Model.Domain;

namespace Theseus.App.ViewModels;

/// <summary>Every plan file that could be read, by key, and how many could not, as read off the window's thread.</summary>
/// <param name="Plans">The plans, by key.</param>
/// <param name="Unreadable">How many plan files could not be read.</param>
public sealed record PlanReading(IReadOnlyDictionary<string, SessionPlan> Plans, int Unreadable);
