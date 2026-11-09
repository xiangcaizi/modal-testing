using System.ComponentModel;
using System.Runtime.InteropServices;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Storage.Signals;

public interface ISignalSpaceProbe
{
    long AvailableBytes(string directory);
}

public sealed class WindowsSignalSpaceProbe : ISignalSpaceProbe
{
    public long AvailableBytes(string directory)
    {
        // Query the actual directory (including mounted volumes), and respect the caller's quota.
        if (!GetDiskFreeSpaceExW(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)) + Path.DirectorySeparatorChar,
            out var available, out _, out _))
            throw new IOException("无法读取保存位置的可用空间。", new Win32Exception(Marshal.GetLastWin32Error()));
        return checked((long)available);
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceExW(string directory, out ulong available, out ulong total, out ulong free);
}

public sealed class SignalStorageMonitor(string directory, Func<long> fileBytes, ISignalSpaceProbe probe, int channelCount = 2) : ISignalCaptureMonitor
{
    public const long ReserveBytes = 256L * 1024 * 1024;
    public const long WarningBytes = 512L * 1024 * 1024;

    public SignalStorageStatus Check(long sampleCount, double actualRateHz)
    {
        if (sampleCount < 0 || channelCount is < 1 or > 64 || !VoltageCaptureSettings.ValidRate(actualRateHz)) throw new ArgumentOutOfRangeException(nameof(sampleCount));
        var bytes = fileBytes();
        try
        {
            var available = probe.AvailableBytes(directory);
            if (available < 0) throw new IOException("可用空间读数无效。");
            // Header and block overhead are included once samples are available. Before that use a conservative estimate.
            var growth = Math.Max(actualRateHz * channelCount * 8 * 1.01, sampleCount > 0 ? bytes * actualRateHz / sampleCount : 0);
            var seconds = Math.Max(0, available - ReserveBytes) / growth;
            var health = available <= ReserveBytes ? SignalStorageHealth.Stop
                : available <= WarningBytes || seconds <= 600 ? SignalStorageHealth.Warning : SignalStorageHealth.Normal;
            return new(bytes, available, seconds, health, health switch
            {
                SignalStorageHealth.Stop => "可用空间已达到 256 MiB 保留阈值，已请求停止采集并保存已有数据。",
                SignalStorageHealth.Warning => "保存空间偏低，请准备结束录制。",
                _ => "保存正常"
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(bytes, null, null, SignalStorageHealth.Stop, "无法继续监测保存空间，已请求停止采集：" + e.Message);
        }
    }

    public static SignalStorageStatus CheckDestination(string path, double rate, ISignalSpaceProbe probe, int channelCount = 2)
    {
        path = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(path), ".mtsignal", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("连续记录文件须使用 .mtsignal 扩展名。");
        if (File.Exists(path) || Directory.Exists(path)) throw new IOException("此记录已存在，请选择新的文件名；连续采集不会覆盖原始记录。");
        var directory = Path.GetDirectoryName(path)!;
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("保存文件夹不存在，请选择已有位置。");
        var status = new SignalStorageMonitor(directory, () => 0, probe, channelCount).Check(0, rate);
        if (status.Health == SignalStorageHealth.Stop)
            throw new IOException(status.AvailableBytes.HasValue ? "可用空间不足，须大于 256 MiB 才能开始录制。" : "无法检查保存空间，未开始录制。");
        // Verify actual create/write permissions without touching the requested recording or starting hardware.
        using var check = new FileStream(Path.Combine(directory, ".mtsignal-check-" + Guid.NewGuid().ToString("N")),
            FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        check.WriteByte(0); check.Flush(true);
        return status;
    }
}
