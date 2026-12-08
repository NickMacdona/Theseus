using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Theseus.App.Services;
using Theseus.Model.Abstractions;
using Theseus.Model.Attention;
using Theseus.Model.Locks;
using Theseus.Model.Mcp;
using Theseus.Model.Sessions;

namespace Theseus.Tests.Mcp;

/// <summary>The session time server on a real localhost port, the way a session reaches it.</summary>
[TestFixture]
public class McpHttpServerTests
{
    private string _directory = string.Empty;
    private McpHttpServer _server = null!;
    private HttpClient _client = null!;
    private string _url = string.Empty;
    private string _locksUrl = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-mcp-http-{Guid.NewGuid():N}");

        McpHandler handler = new McpHandler(
            new WorkLog(Path.Combine(_directory, "work.jsonl")),
            () => [],
            sessionId => new McpSession(sessionId, "ledger-mcp", "LEDGER MCP"),
            () => DateTimeOffset.UtcNow);

        int port = FreePort();

        LockHttpApi locks = new LockHttpApi(
            new LockBook(
                new LockStateStore(Path.Combine(_directory, "locks.json")),
                new LockHistory(Path.Combine(_directory, "locks-history.jsonl")),
                new AllAlive(),
                new SystemClock()),
            () => DateTimeOffset.UtcNow);

        _server = new McpHttpServer(handler, port, new LocalRequestGate(), locks);
        Assert.That(_server.Start(), Is.True, "the server could not listen on localhost");

        _client = new HttpClient();
        _url = TheseusMcp.UrlFor(port, "session-1");
        _locksUrl = $"http://localhost:{port}/locks/";
    }

    [TearDown]
    public async Task TearDown()
    {
        _client.Dispose();
        await _server.DisposeAsync();

        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Test]
    public async Task Post_AnswersInitializeWithOneJsonObject()
    {
        using HttpResponseMessage response = await Post("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));

        JsonNode body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

        Assert.That(body["result"]!["protocolVersion"]!.GetValue<string>(), Is.EqualTo("2025-06-18"));
    }

    [Test]
    public async Task Post_AcceptsANotificationWith202()
    {
        using HttpResponseMessage response = await Post("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
    }

    [Test]
    public async Task Get_IsRefusedBecauseThereIsNoEventStream()
    {
        using HttpResponseMessage response = await _client.GetAsync(_url);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
    }

    [Test]
    public async Task Post_FromAWebPageOnAnotherOrigin_IsRefused()
    {
        using HttpResponseMessage response = await Post("""{"jsonrpc":"2.0","id":1,"method":"ping"}""", origin: "http://evil.example");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Locks_RequestAndListOverPlainHttp()
    {
        using HttpResponseMessage requested = await Post("""{"lock":"tests","who":"Legacy job migration","purpose":"PersistenceTests.Jobs"}""", url: _locksUrl + "request");
        JsonNode answer = JsonNode.Parse(await requested.Content.ReadAsStringAsync())!;

        Assert.That(answer["status"]!.GetValue<string>(), Is.EqualTo("granted"));

        JsonNode listing = JsonNode.Parse(await _client.GetStringAsync(_locksUrl))!;

        Assert.That(listing["locks"]!.AsArray()[0]!["holder"]!["who"]!.GetValue<string>(), Is.EqualTo("Legacy job migration"));
    }

    [Test]
    public async Task Locks_FromAWebPageOnAnotherOrigin_AreRefused()
    {
        using HttpResponseMessage response = await Post("""{"lock":"tests","who":"a","purpose":"b"}""", origin: "http://evil.example", url: _locksUrl + "request");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    private async Task<HttpResponseMessage> Post(string json, string? origin = null, string? url = null)
    {
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, url ?? _url)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return await _client.SendAsync(request);
    }

    private static int FreePort()
    {
        TcpListener listener = new TcpListener(IPAddress.Loopback, 0);

        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }

    private sealed class AllAlive : ILockLiveness
    {
        public string? StartOf(int processId) => "start";

        public bool IsSessionAlive(string sessionId) => true;
    }
}
