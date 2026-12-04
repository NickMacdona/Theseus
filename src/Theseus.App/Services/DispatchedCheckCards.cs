using System.Windows.Threading;
using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.App.Services;

/// <summary>A step's Review and Tests cards, from a background thread: each call runs on the UI thread, where the board is.</summary>
public sealed class DispatchedCheckCards : ICheckCards
{
    private readonly ICheckCards _inner;
    private readonly Dispatcher _dispatcher;

    /// <summary>Creates the cards over the board's own.</summary>
    public DispatchedCheckCards(ICheckCards inner, Dispatcher dispatcher)
    {
        _inner = inner;
        _dispatcher = dispatcher;
    }

    /// <inheritdoc />
    public string CardFor(CheckStepFacts step, WorkstreamRole role, IReadOnlyList<string> reach) =>
        _dispatcher.Invoke(() => _inner.CardFor(step, role, reach));

    /// <inheritdoc />
    public bool IsRunning(string key) => _dispatcher.Invoke(() => _inner.IsRunning(key));

    /// <inheritdoc />
    public void Start(string key, string brief) => _dispatcher.Invoke(() => _inner.Start(key, brief));

    /// <inheritdoc />
    public void Tell(string builder, string text, bool start) => _dispatcher.Invoke(() => _inner.Tell(builder, text, start));

    /// <inheritdoc />
    public void Pause(string builder, string reason) => _dispatcher.Invoke(() => _inner.Pause(builder, reason));
}
