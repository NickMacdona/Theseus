namespace Theseus.Model.Running;

/// <summary>Who or what asked for a run: shown on the card and recorded with the run.</summary>
public enum RunReason
{
    /// <summary>The owner pressed Start.</summary>
    Owner,

    /// <summary>A recurring duty came due.</summary>
    Duty,

    /// <summary>The overnight queue resumed an idle card whose piece of work is not done.</summary>
    Queue,

    /// <summary>Theseus started a verifier card for a build.</summary>
    Verifier,
}
