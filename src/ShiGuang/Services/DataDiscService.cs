using System.IO;

namespace ShiGuang;

/// <summary>扫描数据光盘（CD/DVD 上的 MP3 / FLAC / WAV 等文件）。</summary>
public static class DataDiscService
{
    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".wav", ".m4a", ".aac", ".ogg", ".opus", ".oga"
    };

    public static bool HasDvdVideo(string root)
    {
        try
        {
            return Directory.Exists(Path.Combine(root, "VIDEO_TS"))
                   || Directory.Exists(Path.Combine(root, "BDMV"));
        }
        catch
        {
            return false;
        }
    }

    public static bool IsAudioFile(string path)
        => AudioExtensions.Contains(Path.GetExtension(path));

    public static List<DiscFile> Scan(string root, CancellationToken ct, int limit = 3000)
    {
        var results = new List<DiscFile>();
        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0 && results.Count < limit)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            string[] files;
            string[] dirs;
            try
            {
                files = Directory.GetFiles(dir);
                dirs = Directory.GetDirectories(dir);
            }
            catch
            {
                continue;
            }

            foreach (var file in files)
            {
                if (!IsAudioFile(file)) continue;
                try
                {
                    var info = new FileInfo(file);
                    if (info.Name.StartsWith('.')) continue;
                    results.Add(new DiscFile
                    {
                        Name = Path.GetFileNameWithoutExtension(file),
                        RelativePath = Path.GetRelativePath(root, file),
                        Size = info.Length,
                        Extension = info.Extension.TrimStart('.').ToLowerInvariant()
                    });
                }
                catch
                {
                    // 跳过读不到的条目
                }
                if (results.Count >= limit) break;
            }

            foreach (var sub in dirs)
            {
                var name = Path.GetFileName(sub);
                if (name.Equals("VIDEO_TS", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("AUDIO_TS", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("BDMV", StringComparison.OrdinalIgnoreCase))
                    continue;
                stack.Push(sub);
            }
        }

        results.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase));
        return results;
    }

    /// <summary>把相对路径安全地解析为光盘内的绝对路径，阻止路径穿越。</summary>
    public static string? Resolve(string root, string relative)
    {
        try
        {
            var safeRoot = Path.GetFullPath(root);
            var full = Path.GetFullPath(Path.Combine(safeRoot, relative));
            if (!full.StartsWith(safeRoot, StringComparison.OrdinalIgnoreCase)) return null;
            return File.Exists(full) ? full : null;
        }
        catch
        {
            return null;
        }
    }

    public static string? FindLyrics(string audioFile)
    {
        try
        {
            var exact = Path.ChangeExtension(audioFile, ".lrc");
            if (File.Exists(exact)) return File.ReadAllText(exact);

            var dir = Path.GetDirectoryName(audioFile);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;

            var target = NormalizeKey(Path.GetFileNameWithoutExtension(audioFile));
            if (target.Length == 0) return null;

            string? bestPath = null;
            var bestScore = 0;
            foreach (var candidate in Directory.EnumerateFiles(dir))
            {
                if (!string.Equals(Path.GetExtension(candidate), ".lrc", StringComparison.OrdinalIgnoreCase))
                    continue;

                var key = NormalizeKey(Path.GetFileNameWithoutExtension(candidate));
                if (key.Length == 0) continue;

                var score = NameScore(target, key);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPath = candidate;
                }
            }

            return bestScore >= 550 && bestPath != null ? File.ReadAllText(bestPath) : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 歌词文件名归一化：只保留文字与数字（去掉符号、空格），并忽略“歌词”“lyrics”等标记。
    /// </summary>
    private static string NormalizeKey(string name)
    {
        var builder = new System.Text.StringBuilder(name.Length);
        foreach (var ch in name)
        {
            if (char.IsLetterOrDigit(ch))
                builder.Append(char.ToLowerInvariant(ch));
        }

        var key = builder.ToString();
        foreach (var noise in new[] { "歌词", "歌詞", "lyrics", "lyric", "lrc" })
            key = key.Replace(noise, string.Empty, StringComparison.Ordinal);
        return key;
    }

    private static int NameScore(string target, string candidate)
    {
        if (target == candidate) return 1000;

        var shorter = target.Length <= candidate.Length ? target : candidate;
        var longer = target.Length <= candidate.Length ? candidate : target;
        if (shorter.Length >= 2 && longer.Contains(shorter, StringComparison.Ordinal))
            return 700 + (int)(300.0 * shorter.Length / longer.Length);

        var max = Math.Max(target.Length, candidate.Length);
        if (max == 0) return 0;
        var distance = Levenshtein(target, candidate);
        return (int)Math.Round(1000.0 * (max - distance) / max);
    }

    private static int Levenshtein(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;

        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) previous[j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }
}
