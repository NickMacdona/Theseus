using System.Diagnostics;
using System.Text;
using Theseus.Core.Transcripts;

namespace Theseus.Tests.Transcripts;

/// <summary>
/// Proves a pass reads only what was appended, by counting bytes rather than timing. Exclude with
/// --filter "TestCategory!=Scale" if the 50 MB file is too slow for a run.
/// </summary>
[TestFixture]
[Category("Scale")]
public class TranscriptFollowerScaleTests
{
    private const long TargetSize = 52L * 1024 * 1024;

    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-transcripts-scale-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    [Test]
    public async Task PumpAsync_ReadsOnlyTheAppendedBytesOfAFiftyMegabyteTranscript()
    {
        string projects = Path.Combine(_root, "projects");
        string transcript = Path.Combine(projects, TranscriptFixtures.ProjectFolder, TranscriptFixtures.SessionId + ".jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(transcript)!);
        long lineCount = WriteLargeTranscript(transcript);
        long size = new FileInfo(transcript).Length;

        CountingFileOpener opener = new();
        CountingObserver observer = new();
        TranscriptFollower follower = new(projects, Path.Combine(_root, "offsets.json"), opener.Open);
        follower.Subscribe(observer);
        follower.Follow(TranscriptFixtures.SessionId);

        long allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        Stopwatch first = Stopwatch.StartNew();
        TranscriptPass firstPass = await follower.PumpAsync(CancellationToken.None);
        first.Stop();
        long allocated = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;

        string appended = Line(999_999, new string('y', 900));
        File.AppendAllText(transcript, appended, new UTF8Encoding(false));
        opener.Reset();
        observer.Lines = 0;

        Stopwatch second = Stopwatch.StartNew();
        TranscriptPass secondPass = await follower.PumpAsync(CancellationToken.None);
        second.Stop();

        TestContext.Out.WriteLine(
            $"file {size:N0} bytes, {lineCount:N0} lines; first pass {first.ElapsedMilliseconds} ms, " +
            $"{firstPass.BytesRead:N0} bytes read, {allocated:N0} bytes allocated, largest batch {observer.LargestBatch:N0} lines; " +
            $"second pass {second.ElapsedMilliseconds} ms, {opener.BytesRead:N0} bytes read for {Encoding.UTF8.GetByteCount(appended):N0} appended");

        Assert.That(size, Is.GreaterThanOrEqualTo(50L * 1024 * 1024));
        Assert.That(firstPass.LinesDelivered, Is.EqualTo(lineCount));
        Assert.That(observer.LargestBatch, Is.LessThanOrEqualTo(2000));
        Assert.That(observer.Lines, Is.EqualTo(1));
        Assert.That(secondPass.BytesRead, Is.EqualTo(opener.BytesRead));
        Assert.That(opener.BytesRead, Is.LessThanOrEqualTo(Encoding.UTF8.GetByteCount(appended) + 2048));
    }

    private static long WriteLargeTranscript(string path)
    {
        string padding = new('x', 900);
        long lines = 0;
        using StreamWriter writer = new(path, append: false, new UTF8Encoding(false), bufferSize: 1 << 20);
        while (writer.BaseStream.Length < TargetSize)
        {
            writer.Write(Line(lines, padding));
            lines++;
            if (lines % 4096 == 0)
            {
                writer.Flush();
            }
        }

        return lines;
    }

    private static string Line(long index, string padding) =>
        $$$"""{"type":"assistant","uuid":"u-{{{index}}}","timestamp":"2026-01-02T03:04:05.000Z","isSidechain":false,"message":{"model":"model-large-1","content":[{"type":"tool_use","id":"t-{{{index}}}","name":"Bash","input":{"command":"echo {{{padding}}}"}}]}}""" + "\n";

    private sealed class CountingObserver : ITranscriptObserver
    {
        public long Lines { get; set; }

        public int LargestBatch { get; private set; }

        public void OnLines(TranscriptSource source, IReadOnlyList<TranscriptLine> lines)
        {
            Lines += lines.Count;
            LargestBatch = Math.Max(LargestBatch, lines.Count);
        }
    }
}
