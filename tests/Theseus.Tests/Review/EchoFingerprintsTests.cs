using System.Text.Json;
using Theseus.Core.Review;

namespace Theseus.Tests.Review;

[TestFixture]
public class EchoFingerprintsTests
{
    private const string Reply = "Renamed it to ThreadsFor and moved the lookup into the store as asked.";

    [TestCase("ok")]
    [TestCase("Done.")]
    [TestCase("Will do, thanks.")]
    [TestCase("   fixed   in   1a2b3c4   ")]
    public void Of_HasNoFingerprintForATextUnderTheMinimumLength(string text) =>
        Assert.That(EchoFingerprints.Of(text), Is.Null);

    [Test]
    public void Of_IgnoresCaseAndHowWhitespaceIsLaidOut() =>
        Assert.That(EchoFingerprints.Of("\n  RENAMED it to ThreadsFor and\r\n\tmoved the lookup   into the store as asked.  "),
            Is.EqualTo(EchoFingerprints.Of(Reply)));

    [Test]
    public void Of_IsTheSameWhenTheTextDiffersOnlyBeyondThePrefix() =>
        Assert.That(EchoFingerprints.Of(Reply + " (edited by the host)"), Is.EqualTo(EchoFingerprints.Of(Reply)));

    [Test]
    public void Of_DiffersWhenTheTextDiffersWithinThePrefix() =>
        Assert.That(EchoFingerprints.Of(Reply.Replace("ThreadsFor", "ThreadsOf", StringComparison.Ordinal)),
            Is.Not.EqualTo(EchoFingerprints.Of(Reply)));

    [Test]
    public void FromToolInput_FindsAStringValueNestedJsonAQuotedArgumentAndAHereDocument()
    {
        const string body = "Kept the old name for the public method; the rest is renamed.";
        const string multiLine = "First line of a longer reply to the thread.\nSecond line of the same reply.";

        using JsonDocument input = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            content = Reply,
            payload = JsonSerializer.Serialize(new { comment = new { text = body } }),
            command = $"reply --thread 456 --body \"{multiLine}\"\ncat <<'EOF' | post-reply\n{multiLine}\nEOF\ncurl -d '{{\"content\":\"{body}\"}}' https://host.test",
        }));

        IReadOnlySet<string> found = EchoFingerprints.FromToolInput(input.RootElement);

        Assert.Multiple(() =>
        {
            Assert.That(found, Does.Contain(EchoFingerprints.Of(Reply)));
            Assert.That(found, Does.Contain(EchoFingerprints.Of(body)));
            Assert.That(found, Does.Contain(EchoFingerprints.Of(multiLine)));
            Assert.That(found, Does.Contain(EchoFingerprints.Of("Second line of the same reply.")), "whole lines of a command");
        });
    }

    [Test]
    public void FromToolInput_ReadsLinesOnlyOfACommand()
    {
        using JsonDocument input = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            content = "public sealed class SampleType\n{\n    public int CountOfThings { get; }\n}",
        }));

        Assert.That(EchoFingerprints.FromToolInput(input.RootElement),
            Does.Not.Contain(EchoFingerprints.Of("public int CountOfThings { get; }")));
    }
}
