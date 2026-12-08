using System.Windows.Threading;
using Theseus.Core.Refresh;

namespace Theseus.App.Features;

internal sealed class WpfUiDispatcher(Dispatcher dispatcher) : IUiDispatcher
{
    public Task InvokeAsync(Action action, CancellationToken cancellationToken) =>
        dispatcher.InvokeAsync(action, DispatcherPriority.Normal, cancellationToken).Task;
}
