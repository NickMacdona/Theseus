using System.Text.Json.Nodes;

namespace Theseus.Model.Mcp;

/// <summary>Adds the duty tools to the server's tools/list answer.</summary>
public static class DutyToolsList
{
    /// <summary>The answer, with <see cref="DutyTools.Definitions"/> appended to its tools.</summary>
    public static JsonObject WithDutyTools(this JsonObject list)
    {
        ArgumentNullException.ThrowIfNull(list);

        JsonArray tools = (JsonArray)list["tools"]!;

        foreach (JsonObject definition in DutyTools.Definitions())
        {
            tools.Add(definition);
        }

        return list;
    }
}
