using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;

namespace Theseus.Core.Pack;

public sealed class PackProcessRunner : IPackProcessRunner
{
    public Task<IPackProcess> StartAsync(
        PackEventSource source,
        IReadOnlyDictionary<string, string>? environment,
        Action<string> onLog,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(onLog);
        cancellationToken.ThrowIfCancellationRequested();

        Process process = new()
        {
            StartInfo = PackProcessStartInfo.Create(source.Command, source.Arguments, source.PackRoot, environment),
        };

        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            process.Dispose();
            throw new PackProcessStartException(source.Command, exception.Message, exception);
        }

        process.StandardInput.NewLine = "\n";

        return Task.FromResult<IPackProcess>(new PackProcess(process, onLog));
    }

    private sealed class PackProcess : IPackProcess
    {
        private static readonly TimeSpan PumpDrainLimit = TimeSpan.FromSeconds(2);

        private readonly Process _process;
        private readonly Action<string> _onLog;
        private readonly Channel<string> _lines =
            Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        private readonly SemaphoreSlim _stdinLock = new(1, 1);
        private readonly Task _stdoutPump;
        private readonly Task _stderrPump;
        private bool _stdinClosed;

        public PackProcess(Process process, Action<string> onLog)
        {
            _process = process;
            _onLog = onLog;
            ProcessId = process.Id;
            _stdoutPump = Task.Run(PumpStandardOutputAsync);
            _stderrPump = Task.Run(PumpStandardErrorAsync);
            Exited = WaitForExitAsync();
        }

        public int ProcessId { get; }

        public Task<int> Exited { get; }

        public async IAsyncEnumerable<string> ReadLinesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (string line in _lines.Reader.ReadAllAsync(cancellationToken))
            {
                yield return line;
            }
        }

        public async Task WriteLineAsync(string json, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(json);
            if (json.Contains('\n') || json.Contains('\r'))
            {
                throw new ArgumentException("A line written to an event source must not contain a line break.", nameof(json));
            }

            await _stdinLock.WaitAsync(cancellationToken);
            try
            {
                if (_stdinClosed)
                {
                    throw new InvalidOperationException("The event source's stdin has been closed.");
                }

                await _process.StandardInput.WriteLineAsync(json.AsMemory(), cancellationToken);
                await _process.StandardInput.FlushAsync(cancellationToken);
            }
            finally
            {
                _stdinLock.Release();
            }
        }

        public async Task<PackStopResult> StopAsync(TimeSpan gracePeriod, CancellationToken cancellationToken)
        {
            await CloseStandardInputAsync(cancellationToken);

            Task finished = await Task.WhenAny(Exited, Task.Delay(gracePeriod, cancellationToken));
            if (finished == Exited)
            {
                return PackStopResult.Exited;
            }

            cancellationToken.ThrowIfCancellationRequested();
            KillTree();
            await Exited.WaitAsync(cancellationToken);

            return PackStopResult.Killed;
        }

        public async ValueTask DisposeAsync()
        {
            KillTree();
            await Exited;
            // A grandchild that outlived the source can still hold its pipes open; do not wait on it forever.
            await Task.WhenAny(Task.WhenAll(_stdoutPump, _stderrPump), Task.Delay(PumpDrainLimit));
            _process.Dispose();
            _stdinLock.Dispose();
        }

        private async Task CloseStandardInputAsync(CancellationToken cancellationToken)
        {
            await _stdinLock.WaitAsync(cancellationToken);
            try
            {
                if (!_stdinClosed)
                {
                    _stdinClosed = true;
                    try
                    {
                        _process.StandardInput.Close();
                    }
                    catch (IOException) when (_process.HasExited)
                    {
                        // The pipe is already broken because the process has gone, which is the goal.
                    }
                }
            }
            finally
            {
                _stdinLock.Release();
            }
        }

        private void KillTree()
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException) when (_process.HasExited)
            {
                // Exited between the check and the kill.
            }
        }

        private async Task<int> WaitForExitAsync()
        {
            await _process.WaitForExitAsync(CancellationToken.None);
            return _process.ExitCode;
        }

        private async Task PumpStandardOutputAsync()
        {
            StringBuilder pending = new();
            char[] buffer = new char[4096];
            try
            {
                int read;
                while ((read = await _process.StandardOutput.ReadAsync(buffer.AsMemory(), CancellationToken.None)) > 0)
                {
                    for (int index = 0; index < read; index++)
                    {
                        char character = buffer[index];
                        if (character != '\n')
                        {
                            pending.Append(character);
                            continue;
                        }

                        if (pending.Length > 0 && pending[^1] == '\r')
                        {
                            pending.Length--;
                        }

                        _lines.Writer.TryWrite(pending.ToString());
                        pending.Clear();
                    }
                }

                if (pending.Length > 0)
                {
                    _onLog($"Incomplete final stdout line discarded: {pending}");
                }

                _lines.Writer.TryComplete();
            }
            catch (Exception exception)
            {
                _lines.Writer.TryComplete(exception);
                throw;
            }
        }

        private async Task PumpStandardErrorAsync()
        {
            string? line;
            while ((line = await _process.StandardError.ReadLineAsync(CancellationToken.None)) is not null)
            {
                _onLog(line);
            }
        }
    }
}
