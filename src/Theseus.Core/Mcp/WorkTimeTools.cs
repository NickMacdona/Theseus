using Theseus.Core.Attention;
using Theseus.Core.Domain;
using Theseus.Core.Refresh;

namespace Theseus.Core.Mcp;

/// <summary>The four tools the server has always offered, over one work log.</summary>
public static class WorkTimeTools
{
    public static readonly IReadOnlyList<string> Names =
        [StartWorkTool.ToolName, StopWorkTool.ToolName, TimeForTool.ToolName, WhoAmITool.ToolName];

    /// <param name="card">The card with a key as the board holds it, or null when there is none.</param>
    /// <param name="cardFile">Where the card with a key is kept on the board.</param>
    /// <param name="zone">The time zone a bare date means midnight in. Defaults to this machine's.</param>
    /// <param name="whoAmI">What other features add to <c>whoami</c>.</param>
    public static IReadOnlyList<IMcpTool> Create(
        WorkLog work,
        Func<string, Workstream?> card,
        Func<string, string> cardFile,
        Func<IReadOnlyList<AttentionInterval>> attention,
        ICardIssues issues,
        IRefreshRequests refresh,
        Func<DateTimeOffset> clock,
        TimeZoneInfo? zone = null,
        WhoAmIFacts? whoAmI = null)
    {
        TimeZoneInfo local = zone ?? TimeZoneInfo.Local;

        return
        [
            new StartWorkTool(work, issues, refresh, clock, local),
            new StopWorkTool(work, clock, local),
            new TimeForTool(work, attention, clock, local),
            new WhoAmITool(work, card, cardFile, whoAmI),
        ];
    }
}
