namespace Theseus.App.Services;

/// <summary>Runs work on the window's thread, where the board is, without the caller's thread waiting for it.</summary>
public interface IWindowThread
{
    /// <summary>Queues <paramref name="work"/> on the window's thread; the task ends when it has run.</summary>
    Task<T> Run<T>(Func<T> work);
}
