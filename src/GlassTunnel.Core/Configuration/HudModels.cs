using GlassTunnel.Core.Metrics;

namespace GlassTunnel.Core.Configuration;

/// <summary>
/// Phase 2 新增：HUD 外观。颜色统一使用 #RRGGBB / #AARRGGBB 字符串，
/// 便于 JSON 导入导出，也方便用户在设置里直接输入色值。
/// </summary>
public sealed class HudAppearance
{
    public string FontFamily { get; set; } = "Microsoft YaHei UI";
    public double FontSize { get; set; } = 14;
    public string TextColor { get; set; } = "#F4F8FF";
    public string BackgroundColor { get; set; } = "#0B1019";
    public double BackgroundOpacity { get; set; } = 0.78;
    public bool ShowBackground { get; set; } = true;
    public string BorderColor { get; set; } = "#26FFFFFF";
    public double BorderThickness { get; set; } = 1;
    public double CornerRadius { get; set; } = 12;
    public double Padding { get; set; } = 10;
    public double LineSpacing { get; set; } = 4;

    /// <summary>Left / Center / Right。</summary>
    public string Alignment { get; set; } = "Left";

    /// <summary>Vertical / Horizontal。</summary>
    public string Orientation { get; set; } = "Vertical";

    public bool Compact { get; set; }
    public double X { get; set; } = 32;
    public double Y { get; set; } = 120;
    public int MonitorIndex { get; set; }
    public bool SnapToEdges { get; set; } = true;
    public bool ShowFpsGraph { get; set; } = true;
    public double FpsGraphHeight { get; set; } = 34;

    /// <summary>【新增】HUD 布局模式：Block=整块面板（原有）；Free=每项独立定位。</summary>
    public string LayoutMode { get; set; } = "Block";

    /// <summary>【新增】Free 模式下是否开启边缘/项目间吸附。</summary>
    public bool SnapEnabled { get; set; } = true;

    /// <summary>【新增】吸附阈值（像素）。</summary>
    public double SnapStrength { get; set; } = 12;

    /// <summary>【新增】HUD 液态玻璃强度 0-100：0=近乎透明，100=明显磨砂。</summary>
    public double GlassStrength { get; set; } = 70;

    /// <summary>【新增】HUD 文字描边/阴影，保证亮暗场景都清晰。</summary>
    public bool TextOutline { get; set; } = true;

    public string TextOutlineColor { get; set; } = "#000000";
    public double TextOutlineOpacity { get; set; } = 0.55;
    public double TextShadowBlur { get; set; } = 2;

    /// <summary>【新增】HUD 背景模式：Glass=磨砂玻璃（默认）/Solid=纯色/None=无背景/OutlineText=仅描边文字。</summary>
    public string BackgroundMode { get; set; } = "Glass";

    /// <summary>【新增】HUD 整体缩放（0.5–2.0），不用逐个改字号。</summary>
    public double Scale { get; set; } = 1.0;

    /// <summary>【Phase 4】HUD 柔和外光晕强度（0-40，0=关闭）。</summary>
    public double GlowStrength { get; set; }

    /// <summary>【Phase 4】HUD 表层微光高光（静态）；流动动画后续。</summary>
    public bool Shine { get; set; }

    /// <summary>【新增】折叠的分组名；该分组在 HUD 里只显示标题、不显示条目。</summary>
    public List<string> CollapsedGroups { get; set; } = new();
}

/// <summary>单条监控指标的显示配置；Order 越小越靠前。</summary>
public sealed class HudMetricSettings
{
    public MetricKind Kind { get; set; }
    public bool Enabled { get; set; } = true;
    public string Label { get; set; } = string.Empty;
    public int Order { get; set; }
    public string Group { get; set; } = string.Empty;
    public double FontSize { get; set; }
    public string FontFamily { get; set; } = string.Empty;
    public string TextColor { get; set; } = string.Empty;
    public string WarningColor { get; set; } = "#FFC46B";
    public string DangerColor { get; set; } = "#FF6B81";
    public double Opacity { get; set; } = 1;
    public bool ShowUnit { get; set; } = true;
    public string UnitOverride { get; set; } = string.Empty;

    /// <summary>【新增】显示模式：Text=文字（默认）/Bar=模组风格可视化条（能量/流体/容量条）。</summary>
    public string DisplayMode { get; set; } = "Text";

    /// <summary>【新增】条颜色。</summary>
    public string BarColor { get; set; } = "#5EE7FF";

    /// <summary>【新增】条满值；0 表示使用该指标默认范围上限。</summary>
    public double BarMax { get; set; }

    // ===== 【新增】独立定位（仅 LayoutMode=Free 时生效）=====

    /// <summary>独立 X 坐标；null 表示交给自动布局（避免 double.NaN 无法 JSON 序列化）。</summary>
    public double? X { get; set; }

    /// <summary>独立 Y 坐标；null 表示交给自动布局。</summary>
    public double? Y { get; set; }

    /// <summary>是否锁定该项位置，锁定后编辑模式下不可拖动。</summary>
    public bool Locked { get; set; }
}

public sealed class KeyBindingSettings
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public int Order { get; set; }
}

/// <summary>按键 HUD 的独立配置。位置与主 HUD 分开保存。</summary>
public sealed class KeyHudSettings
{
    public double X { get; set; } = 32;
    public double Y { get; set; } = 420;
    public int MonitorIndex { get; set; }
    public string Orientation { get; set; } = "Horizontal";
    public bool Compact { get; set; } = true;
    public string FontFamily { get; set; } = "Microsoft YaHei UI";
    public double FontSize { get; set; } = 13;
    public string TextColor { get; set; } = "#F4F8FF";
    public string BackgroundColor { get; set; } = "#0B1019";
    public double BackgroundOpacity { get; set; } = 0.72;
    public string BorderColor { get; set; } = "#26FFFFFF";
    public double BorderThickness { get; set; } = 1;
    public double CornerRadius { get; set; } = 8;
    public string PressedColor { get; set; } = "#5EE7FF";
    public string PressedTextColor { get; set; } = "#06121A";
    public bool Cooldown { get; set; } = true;
    public int CooldownMs { get; set; } = 120;
    public bool ShowMouse { get; set; } = true;
    public bool ShowWheel { get; set; } = true;
    public List<KeyBindingSettings> Keys { get; set; } = new();

    /// <summary>【新增】按键 HUD 液态玻璃强度 0-100。</summary>
    public double GlassStrength { get; set; } = 70;

    /// <summary>【新增】按键文字描边。</summary>
    public bool TextOutline { get; set; } = true;

    public string TextOutlineColor { get; set; } = "#000000";

    /// <summary>【新增】按键 HUD 背景模式（Glass/Solid/None/OutlineText）。</summary>
    public string BackgroundMode { get; set; } = "Glass";

    /// <summary>【新增】按键 HUD 整体缩放。</summary>
    public double Scale { get; set; } = 1.0;

    /// <summary>【Phase 4】按键 HUD 外光晕强度（0-40）。</summary>
    public double GlowStrength { get; set; }
}

/// <summary>一套可导入导出的 HUD 预设。</summary>
public sealed class HudPreset
{
    public int SchemaVersion { get; set; } = 2;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "新预设";
    public bool IsBuiltIn { get; set; }
    public string Description { get; set; } = string.Empty;
    public List<string> ProcessNames { get; set; } = new();
    public bool RequireForeground { get; set; } = true;
    public string DefaultGroup { get; set; } = "性能";
    public HudAppearance Appearance { get; set; } = new();
    public KeyHudSettings KeyHud { get; set; } = new();
    public List<HudMetricSettings> Metrics { get; set; } = new();

    public HudPreset Clone(string? newName = null)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this);
        var clone = System.Text.Json.JsonSerializer.Deserialize<HudPreset>(json)
                    ?? new HudPreset();
        clone.Id = Guid.NewGuid().ToString("N");
        clone.IsBuiltIn = false;
        clone.Name = newName ?? $"{Name} 副本";
        return clone;
    }
}

public sealed class NetworkSettings
{
    public bool Enabled { get; set; } = true;
    public bool PingEnabled { get; set; } = true;
    public bool TrafficEnabled { get; set; } = true;
    public string PingTarget { get; set; } = "223.5.5.5";
    public int PingIntervalSeconds { get; set; } = 2;
    public int PingTimeoutMs { get; set; } = 1000;

    /// <summary>【新增】单次 Ping 失败后的额外重试次数（0 表示不重试）。</summary>
    public int PingRetryCount { get; set; } = 1;

    /// <summary>【新增】Ping 失败后短暂保留上一次有效延迟，避免数字频繁消失。</summary>
    public bool KeepLastLatencyOnFailure { get; set; } = true;

    /// <summary>【新增】保留上一次有效延迟的秒数；超过后延迟显示 --。</summary>
    public int KeepLastLatencySeconds { get; set; } = 10;

    /// <summary>【新增】是否把每次 Ping 的结果/耗时/失败原因写入日志。</summary>
    public bool VerbosePingLog { get; set; } = true;

    public string InterfaceId { get; set; } = string.Empty;
    public double WarningLatencyMs { get; set; } = 80;
    public double DangerLatencyMs { get; set; } = 150;
    public double WarningPacketLossPercent { get; set; } = 2;
    public double DangerPacketLossPercent { get; set; } = 10;
    public double WarningDownloadBytesPerSecond { get; set; }
    public double DangerDownloadBytesPerSecond { get; set; }
}

public sealed class GameTimeSettings
{
    public bool Enabled { get; set; } = true;
    public bool PauseInBackground { get; set; } = true;
    public bool ContinueInBackground { get; set; }
    public double DailyLimitMinutes { get; set; }
    public double WarningMinutes { get; set; }
    public bool LogSessions { get; set; } = true;
}

public sealed class ChartSeriesSettings
{
    public MetricKind Kind { get; set; }
    public bool Enabled { get; set; } = true;
    public string Color { get; set; } = "#5EE7FF";
}

public sealed class ChartSettings
{
    public int RefreshMs { get; set; } = 1000;
    public int HistorySeconds { get; set; } = 60;
    public bool ShowGrid { get; set; } = true;
    public double GridOpacity { get; set; } = 0.08;
    public List<ChartSeriesSettings> Series { get; set; } = new();
}

public sealed class AlertRule
{
    public MetricKind Kind { get; set; }
    public bool Enabled { get; set; } = true;
    public double Warning { get; set; }
    public double Danger { get; set; }
    public bool Blink { get; set; }
}

public sealed class AlertSettings
{
    public bool Enabled { get; set; } = true;
    public bool Silence { get; set; }
    public bool BlinkByDefault { get; set; } = true;
    public bool LogEnabled { get; set; } = true;
    public List<AlertRule> Rules { get; set; } = new();
}

public sealed class ThemeSettings
{
    public string Name { get; set; } = "默认暗色";
    public double BlurStrength { get; set; } = 70;
    public double Brightness { get; set; } = 100;
    public string AccentColor { get; set; } = "#5EE7FF";

    /// <summary>【新增】应用壳主题模式：Dark=深色玻璃（默认）/Light=浅色玻璃（预留）。</summary>
    public string ThemeMode { get; set; } = "Dark";

    /// <summary>【Phase 4】启动入场动画（淡入 + 滑入，400–700ms），关闭则直接显示。</summary>
    public bool EnableEntryAnimation { get; set; } = true;
}

public sealed class OverlaySettings
{
    public bool Enabled { get; set; }
    public bool SafeDesktopPreview { get; set; } = true;
    public bool Topmost { get; set; } = true;
    public bool HideWhenGameInactive { get; set; } = true;
    public int MonitorIndex { get; set; }
    public bool ShowMetricHud { get; set; } = true;

    /// <summary>【新增】覆盖层异常时自动重试（丢失/未渲染/被遮挡时重建）。</summary>
    public bool AutoRetryEnabled { get; set; } = true;

    /// <summary>【新增】自动重试间隔（秒）；重试只写日志，不弹窗刷屏。</summary>
    public int AutoRetryIntervalSeconds { get; set; } = 5;

    /// <summary>【新增】HUD 置顶等级：Normal=普通置顶；Aggressive=尽量顶层（每秒重新置顶）。</summary>
    public string TopmostLevel { get; set; } = "Aggressive";
}

public sealed class TraySettings
{
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    public bool CloseToTray { get; set; } = true;
}

/// <summary>【新增】全局快捷键配置（格式如 Ctrl+Alt+H，可留空关闭单个）。</summary>
public sealed class HotkeySettings
{
    public bool Enabled { get; set; } = true;
    public string ToggleHud { get; set; } = string.Empty;
    public string CaptureSnapshot { get; set; } = string.Empty;
    public string ToggleSilentMode { get; set; } = string.Empty;
    public string PauseTimer { get; set; } = string.Empty;
}

/// <summary>【AI】OpenAI 兼容接口设置。API Key 通过 DPAPI 单独保存在 ai.key。</summary>
public sealed class AiSettings
{
    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string Model { get; set; } = "gpt-4o-mini";
    public string SystemPrompt { get; set; } =
        "你是 GlassTunnel（只读 Windows 游戏工具箱）的桌面助手。回答用中文，简洁。";
    public bool AllowScreen { get; set; }
}

/// <summary>【Phase 4】插件贡献的一个动作。</summary>
public sealed class PluginAction
{
    /// <summary>OpenUrl / ShowMessage / OpenDownloader / OpenMcToolbox / OpenTunnel / ToggleHud。</summary>
    public string Type { get; set; } = "ShowMessage";
    public string Label { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
}

/// <summary>【Phase 4】插件贡献的游戏识别规则。</summary>
public sealed class PluginGameRule
{
    public string ProcessNames { get; set; } = string.Empty; // 逗号分隔
    public string PresetId { get; set; } = string.Empty;
}

/// <summary>
/// 【Phase 4】插件清单（.gtoolplugin 即此 JSON）。
/// 采用“配置化”插件：不执行任意脚本，天然隔离、无沙箱逃逸、无崩溃风险。
/// 危险权限（改系统文件/驱动/内存/网络攻击）在格式层面不存在。
/// </summary>
public sealed class PluginManifest
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0";
    public string Description { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public List<PluginAction> Actions { get; set; } = new();
    public List<PluginGameRule> GameRules { get; set; } = new();
}

/// <summary>【Phase 4】一条 MC 启动配置。</summary>
public sealed class McLaunchConfig
{
    public string Name { get; set; } = string.Empty;
    public string Command { get; set; } = string.Empty;
    public string Args { get; set; } = string.Empty;
}

/// <summary>【Phase 4】局域网组网隧道配置。</summary>
public sealed class TunnelSettings
{
    public bool Enabled { get; set; } = true;
    public int ServerPort { get; set; } = 25566;
    public string ConnectionKey { get; set; } = string.Empty;
    public bool Encrypt { get; set; }
    public bool LimitBandwidth { get; set; }
    public int BandwidthKbps { get; set; } = 1024;
    public int AutoReconnectCount { get; set; } = 3;
    public int KeepAliveSeconds { get; set; } = 10;
}

/// <summary>【新增】Minecraft 专属选项。</summary>
public sealed class MinecraftSettings
{
    /// <summary>录播干净模式：关闭 HUD 告警闪烁，只保留稳定数据。</summary>
    public bool CleanRecordingMode { get; set; }

    /// <summary>MC 运行时自动降低 HUD 刷新频率（预留，后续接入刷新分组）。</summary>
    public bool AutoLowerRefreshWhileRunning { get; set; } = true;

    /// <summary>【新增】MC 服务器地址（可单独填写，用于服务器延迟）。</summary>
    public string ServerAddress { get; set; } = string.Empty;

    /// <summary>【新增】服务器高延迟阈值（ms），超过则 HUD 醒目提示。</summary>
    public double HighLatencyMs { get; set; } = 150;

    /// <summary>【新增】服务器 Ping 间隔（秒）。</summary>
    public int PingIntervalSeconds { get; set; } = 2;
}

/// <summary>Phase 2 的总配置根。和预设分开保存，预设可以单独导出。</summary>
public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 3;
    public string ActivePresetId { get; set; } = string.Empty;
    public string DefaultPresetId { get; set; } = string.Empty;
    public bool KeyHudEnabled { get; set; } = true;

    /// <summary>【新增】静默模式：一键隐藏全部 HUD，后台继续采集。</summary>
    public bool SilentMode { get; set; }

    public TemperatureUnit TemperatureUnit { get; set; } = TemperatureUnit.Celsius;
    public string Language { get; set; } = "zh-CN";
    public string ScreenshotDirectory { get; set; } = string.Empty;
    public List<HudPreset> Presets { get; set; } = new();
    public NetworkSettings Network { get; set; } = new();
    public GameTimeSettings GameTime { get; set; } = new();
    public ChartSettings Charts { get; set; } = new();

    /// <summary>【新增】硬件采样间隔（ms，250–2000）。与帧率（ETW 事件驱动）、网络 Ping 间隔分开。</summary>
    public int HardwareRefreshMs { get; set; } = 1000;

    /// <summary>【新增】性能预设：Performance=性能优先 / Balanced=均衡 / Visual=视觉极致。</summary>
    public string PerformanceMode { get; set; } = "Balanced";
    public AlertSettings Alerts { get; set; } = new();
    public ThemeSettings Theme { get; set; } = new();
    public OverlaySettings Overlay { get; set; } = new();
    public TraySettings Tray { get; set; } = new();
    public MinecraftSettings Minecraft { get; set; } = new();
    public HotkeySettings Hotkeys { get; set; } = new();
    public TunnelSettings Tunnel { get; set; } = new();

    /// <summary>【Phase 4】MC 快捷启动配置列表。</summary>
    public List<McLaunchConfig> McLaunchConfigs { get; set; } = new();

    /// <summary>【Phase 4】已安装插件清单。</summary>
    public List<PluginManifest> Plugins { get; set; } = new();

    /// <summary>【Phase 4】一键暂停全部插件。</summary>
    public bool PluginsPaused { get; set; }

    /// <summary>【Phase 4】插件自动加载 / 安全校验 / 存放目录。</summary>
    public bool PluginsAutoLoad { get; set; } = true;
    public bool PluginSecurityCheck { get; set; } = true;
    public string PluginDirectory { get; set; } = string.Empty;

    /// <summary>【AI】OpenAI 兼容接口配置（Key 单独用 DPAPI 存储，不进 JSON）。</summary>
    public AiSettings Ai { get; set; } = new();

    /// <summary>【Phase 4】启动时自动检查 GitHub 更新。</summary>
    public bool AutoCheckUpdates { get; set; } = true;

    /// <summary>【Phase 4】游戏识别库开关。</summary>
    public bool GameRecognitionEnabled { get; set; } = true;

    /// <summary>【Phase 4】识别到游戏后自动切换预设。</summary>
    public bool AutoSwitchPreset { get; set; } = true;

    /// <summary>【新增】用户自定义的游戏工具链接列表。</summary>
    public List<ToolLink> ToolLinks { get; set; } = new();

    public HudPreset? FindPreset(string? id) =>
        Presets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
}
