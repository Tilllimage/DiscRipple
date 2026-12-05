using System.IO;
using Microsoft.Win32;

namespace ShiGuang;

/// <summary>把应用注册为 Windows“自动播放”处理程序（仅写入 HKCU，无需管理员权限）。</summary>
public static class AutoPlayService
{
    private const string HandlerName = "ShiGuangPlayDisc";
    private const string ProgId = "ShiGuang.Disc";

    private const string HandlersKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers\Handlers\" + HandlerName;

    private const string EventHandlersKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers\EventHandlers";

    private const string DefaultSelectionKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers\EventHandlersDefaultSelection";

    private static readonly string[] Events =
    {
        "PlayCDAudioOnArrival",
        "PlayEnhancedCDOnArrival",
        "PlayDVDAudioOnArrival",
        "PlayDVDMovieOnArrival",
        "PlayBluRayOnArrival",
        "HandleVideoCDOnArrival",
        "MixedContentOnArrival",
        "UnknownContentOnArrival"
    };

    public static string ExecutablePath
    {
        get
        {
            var path = Environment.ProcessPath;
            if (string.IsNullOrEmpty(path) || path.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
                path = Path.Combine(AppContext.BaseDirectory, "ShiGuang.exe");
            return path;
        }
    }

    public static bool IsRegistered()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(HandlersKey);
            if (key == null) return false;
            var progId = key.GetValue("InvokeProgID") as string;
            if (!string.Equals(progId, ProgId, StringComparison.OrdinalIgnoreCase)) return false;
            using var cmdKey = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{ProgId}\shell\play\command");
            var command = cmdKey?.GetValue(null) as string ?? "";
            if (!command.Contains(ExecutablePath, StringComparison.OrdinalIgnoreCase)) return false;

            // 新增事件（例如 DVD 音频）后，旧的注册也需要补全
            foreach (var evt in Events)
            {
                using var eventKey = Registry.CurrentUser.OpenSubKey($@"{EventHandlersKey}\{evt}");
                var value = eventKey?.GetValue(HandlerName) as string;
                if (!string.Equals(value, HandlerName, StringComparison.OrdinalIgnoreCase)) return false;
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>注册自动播放；同时把 CD/DVD 的默认动作设为用本应用打开。</summary>
    public static bool Register(out string message)
    {
        try
        {
            var exe = ExecutablePath;
            if (!File.Exists(exe))
            {
                message = "未找到程序本体，请在发布后的 exe 中启用自动播放。";
                return false;
            }

            using (var handler = Registry.CurrentUser.CreateSubKey(HandlersKey))
            {
                if (handler == null) throw new IOException("无法写入注册表");
                handler.SetValue(null, "使用碟漾播放");
                handler.SetValue("Action", "使用 碟漾 播放");
                handler.SetValue("DefaultIcon", $"\"{exe}\",0");
                handler.SetValue("InvokeProgID", ProgId);
                handler.SetValue("InvokeVerb", "play");
                handler.SetValue("Provider", "碟漾 DiscRipple");
            }

            using (var progIdKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
            {
                progIdKey?.SetValue(null, "碟漾光盘");
                progIdKey?.SetValue("FriendlyTypeName", "碟漾光盘");
            }

            using (var command = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}\shell\play\command"))
            {
                command?.SetValue(null, $"\"{exe}\" \"%L\"");
            }

            foreach (var evt in Events)
            {
                using var eventKey = Registry.CurrentUser.CreateSubKey($@"{EventHandlersKey}\{evt}");
                eventKey?.SetValue(HandlerName, HandlerName, RegistryValueKind.String);

                using var defaultKey = Registry.CurrentUser.CreateSubKey($@"{DefaultSelectionKey}\{evt}");
                defaultKey?.SetValue(HandlerName, HandlerName, RegistryValueKind.String);
            }

            // 确保系统自动播放开关打开
            using (var autoplay = Registry.CurrentUser.CreateSubKey(
                       @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers"))
            {
                autoplay?.SetValue("DisableAutoplay", 0, RegistryValueKind.DWord);
            }

            message = "已注册。插入 CD/DVD 时将自动唤起碟漾。";
            return true;
        }
        catch (Exception ex)
        {
            message = "注册失败：" + ex.Message;
            return false;
        }
    }

    public static void Unregister()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(HandlersKey, false);
            foreach (var evt in Events)
            {
                using var eventKey = Registry.CurrentUser.OpenSubKey($@"{EventHandlersKey}\{evt}", true);
                eventKey?.DeleteValue(HandlerName, false);
                using var defaultKey = Registry.CurrentUser.OpenSubKey($@"{DefaultSelectionKey}\{evt}", true);
                defaultKey?.DeleteValue(HandlerName, false);
            }
        }
        catch
        {
            // 忽略
        }
    }
}
