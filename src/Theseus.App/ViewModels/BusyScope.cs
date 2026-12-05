namespace Theseus.App.ViewModels;

/// <summary>The window shown busy until disposed.</summary>
public sealed class BusyScope : IDisposable
{
    private readonly IDisposable? _shown;
    private readonly Action _ended;

    /// <summary>Ends what <paramref name="shown"/> began, then calls <paramref name="ended"/>.</summary>
    public BusyScope(IDisposable? shown, Action ended)
    {
        _shown = shown;
        _ended = ended;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _shown?.Dispose();
        _ended();
    }
}
