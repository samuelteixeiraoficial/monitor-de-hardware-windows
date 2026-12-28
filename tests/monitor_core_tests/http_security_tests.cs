using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using MonitorCore;
using Xunit;

namespace MonitorCoreTests;

public sealed class HttpSecurityTests
{
    [Fact]
    public void ValidateHeaders_RejectsHostOriginAndFetchSiteBypass()
    {
        Assert.True(HttpSecurity.ValidateHostHeader("127.0.0.1:8784", 8784));
        Assert.True(HttpSecurity.ValidateHostHeader("localhost:8784", 8784));
        Assert.False(HttpSecurity.ValidateHostHeader("127.0.0.1.:8784", 8784));
        Assert.False(HttpSecurity.ValidateHostHeader("evil.example:8784", 8784));
        Assert.False(HttpSecurity.ValidateHostHeader("127.0.0.1:9999", 8784));
        Assert.False(HttpSecurity.ValidateHostHeader(null, 8784));

        Assert.True(HttpSecurity.ValidateOriginHeader(null, 8784));
        Assert.True(HttpSecurity.ValidateOriginHeader("http://127.0.0.1:8784", 8784));
        Assert.False(HttpSecurity.ValidateOriginHeader("http://evil.example", 8784));

        Assert.True(HttpSecurity.ValidateSecFetchSite(null));
        Assert.True(HttpSecurity.ValidateSecFetchSite("same-origin"));
        Assert.True(HttpSecurity.ValidateSecFetchSite("none"));
        Assert.False(HttpSecurity.ValidateSecFetchSite("cross-site"));
        Assert.False(HttpSecurity.ValidateSecFetchSite("same-site"));

        Assert.False(HttpSecurity.TryResolveStaticRoute("/../secret", out _, out _, out _));
        Assert.False(HttpSecurity.TryResolveStaticRoute("/api/stream", out _, out _, out _));
        Assert.True(HttpSecurity.TryResolveStaticRoute("/favicon.svg", out string file, out string ctype, out bool csp));
        Assert.Equal("hardware-monitor.svg", file);
        Assert.Equal("image/svg+xml", ctype);
        Assert.False(csp);
    }

    [Fact]
    public async Task LoopbackServer_ServesCspFaviconFlatSnapshotAndRejectsBadHost()
    {
        using var hub = new TelemetryHub(new StaticProvider());
        hub.CollectOnce();
        await using var server = new LoopbackServer(hub);
        server.Start();

        string rootResp = await SendRawAsync(server.Port, "GET / HTTP/1.1\r\nHost: 127.0.0.1:" + server.Port + "\r\n\r\n");
        Assert.Contains("200 OK", rootResp);
        Assert.Contains($"Content-Security-Policy: {HttpSecurity.CspHeader}", rootResp);
        Assert.Contains("X-Content-Type-Options: nosniff", rootResp);

        string favResp = await SendRawAsync(server.Port, "GET /favicon.svg HTTP/1.1\r\nHost: 127.0.0.1:" + server.Port + "\r\n\r\n");
        Assert.Contains("200 OK", favResp);
        Assert.Contains("Content-Type: image/svg+xml", favResp);

        string badHost = await SendRawAsync(server.Port, "GET /api/health HTTP/1.1\r\nHost: evil.example:" + server.Port + "\r\n\r\n");
        Assert.Contains("403 Forbidden", badHost);

        string badOrigin = await SendRawAsync(server.Port, "GET /api/snapshot HTTP/1.1\r\nHost: 127.0.0.1:" + server.Port + "\r\nOrigin: https://evil.example\r\n\r\n");
        Assert.Contains("403 Forbidden", badOrigin);

        string snapResp = await SendRawAsync(server.Port, "GET /api/snapshot HTTP/1.1\r\nHost: 127.0.0.1:" + server.Port + "\r\n\r\n");
        string json = snapResp[(snapResp.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..];
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement firstHist = doc.RootElement.GetProperty("history")[0];
        Assert.True(firstHist.TryGetProperty("cpu_temp", out _));
        Assert.False(firstHist.TryGetProperty("live", out _));

        string postResp = await SendRawAsync(server.Port, "POST /api/snapshot HTTP/1.1\r\nHost: 127.0.0.1:" + server.Port + "\r\n\r\n");
        Assert.Contains("405 Method Not Allowed", postResp);
    }

    private static async Task<string> SendRawAsync(int port, string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        using NetworkStream stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    private sealed class StaticProvider : ITelemetryProvider
    {
        public RawSystemSnapshot Read() => new(33.0, 55.0, 4e9, 16e9, [], [], [], []);
        public void Dispose() { }
    }
}
