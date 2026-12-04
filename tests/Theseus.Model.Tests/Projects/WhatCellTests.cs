using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>A workstreams row's What cell marks late work "Added &lt;date&gt;" and a fix to built work "Rework of &lt;what&gt;".</summary>
[TestFixture]
public class WhatCellTests
{
    [Test]
    public void AddedWithADate_IsTaggedWithTheDate_AndTitledByWhatFollows()
    {
        WhatCell cell = new WhatCell("Added 2026-11-25: the Chains panel at scale");

        Assert.That((cell.Tag?.Text, cell.Title), Is.EqualTo(("Added 2026-11-25", "the Chains panel at scale")));
        Assert.That(cell.Tag!.ToolTip, Does.Contain("25 November 2026"));
    }

    [Test]
    public void ReworkOf_IsTaggedRework_WithWhatItReworksOnHover()
    {
        WhatCell cell = new WhatCell("Rework of folder trust: base folders");

        Assert.That((cell.Tag?.Text, cell.Title), Is.EqualTo(("Rework", "base folders")));
        Assert.That(cell.Tag!.ToolTip, Does.StartWith("Rework of folder trust"));
    }

    [Test]
    public void AnythingElse_HasNoTag_AndKeepsItsWords()
    {
        WhatCell cell = new WhatCell("Added support: for colours");

        Assert.That((cell.Tag, cell.Title), Is.EqualTo(((PlanTag?)null, "Added support: for colours")), "Added needs a date");
    }

    [Test]
    public void ARowsTag_ComesFromItsWhatCell()
    {
        ProjectWorkstreamRow row = new("card", "slug", "owner/slug", "repo", 1) { What = "Rework of proposals: warnings only when wrong" };

        Assert.That((row.Tag?.Text, row.Title), Is.EqualTo(("Rework", "warnings only when wrong")));
    }
}
