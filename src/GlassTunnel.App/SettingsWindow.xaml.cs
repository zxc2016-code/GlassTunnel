using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using GlassTunnel.App.Controls;
using GlassTunnel.App.Interop;
using GlassTunnel.App.Services;
using GlassTunnel.App.ViewModels;
using GlassTunnel.Core.Configuration;

namespace GlassTunnel.App;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;
    private readonly MainViewModel _main;
    private readonly MetricHudView _previewMetric = new();
    private readonly KeyHudView _previewKey = new();
    private GlassBackdrop? _glassBackdrop;
    private UpdateInfo? _pendingUpdate;
    private UpdateAsset? _pendingAsset;
    private bool _checkingUpdate;

    public SettingsWindow(AppServices services, MainViewModel main, HudManager hud)
    {
        InitializeComponent();

        SourceInitialized += (_, _) =>
            WindowEffects.Apply(new WindowInteropHelper(this).Handle);
        Loaded += (_, _) =>
        {
            _glassBackdrop ??= new GlassBackdrop(this, SettingsGlassImage);
            _glassBackdrop.Refresh();
        };

        _main = main;
        _viewModel = new SettingsViewModel(services, main, hud);
        DataContext = _viewModel;

        HudPreviewHost.Child = _previewMetric;
        KeyPreviewHost.Child = _previewKey;

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _main.TelemetryUpdated += OnTelemetryUpdated;
        _main.KeyStateUpdated += OnTelemetryUpdated;

        Loaded += (_, _) => RebuildPreview();
        Closing += OnClosing;
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (_checkingUpdate)
        {
            return;
        }

        _checkingUpdate = true;
        UpdateStatusText.Text = "检查中…";
        InstallUpdateButton.Visibility = Visibility.Collapsed;

        try
        {
            var info = await UpdateService.CheckAsync();
            if (info is null)
            {
                UpdateStatusText.Text = $"已是最新版本（{UpdateService.CurrentVersion}）";
                return;
            }

            _pendingUpdate = info;
            _pendingAsset = UpdateService.PickAsset(info);
            if (_pendingAsset is null)
            {
                UpdateStatusText.Text = $"发现 {info.Tag}，但没有可下载的安装包";
                return;
            }

            UpdateStatusText.Text =
                $"发现 {info.Tag}（{_pendingAsset.Size / 1024.0 / 1024.0:F1} MB）";
            InstallUpdateButton.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = "检查失败：" + ex.Message;
        }
        finally
        {
            _checkingUpdate = false;
        }
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is null || _pendingAsset is null)
        {
            return;
        }

        var confirm = MessageBox.Show(
            $"将下载 {_pendingUpdate.Tag}，退出当前程序，解压覆盖后自动重启。\n\n" +
            $"{_pendingUpdate.Name}\n\n继续？",
            "GlassTunnel 更新",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            InstallUpdateButton.IsEnabled = false;
            var progress = new Progress<double>(value =>
                UpdateStatusText.Text = $"下载中 {value * 100:F0}%");
            var path = await UpdateService.DownloadAsync(_pendingUpdate, _pendingAsset, progress);
            UpdateStatusText.Text = "校验完成，正在重启…";
            UpdateService.InstallAndRestart(path);
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = "更新失败：" + ex.Message;
            InstallUpdateButton.IsEnabled = true;
        }
    }

    private void RelaunchAsAdmin_Click(object sender, RoutedEventArgs e)
    {
        if (!ElevationService.RelaunchAsAdmin())
        {
            MessageBox.Show(
                "未能以管理员身份重启（可能取消了 UAC 或系统策略禁止提权）。\n当前实例继续以标准权限运行。",
                "GlassTunnel",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsViewModel.SelectedPreset)
            or nameof(SettingsViewModel.Appearance)
            or nameof(SettingsViewModel.KeyHud)
            or nameof(SettingsViewModel.KeyHudEnabled))
        {
            Dispatcher.BeginInvoke(new Action(RebuildPreview), DispatcherPriority.Background);
        }
    }

    private void OnPreviewInput(object sender, RoutedEventArgs e)
    {
        // 让绑定先写回对象，再刷新预览；不写盘，避免每次输入都触发 I/O。
        Dispatcher.BeginInvoke(new Action(RebuildPreview), DispatcherPriority.Background);
    }

    private void OnTelemetryUpdated()
    {
        _previewMetric.UpdateValues(_main);
        _previewKey.Update(_main);
    }

    private void RebuildPreview()
    {
        var preset = _viewModel.SelectedPreset;
        if (preset is null)
        {
            return;
        }

        _previewMetric.ApplyPreset(preset);
        _previewKey.ApplyPreset(preset);
        _previewKey.Visibility = _main.Settings.KeyHudEnabled
            ? Visibility.Visible
            : Visibility.Collapsed;
        _previewMetric.UpdateValues(_main);
        _previewKey.Update(_main);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _viewModel.SaveAndApply();
        AutostartService.Apply(_main.Settings.Tray.StartWithWindows);
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _main.TelemetryUpdated -= OnTelemetryUpdated;
        _main.KeyStateUpdated -= OnTelemetryUpdated;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // 鼠标已释放。
            }
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    public void SelectTab(int index)
    {
        if (index >= 0 && index < MainTabs.Items.Count)
        {
            MainTabs.SelectedIndex = index;
        }
    }
}
