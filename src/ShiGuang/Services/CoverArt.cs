using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ShiGuang;

/// <summary>从音频文件内嵌标签或所在目录读取封面（MP3 ID3v2 / FLAC PICTURE / cover.jpg）。</summary>
public static class CoverArt
{
    private static readonly string CacheDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShiGuang", "covers");

    private static readonly string[] FolderNames =
    {
        "cover.jpg", "cover.jpeg", "cover.png", "folder.jpg", "folder.jpeg",
        "folder.png", "front.jpg", "front.png", "album.jpg", "album.png"
    };

    public static string? GetDataCover(string letter, string relativePath)
    {
        try
        {
            var root = letter + "\\";
            var full = DataDiscService.Resolve(root, relativePath);
            if (full == null) return null;

            var embedded = ExtractEmbedded(full);
            if (embedded != null) return embedded;

            var dir = Path.GetDirectoryName(full);
            if (dir != null)
            {
                var local = FindFolderCover(dir);
                if (local != null) return local;
            }

            return FindFolderCover(root);
        }
        catch (Exception ex)
        {
            Log.Warn($"读取封面失败：{ex.Message}");
            return null;
        }
    }

    public static string? FindFolderCover(string directory)
    {
        try
        {
            foreach (var name in FolderNames)
            {
                var path = Path.Combine(directory, name);
                if (File.Exists(path)) return path;
            }
        }
        catch
        {
            // 忽略
        }
        return null;
    }

    private static string? ExtractEmbedded(string file)
    {
        try
        {
            var info = new FileInfo(file);
            var key = ShortHash($"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}");
            Directory.CreateDirectory(CacheDir);
            foreach (var ext in new[] { "jpg", "png" })
            {
                var cached = Path.Combine(CacheDir, key + "." + ext);
                if (File.Exists(cached)) return cached;
            }

            byte[]? image = null;
            var header = new byte[10];
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (stream.Read(header, 0, 10) < 4) return null;
                if (header[0] == 'I' && header[1] == 'D' && header[2] == '3')
                {
                    image = ExtractFromId3(stream, header);
                }
                else if (header[0] == 'f' && header[1] == 'L' && header[2] == 'a' && header[3] == 'C')
                {
                    stream.Position = 4;
                    image = ExtractFromFlac(stream);
                }
            }

            if (image == null || image.Length < 100) return null;

            var extension = IsPng(image) ? "png" : "jpg";
            var target = Path.Combine(CacheDir, key + "." + extension);
            File.WriteAllBytes(target, image);
            Log.Info($"已提取内嵌封面：{file}（{target}，{image.Length} 字节）");
            return target;
        }
        catch (Exception ex)
        {
            Log.Warn($"解析封面失败：{file}：{ex.Message}");
            return null;
        }
    }

    private static byte[]? ExtractFromId3(Stream stream, byte[] header)
    {
        var major = header[3];
        var tagSize = SyncSafe(header, 6, 4);
        if (tagSize <= 0 || tagSize > 32 * 1024 * 1024) return null;

        var tag = new byte[tagSize];
        var read = 0;
        while (read < tagSize)
        {
            var n = stream.Read(tag, read, tagSize - read);
            if (n <= 0) break;
            read += n;
        }
        if (read < 16) return null;

        var position = 0;
        while (position + (major == 2 ? 6 : 10) <= read)
        {
            int frameSize;
            string id;
            int headerSize;

            if (major == 2)
            {
                id = Encoding.ASCII.GetString(tag, position, 3);
                frameSize = (tag[position + 3] << 16) | (tag[position + 4] << 8) | tag[position + 5];
                headerSize = 6;
            }
            else
            {
                id = Encoding.ASCII.GetString(tag, position, 4);
                frameSize = major == 4
                    ? SyncSafe(tag, position + 4, 4)
                    : (tag[position + 4] << 24) | (tag[position + 5] << 16) | (tag[position + 6] << 8) | tag[position + 7];
                headerSize = 10;
            }

            if (frameSize <= 0) break;
            var bodyStart = position + headerSize;
            if (bodyStart + frameSize > read) break;

            if (id is "APIC" or "PIC")
            {
                var image = FindImage(tag, bodyStart, frameSize);
                if (image != null) return image;
            }

            position = bodyStart + frameSize;
        }
        return null;
    }

    private static byte[]? ExtractFromFlac(Stream stream)
    {
        var header = new byte[4];
        while (true)
        {
            if (stream.Read(header, 0, 4) < 4) return null;
            var isLast = (header[0] & 0x80) != 0;
            var type = header[0] & 0x7F;
            var length = (header[1] << 16) | (header[2] << 8) | header[3];
            if (length <= 0 || length > 32 * 1024 * 1024) return null;

            if (type == 6)
            {
                var block = new byte[length];
                var read = 0;
                while (read < length)
                {
                    var n = stream.Read(block, read, length - read);
                    if (n <= 0) break;
                    read += n;
                }
                if (read < length) return null;

                var p = 4; // picture type
                var mimeLength = BigEndian(block, p, 4);
                p += 4 + mimeLength;
                var descLength = BigEndian(block, p, 4);
                p += 4 + descLength;
                p += 16; // width/height/depth/colors
                var dataLength = BigEndian(block, p, 4);
                p += 4;
                if (dataLength <= 0 || p + dataLength > block.Length) return null;
                var image = new byte[dataLength];
                Array.Copy(block, p, image, 0, dataLength);
                return image;
            }

            stream.Seek(length, SeekOrigin.Current);
            if (isLast) return null;
        }
    }

    private static byte[]? FindImage(byte[] data, int start, int length)
    {
        var end = Math.Min(data.Length, start + length);
        for (var i = start; i + 3 < end; i++)
        {
            if (data[i] == 0xFF && data[i + 1] == 0xD8 && data[i + 2] == 0xFF)
            {
                var image = new byte[end - i];
                Array.Copy(data, i, image, 0, image.Length);
                return image;
            }
            if (data[i] == 0x89 && data[i + 1] == 0x50 && data[i + 2] == 0x4E && data[i + 3] == 0x47)
            {
                var image = new byte[end - i];
                Array.Copy(data, i, image, 0, image.Length);
                return image;
            }
        }
        return null;
    }

    private static bool IsPng(byte[] data)
        => data.Length > 4 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47;

    private static int SyncSafe(byte[] data, int offset, int length)
    {
        var value = 0;
        for (var i = 0; i < length && offset + i < data.Length; i++)
            value = (value << 7) | (data[offset + i] & 0x7F);
        return value;
    }

    private static int BigEndian(byte[] data, int offset, int length)
    {
        var value = 0;
        for (var i = 0; i < length && offset + i < data.Length; i++)
            value = (value << 8) | data[offset + i];
        return value;
    }

    private static string ShortHash(string text)
        => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();
}
