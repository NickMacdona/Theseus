using System.IO;
using System.Net;
using System.Text;
using Theseus.Model.Diagnostics;
using Theseus.Model.Locks;
using Theseus.Model.Mcp;

namespace Theseus.App.Services;

/// <summary>
/// The session time server on the wire: MCP's Streamable HTTP transport, on localhost only, at
/// <c>/mcp/&lt;session id&gt;</c>. POST carries every message and gets one JSON object back; there is no
/// event stream, so GET is refused, which the transport allows.
///
/// Every request passes the <see cref="LocalRequestGate"/> first: a session's own secret for the tools, the lock secret
/// for the lock calls, and no Origin at all, so a web page cannot reach it by DNS rebinding or from localhost. If the
/// port cannot be had, Theseus carries on without it and sessions are started without the server rather than pointed
/// at nothing.
/// </summary>
public sealed class McpHttpServer : IAsyncDisposable
{
    private const string Path = "/mcp/";
    private const string LocksPath = "/locks/";
    private const long LargestBody = 1024 * 1024;

    private readonly McpHandler _handler;
    private readonly LockHttpApi? _locks;
    private readonly LocalRequestGate _gate;
    private readonly HttpListener _listener = new();
    private Task? _loop;

    /// <summary>
    /// Creates a server for a handler on one port, and, when given the lock API, the plain HTTP lock
    /// calls at <c>/locks/</c> that the wrapper script and the guard hook use.
    /// </summary>
    public McpHttpServer(McpHandler handler, int port, LocalRequestGate gate, LockHttpApi? locks = null)
    {
        _handler = handler;
        _gate = gate;
        _locks = locks;
        Port = port;
        _listener.Prefixes.Add($"http://localhost:{port}{Path}");

        if (locks is not null)
        {
            _listener.Prefixes.Add($"http://localhost:{port}{LocksPath}");
        }
    }

    /// <summary>The port it listens on.</summary>
    public int Port { get; }

    /// <summary>Starts listening, or says why it could not and returns false.</summary>
    public bool Start()
    {
        try
        {
            _listener.Start();
        }
        catch (HttpListenerException exception)
        {
            TheseusLog.Warning(exception, "The session time server could not listen on port {Port}; sessions will start without it", Port);

            return false;
        }

        _loop = Task.Run(ListenAsync);
        TheseusLog.Information("Serving session time tools at http://localhost:{Port}{Path}", Port, Path);

        return true;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_listener.IsListening)
        {
            _listener.Stop();
        }

        _listener.Close();

        if (_loop is not null)
        {
            await _loop.ConfigureAwait(false);
        }
    }

    private async Task ListenAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;

            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            _ = Task.Run(() => ServeAsync(context));
        }
    }

    private async Task ServeAsync(HttpListenerContext context)
    {
        var response = context.Response;

        try
        {
            var request = context.Request;
            var path = request.Url?.AbsolutePath ?? string.Empty;
            var sessionId = path.StartsWith(Path, StringComparison.Ordinal) ? Uri.UnescapeDataString(path[Path.Length..].Trim('/')) : string.Empty;

            string? origin = request.Headers["Origin"];
            string? authorization = request.Headers["Authorization"];

            if (_locks is not null && path.StartsWith(LocksPath, StringComparison.Ordinal))
            {
                if (_gate.ForLocks(origin, authorization) is { } lockRefusal)
                {
                    await WriteAsync(response, Refused(lockRefusal)).ConfigureAwait(false);
                    return;
                }

                if (request.ContentLength64 > LargestBody)
                {
                    response.StatusCode = 413;
                    return;
                }

                await WriteAsync(response, _locks.Handle(request.HttpMethod, path[LocksPath.Length..].Trim('/'), await ReadAsync(request).ConfigureAwait(false)))
                    .ConfigureAwait(false);
                return;
            }

            if (sessionId.Length == 0 || sessionId.Contains('/'))
            {
                response.StatusCode = 404;
                return;
            }

            if (_gate.ForSession(sessionId, origin, authorization) is { } refusal)
            {
                await WriteAsync(response, Refused(refusal)).ConfigureAwait(false);
                return;
            }

            if (!string.Equals(request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
            {
                response.StatusCode = 405;
                response.AddHeader("Allow", "POST");
                return;
            }

            if (request.ContentLength64 > LargestBody)
            {
                response.StatusCode = 413;
                return;
            }

            var body = await ReadAsync(request).ConfigureAwait(false);

            await WriteAsync(response, _handler.Handle(sessionId, body, request.Headers["MCP-Protocol-Version"])).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or HttpListenerException or InvalidOperationException or ArgumentException)
        {
            TheseusLog.Debug("A session time request failed: {Reason}", exception.Message);
        }
        finally
        {
            try
            {
                response.Close();
            }
            catch (Exception exception) when (exception is ObjectDisposedException or HttpListenerException or InvalidOperationException)
            {
                TheseusLog.Debug("A session time response could not be closed: {Reason}", exception.Message);
            }
        }
    }

    private static async Task<string> ReadAsync(HttpListenerRequest request)
    {
        using var reader = new StreamReader(request.InputStream, Encoding.UTF8);

        return await reader.ReadToEndAsync().ConfigureAwait(false);
    }

    private static async Task WriteAsync(HttpListenerResponse response, McpResponse answer)
    {
        response.StatusCode = answer.StatusCode;

        if (answer.Body is { } json)
        {
            var bytes = Encoding.UTF8.GetBytes(json);

            response.ContentType = "application/json";
            response.ContentLength64 = bytes.Length;
            await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        }
    }

    private static McpResponse Refused(GateRefusal refusal) =>
        new(refusal.StatusCode, new System.Text.Json.Nodes.JsonObject { ["status"] = "refused", ["detail"] = refusal.Detail }.ToJsonString());
}
