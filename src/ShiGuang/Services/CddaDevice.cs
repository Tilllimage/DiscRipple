using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ShiGuang;

/// <summary>
/// 通过 SCSI Pass-Through 直接与光驱对话：读取 TOC、抓取 CD-DA 原始采样。
/// CD-DA 扇区本身就是 44.1kHz / 16bit / 立体声的小端 PCM，无需解码。
/// </summary>
public sealed class CddaDevice : IDisposable
{
    public const int SectorBytes = 2352;
    private const int MaxSectorsPerRead = 48;

    private readonly SafeFileHandle _handle;
    private readonly object _sync = new();

    public string Letter { get; }

    private CddaDevice(string letter, SafeFileHandle handle)
    {
        Letter = letter;
        _handle = handle;
    }

    public static CddaDevice Open(string letter)
    {
        var handle = NativeMethods.OpenDevice(letter);
        return new CddaDevice(letter, handle);
    }

    public TocInfo ReadToc()
    {
        var input = new CdromReadTocEx
        {
            FormatAndReserved = 0, // CDROM_READ_TOC_EX_FORMAT_TOC
            MsfAndReserved = 0     // 使用 LBA 寻址（MSF 的字节布局在不同驱动上不一致）
        };
        var buffer = Marshal.AllocHGlobal(1024);
        try
        {
            for (var i = 0; i < 1024; i++) Marshal.WriteByte(buffer, i, 0);
            if (!NativeMethods.Ioctl(_handle, NativeMethods.IOCTL_CDROM_READ_TOC_EX,
                    ref input, Marshal.SizeOf<CdromReadTocEx>(), buffer, 1024, out var returned) || returned < 4)
            {
                var error = Marshal.GetLastWin32Error();
                Log.Error($"读取 TOC 失败，Win32 错误 {error}");
                throw new IOException($"读取光盘目录（TOC）失败（错误码 {error}）");
            }

            var data = new byte[returned];
            Marshal.Copy(buffer, data, 0, returned);

            var length = (data[0] << 8) | data[1];
            var firstTrack = data[2];
            var lastTrack = data[3];
            Log.Info($"TOC 读取成功：first={firstTrack} last={lastTrack} bytes={returned}");
            if (length <= 0 || lastTrack == 0 || lastTrack > 99)
                throw new IOException("未在光驱中检测到音轨");

            var starts = new SortedDictionary<int, int>();
            int leadOut = 0;
            var hasDataTrack = false;
            var offset = 4;
            var end = Math.Min(data.Length, length + 2);
            while (offset + 8 <= end)
            {
                var adrControl = data[offset + 1];
                var track = data[offset + 2];
                var lba = (data[offset + 4] << 24) | (data[offset + 5] << 16)
                          | (data[offset + 6] << 8) | data[offset + 7];
                var isData = (adrControl & 0x04) != 0;

                Log.Info($"TOC 条目：轨道 {track}，控制 0x{adrControl:X2}，LBA {lba}，数据轨={(isData ? "是" : "否")}，" +
                         $"原始地址 {data[offset + 4]:X2} {data[offset + 5]:X2} {data[offset + 6]:X2} {data[offset + 7]:X2}");

                if (track == 0xAA)
                {
                    leadOut = lba;
                }
                else if (track >= 1 && track <= 99)
                {
                    if (isData) hasDataTrack = true;
                    else starts[track] = lba;
                }

                offset += 8;
            }

            if (starts.Count == 0)
                throw new IOException(hasDataTrack
                    ? "该光盘是数据光盘，不包含 CD 音轨"
                    : "该光盘不包含音轨");

            var toc = new TocInfo { LeadOutLba = leadOut };
            var numbers = starts.Keys.ToList();
            for (var i = 0; i < numbers.Count; i++)
            {
                var number = numbers[i];
                var start = starts[number];
                var next = i + 1 < numbers.Count ? starts[numbers[i + 1]] : leadOut;
                if (next <= start) next = start;
                toc.Tracks.Add(new TrackInfo { Number = number, StartLba = start, EndLba = next });
            }
            toc.Signature = string.Join(",", toc.Tracks.Select(t => $"{t.Number}@{t.StartLba}")) + "|" + leadOut;
            return toc;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>读取连续扇区，写入 buffer（每扇区 2352 字节，裸 CD-DA 数据）。</summary>
    public void ReadSectors(int lba, int count, byte[] buffer, int offset)
    {
        lock (_sync)
        {
            while (count > 0)
            {
                var chunk = Math.Min(count, MaxSectorsPerRead);
                ReadSectorsOnce(lba, chunk, buffer, offset);
                lba += chunk;
                count -= chunk;
                offset += chunk * SectorBytes;
            }
        }
    }

    private void ReadSectorsOnce(int lba, int count, byte[] buffer, int offset)
    {
        var structSize = Marshal.SizeOf<ScsiPassThroughDirect>();
        const int senseSize = 32;
        var block = Marshal.AllocHGlobal(structSize + senseSize);
        var dataPtr = Marshal.AllocHGlobal(count * SectorBytes);
        var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            for (var i = 0; i < structSize + senseSize; i++) Marshal.WriteByte(block, i, 0);

            var cdb = new byte[16];
            cdb[0] = 0xBE; // READ CD
            cdb[1] = 0x04; // Expected Sector Type: CD-DA
            cdb[2] = (byte)(lba >> 24);
            cdb[3] = (byte)(lba >> 16);
            cdb[4] = (byte)(lba >> 8);
            cdb[5] = (byte)lba;
            cdb[6] = (byte)(count >> 16);
            cdb[7] = (byte)(count >> 8);
            cdb[8] = (byte)count;
            cdb[9] = 0x10; // User Data
            cdb[10] = 0x00; // 无子通道
            cdb[11] = 0x00;

            var sptd = new ScsiPassThroughDirect
            {
                Length = (ushort)structSize,
                CdbLength = 12,
                SenseInfoLength = senseSize,
                DataIn = 1,
                DataTransferLength = (uint)(count * SectorBytes),
                TimeOutValue = 30,
                DataBuffer = dataPtr,
                SenseInfoOffset = (uint)structSize,
                Cdb = cdb
            };
            Marshal.StructureToPtr(sptd, block, false);

            if (!NativeMethods.Ioctl(_handle, NativeMethods.IOCTL_SCSI_PASS_THROUGH_DIRECT,
                    block, structSize + senseSize, block, structSize + senseSize, out _))
            {
                var error = Marshal.GetLastWin32Error();
                Log.Error($"READ CD 失败：LBA={lba} 扇区={count}，Win32 错误 {error}，结构大小={structSize}");
                throw new IOException($"读取音轨数据失败（Win32 错误 {error}）");
            }

            var result = Marshal.PtrToStructure<ScsiPassThroughDirect>(block);
            if (result.ScsiStatus != 0)
            {
                var senseKey = Marshal.ReadByte(block, structSize + 2) & 0x0F;
                var asc = Marshal.ReadByte(block, structSize + 12);
                Log.Error($"READ CD 返回 SCSI 错误：LBA={lba} 扇区={count}，ScsiStatus=0x{result.ScsiStatus:X2}，" +
                          $"SenseKey=0x{senseKey:X}，ASC=0x{asc:X2}");
                throw new IOException($"光驱返回 SCSI 错误 0x{result.ScsiStatus:X2}（SenseKey={senseKey}, ASC=0x{asc:X2}）");
            }

            Marshal.Copy(dataPtr, buffer, offset, count * SectorBytes);
        }
        finally
        {
            pin.Free();
            Marshal.FreeHGlobal(block);
            Marshal.FreeHGlobal(dataPtr);
        }
    }

    /// <summary>读取失败时最多重试 3 次，缓解划痕 / 抖动。</summary>
    public void ReadSectorsWithRetry(int lba, int count, byte[] buffer, int offset)
    {
        var attempt = 0;
        while (true)
        {
            try
            {
                ReadSectors(lba, count, buffer, offset);
                return;
            }
            catch (IOException ex) when (++attempt < 3)
            {
                Log.Warn($"读取重试 {attempt}/2：LBA={lba}，{ex.Message}");
                Thread.Sleep(60 * attempt);
            }
        }
    }

    /// <summary>尝试让光驱停转（预存模式结束后降低噪音）。</summary>
    public void SpinDownQuietly()
    {
        try
        {
            var structSize = Marshal.SizeOf<ScsiPassThroughDirect>();
            var block = Marshal.AllocHGlobal(structSize + 32);
            try
            {
                for (var i = 0; i < structSize + 32; i++) Marshal.WriteByte(block, i, 0);
                var cdb = new byte[16];
                cdb[0] = 0x1B; // START STOP UNIT
                cdb[4] = 0x00; // 停止
                var sptd = new ScsiPassThroughDirect
                {
                    Length = (ushort)structSize,
                    CdbLength = 6,
                    SenseInfoLength = 32,
                    DataIn = 0,
                    DataTransferLength = 0,
                    TimeOutValue = 10,
                    DataBuffer = IntPtr.Zero,
                    SenseInfoOffset = (uint)structSize,
                    Cdb = cdb
                };
                Marshal.StructureToPtr(sptd, block, false);
                NativeMethods.Ioctl(_handle, NativeMethods.IOCTL_SCSI_PASS_THROUGH_DIRECT,
                    block, structSize + 32, block, structSize + 32, out _);
            }
            finally
            {
                Marshal.FreeHGlobal(block);
            }
        }
        catch
        {
            // 停转失败不影响功能
        }
    }

    public static bool Eject(string letter)
    {
        try
        {
            using var handle = NativeMethods.OpenDevice(letter);
            return NativeMethods.Ioctl(handle, NativeMethods.IOCTL_STORAGE_EJECT_MEDIA,
                IntPtr.Zero, 0, IntPtr.Zero, 0, out _);
        }
        catch
        {
            return false;
        }
    }

    public void Dispose() => _handle.Dispose();
}
