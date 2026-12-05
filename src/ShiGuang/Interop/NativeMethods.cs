using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ShiGuang;

internal static class NativeMethods
{
    public const uint GENERIC_READ = 0x80000000;
    public const uint GENERIC_WRITE = 0x40000000;
    public const uint FILE_SHARE_READ = 0x00000001;
    public const uint FILE_SHARE_WRITE = 0x00000002;
    public const uint OPEN_EXISTING = 3;

    public const uint IOCTL_SCSI_PASS_THROUGH_DIRECT = 0x0004D014;
    public const uint IOCTL_CDROM_READ_TOC_EX = 0x00024054;
    public const uint IOCTL_CDROM_SET_SPEED = 0x00024080;
    public const uint IOCTL_STORAGE_EJECT_MEDIA = 0x002D4808;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        SafeFileHandle device, uint ioControlCode,
        IntPtr inBuffer, int inBufferSize,
        IntPtr outBuffer, int outBufferSize,
        out int bytesReturned, IntPtr overlapped);

    public static SafeFileHandle OpenDevice(string letter)
    {
        var path = @"\\.\" + letter.TrimEnd('\\');
        if (!path.EndsWith(':')) path += ":";
        var handle = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE,
            IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var readError = Marshal.GetLastWin32Error();
            Log.Warn($"打开光驱 {path}（只读）失败，Win32 错误 {readError}；尝试读写权限");
            handle = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        }

        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            Log.Error($"打开光驱 {path} 失败，Win32 错误 {error}");
            throw new IOException($"无法打开光驱 {letter}（错误码 {error}，可尝试以管理员身份运行）");
        }
        return handle;
    }

    public static bool Ioctl(SafeFileHandle device, uint code, IntPtr input, int inputSize,
        IntPtr output, int outputSize, out int returned)
        => DeviceIoControl(device, code, input, inputSize, output, outputSize, out returned, IntPtr.Zero);

    public static bool Ioctl<TIn>(SafeFileHandle device, uint code, ref TIn input, IntPtr output,
        int outputSize, out int returned) where TIn : struct
    {
        var size = Marshal.SizeOf<TIn>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(input, ptr, false);
            return DeviceIoControl(device, code, ptr, size, output, outputSize, out returned, IntPtr.Zero);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public static bool Ioctl<TIn>(SafeFileHandle device, uint code, ref TIn input, int inputSize,
        IntPtr output, int outputSize, out int returned) where TIn : struct
    {
        var size = Marshal.SizeOf<TIn>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(input, ptr, false);
            return DeviceIoControl(device, code, ptr, inputSize, output, outputSize, out returned, IntPtr.Zero);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public static bool Ioctl<TIn>(SafeFileHandle device, uint code, ref TIn input, int inputSize,
        out int returned) where TIn : struct
    {
        var ptr = Marshal.AllocHGlobal(inputSize);
        try
        {
            Marshal.StructureToPtr(input, ptr, false);
            return DeviceIoControl(device, code, ptr, inputSize, IntPtr.Zero, 0, out returned, IntPtr.Zero);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    // ---------------- 窗口外观 ----------------

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void ApplyDarkWindow(IntPtr hwnd)
    {
        try
        {
            var dark = 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
            var corner = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));
        }
        catch
        {
            // 旧系统忽略
        }
    }

    // ---------------- 窗口拖动 ----------------

    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HTCAPTION = 2;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// 把鼠标交给系统标题栏拖动循环。WebView2 会捕获鼠标，直接调用 DragMove 容易失效；
    /// 先释放捕获再模拟标题栏按下，可保留拖动、贴边吸附以及最大化时拖拽还原。
    /// </summary>
    public static void StartWindowDrag(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        ReleaseCapture();
        SendMessageW(hwnd, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    // ---------------- 全屏 ----------------

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public int dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr monitor, ref MONITORINFO info);

    /// <summary>获取窗口所在显示器的物理像素边界。</summary>
    public static RectD GetMonitorBounds(IntPtr hwnd)
    {
        try
        {
            var monitor = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (monitor != IntPtr.Zero && GetMonitorInfoW(monitor, ref info))
            {
                var rect = info.rcMonitor;
                return new RectD(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
            }
        }
        catch
        {
            // 忽略
        }
        return new RectD(0, 0, 0, 0);
    }
}

public readonly record struct RectD(double X, double Y, double Width, double Height);

[StructLayout(LayoutKind.Sequential)]
internal struct CdromReadTocEx
{
    public byte FormatAndReserved;
    public byte MsfAndReserved;
    public byte Reserved3;
    public byte SessionTrack;
    public byte Reserved4;
    public byte Reserved5;
    public byte Reserved6;
}

[StructLayout(LayoutKind.Sequential)]
internal struct CdromSetSpeed
{
    public uint RequestType;
    public ushort ReadSpeed;
    public ushort WriteSpeed;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ScsiPassThroughDirect
{
    public ushort Length;
    public byte ScsiStatus;
    public byte PathId;
    public byte TargetId;
    public byte Lun;
    public byte CdbLength;
    public byte SenseInfoLength;
    public byte DataIn;
    public uint DataTransferLength;
    public uint TimeOutValue;
    public IntPtr DataBuffer;
    public uint SenseInfoOffset;

    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
    public byte[] Cdb;
}
