namespace Theseus.App.Services;

/// <summary>
/// The board's refresh, held back while a piece of work that asks for several runs, so the window reads the board once,
/// at its end, however many times the work asked. On the window's thread.
/// </summary>
public sealed class RefreshBatch
{
    private readonly Action _refresh;
    private int _depth;
    private bool _asked;

    /// <summary>Creates the batch over the board's refresh.</summary>
    /// <param name="refresh">Reads the board again.</param>
    public RefreshBatch(Action refresh) => _refresh = refresh;

    /// <summary>Asks for the board to be read again: now, or once at the end of the work running.</summary>
    public void Request()
    {
        if (_depth > 0)
        {
            _asked = true;

            return;
        }

        _refresh();
    }

    /// <summary>Runs the work, then reads the board once if it asked to.</summary>
    public T Once<T>(Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);

        _depth++;

        try
        {
            return work();
        }
        finally
        {
            _depth--;

            if (_depth == 0 && _asked)
            {
                _asked = false;
                _refresh();
            }
        }
    }
}
