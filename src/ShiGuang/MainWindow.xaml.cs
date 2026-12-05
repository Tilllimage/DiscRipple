using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace ShiGuang;

public partial class MainWindow : Window
{
    private string? _startDrive;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            ApplyWindowStyle();
            if (PresentationSource.FromVisual(this) is HwndSource source)
                source.AddHook(WndProc);
        };
    }

    /// <summary>
    /// 拦截系统对标题栏双击的最大化处理，交给网页层统一控制，
    /// 避免系统与 JS 同时切换导致“最大化后立刻还原”。
    /// </summary>
    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_NCLBUTTONDBLCLK = 0x00A3;
        if (msg == WM_NCLBUTTONDBLCLK) handled = true;
        return IntPtr.Zero;
    }

    public void ShowAndActivate()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public async void InitializeWebView(string? initialDrive)
    {
        _startDrive = initialDrive;
        var userData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ShiGuang", "WebView2");
        Directory.CreateDirectory(userData);

        var env = await CoreWebView2Environment.CreateAsync(null, userData, new CoreWebView2EnvironmentOptions
        {
            AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required --disable-features=CalculateNativeWinOcclusion",
            Language = "zh-CN"
        });
        await Web.EnsureCoreWebView2Async(env);

        var core = Web.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsSwipeNavigationEnabled = false;

        core.WebMessageReceived += OnWebMessage;
        core.ProcessFailed += (_, _) => { /* 交给 WebView2 自动恢复 */ };

        AppServices.Drives.DiscInserted += OnDiscInserted;

        var url = $"http://127.0.0.1:{AppServices.Server.Port}/";
        if (!string.IsNullOrEmpty(initialDrive))
            url += $"?drive={Uri.EscapeDataString(initialDrive!)}";
        core.Navigate(url);
    }

    private void OnDiscInserted(string drive)
    {
        Dispatcher.Invoke(() =>
        {
            ShowAndActivate();
            var json = JsonSerializer.Serialize(new { type = "disc-inserted", drive });
            Web.CoreWebView2?.PostWebMessageAsJson(json);
        });
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeEl) || typeEl.GetString() != "win") return;
            var action = root.GetProperty("action").GetString();
            switch (action)
            {
                case "minimize":
                    WindowState = WindowState.Minimized;
                    break;
                case "maximize":
                    WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                    break;
                case "close":
                    Close();
                    break;
                case "fullscreen":
                    SetFullscreen(root.TryGetProperty("value", out var fullEl) && fullEl.ValueKind == JsonValueKind.True);
                    break;
                case "drag":
                    NativeMethods.StartWindowDrag(new WindowInteropHelper(this).Handle);
                    break;
            }
        }
        catch
        {
            // 忽略异常消息
        }
    }

    private void ApplyWindowStyle()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        NativeMethods.ApplyDarkWindow(hwnd);
    }

    private bool _isFullscreen;
    private Rect _restoreBounds;
    private WindowState _restoreState;
    private bool _restoreTopmost;

    private void SetFullscreen(bool on)
    {
        if (on == _isFullscreen) return;
        var hwnd = new WindowInteropHelper(this).Handle;

        if (on)
        {
            _restoreBounds = new Rect(Left, Top, Width, Height);
            _restoreState = WindowState;
            _restoreTopmost = Topmost;

            WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.NoResize;

            var bounds = NativeMethods.GetMonitorBounds(hwnd);
            var source = PresentationSource.FromVisual(this);
            var matrix = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var topLeft = matrix.Transform(new Point(bounds.X, bounds.Y));
            var bottomRight = matrix.Transform(new Point(bounds.X + bounds.Width, bounds.Y + bounds.Height));

            Left = topLeft.X;
            Top = topLeft.Y;
            Width = Math.Max(320, bottomRight.X - topLeft.X);
            Height = Math.Max(240, bottomRight.Y - topLeft.Y);
            Topmost = true;
            _isFullscreen = true;
        }
        else
        {
            Topmost = _restoreTopmost;
            ResizeMode = ResizeMode.CanResize;
            Left = _restoreBounds.X;
            Top = _restoreBounds.Y;
            Width = _restoreBounds.Width;
            Height = _restoreBounds.Height;
            WindowState = _restoreState;
            _isFullscreen = false;
        }

        var json = JsonSerializer.Serialize(new { type = "fullscreen", value = _isFullscreen });
        Web.CoreWebView2?.PostWebMessageAsJson(json);
    }
}
