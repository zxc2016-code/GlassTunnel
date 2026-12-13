using GlassMonitor.Core.Metrics;

namespace GlassMonitor.Core.Configuration;

/// <summary>
/// Phase 2 默认配置与 3 套内置预设。
/// 预设只描述“怎么显示”，不会修改任何硬件状态。
/// </summary>
public static class DefaultSettings
{
    public const string MinecraftPresetId = "builtin-minecraft";
    public const string AaaPresetId = "builtin-aaa";
    public const string CompetitivePresetId = "builtin-competitive";

    public static AppSettings Create()
    {
        var presets = new List<HudPreset>
        {
            CreateMinecraftPreset(),
            CreateAaaPreset(),
            CreateCompetitivePreset(),
        };

        return new AppSettings
        {
            // 默认用“3A 单机通用”，Minecraft/竞技预设由用户绑定后自动切换。
            ActivePresetId = presets[1].Id,
            DefaultPresetId = presets[1].Id,
            KeyHudEnabled = true,
            Presets = presets,
            Network = new NetworkSettings(),
            GameTime = new GameTimeSettings(),
            Charts = CreateChartSettings(),
            Alerts = CreateAlertSettings(),
            Theme = new ThemeSettings(),
            Overlay = new OverlaySettings
            {
                Enabled = false,
                SafeDesktopPreview = true,
            },
            Tray = new TraySettings(),
            ScreenshotDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                "GlassMonitor"),
        };
    }

    public static List<HudPreset> CreateBuiltInPresets() => new()
    {
        CreateMinecraftPreset(),
        CreateAaaPreset(),
        CreateCompetitivePreset(),
    };

    private static HudPreset CreateMinecraftPreset()
    {
        var preset = BasePreset(
            MinecraftPresetId,
            "Minecraft 专用",
            "绿色高对比、只保留 MC 常用按键，适合 Java 版无边框窗口。");

        preset.ProcessNames = new List<string> { "javaw.exe", "java.exe", "minecraft.exe", "Minecraft.Windows" };
        preset.Appearance.BackgroundColor = "#0B1712";
        preset.Appearance.BackgroundOpacity = 0.72;
        preset.Appearance.BorderColor = "#3A5EF2B0";
        preset.Appearance.TextColor = "#EAFFF6";
        preset.Appearance.X = 24;
        preset.Appearance.Y = 24;
        preset.Appearance.FontSize = 15;
        preset.Appearance.ShowFpsGraph = true;
        preset.KeyHud.X = 24;
        preset.KeyHud.Y = 470;
        preset.KeyHud.PressedColor = "#5EF2B0";
        preset.KeyHud.PressedTextColor = "#04120B";
        preset.KeyHud.Compact = true;

        SetEnabled(preset, true,
            MetricKind.FrameRate,
            MetricKind.FrameTime,
            MetricKind.AverageFps,
            MetricKind.OnePercentLow,
            MetricKind.ZeroPointOnePercentLow,
            MetricKind.CpuUsage,
            MetricKind.CpuTemperature,
            MetricKind.GpuUsage,
            MetricKind.GpuTemperature,
            MetricKind.GpuMemoryUsed,
            MetricKind.MemoryUsage,
            MetricKind.JavaMemoryUsed,
            MetricKind.JavaMemoryRemaining,
            MetricKind.NetworkLatency,
            MetricKind.PacketLoss,
            MetricKind.MinecraftServerPing,
            MetricKind.GameTime);

        SetMetricLabel(preset, MetricKind.FrameRate, "FPS");
        SetMetricLabel(preset, MetricKind.FrameTime, "帧时间");
        SetMetricLabel(preset, MetricKind.AverageFps, "平均帧");
        SetMetricLabel(preset, MetricKind.OnePercentLow, "1% Low");
        SetMetricLabel(preset, MetricKind.ZeroPointOnePercentLow, "0.1% Low");
        SetMetricLabel(preset, MetricKind.CpuUsage, "CPU");
        SetMetricLabel(preset, MetricKind.CpuTemperature, "CPU 温度");
        SetMetricLabel(preset, MetricKind.GpuUsage, "GPU");
        SetMetricLabel(preset, MetricKind.GpuTemperature, "GPU 温度");
        SetMetricLabel(preset, MetricKind.GpuMemoryUsed, "显存");
        SetMetricLabel(preset, MetricKind.MemoryUsage, "内存");
        SetMetricLabel(preset, MetricKind.JavaMemoryUsed, "Java 内存");
        SetMetricLabel(preset, MetricKind.JavaMemoryRemaining, "Java 可用");
        SetMetricLabel(preset, MetricKind.NetworkLatency, "网络延迟");
        SetMetricLabel(preset, MetricKind.PacketLoss, "丢包");
        SetMetricLabel(preset, MetricKind.MinecraftServerPing, "服务器延迟");
        SetMetricLabel(preset, MetricKind.GameTime, "游戏时长");

        SetKeys(preset, "W", "A", "S", "D", "Space", "Shift", "Ctrl", "LMB", "RMB");
        return preset;
    }

    private static HudPreset CreateAaaPreset()
    {
        var preset = BasePreset(
            AaaPresetId,
            "3A 单机通用",
            "青色为主、信息完整，适合大多数单机大作。");

        preset.ProcessNames = new List<string>();
        preset.Appearance.BackgroundColor = "#0B1019";
        preset.Appearance.BackgroundOpacity = 0.74;
        preset.Appearance.BorderColor = "#335EE7FF";
        preset.Appearance.X = 32;
        preset.Appearance.Y = 40;
        preset.Appearance.FontSize = 14;
        preset.KeyHud.X = 32;
        preset.KeyHud.Y = 430;
        preset.KeyHud.PressedColor = "#5EE7FF";
        preset.KeyHud.PressedTextColor = "#06121A";

        SetEnabled(preset, true,
            MetricKind.FrameRate,
            MetricKind.FrameTime,
            MetricKind.AverageFps,
            MetricKind.OnePercentLow,
            MetricKind.CpuUsage,
            MetricKind.CpuTemperature,
            MetricKind.GpuUsage,
            MetricKind.GpuTemperature,
            MetricKind.GpuMemoryUsed,
            MetricKind.MemoryUsage,
            MetricKind.GameTime,
            MetricKind.TodayGameTime);

        SetKeys(preset, "W", "A", "S", "D", "Space", "Shift", "Ctrl", "E", "R", "Tab", "LMB", "RMB");
        return preset;
    }

    private static HudPreset CreateCompetitivePreset()
    {
        var preset = BasePreset(
            CompetitivePresetId,
            "竞技 FPS",
            "紫色紧凑排版，突出帧率、1% Low、延迟和丢包。");

        preset.ProcessNames = new List<string>();
        preset.Appearance.BackgroundColor = "#0D0A19";
        preset.Appearance.BackgroundOpacity = 0.7;
        preset.Appearance.BorderColor = "#44A78BFA";
        preset.Appearance.X = 32;
        preset.Appearance.Y = 32;
        preset.Appearance.FontSize = 13;
        preset.Appearance.Compact = true;
        preset.Appearance.FpsGraphHeight = 28;
        preset.KeyHud.X = 32;
        preset.KeyHud.Y = 420;
        preset.KeyHud.FontSize = 12;
        preset.KeyHud.PressedColor = "#A78BFA";
        preset.KeyHud.PressedTextColor = "#0A0618";

        SetEnabled(preset, true,
            MetricKind.FrameRate,
            MetricKind.FrameTime,
            MetricKind.AverageFps,
            MetricKind.OnePercentLow,
            MetricKind.ZeroPointOnePercentLow,
            MetricKind.CpuUsage,
            MetricKind.CpuTemperature,
            MetricKind.GpuUsage,
            MetricKind.GpuTemperature,
            MetricKind.NetworkLatency,
            MetricKind.PacketLoss,
            MetricKind.GameTime);

        SetKeys(preset, "W", "A", "S", "D", "Space", "Shift", "Ctrl", "Alt", "Tab", "E", "R", "LMB", "RMB");
        return preset;
    }

    private static HudPreset BasePreset(string id, string name, string description)
    {
        var preset = new HudPreset
        {
            Id = id,
            Name = name,
            IsBuiltIn = true,
            Description = description,
            Appearance = new HudAppearance(),
            KeyHud = CreateKeyHudSettings(),
            Metrics = MetricCatalog.All
                .Select((definition, index) => new HudMetricSettings
                {
                    Kind = definition.Kind,
                    Enabled = false,
                    Label = definition.DisplayName,
                    Order = index,
                    Group = GroupName(definition.Category),
                })
                .ToList(),
        };

        return preset;
    }

    public static KeyHudSettings CreateKeyHudSettings()
    {
        var keys = new[]
        {
            ("W", "W"), ("A", "A"), ("S", "S"), ("D", "D"),
            ("Space", "SPACE"), ("Shift", "SHIFT"), ("Ctrl", "CTRL"), ("Alt", "ALT"),
            ("Tab", "TAB"), ("E", "E"), ("R", "R"),
            ("LMB", "LMB"), ("RMB", "RMB"), ("WheelUp", "滚轮↑"), ("WheelDown", "滚轮↓"),
        };

        return new KeyHudSettings
        {
            Keys = keys.Select((item, index) => new KeyBindingSettings
            {
                Id = item.Item1,
                Label = item.Item2,
                Enabled = true,
                Order = index,
            }).ToList(),
        };
    }

    private static void SetEnabled(HudPreset preset, bool enabled, params MetricKind[] kinds)
    {
        var set = kinds.ToHashSet();
        foreach (var metric in preset.Metrics)
        {
            metric.Enabled = set.Contains(metric.Kind);
        }
    }

    private static void SetMetricLabel(HudPreset preset, MetricKind kind, string label)
    {
        var metric = preset.Metrics.FirstOrDefault(item => item.Kind == kind);
        if (metric is not null)
        {
            metric.Label = label;
        }
    }

    private static void SetKeys(HudPreset preset, params string[] enabledIds)
    {
        var set = enabledIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in preset.KeyHud.Keys)
        {
            key.Enabled = set.Contains(key.Id);
        }
    }

    private static ChartSettings CreateChartSettings()
    {
        return new ChartSettings
        {
            RefreshMs = 1000,
            HistorySeconds = 60,
            ShowGrid = true,
            GridOpacity = 0.08,
            Series = new List<ChartSeriesSettings>
            {
                new() { Kind = MetricKind.FrameRate, Enabled = true, Color = "#5EF2B0" },
                new() { Kind = MetricKind.GpuTemperature, Enabled = true, Color = "#A78BFA" },
                new() { Kind = MetricKind.CpuUsage, Enabled = true, Color = "#5EE7FF" },
                new() { Kind = MetricKind.DownloadSpeed, Enabled = false, Color = "#FFC46B" },
                new() { Kind = MetricKind.NetworkLatency, Enabled = false, Color = "#FF6B81" },
            },
        };
    }

    private static AlertSettings CreateAlertSettings()
    {
        return new AlertSettings
        {
            Enabled = true,
            BlinkByDefault = true,
            LogEnabled = true,
            Rules = new List<AlertRule>
            {
                new() { Kind = MetricKind.CpuTemperature, Warning = 80, Danger = 90, Enabled = true },
                new() { Kind = MetricKind.GpuTemperature, Warning = 80, Danger = 90, Enabled = true },
                new() { Kind = MetricKind.MemoryUsage, Warning = 85, Danger = 95, Enabled = true },
                new() { Kind = MetricKind.NetworkLatency, Warning = 80, Danger = 150, Enabled = true },
                new() { Kind = MetricKind.PacketLoss, Warning = 2, Danger = 10, Enabled = true },
            },
        };
    }

    private static string GroupName(MetricCategory category) => category switch
    {
        MetricCategory.Cpu => "处理器",
        MetricCategory.Gpu => "显卡",
        MetricCategory.Memory => "内存",
        MetricCategory.Fan => "风扇",
        MetricCategory.FrameRate => "帧率",
        MetricCategory.Network => "网络",
        MetricCategory.GameTime => "时长",
        _ => "其它",
    };
}
