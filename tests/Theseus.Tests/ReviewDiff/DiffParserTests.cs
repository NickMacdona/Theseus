using Theseus.Core.Review;

namespace Theseus.Tests.ReviewDiff;

[TestFixture]
public class DiffParserTests
{
    private const string TwoHunks = """
        diff --git a/src/sample/File.cs b/src/sample/File.cs
        index 1111111..2222222 100644
        --- a/src/sample/File.cs
        +++ b/src/sample/File.cs
        @@ -1,4 +1,5 @@
         first
        -second
        +second, changed
        +an added line
         third
         fourth
        @@ -40,3 +41,2 @@ void Sample()
         forty
        -forty-one
         forty-two

        """;

    [Test]
    public void ParseUnified_NumbersContextAddedAndRemovedLinesOnBothSides()
    {
        DiffBody body = DiffParser.ParseUnified(TwoHunks, 1000);

        Assert.That(body.Hunks[0].Lines, Is.EqualTo(new[]
        {
            new DiffLine(DiffLineKind.Context, 1, 1, "first"),
            new DiffLine(DiffLineKind.Removed, 2, null, "second"),
            new DiffLine(DiffLineKind.Added, null, 2, "second, changed"),
            new DiffLine(DiffLineKind.Added, null, 3, "an added line"),
            new DiffLine(DiffLineKind.Context, 3, 4, "third"),
            new DiffLine(DiffLineKind.Context, 4, 5, "fourth"),
        }));
    }

    [Test]
    public void ParseUnified_KeepsEachHunkWithItsHeaderAndStartingLines()
    {
        DiffBody body = DiffParser.ParseUnified(TwoHunks, 1000);

        Assert.Multiple(() =>
        {
            Assert.That(body.Hunks.Select(hunk => (hunk.Header, hunk.OldStart, hunk.NewStart)), Is.EqualTo(new[]
            {
                ("@@ -1,4 +1,5 @@", 1, 1),
                ("@@ -40,3 +41,2 @@ void Sample()", 40, 41),
            }));
            Assert.That(body.Hunks[1].Lines, Is.EqualTo(new[]
            {
                new DiffLine(DiffLineKind.Context, 40, 41, "forty"),
                new DiffLine(DiffLineKind.Removed, 41, null, "forty-one"),
                new DiffLine(DiffLineKind.Context, 42, 42, "forty-two"),
            }));
            Assert.That((body.TotalLines, body.IsCapped, body.IsBinary), Is.EqualTo((9, false, false)));
        });
    }

    [Test]
    public void ParseUnified_ReadsARenameWithChangesPastItsRenameLines()
    {
        const string renamed = """
            diff --git a/old/Name.cs b/new/Name.cs
            similarity index 80%
            rename from old/Name.cs
            rename to new/Name.cs
            index 1111111..2222222 100644
            --- a/old/Name.cs
            +++ b/new/Name.cs
            @@ -1,2 +1,2 @@
            -before
            +after
             kept
            """;

        DiffBody body = DiffParser.ParseUnified(renamed, 1000);

        Assert.That(body.Hunks.Single().Lines.Select(line => (line.Kind, line.Text)), Is.EqualTo(new[]
        {
            (DiffLineKind.Removed, "before"), (DiffLineKind.Added, "after"), (DiffLineKind.Context, "kept"),
        }));
    }

    [Test]
    public void ParseUnified_SaysABinaryFileIsBinaryAndHasNoLines()
    {
        const string binary = """
            diff --git a/image.bin b/image.bin
            index 1111111..2222222 100644
            Binary files a/image.bin and b/image.bin differ
            """;

        DiffBody body = DiffParser.ParseUnified(binary, 1000);

        Assert.That((body.IsBinary, body.Hunks.Count, body.TotalLines), Is.EqualTo((true, 0, 0)));
    }

    [Test]
    public void ParseUnified_MarksTheLineThatEndsAFileWithNoNewline()
    {
        const string noNewline = "diff --git a/a.txt b/a.txt\n--- a/a.txt\n+++ b/a.txt\n@@ -1,2 +1,2 @@\n kept\n-old end\n\\ No newline at end of file\n+new end\n\\ No newline at end of file\n";

        DiffBody body = DiffParser.ParseUnified(noNewline, 1000);

        Assert.That(body.Hunks.Single().Lines, Is.EqualTo(new[]
        {
            new DiffLine(DiffLineKind.Context, 1, 1, "kept"),
            new DiffLine(DiffLineKind.Removed, 2, null, "old end", NoNewlineAtEnd: true),
            new DiffLine(DiffLineKind.Added, null, 2, "new end", NoNewlineAtEnd: true),
        }));
    }

    [Test]
    public void ParseUnified_DropsTheCarriageReturnOfAFileWithWindowsLineEndings()
    {
        DiffBody body = DiffParser.ParseUnified("@@ -1 +1 @@\n-old\r\n+new\r\n", 1000);

        Assert.That(body.Hunks.Single().Lines.Select(line => line.Text), Is.EqualTo(new[] { "old", "new" }));
    }

    [Test]
    public void ParseUnified_KeepsOnlyTheFirstLinesOfAFileOverTheCapAndSaysHowManyThereWere()
    {
        string big = "@@ -0,0 +1,500 @@\n" + string.Concat(Enumerable.Range(1, 500).Select(number => $"+line {number}\n"));

        DiffBody body = DiffParser.ParseUnified(big, 120);

        Assert.That((body.KeptLines, body.TotalLines, body.IsCapped, body.Hunks.Single().Lines[^1].NewLine), Is.EqualTo((120, 500, true, (int?)120)));
    }

    [Test]
    public void ParseChanges_ReadsStatusCountsRenamesAndBinaryFilesFromTheNulSeparatedListings()
    {
        const string names = "A\0src/Added.cs\0M\0src/Changed.cs\0D\0src/Gone.cs\0R090\0old/Name.cs\0new/Name.cs\0M\0image.bin\0";
        const string counts = "12\t0\tsrc/Added.cs\03\t4\tsrc/Changed.cs\00\t9\tsrc/Gone.cs\01\t2\t\0old/Name.cs\0new/Name.cs\0-\t-\timage.bin\0";

        IReadOnlyList<DiffFileEntry> entries = DiffParser.ParseChanges(names, counts);

        Assert.That(entries, Is.EqualTo(new[]
        {
            new DiffFileEntry("image.bin", null, DiffFileStatus.Modified, null, null, true),
            new DiffFileEntry("new/Name.cs", "old/Name.cs", DiffFileStatus.Renamed, 1, 2, false),
            new DiffFileEntry("src/Added.cs", null, DiffFileStatus.Added, 12, 0, false),
            new DiffFileEntry("src/Changed.cs", null, DiffFileStatus.Modified, 3, 4, false),
            new DiffFileEntry("src/Gone.cs", null, DiffFileStatus.Deleted, 0, 9, false),
        }));
    }

    [Test]
    public void ParseChanges_OfNothingIsEmpty()
    {
        Assert.That(DiffParser.ParseChanges(string.Empty, string.Empty), Is.Empty);
    }

    [Test]
    public void ParseChanges_RefusesAListingThatEndsInsideAnEntry()
    {
        Assert.Throws<FormatException>(() => DiffParser.ParseChanges("R100\0old/Name.cs\0", string.Empty));
    }

    [Test]
    public void AllAdded_NumbersEveryLineOfANewFileAndMarksAMissingFinalNewline()
    {
        DiffBody body = DiffParser.AllAdded("one\r\ntwo\nthree", 1000);

        Assert.That(body.Hunks.Single().Lines, Is.EqualTo(new[]
        {
            new DiffLine(DiffLineKind.Added, null, 1, "one"),
            new DiffLine(DiffLineKind.Added, null, 2, "two"),
            new DiffLine(DiffLineKind.Added, null, 3, "three", NoNewlineAtEnd: true),
        }));
    }

    [Test]
    public void Lines_NumbersAFilesLinesAsTheDiffDoes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(DiffParser.Lines("one\r\ntwo\n"), Is.EqualTo(new[] { "one", "two" }));
            Assert.That(DiffParser.Lines("one\n\nthree"), Is.EqualTo(new[] { "one", string.Empty, "three" }));
            Assert.That(DiffParser.Lines(string.Empty), Is.Empty);
        });
    }
}
