namespace ShiGuang;

public static class AppServices
{
    private static bool _initialized;

    public static SettingsService Settings { get; private set; } = null!;
    public static DiscCacheService Cache { get; private set; } = null!;
    public static OpticalDriveService Drives { get; private set; } = null!;
    public static HttpServer Server { get; private set; } = null!;

    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        Settings = new SettingsService();
        Cache = new DiscCacheService();
        Drives = new OpticalDriveService(Settings, Cache);
        var router = new ApiRouter(Settings, Drives);
        Server = HttpServer.Start(req => router.HandleAsync(req, CancellationToken.None));
        Drives.Start();

        Log.Info($"服务已启动：端口 {Server.Port}，日志 {Log.FilePath}，系统 {Environment.OSVersion.VersionString}");
    }

    public static void Shutdown()
    {
        try { Server?.Dispose(); } catch { /* 忽略 */ }
        try { Drives?.Dispose(); } catch { /* 忽略 */ }
    }
}
