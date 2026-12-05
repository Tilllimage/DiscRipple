using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace ShiGuang;

public sealed class DriveEntry
{
    public string Letter { get; init; } = "";
    public bool IsReady { get; set; }
    public string VolumeLabel { get; set; } = "";
    public MediaKind Kind { get; set; } = MediaKind.Empty;
    public TocInfo? Toc { get; set; }
    public List<DiscFile> Files { get; set; } = new();
    public string MediaId { get; set; } = "";
    public CacheStatus Cache { get; set; } = new();
    public string? Error { get; set; }
    public int Palette { get; set; }
}

/// <summary>轮询检测光盘插入/弹出，并在插入后解析音轨（CD-TEXT 目录）或数据文件。</summary>
public sealed class OpticalDriveService : IDisposable
{
    private const uint IOCTL_STORAGE_CHECK_VERIFY = 0x002D4800;

    private readonly SettingsService _settings;
    private readonly DiscCacheService _cache;
    private readonly ConcurrentDictionary<string, DriveEntry> _entries = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _buildJobs = new();
    private readonly object _gate = new();
    private readonly HashSet<string> _inspecting = new();
    private readonly CancellationTokenSource _cts = new();

    public string? ActiveDrive { get; private set; }
    public event Action<string>? DiscInserted;

    public OpticalDriveService(SettingsService settings, DiscCacheService cache)
    {
        _settings = settings;
        _cache = cache;
        ActiveDrive = settings.Current.ActiveDrive;
    }

    public void Start() => _ = Task.Run(PollLoopAsync);

    public void Dispose() => _cts.Cancel();

    private async Task PollLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                Poll();
            }
            catch
            {
                // 轮询异常不影响后续
            }

            try
            {
                await Task.Delay(1400, _cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Poll()
    {
        List<string> letters;
        try
        {
            letters = DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.CDRom)
                .Select(d => d.Name[..2].ToUpperInvariant())
                .Distinct()
                .ToList();
        }
        catch
        {
            return;
        }

        foreach (var key in _entries.Keys)
        {
            if (!letters.Contains(key))
                RemoveEntry(key);
        }

        foreach (var letter in letters)
        {
            var present = ProbePresent(letter);
            var hasEntry = _entries.TryGetValue(letter, out var entry);
            if (present)
            {
                if (!hasEntry)
                    _entries[letter] = new DriveEntry { Letter = letter };

                if (!hasEntry || !entry!.IsReady)
                    BeginInspect(letter);
            }
            else if (hasEntry && entry!.IsReady)
            {
                ClearMedia(letter);
            }
        }
    }

    private static bool ProbePresent(string letter)
    {
        try
        {
            var info = new DriveInfo(letter + "\\");
            if (info.IsReady) return true;
        }
        catch
        {
            // 继续用设备句柄探测
        }

        try
        {
            using var handle = NativeMethods.OpenDevice(letter);
            if (NativeMethods.Ioctl(handle, IOCTL_STORAGE_CHECK_VERIFY,
                    IntPtr.Zero, 0, IntPtr.Zero, 0, out _))
                return true;

            // ERROR_NOT_READY(21) / ERROR_DEVICE_NOT_CONNECTED(1167)：无介质
            var error = Marshal.GetLastWin32Error();
            return error != 21 && error != 1167 && error != 2;
        }
        catch
        {
            return false;
        }
    }

    private void BeginInspect(string letter)
    {
        lock (_gate)
        {
            if (!_inspecting.Add(letter)) return;
        }

        Task.Run(() =>
        {
            try
            {
                Inspect(letter);
            }
            catch (Exception ex)
            {
                lock (_gate)
                {
                    var entry = _entries.GetOrAdd(letter, l => new DriveEntry { Letter = l });
                    entry.IsReady = true;
                    entry.Kind = MediaKind.Unknown;
                    entry.Error = ex.Message;
                }
            }
            finally
            {
                lock (_gate)
                {
                    _inspecting.Remove(letter);
                }
            }
        });
    }

    private void Inspect(string letter)
    {
        TocInfo? toc = null;
        var tocError = "";
        try
        {
            using var device = CddaDevice.Open(letter);
            toc = device.ReadToc();
        }
        catch (Exception ex)
        {
            tocError = ex.Message;
        }

        var label = "";
        try
        {
            var info = new DriveInfo(letter + "\\");
            if (info.IsReady) label = info.VolumeLabel ?? "";
        }
        catch
        {
            // 音频 CD 无卷标
        }

        var root = letter + "\\";
        var dvdVideo = DataDiscService.HasDvdVideo(root);
        var files = new List<DiscFile>();
        // 单轨 TOC 可能来自 DVD/数据盘，需要结合实际文件系统判断
        if (toc is not { Tracks.Count: > 1 } && Directory.Exists(root))
        {
            try
            {
                files = DataDiscService.Scan(root, _cts.Token);
            }
            catch
            {
                // 扫描失败按未知介质处理
            }
        }

        MediaKind kind;
        var looksLikeData = dvdVideo || files.Count > 0;
        var isAudioCd = toc is { Tracks.Count: > 0 }
                        && !(toc.Tracks.Count == 1 && looksLikeData);
        if (isAudioCd) kind = MediaKind.AudioCd;
        else if (dvdVideo) kind = MediaKind.DvdVideo;
        else if (files.Count > 0) kind = MediaKind.Data;
        else kind = MediaKind.Unknown;

        Log.Info($"扫描光驱 {letter}：类型={KindToString(kind)}，卷标=\"{label}\"，" +
                 $"音轨={(toc?.Tracks.Count ?? 0)}，音频文件={files.Count}，DVD视频={dvdVideo}" +
                 (string.IsNullOrEmpty(tocError) ? "" : $"，TOC 信息：{tocError}"));

        var mediaId = kind switch
        {
            MediaKind.AudioCd => "cd:" + DiscCacheService.KeyFor(toc!, label),
            MediaKind.Data => "data:" + ShortHash(label + "|" + files.Count + "|" + files.Sum(f => f.Size)),
            _ => "media:" + letter
        };

        var palette = PaletteFor(mediaId + label);
        var cacheStatus = new CacheStatus();
        if (kind == MediaKind.AudioCd && toc != null && _cache.IsReady(toc, label))
        {
            cacheStatus.State = "ready";
            cacheStatus.Progress = 1;
            cacheStatus.Message = "已预存到本地，光驱已停转";
            cacheStatus.TotalTracks = toc.Tracks.Count;
        }
        else if (kind == MediaKind.Data && files.Count > 0 && _cache.IsDataReady(mediaId, files))
        {
            cacheStatus.State = "ready";
            cacheStatus.Progress = 1;
            cacheStatus.Message = "已预存到本地，光驱已停转";
            cacheStatus.TotalTracks = files.Count;
        }

        lock (_gate)
        {
            var entry = _entries.GetOrAdd(letter, l => new DriveEntry { Letter = l });
            entry.IsReady = true;
            entry.VolumeLabel = label;
            entry.Kind = kind;
            entry.Toc = kind == MediaKind.AudioCd ? toc : null;
            entry.Files = files;
            entry.MediaId = mediaId;
            entry.Cache = cacheStatus;
            entry.Palette = palette;
            entry.Error = kind == MediaKind.Unknown
                ? (string.IsNullOrEmpty(tocError) ? "无法识别该光盘" : tocError)
                : null;

            ActiveDrive = letter;
        }

        _settings.Update(s => s.ActiveDrive = letter);

        var canPrecache = kind == MediaKind.AudioCd || (kind == MediaKind.Data && files.Count > 0);
        var wantPrecache = _settings.Current.SpeedMode == SpeedMode.Preload || _settings.Current.AutoPrecache;
        if (canPrecache && wantPrecache && cacheStatus.State != "ready")
            StartCacheBuild(letter);

        DiscInserted?.Invoke(letter);
    }

    private void ClearMedia(string letter)
    {
        Log.Info($"光驱 {letter} 介质已移除");
        if (_buildJobs.TryRemove(letter, out var job))
        {
            job.Cancel();
            job.Dispose();
        }

        lock (_gate)
        {
            if (_entries.TryGetValue(letter, out var entry))
            {
                entry.IsReady = false;
                entry.Kind = MediaKind.Empty;
                entry.Toc = null;
                entry.Files = new List<DiscFile>();
                entry.MediaId = "";
                entry.VolumeLabel = "";
                entry.Error = null;
                entry.Cache = new CacheStatus();
            }
        }
    }

    private void RemoveEntry(string letter)
    {
        ClearMedia(letter);
        _entries.TryRemove(letter, out _);
    }

    public void SetActive(string? letter)
    {
        if (string.IsNullOrWhiteSpace(letter)) return;
        var normalized = DriveMutex.Normalize(letter);
        ActiveDrive = normalized;
        _settings.Update(s => s.ActiveDrive = normalized);
    }

    public DriveEntry? Get(string letter)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(DriveMutex.Normalize(letter), out var entry) ? entry : null;
        }
    }

    public List<DriveStateDto> Snapshot()
    {
        lock (_gate)
        {
            return _entries.Values
                .OrderBy(e => e.Letter)
                .Select(ToDto)
                .ToList();
        }
    }

    public DiscInfoDto GetDiscInfo(string letter)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(DriveMutex.Normalize(letter), out var entry))
                return new DiscInfoDto { Letter = letter };

            return new DiscInfoDto
            {
                Letter = entry.Letter,
                MediaKind = KindToString(entry.Kind),
                MediaId = entry.MediaId,
                VolumeLabel = entry.VolumeLabel,
                Toc = ToTocDto(entry.Toc),
                Files = entry.Files.ToList(),
                Error = entry.Error
            };
        }
    }

    public string? GetTrackCachePath(string letter, int number)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(DriveMutex.Normalize(letter), out var entry)) return null;
            if (entry.Toc == null) return null;
            return _cache.TryGetTrack(entry.Toc, entry.VolumeLabel, number);
        }
    }

    public string? GetCachedFilePath(string letter, string relativePath)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(DriveMutex.Normalize(letter), out var entry)) return null;
            if (entry.Kind is not (MediaKind.Data or MediaKind.DvdVideo)) return null;
            return _cache.TryGetDataFile(entry.MediaId, relativePath);
        }
    }

    public string? GetCoverPath(string letter, int? trackNumber, string? relativePath)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(DriveMutex.Normalize(letter), out var entry)) return null;

            if (entry.Toc != null)
            {
                var cover = _cache.TryGetCover(entry.Toc, entry.VolumeLabel);
                if (cover != null) return cover;
                var rootCover = CoverArt.FindFolderCover(entry.Letter + "\\");
                if (rootCover != null) return rootCover;
            }

            if (!string.IsNullOrEmpty(relativePath))
                return CoverArt.GetDataCover(entry.Letter, relativePath);

            return null;
        }
    }

    public string? GetLyrics(string letter, int? trackNumber, string? relativePath)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(DriveMutex.Normalize(letter), out var entry)) return null;

            if (trackNumber is > 0 && entry.Toc != null)
                return _cache.TryGetLyrics(entry.Toc, entry.VolumeLabel, trackNumber.Value);

            if (!string.IsNullOrEmpty(relativePath))
            {
                var full = DataDiscService.Resolve(entry.Letter + "\\", relativePath);
                if (full != null) return DataDiscService.FindLyrics(full);
            }

            return null;
        }
    }

    public (bool Ok, string Message) SetSpeedMode(string letter, SpeedMode mode)
    {
        _settings.Update(s => s.SpeedMode = mode);

        lock (_gate)
        {
            if (!_entries.TryGetValue(DriveMutex.Normalize(letter), out var entry))
                return (true, "已保存，插入光盘后生效");

            if (mode == SpeedMode.Preload)
            {
                if (!entry.IsReady)
                    return (true, "已保存，插入光盘后会开始预存");

                var cacheable = entry.Kind == MediaKind.AudioCd
                                || (entry.Kind == MediaKind.Data && entry.Files.Count > 0);
                if (!cacheable)
                    return (true, "该光盘没有可预存的音频内容");

                if (entry.Cache.State == "ready")
                    return (true, "该光盘已预存到本地");

                if (_buildJobs.ContainsKey(entry.Letter))
                    return (true, "正在预存中…");

                StartCacheBuild(entry.Letter);
                return (true, "正在将整张光盘预存到本地…");
            }

            if (mode == SpeedMode.Low)
            {
                if (entry.Cache.State == "ready")
                    return (true, "该光盘已预存，光驱无需工作");

                var kbps = DriveSpeed.SetLowest(entry.Letter);
                return kbps == 0
                    ? (true, "该光驱不支持调速（可能是虚拟光驱），已保持默认速度")
                    : (true, $"已切换为低速（{DriveSpeed.Describe(kbps)}）");
            }

            DriveSpeed.SetStandard(entry.Letter);
            return (true, "已切换为标准速度");
        }
    }

    public void StartCacheBuild(string letter)
    {
        letter = DriveMutex.Normalize(letter);
        DriveEntry? entry;
        var isAudio = false;

        lock (_gate)
        {
            if (!_entries.TryGetValue(letter, out entry) || !entry.IsReady) return;

            isAudio = entry.Kind == MediaKind.AudioCd && entry.Toc is { Tracks.Count: > 0 };
            if (isAudio)
            {
                if (_cache.IsReady(entry.Toc!, entry.VolumeLabel))
                {
                    entry.Cache.State = "ready";
                    entry.Cache.Progress = 1;
                    entry.Cache.Message = "已预存到本地，光驱已停转";
                    entry.Cache.TotalTracks = entry.Toc!.Tracks.Count;
                    return;
                }
            }
            else
            {
                if (entry.Files.Count == 0) return;
                if (_cache.IsDataReady(entry.MediaId, entry.Files))
                {
                    entry.Cache.State = "ready";
                    entry.Cache.Progress = 1;
                    entry.Cache.Message = "已预存到本地，光驱已停转";
                    entry.Cache.TotalTracks = entry.Files.Count;
                    return;
                }
            }
        }

        if (_buildJobs.ContainsKey(letter)) return;

        var cts = new CancellationTokenSource();
        if (!_buildJobs.TryAdd(letter, cts))
        {
            cts.Dispose();
            return;
        }

        lock (_gate)
        {
            entry.Cache.State = "building";
            entry.Cache.Progress = 0;
            entry.Cache.CurrentTrack = 0;
            entry.Cache.Message = "正在预存…";
            entry.Cache.TotalTracks = isAudio ? entry.Toc!.Tracks.Count : entry.Files.Count;
        }

        var status = entry.Cache;
        var toc = entry.Toc;
        var files = entry.Files.ToList();
        var label = entry.VolumeLabel;
        var mediaId = entry.MediaId;
        Log.Info($"开始预存：光驱 {letter}，类型={(isAudio ? "音频 CD" : "数据光盘")}，" +
                 $"{(isAudio ? toc!.Tracks.Count + " 首音轨" : files.Count + " 个文件")}");

        _ = Task.Run(async () =>
        {
            try
            {
                if (isAudio)
                    await _cache.BuildAsync(letter, toc!, label, status, cts.Token);
                else
                    await _cache.BuildDataAsync(letter, mediaId, files, status, cts.Token);

                Log.Info($"预存完成：光驱 {letter}");
            }
            catch (OperationCanceledException)
            {
                status.State = "none";
                status.Progress = 0;
                status.Message = "已取消预存";
                Log.Warn($"预存已取消：光驱 {letter}");
            }
            catch (Exception ex)
            {
                status.State = "error";
                status.Message = "预存失败：" + ex.Message;
                Log.Error($"预存失败：光驱 {letter}", ex);
            }
            finally
            {
                _buildJobs.TryRemove(letter, out _);
                cts.Dispose();
            }
        });
    }

    public void ClearCache(string letter)
    {
        letter = DriveMutex.Normalize(letter);
        if (_buildJobs.TryRemove(letter, out var job))
        {
            job.Cancel();
            job.Dispose();
        }

        lock (_gate)
        {
            if (_entries.TryGetValue(letter, out var entry))
            {
                if (entry.Toc != null)
                    _cache.ClearFor(entry.Toc, entry.VolumeLabel);
                if (!string.IsNullOrEmpty(entry.MediaId))
                    _cache.ClearData(entry.MediaId);
                entry.Cache = new CacheStatus();
            }
        }
    }

    public long GetCacheSize() => _cache.GetTotalSize();

    public void ClearAllCache()
    {
        foreach (var key in _buildJobs.Keys)
        {
            if (_buildJobs.TryRemove(key, out var job))
            {
                job.Cancel();
                job.Dispose();
            }
        }

        _cache.ClearAll();
        lock (_gate)
        {
            foreach (var entry in _entries.Values)
                entry.Cache = new CacheStatus();
        }
    }

    private static DriveStateDto ToDto(DriveEntry entry) => new()
    {
        Letter = entry.Letter,
        Name = $"{(char.IsLetter(entry.Letter[0]) ? entry.Letter[0] : '?')} 盘驱动器",
        IsReady = entry.IsReady,
        VolumeLabel = entry.VolumeLabel,
        MediaKind = KindToString(entry.Kind),
        MediaId = entry.MediaId,
        Toc = ToTocDto(entry.Toc),
        Cache = new CacheStatus
        {
            State = entry.Cache.State,
            Progress = entry.Cache.Progress,
            CurrentTrack = entry.Cache.CurrentTrack,
            TotalTracks = entry.Cache.TotalTracks,
            Message = entry.Cache.Message
        },
        Error = entry.Error,
        AudioFileCount = entry.Files.Count,
        Palette = entry.Palette
    };

    private static TocDto? ToTocDto(TocInfo? toc)
    {
        if (toc == null) return null;
        var dto = new TocDto { TotalMs = toc.TotalMs };
        foreach (var track in toc.Tracks)
        {
            dto.Tracks.Add(new TrackDto
            {
                Number = track.Number,
                StartMs = (int)Math.Round((track.StartLba - toc.Tracks[0].StartLba) / 75.0 * 1000),
                DurationMs = track.DurationMs
            });
        }
        return dto;
    }

    public static string KindToString(MediaKind kind) => kind switch
    {
        MediaKind.AudioCd => "audio-cd",
        MediaKind.Data => "data",
        MediaKind.DvdVideo => "dvd-video",
        MediaKind.Unknown => "unknown",
        _ => "empty"
    };

    private static string ShortHash(string text)
        => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(text)))[..10].ToLowerInvariant();

    private static int PaletteFor(string text)
    {
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(text));
        return hash[0] % 5;
    }
}
