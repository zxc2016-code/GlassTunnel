using System.Runtime.InteropServices;
using GlassMonitor.Core.Metrics;

namespace GlassMonitor.Core.Providers;

/// <summary>
/// Windows 官方 GlobalMemoryStatusEx 内存数据源，无需管理员权限、无第三方依赖。
/// 数值单位为 MB，与 UI 展示保持一致。
/// </summary>
public sealed class SystemMemoryProvider : IHardwareProvider
{
    private const double BytesPerMegabyte = 1024.0 * 1024.0;

    public string Name => "Windows GlobalMemoryStatusEx";

    public bool IsAvailable { get; private set; }

    public string? LastError { get; private set; }

    public void Initialize()
    {
        IsAvailable = TryRead(out _, out _, out _);
        LastError = IsAvailable ? null : "GlobalMemoryStatusEx 调用失败";
    }

    public IReadOnlyDictionary<MetricKind, double> Poll()
    {
        if (!IsAvailable || !TryRead(out var totalBytes, out var availableBytes, out _))
        {
            return Empty;
        }

        var total = totalBytes / BytesPerMegabyte;
        var used = (totalBytes - availableBytes) / BytesPerMegabyte;
        if (total <= 0)
        {
            return Empty;
        }

        return new Dictionary<MetricKind, double>
        {
            [MetricKind.MemoryUsed] = used,
            [MetricKind.MemoryTotal] = total,
            [MetricKind.MemoryUsage] = used / total * 100.0,
        };
    }

    public void Dispose()
    {
    }

    private static readonly IReadOnlyDictionary<MetricKind, double> Empty =
        new Dictionary<MetricKind, double>();

    private static bool TryRead(out ulong totalBytes, out ulong availableBytes, out uint loadPercent)
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(status))
        {
            totalBytes = 0;
            availableBytes = 0;
            loadPercent = 0;
            return false;
        }

        totalBytes = status.TotalPhys;
        availableBytes = status.AvailPhys;
        loadPercent = status.MemoryLoad;
        return true;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatusEx lpBuffer);

    [StructLayout(LayoutKind.Sequential)]
    private sealed class MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }
}
