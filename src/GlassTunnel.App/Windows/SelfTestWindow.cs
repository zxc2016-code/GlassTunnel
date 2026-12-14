using System.Diagnostics;
using System.Windows;
using GlassTunnel.App.Services;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassTunnel.App.ViewModels;

namespace GlassTunnel.App.Windows;

/// <summary>
/// 【Phase 4】快速稳定性自测（仅测试软件自身，不烤机、不压榨硬件）。
/// 高频刷新 UI/监控，采样内存，检测内存上涨；输出简短报告。
/// </summary>
public sealed class SelfTestWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly TextBlock _report;
    private readonly TextBlock _progress;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private DateTime _start;
    private long _baselineWs;
    private long _baselineGc;
    private long _peakWs;
    private int _ticks;

    public SelfTestWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;

        Title = "快速稳定性自测";
        Width = 640;
        Height = 480;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Color.FromRgb(11, 15, 24));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(BuildHeader());

        var body = new StackPanel { Margin = new Thickness(16, 12, 16, 16) };

        var durations = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        durations.Children.Add(DurationButton("1 分钟", 1));
        durations.Children.Add(DurationButton("3 分钟", 3));
        durations.Children.Add(DurationButton("5 分钟", 5));
        body.Children.Add(durations);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        controls.Children.Add(ActionButton("开始自测", StartTest, true));
        controls.Children.Add(ActionButton("停止", StopTest, false));
        body.Children.Add(controls);

        _progress = new TextBlock { Text = "未开始", FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)), Margin = new Thickness(0, 0, 0, 8) };
        body.Children.Add(_progress);

        _report = new TextBlock
        {
            Text = "自测报告将在此显示。",
            FontSize = 11,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            Foreground = new SolidColorBrush(Color.FromRgb(214, 224, 240)),
            TextWrapping = TextWrapping.Wrap,
        };
        body.Children.Add(_report);

        Grid.SetRow(body, 1);
        root.Children.Add(body);
        Content = root;
        GlassWindow.Apply(this);

        _timer.Tick += (_, _) => OnTick();
        Closed += (_, _) => StopTest();
    }

    private int _durationMinutes = 1;

    private void OnTick()
    {
        _ticks++;

        // 强制刷新监控/HUD（软件自身，不做硬件烤机）。
        _viewModel.RefreshSettingsSummaryPublic();

        var process = Process.GetCurrentProcess();
        var ws = process.WorkingSet64;
        var gc = GC.GetTotalMemory(forceFullCollection: false);
        _peakWs = Math.Max(_peakWs, ws);

        var elapsed = DateTime.Now - _start;
        _progress.Text = $"已运行 {elapsed:mm\\:ss} · 刷新 {_ticks} 次 · 当前内存 {ws / 1024.0 / 1024.0:F1} MB";

        if (elapsed.TotalMinutes >= _durationMinutes)
        {
            Finish();
        }
    }

    private void StartTest()
    {
        StopTest();
        _baselineWs = Process.GetCurrentProcess().WorkingSet64;
        _baselineGc = GC.GetTotalMemory(forceFullCollection: false);
        _peakWs = _baselineWs;
        _ticks = 0;
        _start = DateTime.Now;
        _report.Text = "自测进行中…";
        _timer.Start();
    }

    private void StopTest()
    {
        _timer.Stop();
    }

    private void Finish()
    {
        _timer.Stop();

        var process = Process.GetCurrentProcess();
        var finalWs = process.WorkingSet64;
        var growth = finalWs - _baselineWs;
        var gcGrowth = GC.GetTotalMemory(forceFullCollection: false) - _baselineGc;

        var verdict = growth > 20 * 1024 * 1024
            ? "⚠ 建议关注：工作集上涨超过 20 MB"
            : "✅ 通过：内存稳定";

        _progress.Text = "完成";
        _report.Text =
            $"自测报告\n" +
            $"时长：{_durationMinutes} 分钟（{_ticks} 次刷新）\n" +
            $"工作集：起始 {_baselineWs / 1024.0 / 1024.0:F1} MB → 结束 {finalWs / 1024.0 / 1024.0:F1} MB（峰值 {_peakWs / 1024.0 / 1024.0:F1} MB）\n" +
            $"GC 托管内存增长：{gcGrowth / 1024.0 / 1024.0:F1} MB\n" +
            $"结论：{verdict}";
    }

    private Border BuildHeader()
    {
        var header = new Border { Background = new SolidColorBrush(Color.FromArgb(235, 14, 20, 32)), BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(18, 8, 12, 8) };
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch (InvalidOperationException) { }
            }
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "快速稳定性自测", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)) });
        titles.Children.Add(new TextBlock { Text = "仅测试软件自身 · 不烤机 · 不压榨硬件", FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)) });
        grid.Children.Add(titles);
        var close = new Button { Content = "✕", Width = 34, Height = 30, Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 1);
        grid.Children.Add(close);
        header.Child = grid;
        return header;
    }

    private Button DurationButton(string text, int minutes)
    {
        var btn = new Button
        {
            Content = text,
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 0, 8, 0),
            FontSize = 10,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)),
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
            BorderThickness = new Thickness(1),
        };
        btn.Click += (_, _) => { _durationMinutes = minutes; _progress.Text = $"已选择 {minutes} 分钟"; };
        return btn;
    }

    private static Button ActionButton(string text, Action action, bool primary)
    {
        var btn = new Button
        {
            Content = text,
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 0, 8, 0),
            FontSize = 10,
            Cursor = Cursors.Hand,
            Foreground = primary ? new SolidColorBrush(Color.FromRgb(244, 248, 255)) : new SolidColorBrush(Color.FromRgb(168, 182, 204)),
            Background = primary ? new SolidColorBrush(Color.FromArgb(34, 94, 231, 255)) : new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            BorderBrush = primary ? new SolidColorBrush(Color.FromArgb(60, 94, 231, 255)) : new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
            BorderThickness = new Thickness(1),
        };
        btn.Click += (_, _) => action();
        return btn;
    }
}
