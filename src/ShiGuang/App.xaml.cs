using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Windows;

namespace ShiGuang;

public partial class App : Application
{
    private Mutex? _mutex;
    private SingleInstanceListener? _listener;
    private MainWindow? _window;
    private Window? _keepAlive;

    public App()
    {
        DispatcherUnhandledException += (_, e) => LogException(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogException(e.ExceptionObject as Exception);
    }

    internal static void LogException(Exception? ex)
    {
        if (ex == null) return;
        Log.Error("未捕获异常", ex);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            StartInternal(e);
        }
        catch (Exception ex)
        {
            LogException(ex);
            MessageBox.Show("碟漾 DiscRipple 启动失败：" + ex.Message, "碟漾 DiscRipple", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    private void StartInternal(StartupEventArgs e)
    {
        Log.Info($"碟漾 DiscRipple 启动，参数：{string.Join(" ", e.Args)}");

        // 仅启动本地服务（用于界面调试 / 无窗口预览）
        if (e.Args.Contains("--server-only", StringComparer.OrdinalIgnoreCase))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            AppServices.Initialize();

            // WPF 在没有窗口时会自行退出，这里保留一个不可见的宿主窗口
            _keepAlive = new Window
            {
                Width = 1,
                Height = 1,
                Left = -2000,
                Top = -2000,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                ShowActivated = false,
                Opacity = 0
            };
            _keepAlive.Show();

            var portFile = Path.Combine(Path.GetTempPath(), "shiguang-port.txt");
            File.WriteAllText(portFile, AppServices.Server.Port.ToString());
            return;
        }

        _mutex = new Mutex(true, @"Local\ShiGuang.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            SingleInstanceListener.SendToPrimary(string.Join("|", e.Args));
            Shutdown();
            return;
        }

        var initialDrive = ParseDrive(e.Args);

        AppServices.Initialize();

        // 启动时自检自动播放注册：程序换过目录或系统登记缺失时自动补全（首次向导完成前不打扰）
        if (AppServices.Settings.Current.OobeCompleted
            && AppServices.Settings.Current.AutoPlayEnabled
            && !AutoPlayService.IsRegistered())
        {
            var registered = AutoPlayService.Register(out var message);
            Log.Info("自动播放自检注册：" + (registered ? "成功" : message));
        }

        _listener = new SingleInstanceListener(arg =>
        {
            Dispatcher.Invoke(() =>
            {
                var drive = ParseDrive(arg.Split('|', StringSplitOptions.RemoveEmptyEntries));
                AppServices.Drives.SetActive(drive);
                _window?.ShowAndActivate();
            });
        });
        _listener.Start();

        var window = new MainWindow();
        _window = window;
        MainWindow = window;
        window.Show();
        window.InitializeWebView(initialDrive);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppServices.Shutdown();
        _listener?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private static string? ParseDrive(string[] args)
    {
        foreach (var raw in args)
        {
            var arg = raw.Trim().Trim('"');
            if (arg.Length >= 2 && char.IsLetter(arg[0]) && arg[1] == ':')
                return char.ToUpperInvariant(arg[0]) + ":";
        }
        return null;
    }
}

/// <summary>把第二次启动时拿到的光驱盘符转发给已运行的实例。</summary>
internal sealed class SingleInstanceListener : IDisposable
{
    private const string PipeName = "ShiGuang.Instance.Pipe";
    private readonly Action<string> _onMessage;
    private CancellationTokenSource? _cts;

    public SingleInstanceListener(Action<string> onMessage) => _onMessage = onMessage;

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _ = Task.Run(LoopAsync);
    }

    private async Task LoopAsync()
    {
        while (_cts is { IsCancellationRequested: false })
        {
            try
            {
                using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(_cts.Token);
                using var reader = new StreamReader(server);
                var text = await reader.ReadToEndAsync();
                if (!string.IsNullOrWhiteSpace(text))
                    _onMessage(text);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                // 管道被占用等情况，稍后重试
                await Task.Delay(500);
            }
        }
    }

    public static void SendToPrimary(string args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(1200);
            using var writer = new StreamWriter(client);
            writer.Write(args);
            writer.Flush();
        }
        catch
        {
            // 忽略：主实例可能正在退出
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
    }
}
