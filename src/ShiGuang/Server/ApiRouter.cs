using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ShiGuang;

public sealed class ApiRouter
{
    private const int StreamChunkSectors = 24;
    private const double RealtimeBytesPerSecond = 44100.0 * 4.0; // 176400 B/s

    private readonly SettingsService _settings;
    private readonly OpticalDriveService _drives;
    private readonly string _webRoot;

    public ApiRouter(SettingsService settings, OpticalDriveService drives)
    {
        _settings = settings;
        _drives = drives;
        _webRoot = Path.Combine(AppContext.BaseDirectory, "web");
    }

    public async Task HandleAsync(HttpRequest req, CancellationToken ct)
    {
        try
        {
            switch (req.Path)
            {
                case "/":
                case "/index.html":
                    await ServeStaticAsync(req, "index.html", ct);
                    return;
                case "/api/state":
                    await Http.SendJsonAsync(req.Stream, BuildState());
                    return;
                case "/api/disc":
                    await HandleDiscAsync(req);
                    return;
                case "/api/drive/select":
                    await HandleSelectAsync(req);
                    return;
                case "/api/speed":
                    await HandleSpeedAsync(req);
                    return;
                case "/api/cache/build":
                    _drives.StartCacheBuild(Drive(req));
                    await Http.SendJsonAsync(req.Stream, new { ok = true, message = "开始预存" });
                    return;
                case "/api/cache/clear":
                    await HandleClearCacheAsync(req);
                    return;
                case "/api/eject":
                    var ejected = CddaDevice.Eject(Drive(req));
                    await Http.SendJsonAsync(req.Stream, new { ok = ejected, message = ejected ? "已弹出" : "弹出失败" });
                    return;
                case "/api/autoplay":
                    await HandleAutoplayAsync(req);
                    return;
                case "/api/settings":
                    await HandleSettingsAsync(req);
                    return;
                case "/api/lyrics":
                    await HandleLyricsAsync(req);
                    return;
                case "/api/cover":
                    await HandleCoverAsync(req, ct);
                    return;
                case "/api/diagnostics":
                    await Http.SendJsonAsync(req.Stream, new
                    {
                        logDir = Log.Dir,
                        logFile = Log.FilePath,
                        version = "1.1.0",
                        diagnostics = new { logDir = Log.Dir, logFile = Log.FilePath }
                    });
                    return;
                case "/api/diagnostics/open":
                    try
                    {
                        Directory.CreateDirectory(Log.Dir);
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "explorer.exe",
                            Arguments = $"\"{Log.Dir}\"",
                            UseShellExecute = true
                        });
                        await Http.SendJsonAsync(req.Stream, new { ok = true, logDir = Log.Dir });
                    }
                    catch (Exception ex)
                    {
                        await Http.SendJsonAsync(req.Stream, new { ok = false, message = ex.Message });
                    }
                    return;
                case "/api/open-url":
                    await HandleOpenUrlAsync(req);
                    return;
                case "/media/cdda":
                    await ServeCddaAsync(req, ct);
                    return;
                case "/media/file":
                    await ServeDiscFileAsync(req, ct);
                    return;
            }

            if (req.Path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
                await Http.SendErrorAsync(req.Stream, 404, "接口不存在");
                return;
            }

            await ServeStaticAsync(req, req.Path.TrimStart('/'), ct);
        }
        catch (OperationCanceledException)
        {
            // 客户端断开
        }
        catch (Exception ex)
        {
            try { await Http.SendErrorAsync(req.Stream, 500, ex.Message); } catch { /* 已断开 */ }
        }
    }

    private object BuildState() => new
    {
        version = "1.1.0",
        language = _settings.Current.Language,
        oobeCompleted = _settings.Current.OobeCompleted,
        autoplay = AutoPlayService.IsRegistered(),
        activeDrive = _drives.ActiveDrive,
        settings = new
        {
            speedMode = _settings.Current.SpeedMode.ToString().ToLowerInvariant(),
            performanceMode = _settings.Current.PerformanceMode,
            volume = _settings.Current.Volume,
            theme = _settings.Current.Theme,
            palette = _settings.Current.Palette,
            customAccent = _settings.Current.CustomAccent,
            accentA = _settings.Current.AccentA,
            accentB = _settings.Current.AccentB,
            accentStrength = _settings.Current.AccentStrength,
            coverMode = _settings.Current.CoverMode,
            lyricsScale = _settings.Current.LyricsScale,
            backgroundMotion = _settings.Current.BackgroundMotion,
            visualizerEnabled = _settings.Current.VisualizerEnabled,
            autoPrecache = _settings.Current.AutoPrecache,
            loopMode = _settings.Current.LoopMode,
            richMotion = _settings.Current.RichMotion,
            seekLyricsPreview = _settings.Current.SeekLyricsPreview
        },
        cacheSize = _drives.GetCacheSize(),
        diagnostics = new { logDir = Log.Dir, logFile = Log.FilePath },
        drives = _drives.Snapshot()
    };

    private async Task HandleDiscAsync(HttpRequest req)
    {
        var drive = Drive(req);
        await Http.SendJsonAsync(req.Stream, _drives.GetDiscInfo(drive));
    }

    private async Task HandleSelectAsync(HttpRequest req)
    {
        var drive = BodyString(req, "drive");
        if (!string.IsNullOrEmpty(drive)) _drives.SetActive(drive);
        await Http.SendJsonAsync(req.Stream, new { ok = true });
    }

    private async Task HandleSpeedAsync(HttpRequest req)
    {
        var drive = Drive(req);
        var modeText = BodyString(req, "mode") ?? "standard";
        if (!Enum.TryParse<SpeedMode>(modeText, true, out var mode))
        {
            await Http.SendErrorAsync(req.Stream, 400, "未知的转速模式");
            return;
        }

        var (ok, message) = _drives.SetSpeedMode(drive, mode);
        await Http.SendJsonAsync(req.Stream, new { ok, message });
    }

    private async Task HandleClearCacheAsync(HttpRequest req)
    {
        var all = BodyBool(req, "all");
        if (all == true) _drives.ClearAllCache();
        else _drives.ClearCache(Drive(req));
        await Http.SendJsonAsync(req.Stream, new { ok = true });
    }

    private async Task HandleAutoplayAsync(HttpRequest req)
    {
        if (req.Method == "POST")
        {
            var enable = BodyBool(req, "enable");
            if (enable == true)
            {
                var ok = AutoPlayService.Register(out var message);
                _settings.Update(s => s.AutoPlayEnabled = ok);
                await Http.SendJsonAsync(req.Stream, new { ok, message, autoplay = AutoPlayService.IsRegistered() });
            }
            else
            {
                AutoPlayService.Unregister();
                _settings.Update(s => s.AutoPlayEnabled = false);
                await Http.SendJsonAsync(req.Stream, new { ok = true, message = "已取消自动播放", autoplay = false });
            }
            return;
        }

        await Http.SendJsonAsync(req.Stream, new { autoplay = AutoPlayService.IsRegistered() });
    }

    private async Task HandleSettingsAsync(HttpRequest req)
    {
        var performance = BodyBool(req, "performanceMode");
        var volume = BodyDouble(req, "volume");
        var theme = BodyString(req, "theme");
        var palette = BodyInt(req, "palette");
        var customAccent = BodyBool(req, "customAccent");
        var accentA = BodyString(req, "accentA");
        var accentB = BodyString(req, "accentB");
        var accentStrength = BodyDouble(req, "accentStrength");
        var coverMode = BodyString(req, "coverMode");
        var lyricsScale = BodyDouble(req, "lyricsScale");
        var backgroundMotion = BodyBool(req, "backgroundMotion");
        var visualizer = BodyBool(req, "visualizerEnabled");
        var autoPrecache = BodyBool(req, "autoPrecache");
        var loopMode = BodyString(req, "loopMode");
        var language = BodyString(req, "language");
        var oobeCompleted = BodyBool(req, "oobeCompleted");
        var richMotion = BodyBool(req, "richMotion");
        var seekPreview = BodyBool(req, "seekLyricsPreview");

        _settings.Update(s =>
        {
            if (performance.HasValue) s.PerformanceMode = performance.Value;
            if (volume.HasValue) s.Volume = Math.Clamp(volume.Value, 0, 1);
            if (!string.IsNullOrEmpty(theme) && theme is "dark" or "light") s.Theme = theme;
            if (palette.HasValue) s.Palette = Math.Clamp(palette.Value, -1, 4);
            if (customAccent.HasValue) s.CustomAccent = customAccent.Value;
            if (IsHexColor(accentA)) s.AccentA = NormalizeHex(accentA!);
            if (IsHexColor(accentB)) s.AccentB = NormalizeHex(accentB!);
            if (accentStrength.HasValue) s.AccentStrength = Math.Clamp(accentStrength.Value, 0.2, 1.2);
            if (!string.IsNullOrEmpty(coverMode) && coverMode is "auto" or "cover" or "vinyl")
                s.CoverMode = coverMode;
            if (lyricsScale.HasValue) s.LyricsScale = Math.Clamp(lyricsScale.Value, 0.85, 1.3);
            if (backgroundMotion.HasValue) s.BackgroundMotion = backgroundMotion.Value;
            if (visualizer.HasValue) s.VisualizerEnabled = visualizer.Value;
            if (autoPrecache.HasValue) s.AutoPrecache = autoPrecache.Value;
            if (!string.IsNullOrEmpty(loopMode) && loopMode is "off" or "list" or "one")
                s.LoopMode = loopMode;
            if (!string.IsNullOrEmpty(language) && language is "zh" or "en")
                s.Language = language;
            if (oobeCompleted.HasValue) s.OobeCompleted = oobeCompleted.Value;
            if (richMotion.HasValue) s.RichMotion = richMotion.Value;
            if (seekPreview.HasValue) s.SeekLyricsPreview = seekPreview.Value;
        });
        await Http.SendJsonAsync(req.Stream, new { ok = true });
    }

    private async Task HandleLyricsAsync(HttpRequest req)
    {
        var drive = Drive(req);
        var track = req.QueryInt("track", 0);
        var relative = req.Query("path");
        var lrc = _drives.GetLyrics(drive, track > 0 ? track : null, relative);
        await Http.SendJsonAsync(req.Stream, new { lrc });
    }

    private async Task HandleCoverAsync(HttpRequest req, CancellationToken ct)
    {
        var drive = Drive(req);
        var track = req.QueryInt("track", 0);
        var relative = req.Query("path");
        var cover = _drives.GetCoverPath(drive, track > 0 ? track : null, relative);
        if (cover == null)
        {
            await Http.SendErrorAsync(req.Stream, 404, "没有封面");
            return;
        }

        var type = Http.ContentTypeFor(cover);
        if (type == "application/octet-stream") type = "image/jpeg";
        await Http.SendFileAsync(req.Stream, cover, type,
            req.Headers.GetValueOrDefault("Range"), req.Method == "HEAD", ct);
    }

    private async Task ServeCddaAsync(HttpRequest req, CancellationToken ct)
    {
        var drive = Drive(req);
        var entry = _drives.Get(drive);
        var trackNumber = req.QueryInt("track", 1);
        var track = entry?.Toc?.Tracks.FirstOrDefault(t => t.Number == trackNumber);
        if (track == null)
        {
            await Http.SendErrorAsync(req.Stream, 404, "未找到该音轨，请确认光盘已插入");
            return;
        }

        var cached = _drives.GetTrackCachePath(drive, trackNumber);
        if (cached != null)
        {
            await Http.SendFileAsync(req.Stream, cached, "audio/wav",
                req.Headers.GetValueOrDefault("Range"), req.Method == "HEAD", ct);
            return;
        }

        Log.Info($"播放音轨：{drive} 第 {track.Number} 首，LBA {track.StartLba}-{track.EndLba}，" +
                 $"Range={req.Headers.GetValueOrDefault("Range") ?? "完整"}");

        var sectors = track.EndLba - track.StartLba;
        var dataBytes = (long)sectors * CddaDevice.SectorBytes;
        var total = 44 + dataBytes;
        var header = DiscCacheService.WavHeader(dataBytes);
        var range = Http.ParseRange(req.Headers.GetValueOrDefault("Range"), total);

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

        if (req.Method == "HEAD")
        {
            await Http.SendHeadersAsync(req.Stream, status, "audio/wav", end - start + 1, contentRange, true);
            return;
        }

        var gate = DriveMutex.Get(drive);
        if (!await gate.WaitAsync(TimeSpan.FromSeconds(30), ct))
        {
            await Http.SendErrorAsync(req.Stream, 503, "光驱正忙，请稍后重试");
            return;
        }

        CddaDevice? device = null;
        try
        {
            var mode = _settings.Current.SpeedMode;
            if (mode == SpeedMode.Low) DriveSpeed.SetLowest(drive);
            else DriveSpeed.SetStandard(drive);

            try
            {
                device = CddaDevice.Open(drive);
            }
            catch (Exception ex)
            {
                Log.Error($"打开光驱 {drive} 失败", ex);
                await Http.SendErrorAsync(req.Stream, 500, "无法读取光驱：" + ex.Message);
                return;
            }

            await Http.SendHeadersAsync(req.Stream, status, "audio/wav", end - start + 1, contentRange, true);

            try
            {
                if (start < 44)
                {
                    var headerCount = (int)(Math.Min(44, end + 1) - start);
                    await req.Stream.WriteAsync(header.AsMemory((int)start, headerCount), ct);
                }

                var pcmStart = Math.Max(0, start - 44);
                var pcmEnd = end - 44;
                if (pcmEnd < pcmStart) return;

                var firstSector = (int)(pcmStart / CddaDevice.SectorBytes);
                var intraOffset = (int)(pcmStart % CddaDevice.SectorBytes);
                var remaining = pcmEnd - pcmStart + 1;
                var lba = track.StartLba + firstSector;
                var sectorsLeft = sectors - firstSector;

                var buffer = new byte[StreamChunkSectors * CddaDevice.SectorBytes];
                var stopwatch = Stopwatch.StartNew();
                long pcmWritten = 0;
                var readTicks = 0L;
                long bytesRead = 0;
                var escalated = false;
                var nextCheckSeconds = 6.0;

                while (remaining > 0 && sectorsLeft > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    var chunk = Math.Min(StreamChunkSectors, sectorsLeft);
                    var readStart = Stopwatch.GetTimestamp();
                    device.ReadSectorsWithRetry(lba, chunk, buffer, 0);
                    readTicks += Stopwatch.GetTimestamp() - readStart;
                    bytesRead += chunk * CddaDevice.SectorBytes;

                    var available = chunk * CddaDevice.SectorBytes - intraOffset;
                    var toSend = (int)Math.Min(remaining, available);

                    if (mode == SpeedMode.Low)
                    {
                        // 以约 1.18 倍实时速度推送，给浏览器留出缓冲，同时让光驱小声工作
                        var allowed = 4.0 + stopwatch.Elapsed.TotalSeconds * 1.18;
                        var produced = pcmWritten / RealtimeBytesPerSecond;
                        if (produced > allowed)
                            await Task.Delay(TimeSpan.FromSeconds(produced - allowed), ct);

                        // 低速档无法维持实时读取时自动适度提速，优先保证不卡顿
                        if (!escalated && stopwatch.Elapsed.TotalSeconds >= nextCheckSeconds)
                        {
                            nextCheckSeconds += 6;
                            var readSeconds = readTicks / (double)Stopwatch.Frequency;
                            if (readSeconds > 0.4 && bytesRead / readSeconds < RealtimeBytesPerSecond * 1.35)
                            {
                                DriveSpeed.Set(drive, 705);
                                escalated = true;
                            }
                        }
                    }

                    await req.Stream.WriteAsync(buffer.AsMemory(intraOffset, toSend), ct);
                    pcmWritten += toSend;
                    remaining -= toSend;
                    lba += chunk;
                    sectorsLeft -= chunk;
                    intraOffset = 0;
                }
            }
            catch (IOException)
            {
                // 客户端拖动进度或关闭连接，正常中断
            }
        }
        finally
        {
            device?.Dispose();
            gate.Release();
        }
    }

    private async Task ServeDiscFileAsync(HttpRequest req, CancellationToken ct)
    {
        var drive = Drive(req);
        var encoded = req.Query("p");
        if (string.IsNullOrEmpty(encoded))
        {
            await Http.SendErrorAsync(req.Stream, 400, "缺少文件参数");
            return;
        }

        string relative;
        try
        {
            relative = Encoding.UTF8.GetString(FromBase64Url(encoded));
        }
        catch
        {
            await Http.SendErrorAsync(req.Stream, 400, "无法解析文件参数");
            return;
        }

        var full = DataDiscService.Resolve(drive + "\\", relative);
        if (full == null)
        {
            await Http.SendErrorAsync(req.Stream, 404, "文件不存在");
            return;
        }

        var cached = _drives.GetCachedFilePath(drive, relative);
        if (cached != null)
        {
            await Http.SendFileAsync(req.Stream, cached, Http.ContentTypeFor(full),
                req.Headers.GetValueOrDefault("Range"), req.Method == "HEAD", ct);
            return;
        }

        // 数据光盘也遵循当前读取模式
        if (_settings.Current.SpeedMode == SpeedMode.Low) DriveSpeed.SetLowest(drive);
        else DriveSpeed.SetStandard(drive);

        await Http.SendFileAsync(req.Stream, full, Http.ContentTypeFor(full),
            req.Headers.GetValueOrDefault("Range"), req.Method == "HEAD", ct);
    }

    private async Task ServeStaticAsync(HttpRequest req, string relative, CancellationToken ct)
    {
        var safe = relative.Replace('\\', '/').TrimStart('/');
        if (safe.Contains("..", StringComparison.Ordinal))
        {
            await Http.SendErrorAsync(req.Stream, 404, "Not Found");
            return;
        }

        var full = Path.GetFullPath(Path.Combine(_webRoot, safe));
        if (!full.StartsWith(Path.GetFullPath(_webRoot), StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
        {
            await Http.SendErrorAsync(req.Stream, 404, "Not Found");
            return;
        }

        try
        {
            await Http.SendFileAsync(req.Stream, full, Http.ContentTypeFor(full),
                req.Headers.GetValueOrDefault("Range"), req.Method == "HEAD", ct);
        }
        catch (Exception) when (req.Method == "HEAD")
        {
            // 忽略
        }
    }

    private string Drive(HttpRequest req)
    {
        var drive = req.Query("drive");
        if (string.IsNullOrWhiteSpace(drive)) drive = BodyString(req, "drive");
        if (string.IsNullOrWhiteSpace(drive)) drive = _drives.ActiveDrive;
        return DriveMutex.Normalize(drive ?? "");
    }

    private static string? BodyString(HttpRequest req, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(req.Body);
            if (!doc.RootElement.TryGetProperty(name, out var el)) return null;
            return el.ValueKind switch
            {
                JsonValueKind.String => el.GetString(),
                JsonValueKind.Number => el.GetRawText(),
                _ => null
            };
        }
        catch
        {
            return null;
        }
    }

    private static bool? BodyBool(HttpRequest req, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(req.Body);
            if (!doc.RootElement.TryGetProperty(name, out var el)) return null;
            return el.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null
            };
        }
        catch
        {
            return null;
        }
    }

    private static double? BodyDouble(HttpRequest req, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(req.Body);
            if (!doc.RootElement.TryGetProperty(name, out var el)) return null;
            return el.ValueKind == JsonValueKind.Number ? el.GetDouble() : null;
        }
        catch
        {
            return null;
        }
    }

    private static int? BodyInt(HttpRequest req, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(req.Body);
            if (!doc.RootElement.TryGetProperty(name, out var el)) return null;
            return el.ValueKind == JsonValueKind.Number ? el.GetInt32() : null;
        }
        catch
        {
            return null;
        }
    }

    private async Task HandleOpenUrlAsync(HttpRequest req)
    {
        var text = BodyString(req, "url");
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
        {
            await Http.SendErrorAsync(req.Stream, 400, "只允许打开 GitHub 链接");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            await Http.SendJsonAsync(req.Stream, new { ok = true });
        }
        catch (Exception ex)
        {
            await Http.SendJsonAsync(req.Stream, new { ok = false, message = ex.Message });
        }
    }

    private static bool IsHexColor(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var text = value.Trim();
        if (!text.StartsWith('#')) return false;
        var hex = text[1..];
        return (hex.Length == 3 || hex.Length == 6)
               && hex.All(Uri.IsHexDigit);
    }

    private static string NormalizeHex(string value)
    {
        var hex = value.Trim().TrimStart('#');
        if (hex.Length == 3)
            hex = string.Concat(hex.Select(c => new string(c, 2)));
        return "#" + hex.ToUpperInvariant();
    }

    private static byte[] FromBase64Url(string value)
    {
        var text = value.Replace('-', '+').Replace('_', '/');
        switch (text.Length % 4)
        {
            case 2: text += "=="; break;
            case 3: text += "="; break;
        }
        return Convert.FromBase64String(text);
    }
}
