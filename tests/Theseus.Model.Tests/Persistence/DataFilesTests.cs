using Theseus.Model.Persistence;

namespace Theseus.Tests.Persistence;

[TestFixture]
public class DataFilesTests
{
    [Test]
    public void Claim_GivesThePathInTheDataFolder()
    {
        DataFiles files = new(@"C:\data");

        Assert.That(files.Claim("board.json"), Is.EqualTo(Path.Combine(@"C:\data", "board.json")));
    }

    [Test]
    public void ASecondClaimOnOneFile_IsRefused_WhateverItsCase()
    {
        DataFiles files = new(@"C:\data");
        files.Claim("run-ledger.jsonl");

        Assert.That(() => files.Claim("Run-Ledger.jsonl"), Throws.InvalidOperationException);
    }

    [Test]
    public void FlushDeferred_WritesWhatEveryDeferredStoreHasWaiting()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"theseus-files-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        try
        {
            DataFiles files = new(directory);
            JsonDocumentStore<List<string>> store = new(files.Claim("layout.json"), "the layout", StoreFailureMode.ReadOnly,
                durability: Durability.Deferred);
            files.Defer(store);
            store.Save(["left"]);

            files.FlushDeferred();

            Assert.That(File.ReadAllText(Path.Combine(directory, "layout.json")), Does.Contain("left"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
