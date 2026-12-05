using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ShiGuang;

/// <summary>把整张 CD 抓取为本地 WAV 缓存，之后播放完全不占用光驱（静音）。</summary>
public sealed class DiscCacheService
{
    private const int ChunkSectors = 24;
    private readonly string _root;

    public DiscCacheService()
    {
        _root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShiGuang", "cache");
        Directory.CreateDirectory(_root);
    }

    public static string KeyFor(TocInfo toc, string label)
    {
        var text = $"{label}|{toc.Signature}|{toc.TotalMs}";
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(text));
        return "cd-" + Convert.ToHexString(hash)[..12].ToLowerInvariant();
    }

    public string DirFor(TocInfo toc, string label) => Path.Combine(_root, KeyFor(toc, label));

    public static string TrackPath(string dir, int number) => Path.Combine(dir, $"track{number:00}.wav");

    public bool IsReady(TocInfo toc, string label)
    {
        var dir = DirFor(toc, label);
        if (!File.Exists(Path.Combine(dir, "disc.json"))) return false;
        return toc.Tracks.All(t => File.Exists(TrackPath(dir, t.Number)));
    }

    public string? TryGetTrack(TocInfo toc, string label, int number)
    {
        var path = TrackPath(DirFor(toc, label), number);
        return File.Exists(path) ? path : null;
    }

    public string? TryGetLyrics(TocInfo toc, string label, int number)
    {
        var path = Path.Combine(DirFor(toc, label), "lyrics", $"{number:00}.lrc");
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch
        {
            return null;
        }
    }

    public string? TryGetCover(TocInfo toc, string label)
    {
        var dir = DirFor(toc, label);
        foreach (var name in new[] { "cover.jpg", "cover.jpeg", "cover.png", "folder.jpg", "folder.png" })
        {
            var path = Path.Combine(dir, name);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    /* ---------------- 数据光盘缓存 ---------------- */

    public string DataDirFor(string mediaId)
    {
        var safe = new string(mediaId.Where(char.IsLetterOrDigit).ToArray());
        return Path.Combine(_root, "data-" + safe);
    }

    public bool IsDataReady(string mediaId, IReadOnlyList<DiscFile> files)
    {
        try
        {
            var dir = DataDirFor(mediaId);
            if (!File.Exists(Path.Combine(dir, "disc.json"))) return false;
            return files.All(f => ResolveInside(dir, f.RelativePath) is { } full && File.Exists(full));
        }
        catch
        {
            return false;
        }
    }

    public string? TryGetDataFile(string mediaId, string relative)
    {
        try
        {
            var dir = DataDirFor(mediaId);
            var full = ResolveInside(dir, relative);
            return full != null && File.Exists(full) ? full : null;
        }
        catch
        {
            return null;
        }
    }

    public async Task BuildDataAsync(string letter, string mediaId, IReadOnlyList<DiscFile> files,
        CacheStatus status, CancellationToken ct)
    {
        var dir = DataDirFor(mediaId);
        var temp = dir + ".tmp";
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        Directory.CreateDirectory(temp);

        status.State = "building";
        status.TotalTracks = files.Count;
        status.CurrentTrack = 0;
        status.Progress = 0;
        status.Message = "正在预存…";
        Log.Info($"开始预存数据光盘：{letter}，{files.Count} 个文件，目标 {dir}");

        DriveSpeed.SetStandard(letter);

        try
        {
            var totalBytes = Math.Max(1L, files.Sum(f => f.Size));
            long doneBytes = 0;
            var buffer = new byte[1 << 20];

            for (var i = 0; i < files.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var file = files[i];
                status.CurrentTrack = i + 1;

                var source = DataDiscService.Resolve(letter + "\\", file.RelativePath)
                             ?? throw new IOException("找不到文件：" + file.RelativePath);
                var dest = ResolveInside(temp, file.RelativePath)
                           ?? throw new IOException("非法的文件路径：" + file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

                await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
                                 1 << 16, useAsync: true))
                await using (var output = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None,
                                 1 << 16, useAsync: true))
                {
                    int read;
                    while ((read = await input.ReadAsync(buffer, ct)) > 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        await output.WriteAsync(buffer.AsMemory(0, read), ct);
                        doneBytes += read;
                        status.Progress = Math.Clamp((double)doneBytes / totalBytes, 0, 1);
                    }
                }

                Log.Info($"预存文件完成：{file.RelativePath}，进度 {status.Progress:P0}");
            }

            var manifest = new
            {
                mediaId,
                createdAt = DateTimeOffset.Now,
                files = files.Select(f => new { f.RelativePath, f.Size, f.Name })
            };
            await File.WriteAllTextAsync(Path.Combine(temp, "disc.json"),
                JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }), ct);

            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.Move(temp, dir);

            status.State = "ready";
            status.Progress = 1;
            status.Message = "已预存到本地，光驱已停转";
            Log.Info($"数据光盘预存完成：{dir}");
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                try { Directory.Delete(temp, true); } catch { /* 忽略 */ }
            }
        }
    }

    public void ClearData(string mediaId)
    {
        try
        {
            var dir = DataDirFor(mediaId);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch
        {
            // 忽略
        }
    }

    private static string? ResolveInside(string root, string relative)
    {
        try
        {
            var safeRoot = Path.GetFullPath(root);
            var full = Path.GetFullPath(Path.Combine(safeRoot, relative));
            if (!full.StartsWith(safeRoot, StringComparison.OrdinalIgnoreCase)) return null;
            return full;
        }
        catch
        {
            return null;
        }
    }

    public async Task BuildAsync(string letter, TocInfo toc, string label, CacheStatus status,
        CancellationToken ct)
    {
        var dir = DirFor(toc, label);
        var temp = dir + ".tmp";
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        Directory.CreateDirectory(temp);
        Directory.CreateDirectory(Path.Combine(temp, "lyrics"));

        var gate = DriveMutex.Get(letter);
        var acquired = await gate.WaitAsync(TimeSpan.FromSeconds(20), ct);
        if (!acquired) throw new IOException("光驱正忙，请稍后再试");

        try
        {
            DriveSpeed.SetStandard(letter);
            status.TotalTracks = toc.Tracks.Count;
            status.State = "building";
            status.Progress = 0;
            status.Message = "正在预存…";
            Log.Info($"预存开始：{letter}，共 {toc.Tracks.Count} 首，目标 {dir}");

            using var device = CddaDevice.Open(letter);
            var buffer = new byte[ChunkSectors * CddaDevice.SectorBytes];
            var totalSectors = Math.Max(1, toc.Tracks.Sum(t => t.EndLba - t.StartLba));
            var done = 0L;

            foreach (var track in toc.Tracks)
            {
                ct.ThrowIfCancellationRequested();
                status.CurrentTrack = track.Number;

                var path = TrackPath(temp, track.Number);
                var dataBytes = (long)(track.EndLba - track.StartLba) * CddaDevice.SectorBytes;

                await using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None,
                                 1 << 16, useAsync: true))
                {
                    await stream.WriteAsync(WavHeader(dataBytes), ct);

                    var lba = track.StartLba;
                    var remaining = track.EndLba - track.StartLba;
                    while (remaining > 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        var chunk = Math.Min(remaining, ChunkSectors);
                        device.ReadSectorsWithRetry(lba, chunk, buffer, 0);
                        await stream.WriteAsync(buffer.AsMemory(0, chunk * CddaDevice.SectorBytes), ct);
                        lba += chunk;
                        remaining -= chunk;
                        done += chunk;
                        status.Progress = Math.Clamp((double)done / totalSectors, 0, 1);
                    }
                }

                Log.Info($"预存音轨 {track.Number} 完成：{track.EndLba - track.StartLba} 扇区，进度 {status.Progress:P0}");
            }

            var meta = new
            {
                label,
                signature = toc.Signature,
                totalMs = toc.TotalMs,
                tracks = toc.Tracks.Select(t => new { t.Number, t.StartLba, t.EndLba, t.DurationMs }),
                createdAt = DateTimeOffset.Now
            };
            await File.WriteAllTextAsync(Path.Combine(temp, "disc.json"),
                JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true }), ct);

            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.Move(temp, dir);

            status.State = "ready";
            status.Progress = 1;
            status.Message = "已预存到本地，光驱已停转";

            device.SpinDownQuietly();
        }
        finally
        {
            gate.Release();
            if (Directory.Exists(temp))
            {
                try { Directory.Delete(temp, true); } catch { /* 忽略 */ }
            }
        }
    }

    public long GetTotalSize()
    {
        try
        {
            return Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)
                .Sum(f => new FileInfo(f).Length);
        }
        catch
        {
            return 0;
        }
    }

    public void ClearAll()
    {
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(_root))
                Directory.Delete(dir, true);
        }
        catch
        {
            // 忽略
        }
    }

    public void ClearFor(TocInfo toc, string label)
    {
        try
        {
            var dir = DirFor(toc, label);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch
        {
            // 忽略
        }
    }

    public static byte[] WavHeader(long dataBytes)
    {
        var header = new byte[44];
        var dataSize = (uint)Math.Min(dataBytes, uint.MaxValue);
        Encoding.ASCII.GetBytes("RIFF").CopyTo(header, 0);
        BitConverter.GetBytes((uint)(36 + dataSize)).CopyTo(header, 4);
        Encoding.ASCII.GetBytes("WAVE").CopyTo(header, 8);
        Encoding.ASCII.GetBytes("fmt ").CopyTo(header, 12);
        BitConverter.GetBytes(16u).CopyTo(header, 16);
        BitConverter.GetBytes((ushort)1).CopyTo(header, 20);      // PCM
        BitConverter.GetBytes((ushort)2).CopyTo(header, 22);      // 声道
        BitConverter.GetBytes(44100u).CopyTo(header, 24);
        BitConverter.GetBytes(44100u * 4).CopyTo(header, 28);
        BitConverter.GetBytes((ushort)4).CopyTo(header, 32);
        BitConverter.GetBytes((ushort)16).CopyTo(header, 34);
        Encoding.ASCII.GetBytes("data").CopyTo(header, 36);
        BitConverter.GetBytes(dataSize).CopyTo(header, 40);
        return header;
    }
}
