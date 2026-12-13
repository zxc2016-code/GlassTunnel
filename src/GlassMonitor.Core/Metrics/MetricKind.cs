namespace GlassMonitor.Core.Metrics;

/// <summary>
/// 所有可采集的指标类型。新增指标时先在这里登记，再在 MetricCatalog 里补充元数据，
/// 最后在对应的 IHardwareProvider 中产生数值即可，UI 层无需关心数据来源。
/// </summary>
public enum MetricKind
{
    CpuUsage,
    CpuTemperature,
    CpuFanRpm,
    SystemFanRpm,

    GpuUsage,
    GpuTemperature,
    GpuMemoryUsed,
    GpuMemoryTotal,
    GpuFanPercent,

    MemoryUsed,
    MemoryTotal,
    MemoryUsage,

    // Phase 2：ETW 帧率模块。
    FrameRate,
    FrameTime,
    AverageFps,
    MinFps,
    OnePercentLow,
    ZeroPointOnePercentLow,

    // Phase 2：网络模块。
    NetworkLatency,
    PacketLoss,
    DownloadSpeed,
    UploadSpeed,

    // Phase 2：游戏时长模块。
    GameTime,
    TodayGameTime,
    TotalGameTime,

    // Phase 3：系统扩展（电池 / 磁盘 / 音频）。
    BatteryPercent,
    BatteryCharging,
    BatteryRuntimeRemaining,
    DiskUsage,
    DiskUsed,
    DiskFree,
    DiskReadSpeed,
    DiskWriteSpeed,
    AudioVolume,
    AudioMuted,

    // Phase 3：Minecraft 专属。
    JavaMemoryUsed,
    JavaMemoryRemaining,
    MinecraftServerPing,
}
