using System.Net;
using Xunit;

namespace Tamp.Http.Tests;

/// <summary>
/// An injected HttpClient can be shared: it is never modified, and each client sends to its own BaseUri with its
/// own credential (#19). Also pins how request URIs are combined with BaseUri.
/// </summary>
public sealed class SharedHttpClientTests
{
    private static readonly Uri HostA = new("https://a.example.com/");
    private static readonly Uri HostB = new("https://b.example.com/api");

    private static ApiCredential Bearer(string token) => ApiCredential.Bearer(new Secret("token", token));

    // ---- two clients, one HttpClient ----

    [Fact]
    public async Task Two_Clients_On_One_HttpClient_Each_Send_To_Their_Own_Host_With_Their_Own_Credential()
    {
        using var serverA = new LoopbackServer();
        using var serverB = new LoopbackServer();
        using var http = new HttpClient();
        using var a = new TestApiClient(serverA.Url, Bearer("token-a"), http);
        using var b = new TestApiClient(serverB.Url, Bearer("token-b"), http);

        await a.Delete("one");
        await b.Delete("two");
        await a.Delete("three");

        Assert.Equal(["DELETE /one HTTP/1.1", "DELETE /three HTTP/1.1"], serverA.Requests.Select(r => r.Split("\r\n")[0]));
        Assert.All(serverA.Requests, r => Assert.Contains("Authorization: Bearer token-a\r\n", r));
        var toB = Assert.Single(serverB.Requests);
        Assert.StartsWith("DELETE /two HTTP/1.1\r\n", toB);
        Assert.Contains("Authorization: Bearer token-b\r\n", toB);
        Assert.All(serverA.Requests.Concat(serverB.Requests), r =>
        {
            Assert.Contains("User-Agent: Tamp.Http/0.1.0\r\n", r);
            Assert.Contains("Accept: application/json\r\n", r);
        });
    }

    [Fact]
    public async Task Two_Clients_On_One_HttpClient_SendRaw_Goes_To_Its_Own_Host()
    {
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        using var a = new TestApiClient(HostA, Bearer("token-a"), http);
        using var b = new TestApiClient(HostB, Bearer("token-b"), http);

        using var toA = new HttpRequestMessage(HttpMethod.Get, "raw");
        using var toB = new HttpRequestMessage(HttpMethod.Get, "raw");
        (await a.Raw(toA)).Dispose();
        (await b.Raw(toB)).Dispose();

        Assert.Equal(["https://a.example.com/raw", "https://b.example.com/api/raw"], handler.Requests.Select(r => r.RequestUri!.AbsoluteUri));
        Assert.Equal(["Bearer token-a", "Bearer token-b"], handler.Requests.Select(r => r.Headers["Authorization"].Single()));
    }

    [Fact]
    public async Task HttpClient_That_Has_Already_Sent_A_Request_Can_Be_Injected()
    {
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        (await http.GetAsync("https://elsewhere.example.com/health")).Dispose();

        using var client = new TestApiClient(HostA, ApiCredential.None, http);
        await client.Delete("things/1");

        Assert.Equal("https://a.example.com/things/1", handler.Requests[1].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task BaseAddress_Of_The_Injected_HttpClient_Does_Not_Override_BaseUri()
    {
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler) { BaseAddress = HostA };
        using var client = new TestApiClient(HostB, Bearer("token-b"), http);

        await client.Delete("things/1");

        Assert.Equal("https://b.example.com/api/things/1", Assert.Single(handler.Requests).RequestUri!.AbsoluteUri);
        Assert.Equal(HostA, http.BaseAddress);
    }

    [Fact]
    public async Task Injected_HttpClient_Is_Not_Modified()
    {
        using var http = new HttpClient(new RecordingHandler());
        using var client = new TestApiClient(HostA, Bearer("token-a"), http);
        Assert.Null(http.BaseAddress);
        Assert.Empty(http.DefaultRequestHeaders);

        await client.Post("things", new SampleRequest("x"));
        Assert.Null(http.BaseAddress);
        Assert.Empty(http.DefaultRequestHeaders);
    }

    // ---- headers ----

    [Fact]
    public async Task Default_Headers_Of_The_Injected_HttpClient_Are_Still_Sent_In_Front_Of_The_Clients_Own()
    {
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("my-build/2.0 (ci)");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/problem+json");
        http.DefaultRequestHeaders.Add("X-Trace", "t1");
        using var client = new TestApiClient(HostA, ApiCredential.None, http);

        await client.Delete("x");
        await client.Delete("y");

        Assert.All(handler.Requests, r =>
        {
            Assert.Equal("my-build/2.0 (ci) Tamp.Http/0.1.0", string.Join(' ', r.Headers["User-Agent"]));
            Assert.Equal("application/problem+json, application/json", string.Join(", ", r.Headers["Accept"]));
            Assert.Equal("t1", Assert.Single(r.Headers["X-Trace"]));
        });
        Assert.Equal("my-build/2.0 (ci)", http.DefaultRequestHeaders.UserAgent.ToString());
        Assert.Equal("application/problem+json", http.DefaultRequestHeaders.Accept.ToString());
    }

    [Fact]
    public async Task SendRaw_Keeps_A_User_Agent_And_Accept_Set_On_The_Request()
    {
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        using var client = new TestApiClient(HostA, ApiCredential.None, http);

        using var request = new HttpRequestMessage(HttpMethod.Get, "log");
        request.Headers.Accept.ParseAdd("text/plain");
        request.Headers.UserAgent.ParseAdd("custom/1");
        (await client.Raw(request)).Dispose();

        Assert.Equal("text/plain", Assert.Single(handler.Requests[0].Headers["Accept"]));
        Assert.Equal("custom/1", Assert.Single(handler.Requests[0].Headers["User-Agent"]));
    }

    [Fact]
    public void Invalid_User_Agent_Is_Rejected_By_The_Constructor()
    {
        using var http = new HttpClient();
        Assert.Throws<FormatException>(() => new CustomAgentClient(HostA, "not a (valid", http));
        Assert.Throws<FormatException>(() => new CustomAgentClient(HostA, "not a (valid", null));
    }

    // ---- the request on the wire, the same with an owned and an injected HttpClient ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Get_And_Post_Send_Exactly_These_Bytes(bool inject)
    {
        using var server = new LoopbackServer();
        using var http = inject ? new HttpClient() : null;
        using var client = http is null
            ? new TestApiClient(server.Url, Bearer("made-up"))
            : new TestApiClient(server.Url, Bearer("made-up"), http);

        await client.Get<Dictionary<string, int>>("things?top=1");
        await client.Post("things", new SampleRequest("Hello"));

        var headers = $"Host: {server.Url.Authority}\r\nAuthorization: Bearer made-up\r\nUser-Agent: Tamp.Http/0.1.0\r\nAccept: application/json\r\n";
        Assert.Equal("GET /things?top=1 HTTP/1.1\r\n" + headers + "\r\n", server.Requests[0]);
        Assert.Equal(
            "POST /things HTTP/1.1\r\n" + headers + "Content-Type: application/json; charset=utf-8\r\nContent-Length: 17\r\n\r\n{\"title\":\"Hello\"}",
            server.Requests[1]);
    }

    [Theory]
    // Base with and without a trailing slash, with and without a path.
    [InlineData("", "a/b", "/a/b")]
    [InlineData("/", "a/b", "/a/b")]
    [InlineData("/org", "a/b", "/org/a/b")]
    [InlineData("/org/_apis/", "a/b", "/org/_apis/a/b")]
    [InlineData("/org", "", "/org/")]
    // A leading slash replaces the path of the base.
    [InlineData("", "/a/b", "/a/b")]
    [InlineData("/org/_apis/", "/a/b", "/a/b")]
    [InlineData("/org", "../up", "/up")]
    // Queries, reserved and escaped characters.
    [InlineData("/org", "?x=1", "/org/?x=1")]
    [InlineData("/org", "a?x=1&y=%20z&u=https%3A%2F%2Fh%2F", "/org/a?x=1&y=%20z&u=https%3A%2F%2Fh%2F")]
    [InlineData("/org", "wit/$Bug?$top=5&$filter=a eq 'b'", "/org/wit/$Bug?$top=5&$filter=a%20eq%20'b'")]
    [InlineData("/org", "p%2Fq/a+b/c%25/x:y", "/org/p%2Fq/a+b/c%25/x:y")]
    [InlineData("/org", "a//b/", "/org/a//b/")]
    public async Task Relative_Uri_Is_Combined_With_BaseUri(string basePath, string relative, string expectedTarget)
    {
        using var server = new LoopbackServer();
        var baseUri = new Uri(server.Url.AbsoluteUri.TrimEnd('/') + basePath);
        using var http = new HttpClient();
        using var owned = new TestApiClient(baseUri, ApiCredential.None);
        using var injected = new TestApiClient(baseUri, ApiCredential.None, http);

        foreach (var client in new[] { owned, injected })
        {
            await client.Delete(relative);
            using var request = new HttpRequestMessage(HttpMethod.Delete, relative);
            (await client.Raw(request)).Dispose();
        }

        Assert.Equal(4, server.Requests.Count);
        Assert.All(server.Requests, r => Assert.StartsWith($"DELETE {expectedTarget} HTTP/1.1\r\n", r));
    }

    // ---- absolute URIs ----

    [Theory]
    [InlineData("https://b.example.com/other?x=1")]
    [InlineData("HTTPS://B.example.com:443/other?x=1")]
    public async Task Absolute_Uri_With_The_Origin_Of_BaseUri_Is_Sent_As_Given(string uri)
    {
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        using var client = new TestApiClient(HostB, ApiCredential.None, http);

        await client.Delete(uri);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        (await client.Raw(request)).Dispose();

        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, r => Assert.Equal("https://b.example.com/other?x=1", r.RequestUri!.AbsoluteUri));
    }

    [Theory]
    [InlineData("https://other.example.com/x")]
    [InlineData("https://b.example.com:8443/x")]
    [InlineData("http://b.example.com/x")]
    [InlineData("https://b.example.com@other.example.com/x")]
    [InlineData("//other.example.com/x")]
    public async Task Uri_With_Another_Origin_Is_Refused_And_Nothing_Is_Sent(string uri)
    {
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        using var client = new TestApiClient(HostB, Bearer("token-b"), http);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => client.Delete(uri));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Raw(request));

        Assert.Contains("https://b.example.com:443", ex.Message);
        Assert.Empty(handler.Requests);
        Assert.Null(request.Headers.Authorization);
    }

    // ---- diagnostics ----

    [Fact]
    public async Task Error_Names_The_Uri_The_Request_Went_To()
    {
        var handler = new RecordingHandler { Responder = _ => new HttpResponseMessage(HttpStatusCode.NotFound) };
        using var http = new HttpClient(handler) { BaseAddress = HostA };
        using var client = new TestApiClient(HostB, ApiCredential.None, http);

        var ex = await Assert.ThrowsAsync<ApiClientException>(() => client.Delete("/missing"));

        Assert.Equal("https://b.example.com/missing", ex.RequestUri);
        Assert.Equal(handler.Requests[0].RequestUri!.AbsoluteUri, ex.RequestUri);
    }

    private sealed class CustomAgentClient(Uri baseUri, string userAgent, HttpClient? http)
        : TampApiClient(baseUri, ApiCredential.None, http: http, userAgent: userAgent);
}
