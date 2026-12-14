using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using GlassTunnel.App.Interop;
using GlassTunnel.App.Services;
using GlassTunnel.App.ViewModels;
using GlassTunnel.App.Windows;

namespace GlassTunnel.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly HudManager _hudManager;
    private TrayService? _tray;
    private SettingsWindow? _settingsWindow;
    private ChartsWindow? _chartsWindow;
    private ToolLinksWindow? _toolLinksWindow;
    private LogWindow? _logWindow;
    private McToolboxWindow? _mcToolboxWindow;
    private TunnelWindow? _tunnelWindow;
    private DownloaderWindow? _downloaderWindow;
    private PluginsWindow? _pluginsWindow;
    private SelfTestWindow? _selfTestWindow;
    private GamesWindow? _gamesWindow;
    private AiChatWindow? _aiWindow;
    private GlassBackdrop? _glassBackdrop;
    private HotkeyService? _hotkeys;
    private bool _disposed;
    private bool _allowClose;
    private bool _shuttingDown;
    private bool _loadingPresetCombo;

    public MainWindow()
    {
        InitializeComponent();

        var services = ((App)Application.Current).Services;
        _viewModel = new MainViewModel(services);
        _hudManager = new HudManager(_viewModel);
        _hudManager.StatusChanged += OnHudStatusChanged;
        DataContext = _viewModel;

        try
        {
            _tray = new TrayService(
                ShowMain,
                ToggleHud,
                CaptureHudSnapshot,
                () => OpenSettings(0),
                OpenDownloader,
                HandleTrayCommand,
                () => OpenSettings(4),
                ExportLogsFromTray,
                ExitApplication,
                () => _viewModel.Settings.Presets,
                SelectPresetFromTray);
        }
        catch
        {
            _tray = null;
        }

        AutostartService.Apply(_viewModel.Settings.Tray.StartWithWindows);
        _viewModel.Services.SettingsApplied += OnSettingsApplied;

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;

        if (HwndSource.FromHwnd(handle) is { CompositionTarget: not null } source)
        {
            // 让 WPF 的合成背景真正透明，DWM Acrylic 才能透出桌面模糊。
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
        }

        _viewModel.BackdropText = WindowEffects.Apply(handle);

        // 【新增】全局热键（官方 RegisterHotKey，无键盘 Hook）。
        _hotkeys = new HotkeyService(handle);
        _hotkeys.Triggered += OnHotkeyTriggered;
        RegisterHotkeys();
        HwndSource.FromHwnd(handle)?.AddHook(HotkeyWndProc);
    }

    private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_hotkeys?.HandleMessage(msg, wParam) == true)
        {
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void RegisterHotkeys()
    {
        var settings = _viewModel.Settings.Hotkeys;
        if (!settings.Enabled)
        {
            _hotkeys?.UnregisterAll();
            return;
        }

        _hotkeys?.RegisterAll(new Dictionary<string, string>
        {
            ["ToggleHud"] = settings.ToggleHud,
            ["CaptureSnapshot"] = settings.CaptureSnapshot,
            ["ToggleSilentMode"] = settings.ToggleSilentMode,
            ["PauseTimer"] = settings.PauseTimer,
        });
    }

    private void OnHotkeyTriggered(string action)
    {
        switch (action)
        {
            case "ToggleHud":
                ToggleHud();
                break;
            case "CaptureSnapshot":
                CaptureHudSnapshot();
                break;
            case "ToggleSilentMode":
                SilentMode_Click(this, new RoutedEventArgs());
                break;
            case "PauseTimer":
                _viewModel.Services.Log.Info("热键", "暂停计时热键已触发（预留，尚未接入暂停开关）");
                break;
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            if (args.Any(arg => string.Equals(arg, "--no-overlay", StringComparison.OrdinalIgnoreCase)))
            {
                _viewModel.Settings.Overlay.Enabled = false;
            }

            await _viewModel.StartAsync();
            ApplyTheme();

            _glassBackdrop = new GlassBackdrop(this, GlassBackdropImage);
            _glassBackdrop.Refresh();

            _hudManager.Refresh();
            UpdateHudToggleUi();
            RefreshPresetCombo();
            OnHudStatusChanged(_hudManager.StatusText);

            if (_viewModel.Settings.Theme.EnableEntryAnimation)
            {
                PlayEntryAnimation();
            }
            if (args.Any(arg => string.Equals(arg, "--settings", StringComparison.OrdinalIgnoreCase)))
            {
                OpenSettings(0);
            }

            if (args.Any(arg => string.Equals(arg, "--preview", StringComparison.OrdinalIgnoreCase)))
            {
                _hudManager.ShowPreview();
            }

            _ = CheckUpdatesOnStartupAsync();

            if (args.Any(arg => string.Equals(arg, "--charts", StringComparison.OrdinalIgnoreCase)))
            {
                OpenCharts();
            }

            if (args.Any(arg => string.Equals(arg, "--snapshot", StringComparison.OrdinalIgnoreCase)))
            {
                _hudManager.ShowPreview();
                await Task.Delay(1200);
                var snapshot = _hudManager.CaptureSnapshot();
                if (!string.IsNullOrWhiteSpace(snapshot))
                {
                    File.Copy(snapshot, Path.Combine(AppContext.BaseDirectory, "hud-snapshot.png"), overwrite: true);
                }
            }

            if (args.Any(arg => string.Equals(arg, "--overlay", StringComparison.OrdinalIgnoreCase)))
            {
                _viewModel.Settings.Overlay.Enabled = true;
                _viewModel.Settings.Overlay.HideWhenGameInactive = false;
                _hudManager.SetOverlayEnabled(true);
            }

            if (args.Any(arg => string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase)) &&
                _tray is not null)
            {
                Hide();
                _tray.ShowBalloon("GlassTunnel", "已最小化到托盘，右键托盘图标打开菜单。");
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"传感器初始化失败：\n{exception.Message}",
                "GlassTunnel",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ClickCount == 2)
        {
            return;
        }

        if (e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // 鼠标在 DragMove 前已经释放，忽略即可。
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle)
        {
            return;
        }

        var label = FindNavLabel(toggle.Content as DependencyObject);

        // 单击导航只打开对应窗口/设置页，不改变当前选中状态。
        toggle.IsChecked = false;

        switch (label)
        {
            case "游戏工具直达":
                OpenToolLinks();
                return;
            case "调试日志":
                OpenLogWindow();
                return;
            case "HUD 布局编辑":
                _hudManager.ShowPreviewInEditMode();
                return;
            case "Minecraft 专属":
                OpenMcToolbox();
                return;
            case "其他游戏辅助":
                OpenGamesWindow();
                return;
            case "组网隧道":
                OpenTunnelWindow();
                return;
            case "插件中心":
                OpenPluginsWindow();
                return;
        }

        // 设置页顺序：0 预设与指标 · 1 HUD 外观 · 2 样式配色 · 3 按键 HUD ·
        // 4 网络 · 5 计时与告警 · 6 图表与日志 · 7 系统与风险
        var tab = label switch
        {
            "样式配色" => 2,
            "按键 HUD" => 3,
            "网络工具" => 4,
            "Minecraft 专属" => 0, // MC 专属设置页后续补全，暂指向预设（内置 MC 预设）
            "预设管理" => 0,
            "告警设置" => 5,
            "通用设置" => 7,
            _ => 0,
        };

        OpenSettings(tab);
    }

    private void OpenSettings(int tab)
    {
        try
        {
            if (_settingsWindow is { IsVisible: true })
            {
                _settingsWindow.SelectTab(tab);
                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = new SettingsWindow(
                ((App)Application.Current).Services,
                _viewModel,
                _hudManager)
            {
                Owner = this,
            };
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
            _settingsWindow.Activate();
            _settingsWindow.SelectTab(tab);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"打开设置失败：{ex.Message}",
                "GlassTunnel",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OpenCharts_Click(object sender, RoutedEventArgs e) => OpenCharts();

    // ===== 【新增】顶部常用操作区 =====

    private void HudToggle_Click(object sender, RoutedEventArgs e)
    {
        var enabled = !_viewModel.Settings.Overlay.Enabled;
        _hudManager.SetOverlayEnabled(enabled);
        UpdateHudToggleUi();
    }

    private void HudForceRefresh_Click(object sender, RoutedEventArgs e)
    {
        _hudManager.ForceRefresh();
    }

    private void LayoutEditor_Click(object sender, RoutedEventArgs e)
    {
        _hudManager.ShowPreviewInEditMode();
    }

    private void SilentMode_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.Settings.SilentMode = !_viewModel.Settings.SilentMode;
        _viewModel.Services.Settings.Save();
        _hudManager.Refresh();
        SilentModeButton.Content = _viewModel.Settings.SilentMode ? "静默中" : "静默";
    }

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingPresetCombo || PresetCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string id)
        {
            return;
        }

        _viewModel.Services.Settings.SetActivePreset(id);
        _hudManager.Refresh();
    }

    private void RefreshPresetCombo()
    {
        _loadingPresetCombo = true;
        try
        {
            var activeId = _viewModel.Settings.ActivePresetId;
            PresetCombo.Items.Clear();
            foreach (var preset in _viewModel.Settings.Presets)
            {
                PresetCombo.Items.Add(new ComboBoxItem { Content = preset.Name, Tag = preset.Id });
            }

            PresetCombo.SelectedItem = PresetCombo.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(candidate => string.Equals((string)candidate.Tag, activeId, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _loadingPresetCombo = false;
        }
    }

    private void UpdateHudToggleUi()
    {
        var enabled = _viewModel.Settings.Overlay.Enabled;
        HudToggleButton.Content = enabled ? "关闭 HUD" : "开启 HUD";
    }

    private void OnHudStatusChanged(string status)
    {
        if (Dispatcher.CheckAccess())
        {
            HudStatusText.Text = $"HUD · {status}";
        }
        else
        {
            Dispatcher.BeginInvoke(new Action(() => HudStatusText.Text = $"HUD · {status}"));
        }
    }

    private void OpenToolLinks()
    {
        if (_toolLinksWindow is { IsVisible: true })
        {
            _toolLinksWindow.Activate();
            return;
        }

        _toolLinksWindow = new ToolLinksWindow(_viewModel);
        _toolLinksWindow.Closed += (_, _) => _toolLinksWindow = null;
        _toolLinksWindow.Show();
        _toolLinksWindow.Activate();
    }

    private void OpenMcToolbox()
    {
        if (_mcToolboxWindow is { IsVisible: true })
        {
            _mcToolboxWindow.Activate();
            return;
        }

        _mcToolboxWindow = new McToolboxWindow(_viewModel);
        _mcToolboxWindow.Closed += (_, _) => _mcToolboxWindow = null;
        _mcToolboxWindow.Show();
        _mcToolboxWindow.Activate();
    }

    private void OpenAiChat_Click(object sender, RoutedEventArgs e)
    {
        if (_aiWindow is { IsVisible: true })
        {
            _aiWindow.Activate();
            return;
        }

        try
        {
            _aiWindow = new AiChatWindow(_viewModel);
            _aiWindow.Closed += (_, _) => _aiWindow = null;
            _aiWindow.Show();
            _aiWindow.Activate();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.ToString(), "AI 窗口创建失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenGamesWindow()
    {
        if (_gamesWindow is { IsVisible: true })
        {
            _gamesWindow.Activate();
            return;
        }

        _gamesWindow = new GamesWindow(_viewModel);
        _gamesWindow.Closed += (_, _) => _gamesWindow = null;
        _gamesWindow.Show();
        _gamesWindow.Activate();
    }

    private void OpenTunnelWindow()
    {
        if (_tunnelWindow is { IsVisible: true })
        {
            _tunnelWindow.Activate();
            return;
        }

        _tunnelWindow = new TunnelWindow(_viewModel);
        _tunnelWindow.Closed += (_, _) => _tunnelWindow = null;
        _tunnelWindow.Show();
        _tunnelWindow.Activate();
    }

    private void OpenDownloader()
    {
        if (_downloaderWindow is { IsVisible: true })
        {
            _downloaderWindow.Activate();
            return;
        }

        _downloaderWindow = new DownloaderWindow(_viewModel);
        _downloaderWindow.Closed += (_, _) => _downloaderWindow = null;
        _downloaderWindow.Show();
        _downloaderWindow.Activate();
    }

    private void OpenPluginsWindow()
    {
        if (_pluginsWindow is { IsVisible: true })
        {
            _pluginsWindow.Activate();
            return;
        }

        _pluginsWindow = new PluginsWindow(_viewModel, RunInternalPluginAction);
        _pluginsWindow.Closed += (_, _) => _pluginsWindow = null;
        _pluginsWindow.Show();
        _pluginsWindow.Activate();
    }

    private void HandleTrayCommand(string command)
    {
        switch (command)
        {
            case "mc":
                OpenMcToolbox();
                break;
            case "tunnel":
                OpenTunnelWindow();
                break;
            case "plugins":
                OpenPluginsWindow();
                break;
            case "selftest":
                OpenSelfTest();
                break;
            case "reset-hud":
                foreach (var metric in _viewModel.ActivePreset.Metrics)
                {
                    metric.X = null;
                    metric.Y = null;
                }

                _viewModel.Services.Settings.Save();
                _hudManager.Refresh();
                _tray?.ShowBalloon("HUD", "已重置全部 HUD 位置。");
                break;
            case "toggle-animation":
                _viewModel.Settings.Theme.EnableEntryAnimation = !_viewModel.Settings.Theme.EnableEntryAnimation;
                _viewModel.Services.Settings.Save();
                break;
            case "toggle-glow":
                var appearance = _viewModel.ActivePreset.Appearance;
                appearance.GlowStrength = appearance.GlowStrength > 0 ? 0 : 12;
                _viewModel.Services.Settings.Save();
                _hudManager.Refresh();
                break;
            case "toggle-hotkeys":
                _viewModel.Settings.Hotkeys.Enabled = !_viewModel.Settings.Hotkeys.Enabled;
                _viewModel.Services.Settings.Save();
                RegisterHotkeys();
                break;
        }
    }

    private void OpenSelfTest()
    {
        if (_selfTestWindow is { IsVisible: true })
        {
            _selfTestWindow.Activate();
            return;
        }

        _selfTestWindow = new SelfTestWindow(_viewModel);
        _selfTestWindow.Closed += (_, _) => _selfTestWindow = null;
        _selfTestWindow.Show();
        _selfTestWindow.Activate();
    }

    private void RunInternalPluginAction(string action)
    {
        switch (action)
        {
            case "OpenDownloader":
                OpenDownloader();
                break;
            case "OpenMcToolbox":
                OpenMcToolbox();
                break;
            case "OpenTunnel":
                OpenTunnelWindow();
                break;
            case "ToggleHud":
                ToggleHud();
                break;
        }
    }

    private void OpenLogWindow()
    {
        if (_logWindow is { IsVisible: true })
        {
            _logWindow.Activate();
            return;
        }

        _logWindow = new LogWindow(_viewModel.Services.Log);
        _logWindow.Closed += (_, _) => _logWindow = null;
        _logWindow.Show();
        _logWindow.Activate();
    }

    private void OpenCharts()
    {
        if (_chartsWindow is { IsVisible: true })
        {
            _chartsWindow.Activate();
            return;
        }

        _chartsWindow = new ChartsWindow(_viewModel);
        _chartsWindow.Closed += (_, _) => _chartsWindow = null;
        _chartsWindow.Show();
        _chartsWindow.Activate();
    }

    private void OnSettingsApplied()
    {
        if (Dispatcher.CheckAccess())
        {
            ApplyTheme();
            RefreshPresetCombo();
            RegisterHotkeys();
            _tray?.RefreshPresets();
        }
        else
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                ApplyTheme();
                RefreshPresetCombo();
                RegisterHotkeys();
                _tray?.RefreshPresets();
            }));
        }
    }

    /// <summary>【Phase 4】启动入场动画：淡入 + 从下方轻微滑入，结束后释放临时变换。</summary>
    private async Task CheckUpdatesOnStartupAsync()
    {
        if (!_viewModel.Settings.AutoCheckUpdates)
        {
            return;
        }

        try
        {
            var info = await UpdateService.CheckAsync();
            if (info is not null)
            {
                _tray?.ShowBalloon("发现新版本", $"{info.Tag} 可在 设置 → 关于与版本 中更新。");
            }
        }
        catch
        {
            // 无网络 / 代理环境静默失败，不打扰用户。
        }
    }

    private void PlayEntryAnimation()
    {
        try
        {
            Opacity = 0;
            var translate = new TranslateTransform(0, 28);
            RenderTransform = translate;

            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            var slide = new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(450))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };

            var storyboard = new Storyboard();
            storyboard.Children.Add(fade);
            storyboard.Children.Add(slide);
            Storyboard.SetTarget(fade, this);
            Storyboard.SetTargetProperty(fade, new PropertyPath(OpacityProperty));
            Storyboard.SetTarget(slide, this);
            Storyboard.SetTargetProperty(slide, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.Y)"));

            storyboard.Completed += (_, _) =>
            {
                // 先提交最终不透明度，再移除 Storyboard；
                // 否则 Remove 会把 Opacity 还原成动画前的 0，窗口会半透明/发白。
                Opacity = 1;
                RenderTransform = null;
                storyboard.Remove(this);
            };

            storyboard.Begin(this);
        }
        catch
        {
            // 动画失败不影响启动，直接显示。
            Opacity = 1;
            RenderTransform = null;
        }
    }

    private void ApplyTheme()
    {
        try
        {
            var theme = _viewModel.Settings.Theme;
            var brightness = Math.Clamp(theme.Brightness, 0, 200);
            BrightnessLayer.Background = brightness < 100 ? Brushes.Black : Brushes.White;
            BrightnessLayer.Opacity = Math.Min(0.35, Math.Abs(brightness - 100) / 100.0 * 0.35);

            // DWM Acrylic 负责真实模糊；着色层只做轻微压暗，强度越高越不透明。
            var blur = Math.Clamp(theme.BlurStrength, 0, 100);
            WindowTintLayer.Opacity = 0.88 + blur / 100.0 * 0.10;
        }
        catch
        {
            // 主题应用失败不影响功能。
        }
    }

    private void ShowMain()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        _viewModel.Services.SetBackgroundMode(false);
        Activate();
    }

    private void ToggleHud()
    {
        var enabled = !_viewModel.Settings.Overlay.Enabled;
        _hudManager.SetOverlayEnabled(enabled);
        _tray?.ShowBalloon(
            "GlassTunnel",
            enabled
                ? "HUD 覆盖层已开启；无边框/窗口化游戏可见，独占全屏建议用桌面预览。"
                : "HUD 覆盖层已关闭。");
    }

    private void CaptureHudSnapshot()
    {
        var path = _hudManager.CaptureSnapshot();
        _tray?.ShowBalloon(
            "HUD 截图",
            path is null
                ? "当前没有可见 HUD，请先打开桌面预览或进入游戏。"
                : $"已保存：{path}");
    }

    private void ExportLogsFromTray()
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "GlassTunnel");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"glasstunnel-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            _viewModel.Services.Telemetry.ExportCsv(path);
            _tray?.ShowBalloon("监控日志", $"已导出：{path}");
        }
        catch (Exception ex)
        {
            _tray?.ShowBalloon("导出失败", ex.Message);
        }
    }

    private void SelectPresetFromTray(string presetId)
    {
        _viewModel.Services.Settings.SetActivePreset(presetId);
        _hudManager.Refresh();
    }

    private void ExitApplication()
    {
        _shuttingDown = true;
        _allowClose = true;
        Application.Current.Shutdown();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_shuttingDown || _allowClose)
        {
            _allowClose = true;
            return;
        }

        // 【Phase 4】右上角 X / 关闭一律隐藏到托盘，不退出进程；只有托盘【完全退出】才结束。
        if (_tray is not null)
        {
            e.Cancel = true;
            Hide();
            _viewModel.Services.SetBackgroundMode(true);
            _tray.ShowBalloon("GlassTunnel", "已隐藏到托盘，监控仍在后台运行（右键托盘选择“完全退出”结束进程）。");
        }
        else
        {
            _allowClose = true;
            _shuttingDown = true;
            Application.Current.Shutdown();
        }
    }

    private static string? FindNavLabel(DependencyObject? root)
    {
        if (root is TextBlock { FontSize: >= 11.5 and <= 12.5 } text)
        {
            return text.Text;
        }

        if (root is null)
        {
            return null;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var result = FindNavLabel(VisualTreeHelper.GetChild(root, i));
            if (!string.IsNullOrWhiteSpace(result))
            {
                return result;
            }
        }

        return null;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (!_disposed)
        {
            _disposed = true;
            _viewModel.Services.SettingsApplied -= OnSettingsApplied;
            _settingsWindow?.Close();
            _mcToolboxWindow?.Close();
            _tunnelWindow?.Close();
            _downloaderWindow?.Close();
            _pluginsWindow?.Close();
            _selfTestWindow?.Close();
            _gamesWindow?.Close();
            _aiWindow?.Close();
            _hudManager.Dispose();
            _tray?.Dispose();
            _hotkeys?.Dispose();
            _viewModel.Dispose();
        }

        base.OnClosed(e);
    }
}
