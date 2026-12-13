using System.Runtime.InteropServices;
using GlassMonitor.Core.Metrics;

namespace GlassMonitor.Core.Providers;

/// <summary>
/// 【新增】笔记本电池数据源（只读）。
/// 使用官方 GetSystemPowerStatus；台式机/无电池时 IsAvailable=false，UI 显示 --。
/// </summary>
public sealed class BatteryProvider : IHardwareProvider
{
    private const byte NoBatteryFlag = 128;
    private const byte Unknown = 255;

    public string Name => "Windows PowerStatus";

    public bool IsAvailable { get; private set; }

    public string? LastError { get; private set; }

    public void Initialize()
    {
        IsAvailable = TryRead(out var status) && !HasNoBattery(status);
        LastError = IsAvailable ? null : "未检测到电池（台式机或电池信息不可用）";
    }

    public IReadOnlyDictionary<MetricKind, double> Poll()
    {
        if (!IsAvailable || !TryRead(out var status) || HasNoBattery(status))
        {
            return Empty;
        }

        var result = new Dictionary<MetricKind, double>();

        if (status.BatteryLifePercent != Unknown)
        {
            result[MetricKind.BatteryPercent] = Math.Clamp((int)status.BatteryLifePercent, 0, 100);
        }

        // ACLineStatus：1=已接电源（充电/满电），0=电池供电。
        result[MetricKind.BatteryCharging] = status.ACLineStatus == 1 ? 1 : 0;

        // 仅在电池供电时提供“剩余续航”；未知值 0xFFFFFFFF 不输出。
        if (status.ACLineStatus == 0 && status.BatteryLifeTime != 0xFFFFFFFF)
        {
            result[MetricKind.BatteryRuntimeRemaining] = status.BatteryLifeTime / 60.0;
        }

        return result;
    }

    public void Dispose()
    {
    }

    private static readonly IReadOnlyDictionary<MetricKind, double> Empty =
        new Dictionary<MetricKind, double>();

    private static bool HasNoBattery(SystemPowerStatus status) =>
        (status.BatteryFlag & NoBatteryFlag) != 0;

    private static bool TryRead(out SystemPowerStatus status)
    {
        status = default;
        return GetSystemPowerStatus(out status);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus lpSystemPowerStatus);

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }
}
