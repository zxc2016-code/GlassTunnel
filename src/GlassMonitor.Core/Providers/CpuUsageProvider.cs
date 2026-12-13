using System.Runtime.InteropServices;
using GlassMonitor.Core.Metrics;

namespace GlassMonitor.Core.Providers;

/// <summary>
/// 基于 Windows 官方 GetSystemTimes 的 CPU 总占用率。
/// 它是 LibreHardwareMonitor 不可用时的兜底数据源，不需要管理员权限，也没有驱动依赖。
/// </summary>
public sealed class CpuUsageProvider : IHardwareProvider
{
    private ulong _lastIdle;
    private ulong _lastKernel;
    private ulong _lastUser;
    private bool _hasBaseline;

    public string Name => "Windows GetSystemTimes";

    public bool IsAvailable { get; private set; }

    public string? LastError { get; private set; }

    public void Initialize()
    {
        try
        {
            _hasBaseline = TryRead(out _, out _, out _);
            IsAvailable = true;
            LastError = null;
        }
        catch (Exception ex)
        {
            IsAvailable = false;
            LastError = ex.Message;
        }
    }

    public IReadOnlyDictionary<MetricKind, double> Poll()
    {
        if (!IsAvailable)
        {
            return Empty;
        }

        if (!TryRead(out var idle, out var kernel, out var user))
        {
            return Empty;
        }

        if (!_hasBaseline)
        {
            _lastIdle = idle;
            _lastKernel = kernel;
            _lastUser = user;
            _hasBaseline = true;
            return Empty;
        }

        var idleDelta = idle - _lastIdle;
        var kernelDelta = kernel - _lastKernel;
        var userDelta = user - _lastUser;

        _lastIdle = idle;
        _lastKernel = kernel;
        _lastUser = user;

        // kernel 时间包含 idle，因此总时间 = kernel + user。
        var total = kernelDelta + userDelta;
        if (total == 0 || idleDelta > total)
        {
            return Empty;
        }

        var usage = Math.Clamp((1.0 - (double)idleDelta / total) * 100.0, 0, 100);
        return new Dictionary<MetricKind, double>
        {
            [MetricKind.CpuUsage] = usage,
        };
    }

    public void Dispose()
    {
    }

    private static readonly IReadOnlyDictionary<MetricKind, double> Empty =
        new Dictionary<MetricKind, double>();

    private static bool TryRead(out ulong idle, out ulong kernel, out ulong user)
    {
        idle = 0;
        kernel = 0;
        user = 0;

        if (!GetSystemTimes(out var idleTime, out var kernelTime, out var userTime))
        {
            return false;
        }

        idle = idleTime.ToUInt64();
        kernel = kernelTime.ToUInt64();
        user = userTime.ToUInt64();
        return true;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(
        out FileTime idleTime,
        out FileTime kernelTime,
        out FileTime userTime);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint LowDateTime;
        public uint HighDateTime;

        public ulong ToUInt64() => ((ulong)HighDateTime << 32) | LowDateTime;
    }
}
