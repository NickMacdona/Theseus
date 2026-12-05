using Theseus.App.ViewModels;
using Theseus.Model.Settings;

namespace Theseus.Tests.ViewModels;

/// <summary>The locks panel's folds: their defaults, Expand all and Collapse all, and that they are remembered.</summary>
[TestFixture]
public class LockFoldsTests
{
    [Test]
    public void AFoldNeverTouched_TakesItsDefault()
    {
        LockFolds folds = new LockFolds();

        Assert.That(folds.For("lock:tests", open: false).IsExpanded, Is.False);
        Assert.That(folds.For("queue:tests", open: true).IsExpanded, Is.True);
    }

    [Test]
    public void TheSameKey_GivesTheSameFold()
    {
        LockFolds folds = new LockFolds();

        FoldState first = folds.For("lock:tests", open: false);

        Assert.That(folds.For("lock:tests", open: true), Is.SameAs(first));
    }

    [Test]
    public void AFoldChangedByHand_IsRemembered_AndComesBackAfterARestart()
    {
        MemorySettingsStore store = new MemorySettingsStore();
        LockFolds folds = new LockFolds { Settings = store };

        folds.For("lock:tests", open: false).IsExpanded = true;
        folds.For("queue:tests", open: true).IsExpanded = false;

        LockFolds again = new LockFolds { Settings = store };

        Assert.That(store.Settings.LocksFolds["lock:tests"], Is.True);
        Assert.That(again.For("lock:tests", open: false).IsExpanded, Is.True);
        Assert.That(again.For("queue:tests", open: true).IsExpanded, Is.False);
    }

    [Test]
    public void ExpandAll_OpensEveryFold_AndCollapseAll_FoldsEveryOne()
    {
        LockFolds folds = new LockFolds();
        FoldState lockFold = folds.For("lock:tests", open: false);
        FoldState queue = folds.For("queue:tests", open: true);
        FoldState section = folds.For("section:rulings", open: false);

        folds.ExpandAllCommand.Execute(null);
        Assert.That(new[] { lockFold.IsExpanded, queue.IsExpanded, section.IsExpanded }, Is.All.True);

        folds.CollapseAllCommand.Execute(null);
        Assert.That(new[] { lockFold.IsExpanded, queue.IsExpanded, section.IsExpanded }, Is.All.False);
    }

    [Test]
    public void ExpandAll_IsRemembered_WithOneWrite()
    {
        MemorySettingsStore store = new MemorySettingsStore();
        LockFolds folds = new LockFolds { Settings = store };
        folds.For("lock:tests", open: false);
        folds.For("lock:llama", open: false);
        int before = store.Writes;

        folds.ExpandAllCommand.Execute(null);

        Assert.That(store.Writes - before, Is.EqualTo(1));
        Assert.That(store.Settings.LocksFolds.Values, Is.All.True);
        Assert.That(store.Settings.LocksFolds.Keys, Is.EquivalentTo(new[] { "lock:tests", "lock:llama" }));
    }

    [Test]
    public void TheRememberedFolds_AreKeptByTheSettingsFile()
    {
        TheseusSettings settings = TheseusSettings.Default with { LocksFolds = new Dictionary<string, bool> { ["lock:tests"] = true } };

        Assert.That(settings.LocksFolds["lock:tests"], Is.True);
        Assert.That(TheseusSettings.Default.LocksFolds, Is.Empty);
    }
}
