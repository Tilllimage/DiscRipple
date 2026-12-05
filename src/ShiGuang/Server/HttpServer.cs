using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ShiGuang;

public sealed class HttpRequest
{
    public string Method { get; init; } = "GET";
    public string Path { get; init; } = "/";
    public string RawQuery { get; init; } = "";
    public Dictionary<string, string> Headers { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public byte[] Body { get; init; } = Array.Empty<byte>();
    public NetworkStream Stream { get; init; } = null!;

    public string? Query(string key)
    {
        if (string.IsNullOrEmpty(RawQuery)) return null;
        foreach (var pair in RawQuery.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var index = pair.IndexOf('=');
            var name = index < 0 ? pair : pair[..index];
            if (!Uri.UnescapeDataString(name).Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
            var value = index < 0 ? "" : Uri.UnescapeDataString(pair[(index + 1)..].Replace('+', ' '));
            return value;
        }
        return null;
    }

    public int QueryInt(string key, int fallback)
        => int.TryParse(Query(key), out var value) ? value : fallback;
}

/// <summary>极简本地 HTTP 服务：只为 WebView2 提供界面与音频流，不依赖 ASP.NET Core。</summary>
public sealed class HttpServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly Func<HttpRequest, Task> _handler;
    private readonly CancellationTokenSource _cts = new();

    public int Port { get; }

    private HttpServer(TcpListener listener, Func<HttpRequest, Task> handler)
    {
        _listener = listener;
        _handler = handler;
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public static HttpServer Start(Func<HttpRequest, Task> handler)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start(64);
        var server = new HttpServer(listener, handler);
        _ = server.AcceptLoopAsync();
        return server;
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                await Task.Delay(50);
                continue;
            }

            _ = HandleClientAsync(client);
        }
    }

    private async Task HandleClientAsync(TcpClient client)
    {
        using (client)
        {
            client.NoDelay = true;
            client.ReceiveTimeout = 10000;
            client.SendTimeout = 20000;
            try
            {
                await using var stream = client.GetStream();
                var request = await ReadRequestAsync(stream, _cts.Token);
                if (request == null) return;
                await _handler(request);
                try { await stream.FlushAsync(_cts.Token); } catch { /* 客户端已断开 */ }
            }
            catch (IOException)
            {
                // 播放器拖动进度时会主动断开连接，属正常现象
            }
            catch (OperationCanceledException)
            {
                // 关闭服务
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[http] " + ex.Message);
            }
        }
    }

    private static async Task<HttpRequest?> ReadRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new List<byte>(1024);
        var chunk = new byte[2048];
        var headerEnd = -1;

        while (buffer.Count < 64 * 1024)
        {
            var read = await stream.ReadAsync(chunk, ct);
            if (read <= 0) return null;
            buffer.AddRange(chunk.AsSpan(0, read).ToArray());
            headerEnd = IndexOfHeaderEnd(buffer);
            if (headerEnd >= 0) break;
        }

        if (headerEnd < 0) return null;

        var headerText = Encoding.ASCII.GetString(buffer.GetRange(0, headerEnd).ToArray());
        var rest = buffer.GetRange(headerEnd + 4, buffer.Count - headerEnd - 4);
        var lines = headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) return null;

        var parts = lines[0].Split(' ');
        if (parts.Length < 2) return null;

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < lines.Length; i++)
        {
            var index = lines[i].IndexOf(':');
            if (index <= 0) continue;
            headers[lines[i][..index].Trim()] = lines[i][(index + 1)..].Trim();
        }

        var body = rest;
        if (headers.TryGetValue("Content-Length", out var lengthText)
            && int.TryParse(lengthText, out var length) && length > 0)
        {
            while (body.Count < length)
            {
                var read = await stream.ReadAsync(chunk, ct);
                if (read <= 0) break;
                body.AddRange(chunk.AsSpan(0, read).ToArray());
            }
            if (body.Count > length) body = body.GetRange(0, length);
        }

        var target = parts[1];
        var queryIndex = target.IndexOf('?');
        var path = queryIndex < 0 ? target : target[..queryIndex];
        var query = queryIndex < 0 ? "" : target[(queryIndex + 1)..];

        return new HttpRequest
        {
            Method = parts[0].ToUpperInvariant(),
            Path = Uri.UnescapeDataString(path),
            RawQuery = query,
            Headers = headers,
            Body = body.ToArray(),
            Stream = stream
        };
    }

    private static int IndexOfHeaderEnd(List<byte> data)
    {
        for (var i = 3; i < data.Count; i++)
        {
            if (data[i - 3] == 13 && data[i - 2] == 10 && data[i - 1] == 13 && data[i] == 10)
                return i - 3;
        }
        return -1;
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _listener.Stop(); } catch { /* 忽略 */ }
    }
}

public static class Http
{
    public static async Task SendJsonAsync(NetworkStream stream, object payload, int status = 200)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(payload, JsonOptions);
        await SendTextAsync(stream, json, "application/json; charset=utf-8", status);
    }

    public static async Task SendTextAsync(NetworkStream stream, string text, string contentType, int status = 200)
    {
        var body = Encoding.UTF8.GetBytes(text);
        await SendHeadersAsync(stream, status, contentType, body.Length);
        await stream.WriteAsync(body);
    }

    public static async Task SendHeadersAsync(NetworkStream stream, int status, string contentType,
        long? contentLength, string? contentRange = null, bool acceptRanges = false, string? disposition = null)
    {
        var sb = new StringBuilder(256);
        sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(StatusText(status)).Append("\r\n");
        sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
        if (contentLength.HasValue) sb.Append("Content-Length: ").Append(contentLength.Value).Append("\r\n");
        if (acceptRanges) sb.Append("Accept-Ranges: bytes\r\n");
        if (!string.IsNullOrEmpty(contentRange)) sb.Append("Content-Range: ").Append(contentRange).Append("\r\n");
        if (!string.IsNullOrEmpty(disposition)) sb.Append("Content-Disposition: ").Append(disposition).Append("\r\n");
        sb.Append("Cache-Control: no-store\r\n");
        sb.Append("Access-Control-Allow-Origin: *\r\n");
        sb.Append("Connection: close\r\n\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()));
    }

    public static async Task SendErrorAsync(NetworkStream stream, int status, string message)
        => await SendJsonAsync(stream, new { error = message }, status);

    /// <summary>解析单段 Range，返回 (start, end) 闭区间；无效时返回 null。</summary>
    public static (long Start, long End)? ParseRange(string? header, long total)
    {
        if (string.IsNullOrWhiteSpace(header) || total <= 0) return null;
        var text = header.Trim();
        if (!text.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return null;
        text = text[6..];
        var dash = text.IndexOf('-');
        if (dash < 0) return null;

        var startText = text[..dash].Trim();
        var endText = text[(dash + 1)..].Trim();
        long start, end;

        if (startText.Length == 0)
        {
            if (!long.TryParse(endText, out var suffix) || suffix <= 0) return null;
            start = Math.Max(0, total - suffix);
            end = total - 1;
        }
        else
        {
            if (!long.TryParse(startText, out start)) return null;
            if (endText.Length == 0 || !long.TryParse(endText, out end)) end = total - 1;
        }

        if (start < 0 || start >= total) return null;
        end = Math.Min(end, total - 1);
        if (end < start) return null;
        return (start, end);
    }

    public static async Task SendFileAsync(NetworkStream stream, string path, string contentType,
        string? rangeHeader, bool headOnly, CancellationToken ct)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16,
            useAsync: true);
        var total = file.Length;
        var range = ParseRange(rangeHeader, total);
        long start = 0, end = total - 1;
        var status = 200;
        string? contentRange = null;

        if (range.HasValue)
        {
            start = range.Value.Start;
            end = range.Value.End;
            status = 206;
            contentRange = $"bytes {start}-{end}/{total}";
        }

        await SendHeadersAsync(stream, status, contentType, end - start + 1, contentRange, acceptRanges: true);
        if (headOnly) return;

        file.Seek(start, SeekOrigin.Begin);
        var buffer = new byte[64 * 1024];
        var remaining = end - start + 1;
        while (remaining > 0)
        {
            ct.ThrowIfCancellationRequested();
            var read = await file.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), ct);
            if (read <= 0) break;
            await stream.WriteAsync(buffer.AsMemory(0, read), ct);
            remaining -= read;
        }
    }

    public static string ContentTypeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".js" => "application/javascript; charset=utf-8",
        ".json" => "application/json; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".woff2" => "font/woff2",
        ".mp3" => "audio/mpeg",
        ".flac" => "audio/flac",
        ".wav" => "audio/wav",
        ".m4a" or ".aac" => "audio/mp4",
        ".ogg" or ".oga" => "audio/ogg",
        ".opus" => "audio/ogg",
        _ => "application/octet-stream"
    };

    public static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private static string StatusText(int status) => status switch
    {
        200 => "OK",
        206 => "Partial Content",
        400 => "Bad Request",
        404 => "Not Found",
        405 => "Method Not Allowed",
        500 => "Internal Server Error",
        503 => "Service Unavailable",
        _ => "OK"
    };
}
