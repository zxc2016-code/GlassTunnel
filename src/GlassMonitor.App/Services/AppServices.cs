using GlassMonitor.App.Interop;
using GlassMonitor.Core.Configuration;
using GlassMonitor.Core.Diagnostics;
using GlassMonitor.Core.Input;
using GlassMonitor.Core.Metrics;
using GlassMonitor.Core.Monitoring;
using GlassMonitor.Core.Networking;
using GlassMonitor.Core.Providers;
using GlassMonitor.Providers.Etw;
using GlassMonitor.Providers.LibreHardwareMonitor;
using GlassMonitor.Providers.Nvml;

namespace GlassMonitor.App.Services;

/// <summary>
/// Phase 2 新增：应用级服务容器。
///
/// 把硬件采样、网络、游戏时长、输入、ETW、进程监听、告警、日志集中在一个生命周期里，
/// MainViewModel / SettingsWindow / HUD 都通过这个容器共享数据，避免互相 new。
/// 所有服务都是独立的类，后续可以单独替换。
/// </summary>
public sealed class AppServices : IDisposable
{
    private bool _started;
    private bool _disposed;
    private bool _backgroundMode;

    public AppServices()
    {
        Log = new LogService();

        Settings = new SettingsService();
        Settings.Load();
        Settings.Changed += ApplySettings;
        if (!Settings.CanPersist)
        {
            Log.Warning("配置", $"配置目录不可写，本次仅内存运行：{Settings.LastLoadError}");
        }

        var hub = new SensorHub(new IHardwareProvider[]
        {
            new NvmlProvider(),
            new LhmProvider(),
            new SystemMemoryProvider(),
            new CpuUsageProvider(),
            new BatteryProvider(),
            new DiskProvider(),
            new AudioProvider(),
        });

        Hardware = new MonitoringService(hub)
        {
            Interval = TimeSpan.FromSeconds(1),
        };

        Network = new NetworkMonitor();
        Network.Logged += (level, category, message) => Log.Write(level, category, message);
        Network.UpdateSettings(Settings.Current.Network);

        McServerPing = new MinecraftServerPingService();

        Downloader = new DownloaderService();
        Downloader.Configure(
            Current.Tunnel.BandwidthKbps * 1024,
            Current.Tunnel.LimitBandwidth);

        GameTime = new GameTimeService(Settings.BaseDirectory);
        GameTime.UpdateSettings(Settings.Current.GameTime);

        Input = new InputMonitor();
        Wheel = new RawInputWheelSource();
        Wheel.Wheel += direction => Input.PulseWheel(direction);

        Frames = new EtwFrameMonitor();
        Processes = new GameProcessWatcher(
            () => Settings.Current.Presets,
            () => Settings.Current.GameRecognitionEnabled);
        Processes.Changed += OnGameProcessChanged;

        Alerts = new AlertService(Settings.BaseDirectory);
        Alerts.UpdateSettings(Settings.Current.Alerts);

        Telemetry = new TelemetryLogService(Settings.BaseDirectory);

        UpdateTrackedProcesses();
        ApplySettings();
    }

    public SettingsService Settings { get; }

    /// <summary>【新增】全局日志中枢；调试日志面板与各模块共用。</summary>
    public LogService Log { get; }

    public MonitoringService Hardware { get; }

    public NetworkMonitor Network { get; }

    /// <summary>【新增】MC 服务器单独 Ping。</summary>
    public MinecraftServerPingService McServerPing { get; }

    /// <summary>【Phase 4】内置高速下载器。</summary>
    public DownloaderService Downloader { get; }

    public GameTimeService GameTime { get; }

    public InputMonitor Input { get; }

    public RawInputWheelSource Wheel { get; }

    public EtwFrameMonitor Frames { get; }

    public GameProcessWatcher Processes { get; }

    public AlertService Alerts { get; }

    public TelemetryLogService Telemetry { get; }

    public AppSettings Current => Settings.Current;

    public GameProcessInfo? CurrentGame => Processes.Current;

    public event Action? SettingsApplied;

    public event Action<GameProcessInfo?>? GameChanged;

    public async Task StartAsync()
    {
        if (_disposed)
        {
            return;
        }

        StartPhase2();
        await Hardware.StartAsync().ConfigureAwait(false);
    }

    public void StartPhase2()
    {
        if (_started || _disposed)
        {
            return;
        }

        _started = true;
        Input.Start();
        Wheel.Start();
        Input.WheelAvailable = Wheel.IsAvailable;
        Network.Start();
        McServerPing.Start();
        Downloader.Start();
        GameTime.Start();
        Log.Info("系统", "后台采集线程已启动（输入/网络/MC 服务器/计时）");
    }

    public void ApplyCurrentSettings()
    {
        ApplySettings();
    }

    /// <summary>【Phase 4】切换到托盘后台时降低采样频率、回收闲置刷新。</summary>
    public void SetBackgroundMode(bool background)
    {
        if (_backgroundMode == background)
        {
            return;
        }

        _backgroundMode = background;
        ApplySettings();
        Log.Info("系统", background ? "进入后台托盘模式（降低采样频率）" : "回到前台模式");
    }

    private int EffectiveHardwareMs()
    {
        var ms = Current.PerformanceMode switch
        {
            "Performance" => 2000,
            "Visual" => 500,
            _ => Current.HardwareRefreshMs,
        };

        // 后台托盘再降频，避免闲置占用。
        if (_backgroundMode)
        {
            ms = Math.Max(ms, 2000);
        }

        return Math.Clamp(ms, 250, 5000);
    }

    private void ApplySettings()
    {
        try
        {
            Network.UpdateSettings(Current.Network);
            McServerPing.UpdateSettings(
                Current.Minecraft.ServerAddress,
                Current.Minecraft.HighLatencyMs,
                Current.Minecraft.PingIntervalSeconds);
            GameTime.UpdateSettings(Current.GameTime);
            Alerts.UpdateSettings(Current.Alerts);

            // 【Phase 4】刷新分组 + 性能预设 + 后台降频。
            Hardware.Interval = TimeSpan.FromMilliseconds(EffectiveHardwareMs());

            UpdateTrackedProcesses();
            SettingsApplied?.Invoke();
        }
        catch
        {
            // 配置应用失败不应导致监控退出；下一轮保存会再尝试。
        }
    }

    private void UpdateTrackedProcesses()
    {
        var names = Current.Presets
            .SelectMany(preset => preset.ProcessNames)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        GameTime.SetTrackedProcesses(names);
    }

    private void OnGameProcessChanged(GameProcessInfo? info)
    {
        try
        {
            if (info is null)
            {
                Frames.Stop();
                Downloader.SetGameRunning(false);
                Log.Info("进程", "游戏进程已退出，HUD 回到默认预设");

                // 进程退出后回到默认预设；避免 HUD 停留在某个游戏的专用布局。
                if (Current.AutoSwitchPreset && !string.IsNullOrWhiteSpace(Current.DefaultPresetId))
                {
                    Settings.SetActivePreset(Current.DefaultPresetId);
                }
            }
            else
            {
                Frames.Start(info.ProcessId, info.ProcessName);
                Downloader.SetGameRunning(true);
                Log.Info("进程", $"识别到游戏进程：{info.ProcessName} (PID {info.ProcessId})，预设 {info.PresetId}");
                if (Current.AutoSwitchPreset &&
                    !string.Equals(
                        Current.ActivePresetId,
                        info.PresetId,
                        StringComparison.OrdinalIgnoreCase))
                {
                    Settings.SetActivePreset(info.PresetId);
                }
            }

            GameChanged?.Invoke(info);
        }
        catch
        {
            // ETW/进程切换失败不影响主界面。
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Settings.Changed -= ApplySettings;
        Processes.Changed -= OnGameProcessChanged;
        Log.Info("系统", "开始关闭：停止所有采集线程并释放 HUD");

        try
        {
            Input.Stop();
            Wheel.Dispose();
            Network.Dispose();
            McServerPing.Dispose();
            Downloader.Dispose();
            GameTime.Dispose();
            Frames.Dispose();
            Alerts.UpdateSettings(new AlertSettings { Enabled = false });
            Telemetry.Dispose();
            Hardware.Dispose();
            Processes.Dispose();
            Settings.Save();
        }
        catch
        {
            // 退出阶段忽略清理异常。
        }
    }
}
