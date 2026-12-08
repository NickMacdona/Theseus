namespace Theseus.Core.Refresh;

/// <summary>How a feature asks for the board to be refreshed after something it did.</summary>
public interface IRefreshRequests
{
    /// <summary>Returns at once; safe from any thread. Requests made during a refresh fold into one more.</summary>
    void Request(string reason);
}
