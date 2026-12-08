namespace Theseus.Model.Projects;

/// <summary>What a review finding is about. The readability kinds are checked in every review, whatever the brief.</summary>
public enum FindingKind
{
    /// <summary>The code does the wrong thing, or misses a case the brief asks for.</summary>
    Correctness,

    /// <summary>The design: layering, placement, an abstraction, a dependency.</summary>
    Design,

    /// <summary>A missing, weak or misnamed test.</summary>
    Tests,

    /// <summary>A secret, a trust boundary, or anything unsafe.</summary>
    Security,

    /// <summary>Speed, memory, or work on the window's thread.</summary>
    Performance,

    /// <summary>A name or structure that does not say what the code means.</summary>
    Naming,

    /// <summary>A class or method too large to read: it should be split into small, well-named classes.</summary>
    ClassSize,

    /// <summary>A class split into partial files to make each file shorter.</summary>
    PartialClass,

    /// <summary>A comment that is not needed: the code could say it, or it says nothing the code does not.</summary>
    ExtraComment,

    /// <summary>A comment that disagrees with the code, restates it, or records history, a decision or a plan.</summary>
    CommentDrift,

    /// <summary>A diagram that disagrees with the text it illustrates or with the code it describes.</summary>
    Diagram,

    /// <summary>Anything else.</summary>
    Other,

    /// <summary>A breach of a rule in the method's coding rules that no other kind names.</summary>
    CodingRule,
}
