using Theseus.Core.Inbox;

namespace Theseus.Tests.Inbox;

[TestFixture]
public class InboxTextTests
{
    [Test]
    public void Normalise_TrimsCollapsesWhitespaceAndIgnoresCase() =>
        Assert.That(InboxText.Normalise("  Which\tport \n\n should IT use? "), Is.EqualTo(InboxText.Normalise("which port should it use?")));

    [Test]
    public void Normalise_KeepsDifferentWordsDifferent() =>
        Assert.That(InboxText.Normalise("Which port?"), Is.Not.EqualTo(InboxText.Normalise("Which ports?")));

    [Test]
    public void FirstLine_IsTheFirstLineWithText() =>
        Assert.That(InboxText.FirstLine("\n\n   Deploy   the build \nthen tell me"), Is.EqualTo("Deploy the build"));

    [Test]
    public void FirstLine_IsCutWithAMarkerWhenLong()
    {
        string line = InboxText.FirstLine(new string('a', 500));

        Assert.That(line, Has.Length.EqualTo(InboxText.FirstLineLength));
        Assert.That(line, Does.EndWith("..."));
    }

    [Test]
    public void Gist_IsTheFirstFewWordsOfTheFirstLine() =>
        Assert.That(InboxText.Gist("Should the new column be nullable or have a default value?\nMore detail."),
            Is.EqualTo("Should the new column be nullable or have..."));

    [Test]
    public void Gist_OfAShortQuestionIsTheWholeQuestion() =>
        Assert.That(InboxText.Gist("Which port?"), Is.EqualTo("Which port?"));

    [Test]
    public void RefuseOptions_RefusesARepeatedOption() =>
        Assert.That(InboxText.RefuseOptions(["Yes", "yes "]), Is.EqualTo("The option 'yes' is given twice."));

    [Test]
    public void RefuseOptions_RefusesTooMany() =>
        Assert.That(InboxText.RefuseOptions([.. Enumerable.Range(0, InboxText.MaxOptions + 1).Select(index => $"o{index}")]),
            Does.StartWith("There are 9 options"));

    [Test]
    public void RefuseOptions_RefusesALongOption() =>
        Assert.That(InboxText.RefuseOptions([new string('o', InboxText.MaxOptionLength + 1)]), Does.Contain("longer than"));

    [Test]
    public void RefuseText_RefusesAnEmptyQuestion() =>
        Assert.That(InboxText.RefuseText(" ", "question"), Is.EqualTo("The question is empty."));
}
