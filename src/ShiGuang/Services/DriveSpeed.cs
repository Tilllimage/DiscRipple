using System.Runtime.InteropServices;

namespace ShiGuang;

/// <summary>通过 IOCTL_CDROM_SET_SPEED 控制光驱读取速度。</summary>
public static class DriveSpeed
{
    private const ushort MaxSpeedMarker = 0xFFFF;

    // CD 音频 1x ≈ 176 KB/s；逐级尝试，返回设备真正接受的速度
    private static readonly ushort[] LowSteps = { 176, 352, 705, 1058 };

    public static bool Set(string letter, ushort readKbps)
    {
        var ioctlOk = SetViaIoctl(letter, readKbps);
        if (ioctlOk)
        {
            Log.Info($"设置光驱 {letter} 读取速度 {Describe(readKbps)}：成功（IOCTL）");
            return true;
        }

        var scsiOk = SetViaScsi(letter, readKbps);
        Log.Warn(scsiOk
            ? $"设置光驱 {letter} 读取速度 {Describe(readKbps)}：IOCTL 不支持，已通过 SCSI 指令生效"
            : $"设置光驱 {letter} 读取速度 {Describe(readKbps)} 失败（设备可能为虚拟光驱或不支持调速）");
        return scsiOk;
    }

    private static bool SetViaIoctl(string letter, ushort readKbps)
    {
        try
        {
            using var handle = NativeMethods.OpenDevice(letter);
            var input = new CdromSetSpeed
            {
                RequestType = 0, // CdromSetSpeed
                ReadSpeed = readKbps,
                WriteSpeed = 0
            };
            var ok = NativeMethods.Ioctl(handle, NativeMethods.IOCTL_CDROM_SET_SPEED,
                ref input, Marshal.SizeOf<CdromSetSpeed>(), out _);
            if (!ok)
                Log.Warn($"IOCTL_CDROM_SET_SPEED {Describe(readKbps)} 失败，Win32 错误 {Marshal.GetLastWin32Error()}");
            return ok;
        }
        catch (Exception ex)
        {
            Log.Warn($"IOCTL_CDROM_SET_SPEED 异常：{ex.Message}");
            return false;
        }
    }

    /// <summary>部分驱动不支持 IOCTL，改发 MMC 的 SET CD SPEED(0xBB) 指令。</summary>
    private static bool SetViaScsi(string letter, ushort readKbps)
    {
        try
        {
            using var handle = NativeMethods.OpenDevice(letter);
            var structSize = Marshal.SizeOf<ScsiPassThroughDirect>();
            const int senseSize = 32;
            var block = Marshal.AllocHGlobal(structSize + senseSize);
            try
            {
                for (var i = 0; i < structSize + senseSize; i++) Marshal.WriteByte(block, i, 0);

                var cdb = new byte[16];
                cdb[0] = 0xBB; // SET CD SPEED
                cdb[2] = (byte)(readKbps >> 8);
                cdb[3] = (byte)readKbps;

                var sptd = new ScsiPassThroughDirect
                {
                    Length = (ushort)structSize,
                    CdbLength = 12,
                    SenseInfoLength = senseSize,
                    DataIn = 0,
                    DataTransferLength = 0,
                    TimeOutValue = 10,
                    DataBuffer = IntPtr.Zero,
                    SenseInfoOffset = (uint)structSize,
                    Cdb = cdb
                };
                Marshal.StructureToPtr(sptd, block, false);

                if (!NativeMethods.Ioctl(handle, NativeMethods.IOCTL_SCSI_PASS_THROUGH_DIRECT,
                        block, structSize + senseSize, block, structSize + senseSize, out _))
                {
                    Log.Warn($"SET CD SPEED SCSI 调用失败，Win32 错误 {Marshal.GetLastWin32Error()}");
                    return false;
                }

                var result = Marshal.PtrToStructure<ScsiPassThroughDirect>(block);
                if (result.ScsiStatus != 0)
                {
                    var senseKey = Marshal.ReadByte(block, structSize + 2) & 0x0F;
                    var asc = Marshal.ReadByte(block, structSize + 12);
                    Log.Warn($"SET CD SPEED 返回 SCSI 错误：Status=0x{result.ScsiStatus:X2}，" +
                             $"SenseKey=0x{senseKey:X}，ASC=0x{asc:X2}");
                    return false;
                }
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(block);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"SET CD SPEED 异常：{ex.Message}");
            return false;
        }
    }

    public static bool SetStandard(string letter) => Set(letter, MaxSpeedMarker);

    /// <summary>尝试最低速度；设备拒绝时逐级提升。返回生效档位（KB/s），失败返回 0。</summary>
    public static ushort SetLowest(string letter)
    {
        foreach (var step in LowSteps)
        {
            if (Set(letter, step))
            {
                Log.Info($"光驱 {letter} 低速档位生效：{DriveSpeed.Describe(step)}");
                return step;
            }
        }
        Log.Warn($"光驱 {letter} 拒绝了所有低速档位，保持设备默认速度");
        return 0;
    }

    public static string Describe(ushort kbps) => kbps switch
    {
        0 => "默认速度",
        176 => "1x",
        352 => "2x",
        705 => "4x",
        1058 => "6x",
        MaxSpeedMarker => "标准（设备最高）",
        _ => $"{Math.Round(kbps / 176.0, 1)}x"
    };
}
