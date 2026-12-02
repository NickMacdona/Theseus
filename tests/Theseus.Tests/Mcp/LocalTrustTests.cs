using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Theseus.App.Services;
using Theseus.Model.Abstractions;
using Theseus.Model.Attention;
using Theseus.Model.Locks;
using Theseus.Model.Mcp;

namespace Theseus.Tests.Mcp;

/// <summary>
/// The local server's trust boundary: a session is who its secret says, not who its path says, and the lock
/// calls need the lock secret. Nothing is answered for a request from a web page.
/// </summary>
[TestFixture]
public class LocalTrustTests
{
    private const string Launched = "session-launched";
    private const string LockSecret = "lock-secret-for-this-launch";

    private string _directory = string.Empty;
    private McpHttpServer _server = null!;
    private HttpClient _client = null!;
    private SessionSecrets _secrets = null!;
    private int _port;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-local-trust-{Guid.NewGuid():N}");
        _secrets = new SessionSecrets(Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());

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
        _server = new McpHttpServer(handler, _port, new LocalRequestGate(_secrets, sessionId => sessionId == Launched, LockSecret), locks);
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
    public async Task AValidSessionIdWithNoSecret_IsRefused()
    {
        using HttpResponseMessage response = await Mcp(Launched, secret: null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task AValidSessionIdWithAnotherSessionsSecret_IsRefused()
    {
        using HttpResponseMessage response = await Mcp(Launched, _secrets.For("some-other-session"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task AnUnknownSessionId_IsRefused_EvenWithTheSecretItWouldHave()
    {
        using HttpResponseMessage response = await Mcp("never-launched", _secrets.For("never-launched"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task ALaunchedSessionWithItsSecret_IsAnswered()
    {
        using HttpResponseMessage response = await Mcp(Launched, _secrets.For(Launched));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task ARequestWithAnyOrigin_IsRefused_EvenFromLocalhostWithTheSecret()
    {
        using HttpResponseMessage response = await Mcp(Launched, _secrets.For(Launched), origin: $"http://localhost:{_port}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task ALockRequestWithNoSecret_IsRefused()
    {
        using HttpResponseMessage response = await Locks("request", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task TheLockListingWithNoSecret_IsRefused()
    {
        using HttpResponseMessage response = await _client.GetAsync($"http://localhost:{_port}/locks/");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task ALockRequestWithASessionsSecretInsteadOfTheLockSecret_IsRefused()
    {
        using HttpResponseMessage response = await Locks("request", _secrets.For(Launched));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task ALockRequestWithTheLockSecret_IsAnswered()
    {
        using HttpResponseMessage response = await Locks("request", LockSecret);
        JsonNode answer = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

        Assert.That(answer["status"]!.GetValue<string>(), Is.EqualTo("granted"));
    }

    [Test]
    public async Task ARefusal_SaysWhyInPlainWords()
    {
        using HttpResponseMessage response = await Locks("request", null);
        JsonNode answer = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

        Assert.That(answer["detail"]!.GetValue<string>(), Does.Contain("secret"));
    }

    [Test]
    public void TheMcpConfig_CarriesTheSessionsSecretAsABearerHeader()
    {
        JsonNode config = JsonNode.Parse(TheseusMcp.ConfigJson(_port, Launched, _secrets.For(Launched)))!;

        Assert.That(config["mcpServers"]!["theseus"]!["headers"]!["Authorization"]!.GetValue<string>(),
            Is.EqualTo($"Bearer {_secrets.For(Launched)}"));
    }

    [Test]
    public void EachSession_HasItsOwnSecret_AndTheSameOneAfterARestart()
    {
        SessionSecrets restarted = new(Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());

        Assert.That(_secrets.For("a"), Is.Not.EqualTo(_secrets.For("b")));
        Assert.That(restarted.For("a"), Is.EqualTo(_secrets.For("a")));
    }

    private async Task<HttpResponseMessage> Mcp(string sessionId, string? secret, string? origin = null) =>
        await Send(TheseusMcp.UrlFor(_port, sessionId), """{"jsonrpc":"2.0","id":1,"method":"ping"}""", secret, origin);

    private async Task<HttpResponseMessage> Locks(string verb, string? secret) =>
        await Send($"http://localhost:{_port}/locks/{verb}", """{"lock":"tests","who":"Legacy job migration","purpose":"PersistenceTests.Jobs"}""", secret, null);

    private async Task<HttpResponseMessage> Send(string url, string json, string? secret, string? origin)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, url)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

        if (secret is not null)
        {
            request.Headers.Add("Authorization", $"Bearer {secret}");
        }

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
