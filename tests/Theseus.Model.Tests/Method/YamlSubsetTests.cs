using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>The YAML the method's pipelines are written in, and what it refuses.</summary>
[TestFixture]
public class YamlSubsetTests
{
    [Test]
    public void FoldedText_IsJoinedIntoOneLine()
    {
        YamlMap map = new YamlSubset("produces: >\n  What exists today,\n  and what it touches.\nnext: 1\n").Read();

        Assert.Multiple(() =>
        {
            Assert.That(map.Text("produces"), Is.EqualTo("What exists today, and what it touches."));
            Assert.That(map.Text("next"), Is.EqualTo("1"));
        });
    }

    [Test]
    public void InlineListsAndMaps_AreRead_WithCommasInsideBracketsKept()
    {
        YamlMap map = new YamlSubset("inputs: [the code (in a, b), the spec]\ngate: {kind: none}\n").Read();

        Assert.Multiple(() =>
        {
            Assert.That(map.List("inputs"), Is.EqualTo(new object[] { "the code (in a, b)", "the spec" }));
            Assert.That(((YamlMap)map["gate"]!).Text("kind"), Is.EqualTo("none"));
        });
    }

    [Test]
    public void AListOfMaps_KeepsEachMapsKeys_AndTheLineItStartsOn()
    {
        YamlMap map = new YamlSubset("stages:\n  - id: a\n    role: one\n  # a comment\n  - id: b\n    gate:\n      kind: human\n").Read();
        List<YamlMap> stages = [.. map.List("stages").Cast<YamlMap>()];

        Assert.Multiple(() =>
        {
            Assert.That(stages.Select(stage => stage.Text("id")), Is.EqualTo(new[] { "a", "b" }));
            Assert.That(stages[0].Text("role"), Is.EqualTo("one"));
            Assert.That(((YamlMap)stages[1]["gate"]!).Text("kind"), Is.EqualTo("human"));
            Assert.That(stages[1].Line, Is.EqualTo(5));
        });
    }

    [Test]
    public void ATrailingComment_IsLeftOffAValue()
    {
        Assert.That(new YamlSubset("version: 1  # why it is 1\n").Read().Text("version"), Is.EqualTo("1"));
    }

    [Test]
    public void ATabIndent_IsRefused_WithItsLine()
    {
        MethodFormatException refused = Assert.Throws<MethodFormatException>(() => new YamlSubset("a:\n\tb: 1\n").Read())!;

        Assert.That(refused.Line, Is.EqualTo(2));
    }

    [Test]
    public void AnUnclosedList_IsRefused_WithItsLine()
    {
        MethodFormatException refused = Assert.Throws<MethodFormatException>(() => new YamlSubset("name: x\nshown: [a, b\n").Read())!;

        Assert.Multiple(() =>
        {
            Assert.That(refused.Line, Is.EqualTo(2));
            Assert.That(refused.Message, Does.Contain("does not close"));
        });
    }

    [Test]
    public void ALineWithNoNameAndValue_IsRefused_WithItsLine()
    {
        MethodFormatException refused = Assert.Throws<MethodFormatException>(() => new YamlSubset("name: x\njust words\n").Read())!;

        Assert.That(refused.Line, Is.EqualTo(2));
    }
}
