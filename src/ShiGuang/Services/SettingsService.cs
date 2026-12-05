using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShiGuang;

public sealed class AppSettings
{
    public SpeedMode SpeedMode { get; set; } = SpeedMode.Standard;
    public bool PerformanceMode { get; set; }
    public double Volume { get; set; } = 0.85;
    public string? ActiveDrive { get; set; }
    public bool AutoPlayEnabled { get; set; } = true;

    // 外观自定义
    public string Theme { get; set; } = "dark";        // dark | light
    public int Palette { get; set; } = -1;            // -1 跟随光盘，0-4 固定配色
    public bool CustomAccent { get; set; }
    public string AccentA { get; set; } = "#f4b39c";
    public string AccentB { get; set; } = "#b9a6ea";
    public double AccentStrength { get; set; } = 1.0; // 0.2 - 1.2，渐变浓度
    public string CoverMode { get; set; } = "auto";   // auto | cover | vinyl
    public double LyricsScale { get; set; } = 1.0;
    public bool BackgroundMotion { get; set; } = true;
    public bool VisualizerEnabled { get; set; } = true;

    // 播放
    public bool AutoPrecache { get; set; }
    public string LoopMode { get; set; } = "list";    // off | list | one

    // 界面语言：zh | en
    public string Language { get; set; } = "zh";

    // 首次启动的向导是否已完成
    public bool OobeCompleted { get; set; }

    // 实验性功能
    public bool RichMotion { get; set; }          // 更好的动画效果
    public bool SeekLyricsPreview { get; set; }   // 进度条拖动时歌词实时预览
}

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _path;
    private readonly object _sync = new();

    public AppSettings Current { get; private set; } = new();

    public SettingsService()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShiGuang");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "settings.json");
        try
        {
            if (File.Exists(_path))
            {
                var json = File.ReadAllText(_path);
                Current = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                // 旧版本配置里没有向导字段，视为老用户已完成，不再打扰
                if (!HasProperty(json, "oobeCompleted")) Current.OobeCompleted = true;
            }
        }
        catch
        {
            Current = new AppSettings();
        }
    }

    private static bool HasProperty(string json, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                   && doc.RootElement.EnumerateObject()
                       .Any(prop => string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    public void Save()
    {
        lock (_sync)
        {
            try
            {
                File.WriteAllText(_path, JsonSerializer.Serialize(Current, JsonOptions));
            }
            catch
            {
                // 设置写入失败不影响播放
            }
        }
    }

    public void Update(Action<AppSettings> mutate)
    {
        lock (_sync)
        {
            mutate(Current);
            Save();
        }
    }
}
