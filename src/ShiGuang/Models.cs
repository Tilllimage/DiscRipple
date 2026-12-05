namespace ShiGuang;

public enum MediaKind
{
    Empty,
    AudioCd,
    Data,
    DvdVideo,
    Unknown
}

public enum SpeedMode
{
    Standard,
    Low,
    Preload
}

public sealed class TrackInfo
{
    public int Number { get; init; }
    public int StartLba { get; init; }
    public int EndLba { get; init; }
    public double DurationSeconds => Math.Max(0, (EndLba - StartLba) / 75.0);
    public int DurationMs => (int)Math.Round(DurationSeconds * 1000);
}

public sealed class TocInfo
{
    public List<TrackInfo> Tracks { get; } = new();
    public int LeadOutLba { get; set; }
    public string Signature { get; set; } = "";

    public double TotalSeconds => Tracks.Sum(t => t.DurationSeconds);
    public int TotalMs => Tracks.Sum(t => t.DurationMs);
}

public sealed class DiscFile
{
    public string Name { get; init; } = "";
    public string RelativePath { get; init; } = "";
    public long Size { get; init; }
    public string Extension { get; init; } = "";
    public long DurationHintMs { get; init; }
}

public sealed class CacheStatus
{
    public string State { get; set; } = "none"; // none | building | ready | error
    public double Progress { get; set; }
    public int CurrentTrack { get; set; }
    public int TotalTracks { get; set; }
    public string? Message { get; set; }
}

public sealed class TrackDto
{
    public int Number { get; set; }
    public int StartMs { get; set; }
    public int DurationMs { get; set; }
}

public sealed class TocDto
{
    public List<TrackDto> Tracks { get; set; } = new();
    public int TotalMs { get; set; }
}

public sealed class DriveStateDto
{
    public string Letter { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsReady { get; set; }
    public string VolumeLabel { get; set; } = "";
    public string MediaKind { get; set; } = "empty";
    public string MediaId { get; set; } = "";
    public TocDto? Toc { get; set; }
    public CacheStatus Cache { get; set; } = new();
    public string? Error { get; set; }
    public int AudioFileCount { get; set; }
    public int Palette { get; set; }
}

public sealed class DiscInfoDto
{
    public string Letter { get; set; } = "";
    public string MediaKind { get; set; } = "empty";
    public string MediaId { get; set; } = "";
    public string VolumeLabel { get; set; } = "";
    public TocDto? Toc { get; set; }
    public List<DiscFile> Files { get; set; } = new();
    public string? Error { get; set; }
}
