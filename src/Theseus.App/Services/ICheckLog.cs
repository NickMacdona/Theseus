namespace Theseus.App.Services;

/// <summary>Where the review and tests of each coding step say what they did, and what stopped them.</summary>
public interface ICheckLog
{
    /// <summary>Something the checks of a building card did.</summary>
    void Did(string builder, string what);

    /// <summary>The checks of a building card could not go on.</summary>
    void Failed(string builder, Exception exception);
}
