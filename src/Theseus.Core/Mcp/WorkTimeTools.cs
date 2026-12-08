using Theseus.Core.Attention;

namespace Theseus.Core.Mcp;

/// <summary>The four tools the server has always offered, over one work log.</summary>
public static class WorkTimeTools
{
    public static readonly IReadOnlyList<string> Names =
        [StartWorkTool.ToolName, StopWorkTool.ToolName, TimeForTool.ToolName, WhoAmITool.ToolName];

    /// <param name="zone">The time zone a bare date means midnight in. Defaults to this machine's.</param>
    public static IReadOnlyList<IMcpTool> Create(
        WorkLog work,
        Func<IReadOnlyList<AttentionInterval>> attention,
        Func<DateTimeOffset> clock,
        TimeZoneInfo? zone = null)
    {
        TimeZoneInfo local = zone ?? TimeZoneInfo.Local;

        return
        [
            new StartWorkTool(work, clock, local),
            new StopWorkTool(work, clock, local),
            new TimeForTool(work, attention, clock, local),
            new WhoAmITool(work),
        ];
    }
}
