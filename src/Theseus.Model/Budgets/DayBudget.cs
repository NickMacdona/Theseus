using Theseus.Model.Running;

namespace Theseus.Model.Budgets;

/// <summary>
/// Decides whether a headless run may start, from what the ledger says its card and project have spent today, and
/// gives it the least of the per-run limits and what is left of each day. Runs still going are not
/// counted: their cost is only known when they end.
/// </summary>
public static class DayBudget
{
    /// <summary>Checks one card's next run.</summary>
    /// <param name="settings">The limits in force: the project's own, or the app's.</param>
    /// <param name="ledger">Every ended run.</param>
    /// <param name="workstream">The card's key.</param>
    /// <param name="project">The card's project, or null.</param>
    /// <param name="now">Now.</param>
    /// <param name="zone">The zone whose calendar day the day limits count in.</param>
    public static BudgetVerdict Check(
        BudgetSettings settings,
        IEnumerable<RunRecord> ledger,
        string workstream,
        string? project,
        DateTimeOffset now,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(zone);

        DateTime today = TimeZoneInfo.ConvertTime(now, zone).Date;
        List<RunRecord> todays = ledger.Where(run => TimeZoneInfo.ConvertTime(run.EndedUtc, zone).Date == today).ToList();

        decimal cardSpent = Spent(todays.Where(run => Same(run.Workstream, workstream)));
        if (settings.CardDayCostLimitUsd is { } cardLimit && cardSpent >= cardLimit)
        {
            return Refused(BudgetLimit.CardDay,
                $"Stopped at its limit: card's spend today {Money.Usd(cardSpent)} of {Money.Usd(cardLimit)} a day.");
        }

        decimal projectSpent = project is null ? 0m : Spent(todays.Where(run => Same(run.Project, project)));
        if (project is not null && settings.ProjectDayCostLimitUsd is { } projectLimit && projectSpent >= projectLimit)
        {
            return Refused(BudgetLimit.ProjectDay,
                $"Stopped at its limit: project {project}'s spend today {Money.Usd(projectSpent)} of {Money.Usd(projectLimit)} a day.");
        }

        (decimal? cost, BudgetLimit kind, decimal? full) = (settings.RunCostLimitUsd, BudgetLimit.RunCost, settings.RunCostLimitUsd);

        if (settings.CardDayCostLimitUsd is { } cardDay && (cost is null || cardDay - cardSpent < cost))
        {
            (cost, kind, full) = (cardDay - cardSpent, BudgetLimit.CardDay, cardDay);
        }

        if (project is not null && settings.ProjectDayCostLimitUsd is { } projectDay && (cost is null || projectDay - projectSpent < cost))
        {
            (cost, kind, full) = (projectDay - projectSpent, BudgetLimit.ProjectDay, projectDay);
        }

        return new BudgetVerdict(
            new RunLimits(cost, settings.RunTokenLimit, settings.RunTimeLimitMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : null, kind, full,
                settings.StopAtPercent),
            null,
            null);
    }

    private static BudgetVerdict Refused(BudgetLimit limit, string detail) => new(null, limit, detail);

    private static decimal Spent(IEnumerable<RunRecord> runs) => runs.Sum(run => run.CostUsd ?? 0m);

    private static bool Same(string? left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
