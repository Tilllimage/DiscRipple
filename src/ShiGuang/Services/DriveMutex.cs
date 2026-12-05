using System.Collections.Concurrent;

namespace ShiGuang;

/// <summary>同一光驱上的读取操作串行化，避免磁头来回寻道。</summary>
public static class DriveMutex
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

    public static SemaphoreSlim Get(string letter)
        => Locks.GetOrAdd(Normalize(letter), _ => new SemaphoreSlim(1, 1));

    public static string Normalize(string letter)
        => letter.TrimEnd('\\', '/').ToUpperInvariant();
}
