using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using GlassMonitor.App.Interop;
using GlassMonitor.App.Services;
using GlassMonitor.Core.Configuration;
using GlassMonitor.Core.Input;
using GlassMonitor.Core.Metrics;
using GlassMonitor.Core.Monitoring;
using GlassMonitor.Core.Providers;
using GlassMonitor.Providers.Etw;

namespace GlassMonitor.App.ViewModels;

/// <summary>
/// 主窗口 / HUD 共用的 ViewModel。
///
/// Phase 1 的硬件属性保持不变；Phase 2 在其上追加：
/// - FPS / 帧时间 / 1% Low / 0.1% Low
/// - 网络延迟 / 丢包 / 上下行速率
/// - 游戏时长
/// - 告警等级
/// - 当前按键状态
///
/// 数据源来自 AppServices；UI 线程只做映射，不直接读硬件/网络。
/// </summary>
public sealed class MainViewModel : ObservableObject, IDisposable
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly Dispatcher _dispatcher;
    private readonly AppServices _services;
    private readonly Dictionary<MetricKind, SensorRowViewModel> _rows = new();
    private readonly HistoryBuffer _latencyHistory = new(3000);
    private readonly HistoryBuffer _downloadHistory = new(3000);
    private readonly HistoryBuffer _fpsHistory = new(3000);

    private bool _started;
    private bool _disposed;
    private bool _isLive;
    private bool _isElevated;
    private bool _canLoadDriver;
    private bool _adminHealthy;
    private bool _cpuTempAvailable;

    private string _statusText = "准备中…";
    private string _statusDetail = "等待传感器初始化";
    private string _providerSummary = "正在初始化…";
    private string _adminText = "检测权限中…";
    private string _backdropText = "初始化窗口特效…";
    private string _versionText = "Beta 1.0";
    private string _activePresetName = "—";
    private string _chartRefreshText = "1.0 s";
    private string _chartHistoryText = "60 s";
    private string _alertSummaryText = "正常";
    private int _activeAlertCount;

    private string _cpuUsageText = "--";
    private double _cpuUsagePercent;
    private string _cpuTempText = "--";
    private string _cpuTempHint = "正在等待 CPU 温度…";
    private string _cpuSourceText = "—";
    private double[] _cpuSeries = Array.Empty<double>();

    private string _gpuUsageText = "--";
    private double _gpuUsagePercent;
    private string _gpuTempText = "--";
    private string _gpuFanText = "--";
    private double _gpuFanPercent;
    private string _vramText = "--";
    private string _gpuSourceText = "—";
    private double[] _gpuSeries = Array.Empty<double>();
    private double[] _gpuTempSeries = Array.Empty<double>();

    private string _memoryUsageText = "--";
    private double _memoryPercent;
    private string _memoryUsedText = "--";
    private string _memoryTotalText = string.Empty;
    private string _memorySourceText = "—";
    private double[] _memorySeries = Array.Empty<double>();

    private string _systemFanText = "--";
    private string _systemFanSourceText = "—";

    private string _fpsText = "--";
    private string _frameTimeText = "--";
    private string _averageFpsText = "--";
    private string _minFpsText = "--";
    private string _onePercentLowText = "--";
    private string _pointOnePercentLowText = "--";
    private bool _fpsAvailable;
    private string _fpsError = "ETW 未启动";
    private double[] _fpsSeries = Array.Empty<double>();
    private FrameStats _frameStats = FrameStats.Empty;

    private string _pingAverageText = "--";
    private string _pingMinText = "--";
    private string _pingMaxText = "--";
    private string _packetLossText = "--";
    private string _downloadText = "--";
    private string _uploadText = "--";
    private string _networkInterfaceText = "未选择网卡";
    private string _networkError = string.Empty;
    private string _networkStatusText = "网络 · 初始化…";
    private bool _networkAvailable;
    private double[] _latencySeries = Array.Empty<double>();
    private double[] _downloadSeries = Array.Empty<double>();
    private NetworkStats _networkStats = NetworkStats.Empty;
    private MinecraftServerStats _mcServerStats = new(null, "未设置 MC 服务器地址", false);
    private bool _mcServerHighLatency;

    private string _gameSessionText = "00:00:00";
    private string _gameTodayText = "00:00:00";
    private string _gameTotalText = "00:00:00";
    private string _gameName = "未检测到游戏";
    private string _gameStatusText = "等待绑定进程";
    private bool _gameLimitExceeded;
    private bool _gameWarning;
    private GameTimeStats _gameStats = new(
        string.Empty, string.Empty, false, false, false, 0, 0, 0, 0, false, false, null);

    private InputSnapshot _currentInput =
        new(DateTime.UtcNow, new HashSet<InputKey>(), WheelDirection.None);

    private IReadOnlyDictionary<MetricKind, double?> _values =
        new Dictionary<MetricKind, double?>();

    private IReadOnlyDictionary<MetricKind, AlertLevel> _alertLevels =
        new Dictionary<MetricKind, AlertLevel>();

    private GameProcessInfo? _currentGame;
    private DateTime _lastTelemetryUtc = DateTime.MinValue;

    public MainViewModel(AppServices services)
    {
        _services = services;
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

        IsElevated = PrivilegeProbe.IsElevated();
        CanLoadDriver = PrivilegeProbe.HasLoadDriverPrivilege();
        UpdateAdminState();

        BuildSensorRows();

        _services.Hardware.FrameReady += OnHardwareFrame;
        _services.Hardware.ProvidersReady += OnProvidersReady;
        _services.Hardware.StatusChanged += OnStatusChanged;
        _services.Network.Updated += OnNetworkUpdated;
        _services.McServerPing.Updated += OnMcServerPingUpdated;
        _services.GameTime.Updated += OnGameTimeUpdated;
        _services.Frames.Updated += OnFrameStatsUpdated;
        _services.Input.Updated += OnInputUpdated;
        _services.GameChanged += OnGameChanged;
        _services.SettingsApplied += OnSettingsApplied;

        RefreshSettingsSummary();
    }

    public AppServices Services => _services;

    public AppSettings Settings => _services.Current;

    public HudPreset ActivePreset =>
        Settings.FindPreset(Settings.ActivePresetId) ?? Settings.Presets.First();

    public ObservableCollection<SensorRowViewModel> SensorRows { get; } = new();

    public IReadOnlyDictionary<MetricKind, double?> Values
    {
        get => _values;
        private set => SetProperty(ref _values, value);
    }

    public IReadOnlyDictionary<MetricKind, AlertLevel> AlertLevels
    {
        get => _alertLevels;
        private set => SetProperty(ref _alertLevels, value);
    }

    public InputSnapshot CurrentInput
    {
        get => _currentInput;
        private set => SetProperty(ref _currentInput, value);
    }

    public FrameStats FrameStats
    {
        get => _frameStats;
        private set => SetProperty(ref _frameStats, value);
    }

    public NetworkStats NetworkStats
    {
        get => _networkStats;
        private set => SetProperty(ref _networkStats, value);
    }

    public MinecraftServerStats McServerStats
    {
        get => _mcServerStats;
        private set => SetProperty(ref _mcServerStats, value);
    }

    public bool McServerHighLatency
    {
        get => _mcServerHighLatency;
        private set => SetProperty(ref _mcServerHighLatency, value);
    }

    public GameTimeStats GameStats
    {
        get => _gameStats;
        private set => SetProperty(ref _gameStats, value);
    }

    public GameProcessInfo? CurrentGame
    {
        get => _currentGame;
        private set => SetProperty(ref _currentGame, value);
    }

    public event Action? TelemetryUpdated;

    public event Action? KeyStateUpdated;

    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public string StatusDetail { get => _statusDetail; private set => SetProperty(ref _statusDetail, value); }
    public string ProviderSummary { get => _providerSummary; private set => SetProperty(ref _providerSummary, value); }
    public string AdminText { get => _adminText; private set => SetProperty(ref _adminText, value); }
    public string BackdropText { get => _backdropText; set => SetProperty(ref _backdropText, value); }
    public string VersionText { get => _versionText; private set => SetProperty(ref _versionText, value); }
    public string ActivePresetName { get => _activePresetName; private set => SetProperty(ref _activePresetName, value); }
    public string ChartRefreshText { get => _chartRefreshText; private set => SetProperty(ref _chartRefreshText, value); }
    public string ChartHistoryText { get => _chartHistoryText; private set => SetProperty(ref _chartHistoryText, value); }
    public string AlertSummaryText { get => _alertSummaryText; private set => SetProperty(ref _alertSummaryText, value); }
    public int ActiveAlertCount { get => _activeAlertCount; private set => SetProperty(ref _activeAlertCount, value); }
    public bool IsLive { get => _isLive; private set => SetProperty(ref _isLive, value); }
    public bool IsElevated { get => _isElevated; private set => SetProperty(ref _isElevated, value); }
    public bool CanLoadDriver { get => _canLoadDriver; private set => SetProperty(ref _canLoadDriver, value); }
    public bool AdminHealthy { get => _adminHealthy; private set => SetProperty(ref _adminHealthy, value); }

    public string CpuUsageText { get => _cpuUsageText; private set => SetProperty(ref _cpuUsageText, value); }
    public double CpuUsagePercent { get => _cpuUsagePercent; private set => SetProperty(ref _cpuUsagePercent, value); }
    public string CpuTempText { get => _cpuTempText; private set => SetProperty(ref _cpuTempText, value); }
    public string CpuTempHint { get => _cpuTempHint; private set => SetProperty(ref _cpuTempHint, value); }
    public bool CpuTempAvailable { get => _cpuTempAvailable; private set => SetProperty(ref _cpuTempAvailable, value); }
    public string CpuSourceText { get => _cpuSourceText; private set => SetProperty(ref _cpuSourceText, value); }
    public double[] CpuSeries { get => _cpuSeries; private set => SetProperty(ref _cpuSeries, value); }

    public string GpuUsageText { get => _gpuUsageText; private set => SetProperty(ref _gpuUsageText, value); }
    public double GpuUsagePercent { get => _gpuUsagePercent; private set => SetProperty(ref _gpuUsagePercent, value); }
    public string GpuTempText { get => _gpuTempText; private set => SetProperty(ref _gpuTempText, value); }
    public string GpuFanText { get => _gpuFanText; private set => SetProperty(ref _gpuFanText, value); }
    public double GpuFanPercent { get => _gpuFanPercent; private set => SetProperty(ref _gpuFanPercent, value); }
    public string VramText { get => _vramText; private set => SetProperty(ref _vramText, value); }
    public string GpuSourceText { get => _gpuSourceText; private set => SetProperty(ref _gpuSourceText, value); }
    public double[] GpuSeries { get => _gpuSeries; private set => SetProperty(ref _gpuSeries, value); }
    public double[] GpuTempSeries { get => _gpuTempSeries; private set => SetProperty(ref _gpuTempSeries, value); }

    public string MemoryUsageText { get => _memoryUsageText; private set => SetProperty(ref _memoryUsageText, value); }
    public double MemoryPercent { get => _memoryPercent; private set => SetProperty(ref _memoryPercent, value); }
    public string MemoryUsedText { get => _memoryUsedText; private set => SetProperty(ref _memoryUsedText, value); }
    public string MemoryTotalText { get => _memoryTotalText; private set => SetProperty(ref _memoryTotalText, value); }
    public string MemorySourceText { get => _memorySourceText; private set => SetProperty(ref _memorySourceText, value); }
    public double[] MemorySeries { get => _memorySeries; private set => SetProperty(ref _memorySeries, value); }

    public string SystemFanText { get => _systemFanText; private set => SetProperty(ref _systemFanText, value); }
    public string SystemFanSourceText { get => _systemFanSourceText; private set => SetProperty(ref _systemFanSourceText, value); }

    public string FpsText { get => _fpsText; private set => SetProperty(ref _fpsText, value); }
    public string FrameTimeText { get => _frameTimeText; private set => SetProperty(ref _frameTimeText, value); }
    public string AverageFpsText { get => _averageFpsText; private set => SetProperty(ref _averageFpsText, value); }
    public string MinFpsText { get => _minFpsText; private set => SetProperty(ref _minFpsText, value); }
    public string OnePercentLowText { get => _onePercentLowText; private set => SetProperty(ref _onePercentLowText, value); }
    public string PointOnePercentLowText { get => _pointOnePercentLowText; private set => SetProperty(ref _pointOnePercentLowText, value); }
    public bool FpsAvailable { get => _fpsAvailable; private set => SetProperty(ref _fpsAvailable, value); }
    public string FpsError { get => _fpsError; private set => SetProperty(ref _fpsError, value); }
    public double[] FpsSeries { get => _fpsSeries; private set => SetProperty(ref _fpsSeries, value); }

    public string PingAverageText { get => _pingAverageText; private set => SetProperty(ref _pingAverageText, value); }
    public string PingMinText { get => _pingMinText; private set => SetProperty(ref _pingMinText, value); }
    public string PingMaxText { get => _pingMaxText; private set => SetProperty(ref _pingMaxText, value); }
    public string PacketLossText { get => _packetLossText; private set => SetProperty(ref _packetLossText, value); }
    public string DownloadText { get => _downloadText; private set => SetProperty(ref _downloadText, value); }
    public string UploadText { get => _uploadText; private set => SetProperty(ref _uploadText, value); }
    public string NetworkInterfaceText { get => _networkInterfaceText; private set => SetProperty(ref _networkInterfaceText, value); }
    public string NetworkError { get => _networkError; private set => SetProperty(ref _networkError, value); }
    public string NetworkStatusText { get => _networkStatusText; private set => SetProperty(ref _networkStatusText, value); }
    public bool NetworkAvailable { get => _networkAvailable; private set => SetProperty(ref _networkAvailable, value); }
    public double[] LatencySeries { get => _latencySeries; private set => SetProperty(ref _latencySeries, value); }
    public double[] DownloadSeries { get => _downloadSeries; private set => SetProperty(ref _downloadSeries, value); }

    public string GameSessionText { get => _gameSessionText; private set => SetProperty(ref _gameSessionText, value); }
    public string GameTodayText { get => _gameTodayText; private set => SetProperty(ref _gameTodayText, value); }
    public string GameTotalText { get => _gameTotalText; private set => SetProperty(ref _gameTotalText, value); }
    public string GameName { get => _gameName; private set => SetProperty(ref _gameName, value); }
    public string GameStatusText { get => _gameStatusText; private set => SetProperty(ref _gameStatusText, value); }
    public bool GameLimitExceeded { get => _gameLimitExceeded; private set => SetProperty(ref _gameLimitExceeded, value); }
    public bool GameWarning { get => _gameWarning; private set => SetProperty(ref _gameWarning, value); }

    public async Task StartAsync()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        await _services.StartAsync().ConfigureAwait(true);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _services.Hardware.FrameReady -= OnHardwareFrame;
        _services.Hardware.ProvidersReady -= OnProvidersReady;
        _services.Hardware.StatusChanged -= OnStatusChanged;
        _services.Network.Updated -= OnNetworkUpdated;
        _services.McServerPing.Updated -= OnMcServerPingUpdated;
        _services.GameTime.Updated -= OnGameTimeUpdated;
        _services.Frames.Updated -= OnFrameStatsUpdated;
        _services.Input.Updated -= OnInputUpdated;
        _services.GameChanged -= OnGameChanged;
        _services.SettingsApplied -= OnSettingsApplied;
    }

    private void BuildSensorRows()
    {
        AddRow(MetricKind.CpuUsage, "CPU 使用率");
        AddRow(MetricKind.CpuTemperature, "CPU 温度");
        AddRow(MetricKind.GpuUsage, "GPU 使用率");
        AddRow(MetricKind.GpuTemperature, "GPU 温度");
        AddRow(MetricKind.GpuMemoryUsed, "显存占用");
        AddRow(MetricKind.GpuFanPercent, "GPU 风扇");
        AddRow(MetricKind.MemoryUsage, "内存使用率");
        AddRow(MetricKind.SystemFanRpm, "系统风扇");
        AddRow(MetricKind.FrameRate, "帧率");
        AddRow(MetricKind.NetworkLatency, "网络延迟");
        AddRow(MetricKind.DownloadSpeed, "下载速度");
        AddRow(MetricKind.GameTime, "游戏时长");
        AddRow(MetricKind.BatteryPercent, "电池电量");
        AddRow(MetricKind.DiskUsage, "磁盘占用");
        AddRow(MetricKind.AudioVolume, "主音量");
        AddRow(MetricKind.JavaMemoryUsed, "Java 内存");
    }

    private void AddRow(MetricKind kind, string name)
    {
        var row = new SensorRowViewModel(kind, name);
        _rows[kind] = row;
        SensorRows.Add(row);
    }

    private void OnHardwareFrame(MonitorFrame frame)
    {
        _dispatcher.BeginInvoke(new Action(() => ApplyHardwareFrame(frame)));
    }

    private void OnProvidersReady(IReadOnlyList<ProviderState> states)
    {
        _dispatcher.BeginInvoke(new Action(() =>
        {
            var available = states
                .Where(state => state.IsAvailable)
                .Select(state => ShortName(state.Name))
                .Distinct()
                .ToArray();

            ProviderSummary = available.Length > 0
                ? string.Join(" · ", available)
                : "无可用数据源";

            var lhm = states.FirstOrDefault(state => state.Name == "LibreHardwareMonitor");
            if (lhm is { IsAvailable: false } && !string.IsNullOrWhiteSpace(lhm.Error))
            {
                CpuTempHint = $"LibreHardwareMonitor 初始化失败：{lhm.Error}";
            }
        }));
    }

    private void OnStatusChanged(string status)
    {
        _dispatcher.BeginInvoke(new Action(() => StatusText = status));
    }

    private void OnNetworkUpdated(NetworkStats stats)
    {
        _dispatcher.BeginInvoke(new Action(() =>
        {
            NetworkStats = stats;
            NetworkAvailable = stats.PingAvailable || stats.TrafficAvailable;
            NetworkError = stats.LastError ?? string.Empty;
            NetworkInterfaceText = stats.InterfaceName;
            PingAverageText = stats.LatencyAverageMs.HasValue ? $"{stats.LatencyAverageMs.Value:F0} ms" : "--";
            PingMinText = stats.LatencyMinMs.HasValue ? $"{stats.LatencyMinMs.Value:F0} ms" : "--";
            PingMaxText = stats.LatencyMaxMs.HasValue ? $"{stats.LatencyMaxMs.Value:F0} ms" : "--";
            PacketLossText = stats.PingAvailable ? $"{stats.PacketLossPercent:F1} %" : "--";
            DownloadText = stats.TrafficAvailable ? FormatBytes(stats.DownloadBytesPerSecond) : "--";
            UploadText = stats.TrafficAvailable ? FormatBytes(stats.UploadBytesPerSecond) : "--";
            NetworkStatusText = stats.PingAvailable
                ? $"网络 · {stats.LatencyAverageMs?.ToString("F0") ?? "--"} ms · {stats.InterfaceName}"
                : stats.TrafficAvailable
                    ? $"网络 · {stats.InterfaceName}（延迟不可用）"
                    : "网络 · 不可用";

            _latencyHistory.Add(stats.LatencyAverageMs ?? double.NaN);
            _downloadHistory.Add(stats.TrafficAvailable ? stats.DownloadBytesPerSecond : double.NaN);
            LatencySeries = _latencyHistory.ToArray();
            DownloadSeries = _downloadHistory.ToArray();

            UpdateRow(MetricKind.NetworkLatency, PingAverageText, "NetworkMonitor");
            UpdateRow(MetricKind.DownloadSpeed, DownloadText, "NetworkMonitor");
            RebuildValues();
        }));
    }

    private void OnFrameStatsUpdated(FrameStats stats)
    {
        _dispatcher.BeginInvoke(new Action(() =>
        {
            FrameStats = stats;
            FpsAvailable = stats.IsAvailable;
            FpsError = stats.LastError ?? string.Empty;
            FpsText = stats.Fps > 0 ? $"{stats.Fps:F0}" : "--";
            FrameTimeText = stats.FrameTimeMs > 0 ? $"{stats.FrameTimeMs:F1} ms" : "--";
            AverageFpsText = stats.AverageFps > 0 ? $"{stats.AverageFps:F1}" : "--";
            MinFpsText = stats.MinFps > 0 ? $"{stats.MinFps:F1}" : "--";
            OnePercentLowText = stats.OnePercentLow > 0 ? $"{stats.OnePercentLow:F1}" : "--";
            PointOnePercentLowText = stats.PointOnePercentLow > 0 ? $"{stats.PointOnePercentLow:F1}" : "--";
            FpsSeries = stats.FpsHistory;

            _fpsHistory.Add(stats.Fps > 0 ? stats.Fps : double.NaN);
            UpdateRow(MetricKind.FrameRate, FpsText, "ETW Present");
            RebuildValues();
        }));
    }

    private void OnMcServerPingUpdated(MinecraftServerStats stats)
    {
        _dispatcher.BeginInvoke(new Action(() =>
        {
            McServerStats = stats;
            McServerHighLatency = stats.HighLatency;
            RebuildValues();
        }));
    }

    private void OnGameTimeUpdated(GameTimeStats stats)
    {
        _dispatcher.BeginInvoke(new Action(() =>
        {
            GameStats = stats;
            GameSessionText = MetricFormatter.FormatDuration(stats.SessionSeconds);
            GameTodayText = MetricFormatter.FormatDuration(stats.TodaySeconds);
            GameTotalText = MetricFormatter.FormatDuration(stats.TotalSeconds);
            GameName = string.IsNullOrWhiteSpace(stats.DisplayName)
                ? "未检测到游戏"
                : stats.DisplayName;
            GameStatusText = stats.IsRunning
                ? stats.IsPaused ? "后台暂停" : stats.IsForeground ? "游戏中" : "后台计时"
                : "等待绑定进程";
            GameLimitExceeded = stats.LimitExceeded;
            GameWarning = stats.WarningReached;

            UpdateRow(MetricKind.GameTime, GameSessionText, "GameTime");
            RebuildValues();
        }));
    }

    private void OnInputUpdated(InputSnapshot snapshot)
    {
        _dispatcher.BeginInvoke(new Action(() =>
        {
            CurrentInput = snapshot;
            KeyStateUpdated?.Invoke();
        }));
    }

    private void OnGameChanged(GameProcessInfo? info)
    {
        _dispatcher.BeginInvoke(new Action(() =>
        {
            CurrentGame = info;
            if (info is not null)
            {
                GameName = info.DisplayName;
                GameStatusText = info.IsForeground ? "游戏中" : "后台运行";
            }

            KeyStateUpdated?.Invoke();
        }));
    }

    private void OnSettingsApplied()
    {
        _dispatcher.BeginInvoke(new Action(() =>
        {
            RefreshSettingsSummary();
            TelemetryUpdated?.Invoke();
        }));
    }

    public void RefreshSettingsSummaryPublic() => RefreshSettingsSummary();

    private void RefreshSettingsSummary()
    {
        ActivePresetName = ActivePreset.Name;
        ChartRefreshText = $"{Settings.Charts.RefreshMs / 1000.0:F1} s";
        ChartHistoryText = $"{Settings.Charts.HistorySeconds} s";
    }

    private void ApplyHardwareFrame(MonitorFrame frame)
    {
        var snapshot = frame.Snapshot;

        var cpuUsage = snapshot.Get(MetricKind.CpuUsage);
        var cpuTemp = snapshot.Get(MetricKind.CpuTemperature);
        CpuUsagePercent = cpuUsage ?? 0;
        CpuUsageText = FormatNumber(cpuUsage);
        CpuTempText = cpuTemp.HasValue ? $"{cpuTemp.Value:F0} °C" : "N/A";
        CpuTempAvailable = cpuTemp.HasValue;
        CpuSourceText = ShortName(snapshot.SourceOf(MetricKind.CpuUsage));
        CpuSeries = frame.HistoryOf(MetricKind.CpuUsage);

        CpuTempHint = cpuTemp.HasValue
            ? $"来源：{snapshot.SourceOf(MetricKind.CpuTemperature)}"
            : !CanLoadDriver
                ? "CPU 温度需要 LHM 内核驱动；当前令牌缺少 SeLoadDriverPrivilege。请以完整管理员身份运行。"
                : "LHM 未返回 CPU 温度传感器（可能被 HVCI、易受攻击驱动阻止列表或 OEM BIOS 限制）。";

        var gpuUsage = snapshot.Get(MetricKind.GpuUsage);
        var gpuTemp = snapshot.Get(MetricKind.GpuTemperature);
        var gpuFan = snapshot.Get(MetricKind.GpuFanPercent);
        var vramUsed = snapshot.Get(MetricKind.GpuMemoryUsed);
        var vramTotal = snapshot.Get(MetricKind.GpuMemoryTotal);

        GpuUsagePercent = gpuUsage ?? 0;
        GpuUsageText = FormatNumber(gpuUsage);
        GpuTempText = gpuTemp.HasValue ? $"{gpuTemp.Value:F0} °C" : "--";
        GpuFanPercent = gpuFan ?? 0;
        GpuFanText = gpuFan.HasValue ? $"{gpuFan.Value:F0} %" : "--";
        VramText = FormatVram(vramUsed, vramTotal);
        GpuSourceText = ShortName(snapshot.SourceOf(MetricKind.GpuUsage));
        GpuSeries = frame.HistoryOf(MetricKind.GpuUsage);
        GpuTempSeries = frame.HistoryOf(MetricKind.GpuTemperature);

        var memoryPercent = snapshot.Get(MetricKind.MemoryUsage);
        var memoryUsed = snapshot.Get(MetricKind.MemoryUsed);
        var memoryTotal = snapshot.Get(MetricKind.MemoryTotal);

        MemoryPercent = memoryPercent ?? 0;
        MemoryUsageText = FormatNumber(memoryPercent);
        MemoryUsedText = memoryUsed.HasValue ? $"{memoryUsed.Value / 1024.0:F1} GB" : "--";
        MemoryTotalText = memoryTotal.HasValue ? $"/ {memoryTotal.Value / 1024.0:F1} GB" : string.Empty;
        MemorySourceText = ShortName(snapshot.SourceOf(MetricKind.MemoryUsage));
        MemorySeries = frame.HistoryOf(MetricKind.MemoryUsage);

        var systemFan = snapshot.Get(MetricKind.CpuFanRpm)
                        ?? snapshot.Get(MetricKind.SystemFanRpm);
        var systemFanSource = snapshot.SourceOf(MetricKind.CpuFanRpm)
                              ?? snapshot.SourceOf(MetricKind.SystemFanRpm);
        SystemFanText = systemFan.HasValue ? $"{systemFan.Value:N0} RPM" : "--";
        SystemFanSourceText = ShortName(systemFanSource);

        UpdateRow(MetricKind.CpuUsage, FormatPercent(cpuUsage), snapshot.SourceOf(MetricKind.CpuUsage));
        UpdateRow(MetricKind.CpuTemperature, cpuTemp.HasValue ? $"{cpuTemp.Value:F0} °C" : "--", snapshot.SourceOf(MetricKind.CpuTemperature));
        var battery = snapshot.Get(MetricKind.BatteryPercent);
        var diskUsage = snapshot.Get(MetricKind.DiskUsage);
        var audioVolume = snapshot.Get(MetricKind.AudioVolume);
        UpdateRow(MetricKind.BatteryPercent, battery.HasValue ? $"{battery.Value:F0}%" : "--", snapshot.SourceOf(MetricKind.BatteryPercent));
        UpdateRow(MetricKind.DiskUsage, diskUsage.HasValue ? $"{diskUsage.Value:F0}%" : "--", snapshot.SourceOf(MetricKind.DiskUsage));
        UpdateRow(MetricKind.AudioVolume, audioVolume.HasValue ? $"{audioVolume.Value:F0}%" : "--", snapshot.SourceOf(MetricKind.AudioVolume));
        var javaMem = JavaProcessMemoryUsedMb();
        UpdateRow(MetricKind.JavaMemoryUsed, javaMem.HasValue ? $"{javaMem.Value / 1024.0:F1} GB" : "--", "JAVA");
        UpdateRow(MetricKind.GpuUsage, FormatPercent(gpuUsage), snapshot.SourceOf(MetricKind.GpuUsage));
        UpdateRow(MetricKind.GpuTemperature, gpuTemp.HasValue ? $"{gpuTemp.Value:F0} °C" : "--", snapshot.SourceOf(MetricKind.GpuTemperature));
        UpdateRow(MetricKind.GpuMemoryUsed, FormatShortVram(vramUsed, vramTotal), snapshot.SourceOf(MetricKind.GpuMemoryUsed));
        UpdateRow(MetricKind.GpuFanPercent, gpuFan.HasValue ? $"{gpuFan.Value:F0} %" : "--", snapshot.SourceOf(MetricKind.GpuFanPercent));
        UpdateRow(MetricKind.MemoryUsage, FormatShortMemory(memoryPercent, memoryUsed), snapshot.SourceOf(MetricKind.MemoryUsage));
        UpdateRow(MetricKind.SystemFanRpm, SystemFanText, systemFanSource);

        _hardwareValues = snapshot.Values.ToDictionary(
            item => item.Key,
            item => (double?)item.Value.Value);

        IsLive = true;
        StatusDetail = $"{DateTime.Now:HH:mm:ss} · {snapshot.Values.Count} 项有效";

        RebuildValues();
    }

    private IReadOnlyDictionary<MetricKind, double?> _hardwareValues =
        new Dictionary<MetricKind, double?>();

    private void RebuildValues()
    {
        var values = new Dictionary<MetricKind, double?>(_hardwareValues)
        {
            [MetricKind.FrameRate] = FrameStats.IsAvailable && FrameStats.Fps > 0 ? FrameStats.Fps : null,
            [MetricKind.FrameTime] = FrameStats.IsAvailable && FrameStats.FrameTimeMs > 0 ? FrameStats.FrameTimeMs : null,
            [MetricKind.AverageFps] = FrameStats.IsAvailable && FrameStats.AverageFps > 0 ? FrameStats.AverageFps : null,
            [MetricKind.MinFps] = FrameStats.IsAvailable && FrameStats.MinFps > 0 ? FrameStats.MinFps : null,
            [MetricKind.OnePercentLow] = FrameStats.IsAvailable && FrameStats.OnePercentLow > 0 ? FrameStats.OnePercentLow : null,
            [MetricKind.ZeroPointOnePercentLow] = FrameStats.IsAvailable && FrameStats.PointOnePercentLow > 0
                ? FrameStats.PointOnePercentLow
                : null,
            [MetricKind.NetworkLatency] = NetworkStats.PingAvailable ? NetworkStats.LatencyAverageMs : null,
            [MetricKind.PacketLoss] = NetworkStats.PingAvailable ? NetworkStats.PacketLossPercent : null,
            [MetricKind.DownloadSpeed] = NetworkStats.TrafficAvailable ? NetworkStats.DownloadBytesPerSecond : null,
            [MetricKind.UploadSpeed] = NetworkStats.TrafficAvailable ? NetworkStats.UploadBytesPerSecond : null,
            [MetricKind.GameTime] = GameStats.IsRunning ? GameStats.SessionSeconds : 0,
            [MetricKind.TodayGameTime] = GameStats.TodaySeconds,
            [MetricKind.TotalGameTime] = GameStats.TotalSeconds,

            // 【新增】Minecraft Java 进程内存（工作集）+ 系统可用内存近似。
            [MetricKind.JavaMemoryUsed] = JavaProcessMemoryUsedMb(),
            [MetricKind.JavaMemoryRemaining] = IsMcProcess() ? AvailableMemoryMb() : null,
            [MetricKind.MinecraftServerPing] = McServerStats.LatencyMs,
        };

        Values = values;
        AlertLevels = _services.Alerts.Evaluate(values);
        ActiveAlertCount = AlertLevels.Values.Count(level => level != AlertLevel.None);
        AlertSummaryText = ActiveAlertCount == 0 ? "正常" : $"{ActiveAlertCount} 项告警";

        if ((DateTime.UtcNow - _lastTelemetryUtc).TotalSeconds >= 1)
        {
            _lastTelemetryUtc = DateTime.UtcNow;
            _services.Telemetry.Add(new TelemetrySample(DateTime.Now, values));
        }

        TelemetryUpdated?.Invoke();
    }

    private void UpdateRow(MetricKind kind, string valueText, string? source)
    {
        if (_rows.TryGetValue(kind, out var row))
        {
            row.Update(valueText, ShortName(source));
        }
    }

    private bool IsMcProcess()
    {
        var name = _currentGame?.ProcessName;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        return name.StartsWith("javaw", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("java", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("Minecraft.Windows", StringComparison.OrdinalIgnoreCase);
    }

    private double? JavaProcessMemoryUsedMb()
    {
        if (!IsMcProcess())
        {
            return null;
        }

        var bytes = _services.Processes.CurrentWorkingSetBytes;
        return bytes > 0 ? bytes / (1024.0 * 1024.0) : null;
    }

    private double? AvailableMemoryMb()
    {
        _hardwareValues.TryGetValue(MetricKind.MemoryUsed, out var used);
        _hardwareValues.TryGetValue(MetricKind.MemoryTotal, out var total);
        return total.HasValue && used.HasValue ? total - used : null;
    }

    private void UpdateAdminState()
    {
        if (!IsElevated)
        {
            AdminText = "标准权限 · 温度可能不可用";
            AdminHealthy = false;
        }
        else if (!CanLoadDriver)
        {
            AdminText = "管理员令牌受限 · 内核驱动未加载";
            AdminHealthy = false;
        }
        else
        {
            AdminText = "管理员 · 温度传感器就绪";
            AdminHealthy = true;
        }
    }

    private static string FormatNumber(double? value, string format = "F0") =>
        value.HasValue ? value.Value.ToString(format, Inv) : "--";

    private static string FormatPercent(double? value) =>
        value.HasValue ? $"{value.Value:F0}%" : "--";

    private static string FormatVram(double? used, double? total)
    {
        if (used.HasValue && total.HasValue && total.Value > 0)
        {
            return $"{used.Value / 1024.0:F1} / {total.Value / 1024.0:F1} GB";
        }

        return used.HasValue ? $"{used.Value / 1024.0:F1} GB" : "--";
    }

    private static string FormatShortVram(double? used, double? total)
    {
        if (used.HasValue && total.HasValue && total.Value > 0)
        {
            return $"{used.Value / 1024.0:F1}/{total.Value / 1024.0:F1} GB";
        }

        return used.HasValue ? $"{used.Value / 1024.0:F1} GB" : "--";
    }

    private static string FormatShortMemory(double? percent, double? used)
    {
        if (percent.HasValue && used.HasValue)
        {
            return $"{percent.Value:F0}% · {used.Value / 1024.0:F1} GB";
        }

        return FormatPercent(percent);
    }

    private static string FormatBytes(double bytesPerSecond)
    {
        var (value, unit) = MetricFormatter.Format(
            MetricKind.DownloadSpeed,
            bytesPerSecond,
            showUnit: true);
        return $"{value} {unit}";
    }

    private static string ShortName(string? name) => name switch
    {
        null => "—",
        "LibreHardwareMonitor" => "LHM",
        "NVML (NVIDIA)" => "NVML",
        "Windows GlobalMemoryStatusEx" => "Win32",
        "Windows GetSystemTimes" => "Win32",
        "NetworkMonitor" => "NET",
        "GameTime" => "GAME",
        "ETW Present" => "ETW",
        _ => name,
    };
}
