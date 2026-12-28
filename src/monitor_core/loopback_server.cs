using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

namespace MonitorCore;

public sealed class LoopbackServer : IAsyncDisposable
{
    private const int MaxHeaderBytes = 16 * 1024;
    private static readonly byte[] SseKeepalive = Encoding.ASCII.GetBytes(": keepalive\n\n");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        NumberHandling = JsonNumberHandling.Strict,
    };

    private readonly TelemetryHub _hub;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private Task? _acceptLoop;
    private bool _disposed;

    public LoopbackServer(TelemetryHub hub)
    {
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        BaseUrl = $"http://127.0.0.1:{Port}/";
    }

    public int Port { get; }
    public string BaseUrl { get; }

    public void Start()
    {
        if (_acceptLoop is not null)
            return;
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException)
            {
                if (ct.IsCancellationRequested)
                    break;
                continue;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            _ = Task.Run(() => HandleClientAsync(client, ct), CancellationToken.None);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            client.NoDelay = true;
            using NetworkStream stream = client.GetStream();

            try
            {
                using var headerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                headerCts.CancelAfter(TimeSpan.FromSeconds(10));
                HttpRequestData? req = await ReadRequestAsync(stream, headerCts.Token).ConfigureAwait(false);
                if (req is null)
                    return;

                bool isHead = string.Equals(req.Method, "HEAD", StringComparison.Ordinal);
                if (!isHead && !string.Equals(req.Method, "GET", StringComparison.Ordinal))
                {
                    await WriteJsonAsync(stream, 405, "Method Not Allowed", "{\"ok\":false,\"error\":\"method_not_allowed\"}", isHead, ct).ConfigureAwait(false);
                    return;
                }

                string path = StripQuery(req.Target);
                bool isApi = path.StartsWith("/api/", StringComparison.Ordinal);

                req.Headers.TryGetValue("host", out string? host);
                if (!HttpSecurity.ValidateHostHeader(host, Port))
                {
                    await WriteJsonAsync(stream, 403, "Forbidden", "{\"ok\":false,\"error\":\"invalid_host\"}", isHead, ct).ConfigureAwait(false);
                    return;
                }

                if (isApi)
                {
                    req.Headers.TryGetValue("origin", out string? origin);
                    req.Headers.TryGetValue("sec-fetch-site", out string? fetchSite);
                    if (!HttpSecurity.ValidateOriginHeader(origin, Port) || !HttpSecurity.ValidateSecFetchSite(fetchSite))
                    {
                        await WriteJsonAsync(stream, 403, "Forbidden", "{\"ok\":false,\"error\":\"invalid_origin\"}", isHead, ct).ConfigureAwait(false);
                        return;
                    }

                    await HandleApiAsync(stream, path, isHead, ct).ConfigureAwait(false);
                    return;
                }

                if (!HttpSecurity.TryResolveStaticRoute(path, out string resourceFile, out string contentType, out bool includeCsp))
                {
                    await WriteJsonAsync(stream, 404, "Not Found", "{\"ok\":false,\"error\":\"not_found\"}", isHead, ct).ConfigureAwait(false);
                    return;
                }

                byte[]? asset = UiAssets.ReadBytes(resourceFile);
                if (asset is null)
                {
                    await WriteJsonAsync(stream, 404, "Not Found", "{\"ok\":false,\"error\":\"not_found\"}", isHead, ct).ConfigureAwait(false);
                    return;
                }

                await WriteResponseAsync(stream, 200, "OK", contentType, asset, includeCsp, isHead, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Shutdown or timeout.
            }
            catch (IOException)
            {
                // Client disconnected.
            }
            catch (SocketException)
            {
                // Client reset connection.
            }
        }
    }

    private async Task HandleApiAsync(NetworkStream stream, string path, bool isHead, CancellationToken ct)
    {
        switch (path)
        {
            case "/api/health":
            {
                string body = JsonSerializer.Serialize(new
                {
                    ok = true,
                    service = "monitor-de-hardware-windows",
                    host = "127.0.0.1",
                    port = Port,
                    active_clients = _hub.ActiveClients,
                    polling_active = _hub.PollingActive,
                    sample_count = _hub.SampleCount,
                    consecutive_errors = _hub.ConsecutiveErrors,
                }, JsonOptions);
                await WriteJsonAsync(stream, 200, "OK", body, isHead, ct).ConfigureAwait(false);
                break;
            }
            case "/api/snapshot":
            {
                string body = JsonSerializer.Serialize(_hub.GetSnapshot(), JsonOptions);
                await WriteJsonAsync(stream, 200, "OK", body, isHead, ct).ConfigureAwait(false);
                break;
            }
            case "/api/stream":
            {
                if (isHead)
                {
                    await WriteJsonAsync(stream, 405, "Method Not Allowed", "{\"ok\":false,\"error\":\"method_not_allowed\"}", isHead, ct).ConfigureAwait(false);
                    return;
                }
                await ServeSseAsync(stream, ct).ConfigureAwait(false);
                break;
            }
            default:
                await WriteJsonAsync(stream, 404, "Not Found", "{\"ok\":false,\"error\":\"not_found\"}", isHead, ct).ConfigureAwait(false);
                break;
        }
    }

    private async Task ServeSseAsync(NetworkStream stream, CancellationToken ct)
    {
        (ChannelReader<SamplePayload> reader, SnapshotPayload snap, IDisposable subscription) = _hub.Subscribe();
        using (subscription)
        {
            string headers =
                "HTTP/1.1 200 OK\r\n" +
                "Content-Type: text/event-stream; charset=utf-8\r\n" +
                "Cache-Control: no-store\r\n" +
                "X-Content-Type-Options: nosniff\r\n" +
                "Referrer-Policy: no-referrer\r\n" +
                "X-Accel-Buffering: no\r\n" +
                "Connection: close\r\n\r\n";

            await stream.WriteAsync(Encoding.ASCII.GetBytes(headers), ct).ConfigureAwait(false);
            string snapJson = JsonSerializer.Serialize(snap, JsonOptions);
            await stream.WriteAsync(HttpSecurity.FormatSseEvent("snapshot", snapJson), ct).ConfigureAwait(false);
            await stream.FlushAsync(ct).ConfigureAwait(false);

            while (!ct.IsCancellationRequested)
            {
                using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                waitCts.CancelAfter(TimeSpan.FromMilliseconds(500));
                try
                {
                    if (!await reader.WaitToReadAsync(waitCts.Token).ConfigureAwait(false))
                        break;

                    while (reader.TryRead(out SamplePayload? sample))
                    {
                        string sampleJson = JsonSerializer.Serialize(sample, JsonOptions);
                        await stream.WriteAsync(HttpSecurity.FormatSseEvent("sample", sampleJson), ct).ConfigureAwait(false);
                    }
                    await stream.FlushAsync(ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    await stream.WriteAsync(SseKeepalive, ct).ConfigureAwait(false);
                    await stream.FlushAsync(ct).ConfigureAwait(false);
                }
            }
        }
    }

    private static string StripQuery(string target)
    {
        int q = target.IndexOf('?');
        return q >= 0 ? target[..q] : target;
    }

    private static async Task<HttpRequestData?> ReadRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[4096];
        using var ms = new MemoryStream();
        int headerEnd = -1;

        while (headerEnd < 0)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
            if (read == 0)
                return null;
            ms.Write(buffer, 0, read);
            if (ms.Length > MaxHeaderBytes)
                return null;
            headerEnd = FindHeaderEnd(ms.GetBuffer(), (int)ms.Length);
        }

        string rawHeaders = Encoding.ASCII.GetString(ms.GetBuffer(), 0, headerEnd);
        string[] lines = rawHeaders.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0)
            return null;

        string[] parts = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
            return null;

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            int colon = lines[i].IndexOf(':');
            if (colon <= 0)
                continue;
            string name = lines[i][..colon].Trim();
            string value = lines[i][(colon + 1)..].Trim();
            if (!headers.ContainsKey(name))
                headers[name] = value;
        }

        return new HttpRequestData(parts[0], parts[1], headers);
    }

    private static int FindHeaderEnd(byte[] data, int length)
    {
        for (int i = 0; i <= length - 4; i++)
        {
            if (data[i] == '\r' && data[i + 1] == '\n' && data[i + 2] == '\r' && data[i + 3] == '\n')
                return i;
        }
        return -1;
    }

    private static Task WriteJsonAsync(
        NetworkStream stream,
        int statusCode,
        string reason,
        string json,
        bool isHead,
        CancellationToken ct) =>
        WriteResponseAsync(
            stream,
            statusCode,
            reason,
            "application/json; charset=utf-8",
            Encoding.UTF8.GetBytes(json),
            includeCsp: false,
            isHead,
            ct);

    private static async Task WriteResponseAsync(
        NetworkStream stream,
        int statusCode,
        string reason,
        string contentType,
        byte[] body,
        bool includeCsp,
        bool isHead,
        CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.Append($"HTTP/1.1 {statusCode} {reason}\r\n");
        sb.Append($"Content-Type: {contentType}\r\n");
        sb.Append($"Content-Length: {body.Length}\r\n");
        sb.Append("X-Content-Type-Options: nosniff\r\n");
        sb.Append("Referrer-Policy: no-referrer\r\n");
        sb.Append("Cache-Control: no-store\r\n");
        if (includeCsp)
            sb.Append($"Content-Security-Policy: {HttpSecurity.CspHeader}\r\n");
        sb.Append("Connection: close\r\n\r\n");

        await stream.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()), ct).ConfigureAwait(false);
        if (!isHead && body.Length > 0)
            await stream.WriteAsync(body, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;
        _cts.Cancel();
        try
        {
            _listener.Stop();
        }
        catch
        {
            // Ignore shutdown races.
        }

        if (_acceptLoop is not null)
        {
            try
            {
                await _acceptLoop.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch
            {
                // Ignore cancellation.
            }
        }
        _cts.Dispose();
    }

    private sealed record HttpRequestData(
        string Method,
        string Target,
        Dictionary<string, string> Headers);
}
