namespace Theseus.Model.Projects;

/// <summary>What a workstreams row's What cell says about when the work joined the plan: "Added &lt;date&gt;" or "Rework".</summary>
/// <param name="Text">The tag as shown: "Added 2026-11-25" or "Rework".</param>
/// <param name="ToolTip">Its hover: what it means, and for a rework, what it reworks.</param>
public sealed record PlanTag(string Text, string ToolTip);
