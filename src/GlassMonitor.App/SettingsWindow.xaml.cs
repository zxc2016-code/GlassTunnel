using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GlassMonitor.App.Controls;
using GlassMonitor.App.Services;
using GlassMonitor.App.ViewModels;
using GlassMonitor.Core.Configuration;

namespace GlassMonitor.App;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;
    private readonly MainViewModel _main;
    private readonly MetricHudView _previewMetric = new();
    private readonly KeyHudView _previewKey = new();

    public SettingsWindow(AppServices services, MainViewModel main, HudManager hud)
    {
        InitializeComponent();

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
