namespace Theseus.Model.Stopping;

/// <summary>Why a stop request was removed before its session was closed.</summary>
public enum StopRemoval
{
    /// <summary>Its card was started again.</summary>
    StartedAgain,

    /// <summary>The session running now started after the request, so it is not the one that was asked.</summary>
    NewerSession,

    /// <summary>The board's owner declined the stops held back when the board opened.</summary>
    Declined,

    /// <summary>It was four hours old.</summary>
    Expired,

    /// <summary>The session answered it and stayed open, and it was asked to stop again.</summary>
    AskedAgain,
}
