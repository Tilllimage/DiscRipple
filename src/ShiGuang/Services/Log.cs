using System.IO;

namespace ShiGuang;

/// <summary>轻量诊断日志：写入 %LOCALAPPDATA%\ShiGuang\logs\app.log。</summary>
public static class Log
{
    private static readonly object Sync = new();

    public static string Dir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShiGuang", "logs");

    public static string FilePath { get; } = Path.Combine(Dir, "app.log");

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null)
        => Write("ERROR", ex == null ? message : message + Environment.NewLine + ex);

    private static void Write(string level, string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Dir);
                var file = new FileInfo(FilePath);
                if (file.Exists && file.Length > 3 * 1024 * 1024)
                {
                    var backup = Path.Combine(Dir, "app.log.1");
                    if (File.Exists(backup)) File.Delete(backup);
                    File.Move(FilePath, backup);
                }
                File.AppendAllText(FilePath,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // 日志写入失败时不影响主流程
        }
    }
}
