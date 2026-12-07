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

/// <summary>
/// The local server's trust boundary: any process on this machine is answered, with no secret, for
/// the tools and the locks alike; nothing is answered for a request from a web page.
/// </summary>
[TestFixture]
public class LocalTrustTests
{
    private const string Launched = "session-launched";

    private string _directory = string.Empty;
    private McpHttpServer _server = null!;
    private HttpClient _client = null!;
    private int _port;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-local-trust-{Guid.NewGuid():N}");

        McpHandler handler = new(
            new WorkLog(Path.Combine(_directory, "work.jsonl")),
            () => [],
            sessionId => sessionId == Launched ? new McpSession(sessionId, "ledger-mcp", "LEDGER MCP") : null,
            () => DateTimeOffset.UtcNow);

        LockHttpApi locks = new(
            new LockBook(
                new LockStateStore(Path.Combine(_directory, "locks.json")),
                new LockHistory(Path.Combine(_directory, "locks-history.jsonl")),
                new AllAlive(),
                new SystemClock()),
            () => DateTimeOffset.UtcNow);

        _port = FreePort();
        _server = new McpHttpServer(handler, _port, new LocalRequestGate(), locks);
        Assert.That(_server.Start(), Is.True, "the server could not listen on localhost");
        _client = new HttpClient();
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
    public async Task ALaunchedSessionWithNoSecret_IsAnswered()
    {
        using HttpResponseMessage response = await Mcp(Launched);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task ASessionTheseusDidNotLaunch_IsAnswered()
    {
        using HttpResponseMessage response = await Mcp("started-by-hand");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task ARequestWithAnyOrigin_IsRefused_EvenFromLocalhost()
    {
        using HttpResponseMessage response = await Mcp(Launched, origin: $"http://localhost:{_port}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task ALockRequestWithNoSecret_IsAnswered()
    {
        using HttpResponseMessage response = await Locks("request");
        JsonNode answer = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

        Assert.That(answer["status"]!.GetValue<string>(), Is.EqualTo("granted"));
    }

    [Test]
    public async Task TheLockListingWithNoSecret_IsAnswered()
    {
        using HttpResponseMessage response = await _client.GetAsync($"http://localhost:{_port}/locks/");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task ALockRequestFromAWebPage_IsRefused_AndSaysWhyInPlainWords()
    {
        using HttpResponseMessage response = await Locks("request", origin: "https://example.com");
        JsonNode answer = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

        Assert.That((response.StatusCode, answer["detail"]!.GetValue<string>()),
            Is.EqualTo((HttpStatusCode.Forbidden, "Requests from web pages are refused.")));
    }

    [Test]
    public void TheMcpConfig_CarriesNoHeaders()
    {
        JsonNode config = JsonNode.Parse(TheseusMcp.ConfigJson(_port, Launched))!;

        Assert.That(config["mcpServers"]!["theseus"]!["headers"], Is.Null);
    }

    private async Task<HttpResponseMessage> Mcp(string sessionId, string? origin = null) =>
        await Send(TheseusMcp.UrlFor(_port, sessionId), """{"jsonrpc":"2.0","id":1,"method":"ping"}""", origin);

    private async Task<HttpResponseMessage> Locks(string verb, string? origin = null) =>
        await Send($"http://localhost:{_port}/locks/{verb}", """{"lock":"tests","who":"Legacy job migration","purpose":"PersistenceTests.Jobs"}""", origin);

    private async Task<HttpResponseMessage> Send(string url, string json, string? origin)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, url)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return await _client.SendAsync(request);
    }

    private static int FreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);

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
