using Theseus.Model.Primitives;

namespace Theseus.Tests.Primitives;

/// <summary>Selected text, each line with where it is drawn, copied as plain text in the order and shape it is read.</summary>
[TestFixture]
public class PlainTextCopyTests
{
    private static PlacedText At(string text, double left, double top, double width = 100, double height = 20) =>
        new(text, left, top, left + width, top + height);

    [Test]
    public void LinesBelowEachOther_AreCopiedOnePerLine()
    {
        string copied = new PlainTextCopy([At("Objective 4.16", 0, 0), At("0 of 4 criteria met", 0, 20)]).Text;

        Assert.That(copied, Is.EqualTo("Objective 4.16" + Environment.NewLine + "0 of 4 criteria met"));
    }

    [Test]
    public void TextOnOneRow_IsJoinedByTwoSpaces()
    {
        string copied = new PlainTextCopy([At("Where", 0, 0, 60), At("Spec", 72, 0, 40), At("✓ 1 done", 120, 2, 50)]).Text;

        Assert.That(copied, Is.EqualTo("Where  Spec  ✓ 1 done"));
    }

    [Test]
    public void AGapBetweenBlocks_BecomesABlankLine()
    {
        string copied = new PlainTextCopy([At("Heading", 0, 0), At("After a gap", 0, 40)]).Text;

        Assert.That(copied, Is.EqualTo("Heading" + Environment.NewLine + Environment.NewLine + "After a gap"));
    }

    [Test]
    public void AnIndentedLine_KeepsTwoSpacesForEachStep()
    {
        string copied = new PlainTextCopy([At("Links", 8, 0), At("• Reports back", 24, 20), At("• Deeper", 40, 40)]).Text;

        Assert.That(copied, Is.EqualTo(string.Join(Environment.NewLine, "Links", "  • Reports back", "    • Deeper")));
    }

    [Test]
    public void AnIndent_IsOneStepPerMarginFurtherIn_WhateverTheDistance_AndReturnsToAMarginItLeft()
    {
        string copied = new PlainTextCopy([At("Phase", 0, 0), At("Objective", 30, 20), At("Criterion", 34, 40), At("Next objective", 30, 60),
            At("Next phase", 0, 80)]).Text;

        Assert.That(copied, Is.EqualTo(string.Join(Environment.NewLine, "Phase", "  Objective", "  Criterion", "  Next objective", "Next phase")));
    }

    [Test]
    public void ALineBackAtAnEarlierMargin_TakesThatMarginsIndent_EvenAfterALineFurtherOut()
    {
        string copied = new PlainTextCopy([At("Phase", 0, 0), At("0.1 Heading", 40, 20), At("[ ] A criterion", 24, 40),
            At("0.2 Heading", 40, 60)]).Text;

        Assert.That(copied, Is.EqualTo(string.Join(Environment.NewLine, "Phase", "  0.1 Heading", "  [ ] A criterion", "  0.2 Heading")));
    }

    [Test]
    public void ABoxBesideAnother_StartsItsOwnLine_RatherThanJoiningTheFirstBoxsLastLine()
    {
        string copied = new PlainTextCopy([At("Phase 0", 0, 0), At("under way", 0, 20), At("Phase 1", 120, 0), At("next", 120, 20)]).Text;

        Assert.That(copied, Is.EqualTo(string.Join(Environment.NewLine, "Phase 0", "under way", "  Phase 1", "  next")));
    }

    [Test]
    public void ASmallGapBetweenRows_IsNoBlankLine()
    {
        string copied = new PlainTextCopy([At("Where  Spec", 0, 0), At("Who acts next", 0, 28)]).Text;

        Assert.That(copied, Is.EqualTo("Where  Spec" + Environment.NewLine + "Who acts next"));
    }

    [Test]
    public void AWrappedLineOfMoreThanOneLine_KeepsItsIndentOnEachLine()
    {
        string copied = new PlainTextCopy([At("Heading", 0, 0), At("first\nsecond", 32, 20, 100, 40)]).Text;

        Assert.That(copied, Is.EqualTo(string.Join(Environment.NewLine, "Heading", "  first", "  second")));
    }

    [Test]
    public void IconCharacters_AreLeftOut_AndALineOfOnlyIcons_TakesNoPlace()
    {
        string copied = new PlainTextCopy([At("\uE70D", 0, 0, 16), At("Objective 4.16", 24, 0), At("\uE8A7", 24, 20, 16), At("Next", 24, 40)]).Text;

        Assert.That(copied, Is.EqualTo("Objective 4.16" + Environment.NewLine + "Next"));
    }

    [Test]
    public void ABoxDrawnTickedOrEmpty_IsCopiedAsXOrASpaceInBrackets()
    {
        string copied = new PlainTextCopy([At("\uE73A", 0, 0, 16), At("Met", 24, 0), At("\uE739", 0, 20, 16), At("Not yet", 24, 20)]).Text;

        Assert.That(copied, Is.EqualTo("[x]  Met" + Environment.NewLine + "[ ]  Not yet"));
    }

    [Test]
    public void SpacesAtTheEndOfACopiedLine_AreDropped()
    {
        string copied = new PlainTextCopy([At("ends in a space ", 0, 0), At("next", 0, 20)]).Text;

        Assert.That(copied, Is.EqualTo("ends in a space" + Environment.NewLine + "next"));
    }

    [Test]
    public void NothingSelected_CopiesNothing() => Assert.That(new PlainTextCopy([]).Text, Is.Empty);

    [Test]
    public void LineCount_CountsTheCopiedLines_NotTheBlankOnes()
    {
        PlainTextCopy copy = new([At("Heading", 0, 0), At("After a gap", 0, 40), At("And one more", 0, 60)]);

        Assert.That(copy.LineCount, Is.EqualTo(3));
    }
}
