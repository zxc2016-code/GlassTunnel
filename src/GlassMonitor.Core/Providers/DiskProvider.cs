using System.Management;
using GlassMonitor.Core.Metrics;

namespace GlassMonitor.Core.Providers;

/// <summary>
/// 【新增】磁盘数据源（只读）：占用率/已用/剩余 + 实时读写速度。
/// - 占用：DriveInfo（轻量，每次 Poll 读取）；
/// - 读写速度：WMI Win32_PerfFormattedData_PerfDisk_LogicalDisk，按 2 秒缓存，
///   避免高频 WMI 查询拖累游戏。
/// 默认监控系统盘；多盘选择后续加入配置。
/// </summary>
public sealed class DiskProvider : IHardwareProvider
{
    private const double BytesPerGigabyte = 1024.0 * 1024.0 * 1024.0;
    private const int SpeedCacheMs = 2000;
    private DriveInfo? _drive;

    private DateTime _lastSpeedUtc = DateTime.MinValue;
    private double _lastReadBps;
    private double _lastWriteBps;

    public string Name => "Windows DriveInfo";

    public bool IsAvailable { get; private set; }

    public string? LastError { get; private set; }

    public void Initialize()
    {
        try
        {
            _drive = ResolveSystemDrive();
            IsAvailable = _drive is { IsReady: true };
            LastError = IsAvailable ? null : "未找到可用的系统磁盘";
        }
        catch (Exception ex)
        {
            _drive = null;
            IsAvailable = false;
            LastError = $"磁盘初始化失败：{ex.Message}";
        }
    }

    public IReadOnlyDictionary<MetricKind, double> Poll()
    {
        if (!IsAvailable || _drive is null)
        {
            return Empty;
        }

        try
        {
            var total = _drive.TotalSize;
            var free = _drive.TotalFreeSpace;
            if (total <= 0)
            {
                return Empty;
            }

            var used = total - free;
            var result = new Dictionary<MetricKind, double>
            {
                [MetricKind.DiskUsed] = used / BytesPerGigabyte,
                [MetricKind.DiskFree] = free / BytesPerGigabyte,
                [MetricKind.DiskUsage] = used / (double)total * 100.0,
            };

            if ((DateTime.UtcNow - _lastSpeedUtc).TotalMilliseconds >= SpeedCacheMs)
            {
                SampleSpeed();
            }

            if (_lastSpeedUtc != DateTime.MinValue)
            {
                result[MetricKind.DiskReadSpeed] = _lastReadBps;
                result[MetricKind.DiskWriteSpeed] = _lastWriteBps;
            }

            return result;
        }
        catch (Exception ex)
        {
            LastError = $"磁盘读取失败：{ex.Message}";
            return Empty;
        }
    }

    private void SampleSpeed()
    {
#pragma warning disable CA1416
        try
        {
            var driveName = _drive!.Name.TrimEnd('\\'); // 例如 "C:"
            using var searcher = new ManagementObjectSearcher(
                $"SELECT DiskReadBytesPerSec, DiskWriteBytesPerSec " +
                $"FROM Win32_PerfFormattedData_PerfDisk_LogicalDisk WHERE Name = '{driveName}'");

            double read = 0;
            double write = 0;
            foreach (ManagementObject obj in searcher.Get())
            {
                read = Convert.ToDouble(obj["DiskReadBytesPerSec"]);
                write = Convert.ToDouble(obj["DiskWriteBytesPerSec"]);
                break;
            }

            _lastReadBps = Math.Max(0, read);
            _lastWriteBps = Math.Max(0, write);
            _lastSpeedUtc = DateTime.UtcNow;
        }
        catch
        {
            // WMI 可能被禁用/无权限；读写速度保持为 0，占用率仍可用。
        }
#pragma warning restore CA1416
    }

    public void Dispose()
    {
    }

    private static readonly IReadOnlyDictionary<MetricKind, double> Empty =
        new Dictionary<MetricKind, double>();

    private static DriveInfo? ResolveSystemDrive()
    {
        var systemRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var root = Path.GetPathRoot(systemRoot);
        if (!string.IsNullOrWhiteSpace(root))
        {
            try
            {
                return new DriveInfo(root);
            }
            catch
            {
                // 回退到第一个固定盘。
            }
        }

        return DriveInfo.GetDrives()
            .FirstOrDefault(drive => drive.IsReady &&
                                     drive.DriveType == DriveType.Fixed);
    }
}
