using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using GlassMonitor.App.Services;
using GlassMonitor.App.Windows;
using GlassMonitor.Core.Configuration;
using GlassMonitor.Core.Metrics;
using GlassMonitor.Core.Monitoring;
using Microsoft.Win32;

namespace GlassMonitor.App.ViewModels;

public sealed class NetworkInterfaceOption
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;

    public override string ToString() => Name;
}

public sealed class MonitorOption
{
    public int Index { get; init; }
    public string Name { get; init; } = string.Empty;

    public override string ToString() => Name;
}

/// <summary>
/// Phase 2 新增：设置窗口 ViewModel。
/// 直接编辑 AppSettings / HudPreset 对象，点击“保存”后统一写盘；
/// 导入预设、删除、复制等操作会立即保存并刷新列表。
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly MainViewModel _main;
    private readonly HudManager _hud;
    private HudPreset? _selectedPreset;
    private string _processBindingText = string.Empty;
    private string _statusMessage = "修改后点击“保存并应用”。";
    private GameTimeRecord? _selectedGameRecord;
    private string _temperatureUnitText = "Celsius";
    private string _language = "zh-CN";
    private ChartsWindow? _chartsWindow;

    public SettingsViewModel(AppServices services, MainViewModel main, HudManager hud)
    {
        _services = services;
        _main = main;
        _hud = hud;

        Presets = new ObservableCollection<HudPreset>(services.Current.Presets);
        Metrics = new ObservableCollection<HudMetricSettings>();
        KeyBindings = new ObservableCollection<KeyBindingSettings>();
        AlertRules = new ObservableCollection<AlertRule>(services.Current.Alerts.Rules);
        ChartSeries = new ObservableCollection<ChartSeriesSettings>(services.Current.Charts.Series);
        NetworkInterfaces = new ObservableCollection<NetworkInterfaceOption>
        {
            new() { Id = string.Empty, Name = "自动选择（推荐）" },
        };
        foreach (var nic in NetworkMonitor.GetInterfaces())
        {
            NetworkInterfaces.Add(new NetworkInterfaceOption
            {
                Id = nic.Id,
                Name = string.IsNullOrWhiteSpace(nic.Description) ? nic.Name : nic.Description,
            });
        }
        GameRecords = new ObservableCollection<GameTimeRecord>();
        RefreshGameRecords();

        _temperatureUnitText = services.Current.TemperatureUnit.ToString();
        _language = services.Current.Language;
        SelectedPreset = Presets.FirstOrDefault(preset =>
                              string.Equals(preset.Id, services.Current.ActivePresetId, StringComparison.OrdinalIgnoreCase))
                          ?? Presets.FirstOrDefault();

        NewPresetCommand = new RelayCommand(NewPreset);
        CopyPresetCommand = new RelayCommand(CopyPreset, () => SelectedPreset is not null);
        DeletePresetCommand = new RelayCommand(DeletePreset, () => SelectedPreset is not null && Presets.Count > 1);
        ImportPresetCommand = new RelayCommand(ImportPreset);
        PickExeCommand = new RelayCommand(PickExe);
        ExportPresetCommand = new RelayCommand(ExportPreset, () => SelectedPreset is not null);
        ResetBuiltInsCommand = new RelayCommand(ResetBuiltIns);
        ActivatePresetCommand = new RelayCommand(ActivateSelected, () => SelectedPreset is not null);
        SetDefaultPresetCommand = new RelayCommand(SetDefaultPreset, () => SelectedPreset is not null);
        PreviewCommand = new RelayCommand(PreviewSelected, () => SelectedPreset is not null);
        OpenLayoutEditorCommand = new RelayCommand(OpenLayoutEditor, () => SelectedPreset is not null);
        ResetHudPositionsCommand = new RelayCommand(ResetHudPositions, () => SelectedPreset is not null);
        ApplyPaletteCommand = new RelayCommand(ApplyPalette, () => SelectedPreset is not null);
        SaveCommand = new RelayCommand(SaveAndApply);
        MoveMetricUpCommand = new RelayCommand(() => MoveMetric(-1), () => SelectedMetric is not null);
        MoveMetricDownCommand = new RelayCommand(() => MoveMetric(1), () => SelectedMetric is not null);
        AddAlertRuleCommand = new RelayCommand(AddAlertRule);
        AddChartSeriesCommand = new RelayCommand(AddChartSeries);
        OpenChartsCommand = new RelayCommand(OpenCharts);
        ExportCsvCommand = new RelayCommand(ExportCsv);
        CaptureSnapshotCommand = new RelayCommand(CaptureSnapshot);
        BrowseScreenshotCommand = new RelayCommand(BrowseScreenshot);
        ResetSelectedGameCommand = new RelayCommand(ResetSelectedGame, () => SelectedGameRecord is not null);
        ResetAllGameCommand = new RelayCommand(ResetAllGame, () => GameRecords.Count > 0);
    }

    public ObservableCollection<HudPreset> Presets { get; }
    public ObservableCollection<HudMetricSettings> Metrics { get; }
    public ObservableCollection<KeyBindingSettings> KeyBindings { get; }
    public ObservableCollection<AlertRule> AlertRules { get; }
    public ObservableCollection<ChartSeriesSettings> ChartSeries { get; }
    public ObservableCollection<NetworkInterfaceOption> NetworkInterfaces { get; }
    public ObservableCollection<GameTimeRecord> GameRecords { get; }

    public AppSettings Settings => _services.Current;

    public MainViewModel Main => _main;

    /// <summary>【新增】内置配色方案库。</summary>
    public IReadOnlyList<ThemePalette> ThemePalettes => ThemePaletteCatalog.All;

    private ThemePalette? _selectedPalette = ThemePaletteCatalog.Find("deep-glass");

    public ThemePalette? SelectedPalette
    {
        get => _selectedPalette;
        set => SetProperty(ref _selectedPalette, value);
    }

    public HudPreset? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (!SetProperty(ref _selectedPreset, value))
            {
                return;
            }

            RefreshPresetCollections();
            OnPropertyChanged(nameof(Appearance));
            OnPropertyChanged(nameof(KeyHud));
            OnPropertyChanged(nameof(CollapsedGroupsText));
        }
    }

    /// <summary>【新增】折叠分组（逗号分隔），对应 HUD 中只显示标题的分组。</summary>
    public string CollapsedGroupsText
    {
        get => SelectedPreset?.Appearance.CollapsedGroups is { } groups
            ? string.Join(", ", groups)
            : string.Empty;
        set
        {
            if (SelectedPreset is null)
            {
                return;
            }

            SelectedPreset.Appearance.CollapsedGroups = (value ?? string.Empty)
                .Split(new[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            OnPropertyChanged(nameof(CollapsedGroupsText));
            OnPropertyChanged(nameof(Appearance));
        }
    }

    public HudMetricSettings? SelectedMetric { get; set; }

    public HudAppearance? Appearance => SelectedPreset?.Appearance;

    public KeyHudSettings? KeyHud => SelectedPreset?.KeyHud;

    public string ProcessBindingText
    {
        get => _processBindingText;
        set
        {
            if (!SetProperty(ref _processBindingText, value) || SelectedPreset is null)
            {
                return;
            }

            SelectedPreset.ProcessNames = value
                .Split(new[] { ',', ';', '，', '；', '\n', '\r' },
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public GameTimeRecord? SelectedGameRecord
    {
        get => _selectedGameRecord;
        set => SetProperty(ref _selectedGameRecord, value);
    }

    public string TemperatureUnitText
    {
        get => _temperatureUnitText;
        set
        {
            if (!SetProperty(ref _temperatureUnitText, value))
            {
                return;
            }

            Settings.TemperatureUnit = string.Equals(value, "Fahrenheit", StringComparison.OrdinalIgnoreCase)
                ? TemperatureUnit.Fahrenheit
                : TemperatureUnit.Celsius;
        }
    }

    public IReadOnlyList<string> TemperatureUnits { get; } = new[] { "Celsius", "Fahrenheit" };

    public IReadOnlyList<string> Alignments { get; } = new[] { "Left", "Center", "Right" };

    public IReadOnlyList<string> Orientations { get; } = new[] { "Vertical", "Horizontal" };

    public IReadOnlyList<MonitorOption> Monitors { get; } = CreateMonitors();

    private static IReadOnlyList<MonitorOption> CreateMonitors()
    {
        var monitors = new List<MonitorOption>();
        try
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            for (var i = 0; i < screens.Length; i++)
            {
                monitors.Add(new MonitorOption
                {
                    Index = i,
                    Name = $"显示器 {i + 1} · {screens[i].Bounds.Width}×{screens[i].Bounds.Height}" +
                           (screens[i].Primary ? "（主屏）" : string.Empty),
                });
            }
        }
        catch
        {
            monitors.Add(new MonitorOption { Index = 0, Name = "主显示器" });
        }

        return monitors;
    }

    public string Language
    {
        get => _language;
        set => SetProperty(ref _language, value);
    }

    public IReadOnlyList<string> Languages { get; } = new[] { "zh-CN", "en-US" };

    public bool OverlayEnabled
    {
        get => Settings.Overlay.Enabled;
        set
        {
            Settings.Overlay.Enabled = value;
            OnPropertyChanged();
        }
    }

    public bool KeyHudEnabled
    {
        get => Settings.KeyHudEnabled;
        set
        {
            Settings.KeyHudEnabled = value;
            OnPropertyChanged();
        }
    }

    public RelayCommand NewPresetCommand { get; }
    public RelayCommand CopyPresetCommand { get; }
    public RelayCommand DeletePresetCommand { get; }
    public RelayCommand ImportPresetCommand { get; }
    public RelayCommand PickExeCommand { get; }
    public RelayCommand ExportPresetCommand { get; }
    public RelayCommand ResetBuiltInsCommand { get; }
    public RelayCommand ActivatePresetCommand { get; }
    public RelayCommand SetDefaultPresetCommand { get; }
    public RelayCommand PreviewCommand { get; }
    public RelayCommand OpenLayoutEditorCommand { get; }
    public RelayCommand ResetHudPositionsCommand { get; }
    public RelayCommand ApplyPaletteCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand MoveMetricUpCommand { get; }
    public RelayCommand MoveMetricDownCommand { get; }
    public RelayCommand AddAlertRuleCommand { get; }
    public RelayCommand AddChartSeriesCommand { get; }
    public RelayCommand OpenChartsCommand { get; }
    public RelayCommand ExportCsvCommand { get; }
    public RelayCommand CaptureSnapshotCommand { get; }
    public RelayCommand BrowseScreenshotCommand { get; }
    public RelayCommand ResetSelectedGameCommand { get; }
    public RelayCommand ResetAllGameCommand { get; }

    public void SaveAndApply()
    {
        try
        {
            if (SelectedPreset is not null)
            {
                SelectedPreset.Metrics = Metrics.ToList();
                SelectedPreset.KeyHud.Keys = KeyBindings.ToList();
            }

            // 网络页的延迟/丢包阈值与告警规则联动；如果用户还没手动建规则，
            // 就用网络页的值自动建一条，避免“设置了阈值但不生效”。
            EnsureNetworkRule(
                MetricKind.NetworkLatency,
                Settings.Network.WarningLatencyMs,
                Settings.Network.DangerLatencyMs);
            EnsureNetworkRule(
                MetricKind.PacketLoss,
                Settings.Network.WarningPacketLossPercent,
                Settings.Network.DangerPacketLossPercent);

            Settings.Alerts.Rules = AlertRules.ToList();
            Settings.Charts.Series = ChartSeries.ToList();
            Settings.Language = Language;

            _services.Settings.Save();
            _services.ApplyCurrentSettings();
            _main.RefreshSettingsSummaryPublic();
            _hud.Refresh();
            StatusMessage = $"已保存 · {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存失败：{ex.Message}";
        }
    }

    private void EnsureNetworkRule(MetricKind kind, double warning, double danger)
    {
        var rule = AlertRules.FirstOrDefault(item => item.Kind == kind);
        if (rule is null)
        {
            AlertRules.Add(new AlertRule
            {
                Kind = kind,
                Enabled = true,
                Warning = Math.Max(0, warning),
                Danger = Math.Max(0, danger),
                Blink = false,
            });
            return;
        }

        // 默认规则与网络页默认值一致时才跟随网络页；用户改过 Alerts 规则则保留自定义值。
        var defaultWarning = kind == MetricKind.NetworkLatency ? 80 : 2;
        var defaultDanger = kind == MetricKind.NetworkLatency ? 150 : 10;
        if (Math.Abs(rule.Warning - defaultWarning) < 0.01 &&
            Math.Abs(rule.Danger - defaultDanger) < 0.01)
        {
            rule.Warning = Math.Max(0, warning);
            rule.Danger = Math.Max(0, danger);
        }
    }

    public void RefreshGameRecords()
    {
        GameRecords.Clear();
        foreach (var record in _services.GameTime.Records)
        {
            GameRecords.Add(record);
        }
    }

    private void RefreshPresetCollections()
    {
        Metrics.Clear();
        KeyBindings.Clear();
        ProcessBindingText = string.Empty;

        if (SelectedPreset is null)
        {
            return;
        }

        foreach (var metric in SelectedPreset.Metrics.OrderBy(item => item.Order))
        {
            Metrics.Add(metric);
        }

        foreach (var key in SelectedPreset.KeyHud.Keys.OrderBy(item => item.Order))
        {
            KeyBindings.Add(key);
        }

        ProcessBindingText = string.Join(", ", SelectedPreset.ProcessNames);
    }

    private void NewPreset()
    {
        var preset = _services.Settings.CreatePreset();
        Presets.Add(preset);
        SelectedPreset = preset;
        StatusMessage = "已新建预设，记得保存。";
    }

    private void CopyPreset()
    {
        if (SelectedPreset is null)
        {
            return;
        }

        var clone = _services.Settings.ClonePreset(SelectedPreset.Id);
        if (clone is null)
        {
            return;
        }

        Presets.Add(clone);
        SelectedPreset = clone;
        StatusMessage = "已复制预设。";
    }

    private void DeletePreset()
    {
        if (SelectedPreset is null || Presets.Count <= 1)
        {
            return;
        }

        if (MessageBox.Show(
                $"确定删除预设「{SelectedPreset.Name}」？",
                "Glass Monitor",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        var id = SelectedPreset.Id;
        if (!_services.Settings.DeletePreset(id))
        {
            StatusMessage = "至少保留一套预设。";
            return;
        }

        Presets.Remove(SelectedPreset);
        SelectedPreset = Presets.FirstOrDefault();
        StatusMessage = "已删除预设。";
    }

    private void ImportPreset()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Glass Monitor 预设 (*.json)|*.json|所有文件 (*.*)|*.*",
            Title = "导入 HUD 预设",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var preset = _services.Settings.ImportPreset(dialog.FileName);
            Presets.Add(preset);
            SelectedPreset = preset;
            StatusMessage = "预设导入成功。";
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"导入失败：{ex.Message}\n\n文件没有被修改。",
                "Glass Monitor",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void PickExe()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*",
            Title = "选择要绑定的游戏 exe",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var name = Path.GetFileName(dialog.FileName);
        var existing = ProcessBindingText
            .Split(new[] { ',', ';', '，', '；' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        if (!existing.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            existing.Add(name);
            ProcessBindingText = string.Join(", ", existing);
            StatusMessage = $"已添加绑定进程：{name}";
        }
    }

    private void ExportPreset()
    {
        if (SelectedPreset is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "Glass Monitor 预设 (*.json)|*.json",
            FileName = $"{SafeFileName(SelectedPreset.Name)}.json",
            Title = "导出 HUD 预设",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            _services.Settings.ExportPreset(SelectedPreset.Id, dialog.FileName);
            StatusMessage = $"已导出到 {dialog.FileName}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"导出失败：{ex.Message}",
                "Glass Monitor",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void ResetBuiltIns()
    {
        if (MessageBox.Show(
                "用内置默认值覆盖 3 套内置预设？自定义预设不受影响。",
                "Glass Monitor",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        _services.Settings.ResetBuiltInPresets();
        Presets.Clear();
        foreach (var preset in _services.Current.Presets)
        {
            Presets.Add(preset);
        }

        SelectedPreset = Presets.FirstOrDefault();
        StatusMessage = "内置预设已重置。";
    }

    private void ActivateSelected()
    {
        if (SelectedPreset is null)
        {
            return;
        }

        _services.Settings.SetActivePreset(SelectedPreset.Id);
        StatusMessage = $"当前预设：{SelectedPreset.Name}";
    }

    private void SetDefaultPreset()
    {
        if (SelectedPreset is null)
        {
            return;
        }

        Settings.DefaultPresetId = SelectedPreset.Id;
        _services.Settings.Save();
        StatusMessage = $"默认预设：{SelectedPreset.Name}（游戏退出后回到此预设）";
    }

    private void PreviewSelected()
    {
        ActivateSelected();
        SaveAndApply();
        _hud.ShowPreview();
    }

    private void OpenLayoutEditor()
    {
        ActivateSelected();
        SaveAndApply();
        _hud.ShowPreviewInEditMode();
    }

    private void ApplyPalette()
    {
        if (SelectedPreset is null || SelectedPalette is null)
        {
            return;
        }

        var palette = SelectedPalette;
        SelectedPreset.Appearance.BackgroundColor = palette.BackgroundColor;
        SelectedPreset.Appearance.TextColor = palette.TextColor;
        SelectedPreset.Appearance.BorderColor = palette.BorderColor;
        SelectedPreset.Appearance.GlassStrength = palette.GlassStrength;
        Settings.Theme.AccentColor = palette.AccentColor;
        Settings.Theme.Name = palette.Name;

        OnPropertyChanged(nameof(Appearance));
        SaveAndApply();
        StatusMessage = $"已套用配色方案：{palette.Name}";
    }

    private void ResetHudPositions()
    {
        if (SelectedPreset is null)
        {
            return;
        }

        foreach (var metric in SelectedPreset.Metrics)
        {
            metric.X = null;
            metric.Y = null;
        }

        _services.Settings.Save();
        _hud.Refresh();
        StatusMessage = "已重置全部 HUD 项目位置（回到自动布局）。";
    }

    private void MoveMetric(int direction)
    {
        if (SelectedMetric is null)
        {
            return;
        }

        var index = Metrics.IndexOf(SelectedMetric);
        var target = index + direction;
        if (index < 0 || target < 0 || target >= Metrics.Count)
        {
            return;
        }

        Metrics.Move(index, target);
        for (var i = 0; i < Metrics.Count; i++)
        {
            Metrics[i].Order = i;
        }

        SelectedMetric = Metrics[target];
        OnPropertyChanged(nameof(SelectedMetric));
    }

    private void AddAlertRule()
    {
        AlertRules.Add(new AlertRule
        {
            Kind = MetricKind.CpuTemperature,
            Warning = 80,
            Danger = 90,
            Enabled = true,
        });
    }

    private void AddChartSeries()
    {
        ChartSeries.Add(new ChartSeriesSettings
        {
            Kind = MetricKind.FrameRate,
            Enabled = true,
            Color = "#5EE7FF",
        });
    }

    private void OpenCharts()
    {
        if (_chartsWindow is { IsVisible: true })
        {
            _chartsWindow.Activate();
            return;
        }

        _chartsWindow = new ChartsWindow(_main);
        _chartsWindow.Closed += (_, _) => _chartsWindow = null;
        _chartsWindow.Show();
        _chartsWindow.Activate();
    }

    private void ExportCsv()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv",
            FileName = $"glassmonitor-{DateTime.Now:yyyyMMdd-HHmmss}.csv",
            Title = "导出监控日志",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            _services.Telemetry.ExportCsv(dialog.FileName);
            StatusMessage = $"已导出 {dialog.FileName}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"导出失败：{ex.Message}",
                "Glass Monitor",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void CaptureSnapshot()
    {
        var path = _hud.CaptureSnapshot();
        StatusMessage = path is null
            ? "当前没有可见 HUD，请先打开桌面预览或进入游戏。"
            : $"HUD 截图已保存：{path}";
    }

    private void BrowseScreenshot()
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择 HUD 截图保存目录",
            SelectedPath = Settings.ScreenshotDirectory,
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            Settings.ScreenshotDirectory = dialog.SelectedPath;
            OnPropertyChanged(nameof(Settings));
        }
    }

    private void ResetSelectedGame()
    {
        if (SelectedGameRecord is null)
        {
            return;
        }

        _services.GameTime.ResetGame(SelectedGameRecord.ProcessName);
        RefreshGameRecords();
        StatusMessage = $"已重置 {SelectedGameRecord.ProcessName} 的时长。";
    }

    private void ResetAllGame()
    {
        if (MessageBox.Show(
                "清空全部游戏时长记录？此操作不可撤销。",
                "Glass Monitor",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        _services.GameTime.ResetAll();
        RefreshGameRecords();
        StatusMessage = "已清空全部游戏时长。";
    }

    private static string SafeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }

        return string.IsNullOrWhiteSpace(name) ? "preset" : name;
    }
}
