using System.Text.Json;
using System.Text.Json.Serialization;
using GlassTunnel.Core.Metrics;

namespace GlassTunnel.Core.Configuration;

/// <summary>
/// Phase 2 新增：配置与预设持久化。
///
/// 设计原则：
/// - 配置文件损坏时不崩溃：备份坏文件，回退默认配置；
/// - 写入使用临时文件 + Move，避免半截 JSON；
/// - 导入预设做结构校验，失败返回明确错误；
/// - 所有数值在加载时 clamp 到安全范围。
/// </summary>
public sealed class SettingsService
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _gate = new();
    private readonly string _settingsPath;
    private bool _persistenceAvailable;

    public SettingsService(string? baseDirectory = null)
    {
        // 【修复】以前 LocalAppData 不可写时会反复回退到 %TEMP%\GlassTunnel；
        // 但本机环境连 Temp 也被 ACL 拒绝，导致未处理异常弹窗。
        // 现在由 AppPaths 实际写入探针，按 LocalAppData → AppData → 程序目录 → Temp 依次选择。
        if (baseDirectory is null)
        {
            BaseDirectory = AppPaths.ResolveDataDirectory(out _persistenceAvailable);
        }
        else
        {
            BaseDirectory = baseDirectory;
            _persistenceAvailable = AppPaths.IsWritable(baseDirectory);
        }

        _settingsPath = Path.Combine(BaseDirectory, "settings.json");
        Current = DefaultSettings.Create();
    }

    /// <summary>配置目录是否真的可写；false 时只在内存中运行，不弹异常。</summary>
    public bool CanPersist => _persistenceAvailable;

    public string BaseDirectory { get; }

    public string SettingsPath => _settingsPath;

    public AppSettings Current { get; private set; }

    public event Action? Changed;

    public AppSettings Load()
    {
        lock (_gate)
        {
            if (!_persistenceAvailable)
            {
                Current = DefaultSettings.Create();
                LastLoadError = $"配置目录不可写：{BaseDirectory}（本次仅内存运行）";
                return Current;
            }

            try
            {
                Directory.CreateDirectory(BaseDirectory);

                if (!File.Exists(_settingsPath))
                {
                    Current = DefaultSettings.Create();
                    SaveInternal();
                    return Current;
                }

                var json = File.ReadAllText(_settingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
                             ?? DefaultSettings.Create();

                Current = Normalize(loaded);
                SaveInternal();
                return Current;
            }
            catch (Exception ex)
            {
                BackupBrokenFile();
                Current = DefaultSettings.Create();
                try
                {
                    SaveInternal();
                }
                catch
                {
                    // 只读目录等极端情况：内存配置仍然可用。
                }

                LastLoadError = ex.Message;
                return Current;
            }
        }
    }

    public string? LastLoadError { get; private set; }

    public void Save()
    {
        lock (_gate)
        {
            SaveInternal();
        }

        Changed?.Invoke();
    }

    public HudPreset CreatePreset(string name = "新预设")
    {
        var preset = DefaultSettings.CreateBuiltInPresets()[1].Clone(name);
        preset.Name = name;
        preset.ProcessNames.Clear();
        preset.Id = Guid.NewGuid().ToString("N");

        lock (_gate)
        {
            Current.Presets.Add(preset);
            SaveInternal();
        }

        Changed?.Invoke();
        return preset;
    }

    public HudPreset? ClonePreset(string id, string? newName = null)
    {
        lock (_gate)
        {
            var source = Current.FindPreset(id);
            if (source is null)
            {
                return null;
            }

            var clone = source.Clone(newName);
            Current.Presets.Add(clone);
            SaveInternal();
            Changed?.Invoke();
            return clone;
        }
    }

    public bool DeletePreset(string id)
    {
        lock (_gate)
        {
            if (Current.Presets.Count <= 1)
            {
                return false;
            }

            var preset = Current.FindPreset(id);
            if (preset is null)
            {
                return false;
            }

            Current.Presets.Remove(preset);
            if (string.Equals(Current.ActivePresetId, id, StringComparison.OrdinalIgnoreCase))
            {
                Current.ActivePresetId = Current.Presets[0].Id;
            }

            if (string.Equals(Current.DefaultPresetId, id, StringComparison.OrdinalIgnoreCase))
            {
                Current.DefaultPresetId = Current.Presets[0].Id;
            }

            SaveInternal();
            Changed?.Invoke();
            return true;
        }
    }

    public void SetActivePreset(string id)
    {
        lock (_gate)
        {
            if (Current.FindPreset(id) is null)
            {
                return;
            }

            Current.ActivePresetId = id;
            SaveInternal();
        }

        Changed?.Invoke();
    }

    public void ExportPreset(string id, string path)
    {
        var preset = Current.FindPreset(id)
                     ?? throw new InvalidOperationException("找不到要导出的预设。");

        ValidatePreset(preset, throwOnError: true);

        var json = JsonSerializer.Serialize(preset, JsonOptions);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, json);
    }

    public HudPreset ImportPreset(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("预设文件不存在。", path);
        }

        var json = File.ReadAllText(path);
        var preset = JsonSerializer.Deserialize<HudPreset>(json, JsonOptions)
                     ?? throw new InvalidDataException("JSON 内容为空或格式不正确。");

        ValidatePreset(preset, throwOnError: true);

        preset.Id = Guid.NewGuid().ToString("N");
        preset.IsBuiltIn = false;
        preset.Name = string.IsNullOrWhiteSpace(preset.Name) ? "导入预设" : preset.Name.Trim();
        if (Current.Presets.Any(item => string.Equals(item.Name, preset.Name, StringComparison.OrdinalIgnoreCase)))
        {
            preset.Name += "（导入）";
        }

        NormalizePreset(preset);

        lock (_gate)
        {
            Current.Presets.Add(preset);
            SaveInternal();
        }

        Changed?.Invoke();
        return preset;
    }

    public void ResetBuiltInPresets()
    {
        lock (_gate)
        {
            var fresh = DefaultSettings.CreateBuiltInPresets();
            foreach (var builtIn in fresh)
            {
                var index = Current.Presets.FindIndex(item =>
                    string.Equals(item.Id, builtIn.Id, StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                {
                    Current.Presets[index] = builtIn;
                }
                else
                {
                    Current.Presets.Add(builtIn);
                }
            }

            if (Current.FindPreset(Current.ActivePresetId) is null)
            {
                Current.ActivePresetId = Current.Presets[0].Id;
            }

            SaveInternal();
        }

        Changed?.Invoke();
    }

    public void ValidatePreset(HudPreset preset, bool throwOnError)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(preset.Name))
        {
            errors.Add("预设名称不能为空。");
        }

        if (preset.Metrics is null || preset.Metrics.Count == 0)
        {
            errors.Add("预设缺少 metrics 数组。");
        }

        if (preset.Appearance is null)
        {
            errors.Add("预设缺少 appearance 节点。");
        }

        if (preset.KeyHud is null)
        {
            errors.Add("预设缺少 keyHud 节点。");
        }

        if (preset.ProcessNames is null)
        {
            errors.Add("预设的 processNames 不能为 null。");
        }

        if (errors.Count > 0 && throwOnError)
        {
            throw new InvalidDataException(string.Join(Environment.NewLine, errors));
        }
    }

    private void SaveInternal()
    {
        // 【修复】写配置失败不再向 UI 线程抛 UnauthorizedAccessException。
        // 配置目录被 ACL/安全软件锁住时，程序继续以内存配置运行。
        if (!_persistenceAvailable)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(BaseDirectory);
            NormalizeInPlace(Current);

            var tmp = _settingsPath + ".tmp";
            var json = JsonSerializer.Serialize(Current, JsonOptions);
            File.WriteAllText(tmp, json);
            File.Move(tmp, _settingsPath, overwrite: true);
        }
        catch (Exception ex)
        {
            _persistenceAvailable = false;
            LastLoadError = $"配置保存失败，已切换为仅内存模式：{ex.Message}";
        }
    }

    private void BackupBrokenFile()
    {
        if (!_persistenceAvailable)
        {
            return;
        }

        try
        {
            if (File.Exists(_settingsPath))
            {
                var backup = Path.Combine(
                    BaseDirectory,
                    $"settings.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                File.Copy(_settingsPath, backup, overwrite: true);
            }
        }
        catch
        {
            // 备份失败不影响恢复默认配置。
        }
    }

    private AppSettings Normalize(AppSettings settings)
    {
        settings.Presets ??= new List<HudPreset>();
        settings.Presets.RemoveAll(preset => preset is null);

        if (settings.Presets.Count == 0)
        {
            settings.Presets = DefaultSettings.CreateBuiltInPresets();
        }

        // 只在上次保存缺失内置预设时补回；SaveInternal 不会重复补，以尊重用户删除。
        foreach (var builtIn in DefaultSettings.CreateBuiltInPresets())
        {
            if (settings.Presets.All(item =>
                    !string.Equals(item.Id, builtIn.Id, StringComparison.OrdinalIgnoreCase)))
            {
                settings.Presets.Add(builtIn);
            }
        }

        NormalizeInPlace(settings);

        // 【修复】旧版内置 MC 预设缺少 Java 内存 / 服务器延迟 / 1% Low 等 MC 项；
        // 一次性迁移只打开这些开关，不覆盖用户对其它字段的自定义。
        if (settings.SchemaVersion < 3)
        {
            var mc = settings.FindPreset(DefaultSettings.MinecraftPresetId);
            if (mc is not null)
            {
                foreach (var kind in new[]
                         {
                             MetricKind.AverageFps,
                             MetricKind.OnePercentLow,
                             MetricKind.ZeroPointOnePercentLow,
                             MetricKind.JavaMemoryUsed,
                             MetricKind.JavaMemoryRemaining,
                             MetricKind.NetworkLatency,
                             MetricKind.PacketLoss,
                             MetricKind.MinecraftServerPing,
                         })
                {
                    var item = mc.Metrics.FirstOrDefault(metric => metric.Kind == kind);
                    if (item is not null)
                    {
                        item.Enabled = true;
                    }
                }

                if (mc.KeyHud.Y < 420)
                {
                    mc.KeyHud.Y = 470;
                }
            }

            settings.SchemaVersion = 3;
        }

        return settings;
    }

    private void NormalizeInPlace(AppSettings settings)
    {
        settings.Presets ??= new List<HudPreset>();
        if (settings.Presets.Count == 0)
        {
            settings.Presets = DefaultSettings.CreateBuiltInPresets();
        }

        foreach (var preset in settings.Presets)
        {
            if (preset is not null)
            {
                NormalizePreset(preset);
            }
        }

        if (settings.FindPreset(settings.ActivePresetId) is null)
        {
            settings.ActivePresetId = settings.Presets[0].Id;
        }

        if (settings.FindPreset(settings.DefaultPresetId) is null)
        {
            settings.DefaultPresetId = settings.ActivePresetId;
        }

        settings.Network ??= new NetworkSettings();
        settings.Network.PingIntervalSeconds = Math.Clamp(settings.Network.PingIntervalSeconds, 1, 60);
        settings.Network.PingTimeoutMs = Math.Clamp(settings.Network.PingTimeoutMs, 100, 10_000);
        settings.Network.PingRetryCount = Math.Clamp(settings.Network.PingRetryCount, 0, 5);
        settings.Network.KeepLastLatencySeconds = Math.Clamp(settings.Network.KeepLastLatencySeconds, 1, 300);
        settings.GameTime ??= new GameTimeSettings();
        settings.Charts ??= new ChartSettings();
        settings.Charts.RefreshMs = Math.Clamp(settings.Charts.RefreshMs, 100, 2000);
        settings.HardwareRefreshMs = Math.Clamp(settings.HardwareRefreshMs, 250, 2000);
        if (settings.PerformanceMode is not ("Performance" or "Balanced" or "Visual"))
        {
            settings.PerformanceMode = "Balanced";
        }
        settings.Charts.HistorySeconds = settings.Charts.HistorySeconds switch
        {
            <= 10 => 10,
            <= 30 => 30,
            <= 60 => 60,
            _ => 300,
        };
        settings.Charts.Series ??= new List<ChartSeriesSettings>();
        settings.Charts.Series = settings.Charts.Series
            .Where(item => item is not null)
            .ToList();
        settings.Alerts.Rules = settings.Alerts.Rules
            .Where(item => item is not null)
            .ToList();

        settings.Alerts ??= new AlertSettings();
        settings.Alerts.Rules ??= new List<AlertRule>();
        settings.Theme ??= new ThemeSettings();
        if (settings.Theme.ThemeMode is not ("Dark" or "Light"))
        {
            settings.Theme.ThemeMode = "Dark";
        }

        settings.Theme.BlurStrength = Math.Clamp(settings.Theme.BlurStrength, 0, 100);
        settings.Theme.Brightness = Math.Clamp(settings.Theme.Brightness, 0, 200);
        settings.Overlay ??= new OverlaySettings();
        settings.Overlay.AutoRetryIntervalSeconds = Math.Clamp(settings.Overlay.AutoRetryIntervalSeconds, 1, 60);
        if (settings.Overlay.TopmostLevel is not ("Normal" or "Aggressive"))
        {
            settings.Overlay.TopmostLevel = "Aggressive";
        }
        settings.Tray ??= new TraySettings();
        settings.Minecraft ??= new MinecraftSettings();
        settings.Hotkeys ??= new HotkeySettings();
        settings.Tunnel ??= new TunnelSettings();
        settings.Tunnel.ServerPort = Math.Clamp(settings.Tunnel.ServerPort, 1, 65535);
        settings.Tunnel.BandwidthKbps = Math.Clamp(settings.Tunnel.BandwidthKbps, 0, 1_000_000);
        settings.Tunnel.AutoReconnectCount = Math.Clamp(settings.Tunnel.AutoReconnectCount, 0, 100);
        settings.Tunnel.KeepAliveSeconds = Math.Clamp(settings.Tunnel.KeepAliveSeconds, 1, 300);
        settings.McLaunchConfigs ??= new List<McLaunchConfig>();
        settings.McLaunchConfigs = settings.McLaunchConfigs
            .Where(config => config is not null && !string.IsNullOrWhiteSpace(config.Name))
            .ToList();
        settings.Ai ??= new AiSettings();
        settings.Ai.BaseUrl = string.IsNullOrWhiteSpace(settings.Ai.BaseUrl)
            ? "https://api.openai.com/v1"
            : settings.Ai.BaseUrl.Trim().TrimEnd('/');
        settings.Ai.Model = string.IsNullOrWhiteSpace(settings.Ai.Model)
            ? "gpt-4o-mini"
            : settings.Ai.Model.Trim();
        if (string.IsNullOrWhiteSpace(settings.Ai.SystemPrompt))
        {
            settings.Ai.SystemPrompt =
                "你是 GlassTunnel（只读 Windows 游戏工具箱）的桌面助手。回答用中文，简洁。";
        }

        settings.Plugins ??= new List<PluginManifest>();
        settings.Plugins = settings.Plugins
            .Where(plugin => plugin is not null && !string.IsNullOrWhiteSpace(plugin.Name))
            .ToList();
        if (string.IsNullOrWhiteSpace(settings.PluginDirectory))
        {
            settings.PluginDirectory = Path.Combine(BaseDirectory, "plugins");
        }
        settings.Minecraft.HighLatencyMs = Math.Clamp(settings.Minecraft.HighLatencyMs, 1, 5000);
        settings.Minecraft.PingIntervalSeconds = Math.Clamp(settings.Minecraft.PingIntervalSeconds, 1, 60);
        settings.ToolLinks ??= new List<ToolLink>();
        settings.ToolLinks = settings.ToolLinks
            .Where(link => link is not null && !string.IsNullOrWhiteSpace(link.Name))
            .ToList();

        if (string.IsNullOrWhiteSpace(settings.ScreenshotDirectory))
        {
            settings.ScreenshotDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                "GlassTunnel");
        }
    }

    private static void NormalizePreset(HudPreset preset)
    {
        preset.Appearance ??= new HudAppearance();
        preset.KeyHud ??= new KeyHudSettings();
        preset.Metrics ??= new List<HudMetricSettings>();
        preset.ProcessNames ??= new List<string>();

        preset.Appearance.FontSize = Math.Clamp(preset.Appearance.FontSize, 8, 48);
        preset.Appearance.BorderThickness = Math.Clamp(preset.Appearance.BorderThickness, 0, 8);
        preset.Appearance.CornerRadius = Math.Clamp(preset.Appearance.CornerRadius, 0, 40);
        preset.Appearance.Padding = Math.Clamp(preset.Appearance.Padding, 0, 40);
        preset.Appearance.BackgroundOpacity = Math.Clamp(preset.Appearance.BackgroundOpacity, 0, 1);
        preset.Appearance.FpsGraphHeight = Math.Clamp(preset.Appearance.FpsGraphHeight, 0, 120);
        preset.Appearance.GlassStrength = Math.Clamp(preset.Appearance.GlassStrength, 0, 100);
        preset.Appearance.SnapStrength = Math.Clamp(preset.Appearance.SnapStrength, 0, 60);
        preset.Appearance.TextShadowBlur = Math.Clamp(preset.Appearance.TextShadowBlur, 0, 24);
        preset.Appearance.TextOutlineOpacity = Math.Clamp(preset.Appearance.TextOutlineOpacity, 0, 1);
        preset.Appearance.Scale = Math.Clamp(preset.Appearance.Scale, 0.5, 2.0);
        preset.Appearance.GlowStrength = Math.Clamp(preset.Appearance.GlowStrength, 0, 40);
        preset.Appearance.CollapsedGroups ??= new List<string>();

        preset.KeyHud.FontSize = Math.Clamp(preset.KeyHud.FontSize, 7, 36);
        preset.KeyHud.BorderThickness = Math.Clamp(preset.KeyHud.BorderThickness, 0, 8);
        preset.KeyHud.CornerRadius = Math.Clamp(preset.KeyHud.CornerRadius, 0, 30);
        preset.KeyHud.BackgroundOpacity = Math.Clamp(preset.KeyHud.BackgroundOpacity, 0, 1);
        preset.KeyHud.CooldownMs = Math.Clamp(preset.KeyHud.CooldownMs, 0, 2000);
        preset.KeyHud.GlassStrength = Math.Clamp(preset.KeyHud.GlassStrength, 0, 100);
        preset.KeyHud.Scale = Math.Clamp(preset.KeyHud.Scale, 0.5, 2.0);
        preset.KeyHud.GlowStrength = Math.Clamp(preset.KeyHud.GlowStrength, 0, 40);

        // 补齐新增指标，避免旧配置文件缺少新指标。
        foreach (var definition in MetricCatalog.All)
        {
            if (preset.Metrics.All(item => item.Kind != definition.Kind))
            {
                preset.Metrics.Add(new HudMetricSettings
                {
                    Kind = definition.Kind,
                    Enabled = false,
                    Label = definition.DisplayName,
                    Order = preset.Metrics.Count,
                });
            }
        }

        preset.Metrics = preset.Metrics
            .Where(item => item is not null && Enum.IsDefined(item.Kind))
            .OrderBy(item => item.Order)
            .ToList();

        preset.KeyHud.Keys ??= new List<KeyBindingSettings>();
        preset.KeyHud.Keys = preset.KeyHud.Keys
            .Where(item => item is not null && !string.IsNullOrWhiteSpace(item.Id))
            .OrderBy(item => item.Order)
            .ToList();
        if (preset.KeyHud.Keys.Count == 0)
        {
            preset.KeyHud.Keys = DefaultSettings.CreateKeyHudSettings().Keys;
        }
    }
}
