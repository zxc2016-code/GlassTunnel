using System.Windows;
using GlassTunnel.App.Services;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassTunnel.App.Controls;
using GlassTunnel.App.ViewModels;
using GlassTunnel.Core.Configuration;
using GlassTunnel.Core.Metrics;

namespace GlassTunnel.App.Windows;

/// <summary>
/// Phase 2 新增：可配置的监控曲线面板。
/// 每条曲线独立开关/颜色，网格透明度来自设置；不依赖第三方图表库。
/// </summary>
public sealed class ChartsWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly WrapPanel _panel;
    private readonly TextBlock _subtitle;
    private readonly DispatcherTimer _timer;
    private readonly List<ChartCard> _cards = new();

    public ChartsWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;

        Title = "监控曲线";
        Width = 1040;
        Height = 760;
        MinWidth = 760;
        MinHeight = 520;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Color.FromRgb(7, 11, 18));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(230, 10, 16, 26)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(18, 8, 12, 8),
        };
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch (InvalidOperationException) { }
            }
        };

        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock
        {
            Text = "监控曲线",
            FontFamily = new FontFamily("Segoe UI Variable Display, Microsoft YaHei UI"),
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
        });
        _subtitle = new TextBlock
        {
            FontSize = 9,
            Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)),
        };
        titles.Children.Add(_subtitle);
        headerGrid.Children.Add(titles);

        var close = new Button
        {
            Content = "✕",
            Width = 34,
            Height = 30,
            Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
        };
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 1);
        headerGrid.Children.Add(close);
        header.Child = headerGrid;
        root.Children.Add(header);

        _panel = new WrapPanel { Margin = new Thickness(10) };
        var scroll = new ScrollViewer
        {
            Content = _panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        Content = root;
        GlassWindow.Apply(this);
        _timer = new DispatcherTimer();
        _timer.Tick += (_, _) => UpdateValues();
        _viewModel.TelemetryUpdated += OnTelemetryUpdated;
        _viewModel.Services.SettingsApplied += OnSettingsApplied;
        Loaded += (_, _) => Rebuild();
        Closed += (_, _) =>
        {
            _timer.Stop();
            _viewModel.TelemetryUpdated -= OnTelemetryUpdated;
            _viewModel.Services.SettingsApplied -= OnSettingsApplied;
        };
    }

    private void OnSettingsApplied()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(Rebuild));
            return;
        }

        Rebuild();
    }

    private void OnTelemetryUpdated()
    {
        if (Dispatcher.CheckAccess())
        {
            UpdateValues();
        }
    }

    private void Rebuild()
    {
        _panel.Children.Clear();
        _cards.Clear();

        var settings = _viewModel.Settings;
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(settings.Charts.RefreshMs, 100, 2000));
        _timer.Start();
        _subtitle.Text = $"刷新 {settings.Charts.RefreshMs} ms · 历史 {settings.Charts.HistorySeconds} s · 只读";

        var series = settings.Charts.Series.Where(item => item.Enabled).ToArray();
        if (series.Length == 0)
        {
            _panel.Children.Add(new TextBlock
            {
                Text = "没有启用任何曲线，请在“设置 → 图表与日志”里勾选。",
                Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)),
                Margin = new Thickness(16),
            });
            return;
        }

        foreach (var item in series)
        {
            var card = new ChartCard(item, settings);
            _cards.Add(card);
            _panel.Children.Add(card.Container);
        }

        UpdateValues();
    }

    private void UpdateValues()
    {
        var historySeconds = Math.Clamp(_viewModel.Settings.Charts.HistorySeconds, 10, 300);
        var refreshMs = Math.Clamp(_viewModel.Settings.Charts.RefreshMs, 100, 2000);
        var sampleCount = Math.Max(10, historySeconds * 1000 / refreshMs);
        foreach (var card in _cards)
        {
            var values = card.Settings.Kind switch
            {
                MetricKind.FrameRate => _viewModel.FpsSeries,
                MetricKind.GpuTemperature => _viewModel.GpuTempSeries,
                MetricKind.CpuUsage => _viewModel.CpuSeries,
                MetricKind.DownloadSpeed => _viewModel.DownloadSeries,
                MetricKind.NetworkLatency => _viewModel.LatencySeries,
                _ => Array.Empty<double>(),
            };

            // 历史数组可能比配置窗口更长，按“时间窗口 / 刷新间隔”截取最近一段。
            var take = Math.Min(values.Length, sampleCount);
            card.Chart.Values = values.Length > take
                ? values[^take..]
                : values;
            card.LastValue.Text = MetricFormatter.Format(
                card.Settings.Kind,
                card.Chart.Values.DefaultIfEmpty(double.NaN).LastOrDefault(),
                _viewModel.Settings.TemperatureUnit).Value;
        }
    }

    private sealed class ChartCard
    {
        public ChartCard(ChartSeriesSettings settings, AppSettings app)
        {
            Settings = settings;

            var container = new Border
            {
                Width = 470,
                Height = 190,
                Margin = new Thickness(8),
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)),
                BorderThickness = new Thickness(1),
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var head = new Grid();
            var title = new TextBlock
            {
                Text = MetricCatalog.Get(settings.Kind).DisplayName,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            };
            LastValue = new TextBlock
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(94, 231, 255)),
            };
            head.Children.Add(title);
            head.Children.Add(LastValue);
            grid.Children.Add(head);

            var brush = new SolidColorBrush(ParseColor(settings.Color));
            brush.Freeze();
            Chart = new Sparkline
            {
                Stroke = brush,
                Minimum = 0,
                Maximum = settings.Kind switch
                {
                    MetricKind.FrameRate => 240,
                    MetricKind.GpuTemperature => 100,
                    MetricKind.CpuUsage => 100,
                    _ => 100,
                },
                AutoScale = settings.Kind is MetricKind.DownloadSpeed or MetricKind.NetworkLatency,
                ShowGrid = app.Charts.ShowGrid,
                GridOpacity = app.Charts.GridOpacity,
                Height = 130,
                Margin = new Thickness(0, 8, 0, 0),
                ShowFill = true,
            };
            Grid.SetRow(Chart, 1);
            grid.Children.Add(Chart);

            container.Child = grid;
            Container = container;
        }

        public ChartSeriesSettings Settings { get; }
        public Sparkline Chart { get; }
        public TextBlock LastValue { get; }
        public Border Container { get; }

        private static Color ParseColor(string? value)
        {
            try
            {
                return (Color)ColorConverter.ConvertFromString(value ?? "#5EE7FF");
            }
            catch
            {
                return Color.FromRgb(94, 231, 255);
            }
        }
    }
}
