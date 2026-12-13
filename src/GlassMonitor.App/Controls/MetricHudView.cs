using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using GlassMonitor.App.ViewModels;
using GlassMonitor.Core.Configuration;
using GlassMonitor.Core.Metrics;
using GlassMonitor.Core.Monitoring;

namespace GlassMonitor.App.Controls;

/// <summary>
/// Phase 2 新增：主 HUD 渲染控件。
/// 同一套控件同时用于：游戏内透明覆盖层、桌面预览、设置窗口内预览。
///
/// 【新增】Phase 3：支持两种布局模式：
/// - Block（默认）：所有指标组成一个整块面板，与 Phase 2 行为一致；
/// - Free：每条指标是独立的小芯片，按自身 X/Y 摆放在画布上，可单独拖动/锁定。
/// </summary>
public sealed class MetricHudView : Border
{
    private readonly StackPanel _root = new();
    private readonly Canvas _freeCanvas = new();
    private readonly Dictionary<MetricKind, MetricRow> _rows = new();
    private readonly List<Sparkline> _graphs = new();
    private readonly List<(HudMetricSettings Settings, Border Chip)> _freeItems = new();
    private HudPreset? _preset;
    private MainViewModel? _viewModel;

    public MetricHudView()
    {
        SnapsToDevicePixels = true;
        _freeCanvas.Width = 800;
        _freeCanvas.Height = 600;
    }

    /// <summary>【新增】Free 模式下是否允许拖动单项（仅桌面预览编辑模式置 true）。</summary>
    public bool IsInteractionEnabled { get; set; }

    /// <summary>【新增】某项被拖动并松开后触发（用于保存坐标）。</summary>
    public event Action<HudMetricSettings>? ItemMoved;

    public bool IsFreeLayout =>
        _preset?.Appearance.LayoutMode.Equals("Free", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>【新增】Free 模式下设置画布尺寸（与屏幕 DIP 一致）。</summary>
    public void SetFreeCanvasSize(double width, double height)
    {
        _freeCanvas.Width = Math.Max(1, width);
        _freeCanvas.Height = Math.Max(1, height);
    }

    public void ApplyPreset(HudPreset preset)
    {
        _preset = preset;
        _rows.Clear();
        _graphs.Clear();
        _freeItems.Clear();
        _root.Children.Clear();
        _freeCanvas.Children.Clear();

        if (IsFreeLayout)
        {
            ApplyFreeLayout(preset);
        }
        else
        {
            ApplyBlockLayout(preset);
        }

        // 【新增】整体缩放：不逐个改字号，直接缩放整个 HUD。
        var scale = Math.Clamp(preset.Appearance.Scale, 0.5, 2.0);
        RenderTransformOrigin = new Point(0, 0);
        RenderTransform = scale == 1.0
            ? null
            : new ScaleTransform(scale, scale);

        UpdateValues(_viewModel);
    }

    private void ApplyBlockLayout(HudPreset preset)
    {
        var appearance = preset.Appearance;
        Background = appearance.ShowBackground
            ? HudVisuals.HUDBackground(
                appearance.BackgroundMode,
                appearance.BackgroundColor,
                appearance.BackgroundOpacity,
                appearance.GlassStrength,
                Color.FromRgb(11, 16, 25))
            : Brushes.Transparent;
        BorderBrush = HudVisuals.Brush(appearance.BorderColor, Color.FromArgb(38, 255, 255, 255));
        BorderThickness = appearance.ShowBackground && HudVisuals.ShowsBorder(appearance.BackgroundMode)
            ? new Thickness(Math.Max(0, appearance.BorderThickness))
            : new Thickness(0);
        CornerRadius = new CornerRadius(Math.Max(0, appearance.CornerRadius));
        Padding = new Thickness(Math.Max(0, appearance.Compact ? Math.Min(6, appearance.Padding) : appearance.Padding));
        Effect = HudVisuals.Glow(appearance.GlowStrength, appearance.BorderColor);

        var enabled = preset.Metrics
            .Where(metric => metric.Enabled)
            .OrderBy(metric => metric.Order)
            .ToArray();

        var grouped = enabled
            .GroupBy(metric => string.IsNullOrWhiteSpace(metric.Group)
                ? preset.DefaultGroup
                : metric.Group)
            .ToArray();

        // 【新增】分组折叠：折叠组只显示标题，不渲染条目。
        var collapsed = new HashSet<string>(
            appearance.CollapsedGroups ?? new List<string>(),
            StringComparer.OrdinalIgnoreCase);

        foreach (var group in grouped)
        {
            var isCollapsed = collapsed.Contains(group.Key);

            if (!string.IsNullOrWhiteSpace(group.Key) && grouped.Length > 1)
            {
                _root.Children.Add(new TextBlock
                {
                    Text = (isCollapsed ? "▸ " : "▾ ") + group.Key,
                    FontSize = Math.Max(9, appearance.FontSize - 3),
                    FontFamily = HudVisuals.Font(appearance.FontFamily, new FontFamily("Microsoft YaHei UI")),
                    Foreground = HudVisuals.Brush(appearance.TextColor, Colors.White, 0.55),
                    Margin = new Thickness(0, _root.Children.Count == 0 ? 0 : 6, 0, 3),
                });
            }

            if (isCollapsed)
            {
                continue;
            }

            Panel container = appearance.Orientation.Equals("Horizontal", StringComparison.OrdinalIgnoreCase)
                ? new WrapPanel { Orientation = Orientation.Horizontal }
                : new StackPanel { Orientation = Orientation.Vertical };

            foreach (var metric in group)
            {
                var row = new MetricRow(metric, appearance, free: false);
                _rows[metric.Kind] = row;
                container.Children.Add(row.Container);
            }

            _root.Children.Add(container);
        }

        if (appearance.ShowFpsGraph)
        {
            var graph = new Sparkline
            {
                Height = Math.Max(0, appearance.FpsGraphHeight),
                Margin = new Thickness(0, 6, 0, 0),
                Stroke = HudVisuals.Brush("#5EF2B0", Colors.MediumSpringGreen),
                Minimum = 0,
                Maximum = 240,
                ShowGrid = false,
                ShowFill = true,
                ShowLastPoint = false,
            };

            _root.Children.Add(graph);
            _graphs.Add(graph);
        }

        // 【Phase 4】表层微光高光：在内容上叠一层不可命中的柔和白渐变。
        if (appearance.Shine)
        {
            var host = new Grid();
            host.Children.Add(_root);
            var translate = new TranslateTransform(-320, 0);
            var shine = new Border
            {
                IsHitTestVisible = false,
                CornerRadius = CornerRadius,
                RenderTransform = translate,
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new(Color.FromArgb(0, 255, 255, 255), 0),
                        new(Color.FromArgb(80, 255, 255, 255), 0.5),
                        new(Color.FromArgb(0, 255, 255, 255), 1),
                    },
                    new Point(0, 0),
                    new Point(1, 0)),
            };
            host.Children.Add(shine);

            // 【Phase 4】表层微光流动：让高光从左向右循环扫过（可关闭）。
            var sweep = new DoubleAnimation(-320, 900, TimeSpan.FromSeconds(4))
            {
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            translate.BeginAnimation(TranslateTransform.XProperty, sweep);
            Child = host;
        }
        else
        {
            Child = _root;
        }
    }

    private void ApplyFreeLayout(HudPreset preset)
    {
        var appearance = preset.Appearance;
        Child = _freeCanvas;
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(0);

        var enabled = preset.Metrics
            .Where(metric => metric.Enabled)
            .OrderBy(metric => metric.Order)
            .ToArray();

        // 自动布局：X 未设置则靠左 0；Y 未设置则按上一项高度往下排。
        double cursorY = 0;
        const double spacing = 4;

        foreach (var metric in enabled)
        {
            var row = new MetricRow(metric, appearance, free: true);
            _rows[metric.Kind] = row;

            var chip = (Border)row.Container;
            chip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

            var x = metric.X ?? 0;
            var y = metric.Y ?? cursorY;

            Canvas.SetLeft(chip, x);
            Canvas.SetTop(chip, y);
            _freeCanvas.Children.Add(chip);
            _freeItems.Add((metric, chip));

            if (metric.Y is null)
            {
                cursorY = y + chip.DesiredSize.Height + spacing;
            }

            AttachFreeDrag(chip, metric);
        }
    }

    private void AttachFreeDrag(Border chip, HudMetricSettings metric)
    {
        var offset = default(Point);
        var dragging = false;

        chip.MouseLeftButtonDown += (_, e) =>
        {
            if (!IsInteractionEnabled || metric.Locked)
            {
                return;
            }

            dragging = true;
            var position = e.GetPosition(_freeCanvas);
            offset = new Point(
                position.X - Canvas.GetLeft(chip),
                position.Y - Canvas.GetTop(chip));
            chip.CaptureMouse();
            e.Handled = true;
        };

        chip.MouseMove += (_, e) =>
        {
            if (!dragging || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            var position = e.GetPosition(_freeCanvas);
            Canvas.SetLeft(chip, Math.Max(0, position.X - offset.X));
            Canvas.SetTop(chip, Math.Max(0, position.Y - offset.Y));
        };

        chip.MouseLeftButtonUp += (_, _) =>
        {
            if (!dragging)
            {
                return;
            }

            dragging = false;
            chip.ReleaseMouseCapture();
            SnapFreeItem(chip, metric);
            metric.X = Canvas.GetLeft(chip);
            metric.Y = Canvas.GetTop(chip);
            ItemMoved?.Invoke(metric);
        };
    }

    private void SnapFreeItem(Border chip, HudMetricSettings metric)
    {
        var appearance = _preset?.Appearance;
        if (appearance?.SnapEnabled != true)
        {
            return;
        }

        var threshold = Math.Clamp(appearance.SnapStrength, 0, 60);
        var left = Canvas.GetLeft(chip);
        var top = Canvas.GetTop(chip);
        var width = chip.ActualWidth;
        var height = chip.ActualHeight;
        var canvasWidth = _freeCanvas.Width;
        var canvasHeight = _freeCanvas.Height;

        // 边缘吸附
        if (left < threshold)
        {
            left = 0;
        }
        else if (left + width > canvasWidth - threshold)
        {
            left = Math.Max(0, canvasWidth - width);
        }

        if (top < threshold)
        {
            top = 0;
        }
        else if (top + height > canvasHeight - threshold)
        {
            top = Math.Max(0, canvasHeight - height);
        }

        // 项目间轻微对齐（X 或 Y 接近时对齐）
        foreach (var (other, otherChip) in _freeItems)
        {
            if (ReferenceEquals(other, metric))
            {
                continue;
            }

            var otherLeft = Canvas.GetLeft(otherChip);
            var otherTop = Canvas.GetTop(otherChip);
            if (Math.Abs(left - otherLeft) < threshold)
            {
                left = otherLeft;
            }

            if (Math.Abs(top - otherTop) < threshold)
            {
                top = otherTop;
            }
        }

        Canvas.SetLeft(chip, Math.Max(0, left));
        Canvas.SetTop(chip, Math.Max(0, top));
    }

    /// <summary>【新增】一键重置全部项目位置（回到自动布局）。</summary>
    public void ResetAllPositions()
    {
        if (_preset is null)
        {
            return;
        }

        foreach (var metric in _preset.Metrics)
        {
            metric.X = null;
            metric.Y = null;
        }

        ApplyPreset(_preset);
    }

    public void UpdateValues(MainViewModel? viewModel)
    {
        if (viewModel is null || _preset is null)
        {
            return;
        }

        _viewModel = viewModel;
        var settings = viewModel.Settings;
        var unit = settings.TemperatureUnit;
        var blinkOn = Environment.TickCount64 / 500 % 2 == 0;

        foreach (var (kind, row) in _rows)
        {
            var value = viewModel.Values.TryGetValue(kind, out var current) ? current : null;
            var (text, unitText) = MetricFormatter.Format(kind, value, unit, row.Settings.ShowUnit);
            row.Value.Text = string.IsNullOrWhiteSpace(row.Settings.UnitOverride)
                ? text
                : $"{text} {row.Settings.UnitOverride}";
            row.Unit.Text = string.IsNullOrWhiteSpace(row.Settings.UnitOverride)
                ? unitText
                : string.Empty;

            var level = viewModel.AlertLevels.TryGetValue(kind, out var alertLevel)
                ? alertLevel
                : AlertLevel.None;

            // 游戏时长上限/提醒不走通用阈值表，直接使用 GameTimeService 的状态。
            if (kind == MetricKind.GameTime && viewModel.GameLimitExceeded)
            {
                level = AlertLevel.Danger;
            }
            else if (kind == MetricKind.GameTime && viewModel.GameWarning)
            {
                level = AlertLevel.Warning;
            }
            else if (kind == MetricKind.MinecraftServerPing && viewModel.McServerHighLatency)
            {
                level = AlertLevel.Warning;
            }

            var color = level switch
            {
                AlertLevel.Danger => row.Settings.DangerColor,
                AlertLevel.Warning => row.Settings.WarningColor,
                _ => string.IsNullOrWhiteSpace(row.Settings.TextColor)
                    ? _preset.Appearance.TextColor
                    : row.Settings.TextColor,
            };

            // 【新增】MC 录播干净模式：关闭告警闪烁，只保留稳定数据颜色。
            var shouldBlink = level != AlertLevel.None &&
                              viewModel.Services.Alerts.ShouldBlink(kind) &&
                              !viewModel.Settings.Minecraft.CleanRecordingMode;
            row.Value.Foreground = HudVisuals.Brush(color, Colors.White, shouldBlink && !blinkOn ? 0.25 : 1);
            row.Unit.Foreground = row.Value.Foreground;

            // 【新增】模组风格条：更新进度与颜色（颜色随告警等级变化）。
            if (row.Bar is not null)
            {
                var max = row.Settings.BarMax > 0
                    ? row.Settings.BarMax
                    : MetricCatalog.Get(kind).Max;
                row.Bar.Maximum = max;
                row.Bar.Value = value.HasValue ? Math.Clamp(value.Value, 0, max) : 0;
                row.Bar.Foreground = HudVisuals.Brush(
                    string.IsNullOrWhiteSpace(row.Settings.BarColor) ? color : row.Settings.BarColor,
                    Colors.Cyan,
                    shouldBlink && !blinkOn ? 0.25 : 1);
            }

            row.Container.Opacity = Math.Clamp(row.Settings.Opacity, 0, 1);
        }

        foreach (var graph in _graphs)
        {
            graph.Values = viewModel.FpsSeries;
            var max = viewModel.FpsSeries
                .Where(value => !double.IsNaN(value) && !double.IsInfinity(value))
                .DefaultIfEmpty(0)
                .Max();
            graph.Maximum = Math.Max(60, max * 1.1);
        }
    }

    private sealed class MetricRow
    {
        public MetricRow(HudMetricSettings settings, HudAppearance appearance, bool free)
        {
            Settings = settings;
            var horizontal = !free && appearance.Orientation.Equals("Horizontal", StringComparison.OrdinalIgnoreCase);
            var lineSpacing = appearance.Compact ? 1 : appearance.LineSpacing;
            var font = HudVisuals.Font(
                string.IsNullOrWhiteSpace(settings.FontFamily) ? appearance.FontFamily : settings.FontFamily,
                new FontFamily("Microsoft YaHei UI"));
            var fontSize = HudVisuals.FontSize(settings.FontSize, appearance.FontSize);

            Label = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(settings.Label)
                    ? MetricCatalog.Get(settings.Kind).DisplayName
                    : settings.Label,
                FontFamily = font,
                FontSize = fontSize,
                Foreground = HudVisuals.Brush(
                    string.IsNullOrWhiteSpace(settings.TextColor) ? appearance.TextColor : settings.TextColor,
                    Colors.White,
                    0.78),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, horizontal ? 4 : 10, 0),
            };

            Value = new TextBlock
            {
                FontFamily = new FontFamily("Bahnschrift, Segoe UI"),
                FontSize = fontSize,
                FontWeight = FontWeights.SemiBold,
                Foreground = HudVisuals.Brush(
                    string.IsNullOrWhiteSpace(settings.TextColor) ? appearance.TextColor : settings.TextColor,
                    Colors.White),
                VerticalAlignment = VerticalAlignment.Center,
            };

            Unit = new TextBlock
            {
                FontFamily = font,
                FontSize = Math.Max(8, fontSize * 0.72),
                Foreground = HudVisuals.Brush(
                    string.IsNullOrWhiteSpace(settings.TextColor) ? appearance.TextColor : settings.TextColor,
                    Colors.White,
                    0.65),
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(3, 0, 0, 1),
            };

            // 【新增】文字描边/阴影：保证亮暗游戏画面里都清晰。
            var textEffect = HudVisuals.TextEffect(
                appearance.TextOutline,
                appearance.TextOutlineColor,
                appearance.TextOutlineOpacity,
                appearance.TextShadowBlur);
            Label.Effect = textEffect;
            Value.Effect = textEffect;
            Unit.Effect = textEffect;

            var valuePanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };
            valuePanel.Children.Add(Value);
            valuePanel.Children.Add(Unit);

            var barMode = settings.DisplayMode.Equals("Bar", StringComparison.OrdinalIgnoreCase);

            if (free)
            {
                FrameworkElement content;
                if (barMode)
                {
                    Bar = MakeBar(settings);
                    var top = new StackPanel { Orientation = Orientation.Horizontal };
                    top.Children.Add(Label);
                    top.Children.Add(valuePanel);
                    var stack = new StackPanel { Orientation = Orientation.Vertical };
                    stack.Children.Add(top);
                    Bar.Width = 120;
                    Bar.Margin = new Thickness(0, 4, 0, 0);
                    stack.Children.Add(Bar);
                    content = stack;
                }
                else
                {
                    var inline = new StackPanel { Orientation = Orientation.Horizontal };
                    inline.Children.Add(Label);
                    inline.Children.Add(valuePanel);
                    content = inline;
                }

                Container = new Border
                {
                    Child = content,
                    Background = HudVisuals.HUDBackground(
                        appearance.BackgroundMode,
                        appearance.BackgroundColor,
                        Math.Max(0.4, appearance.BackgroundOpacity),
                        appearance.GlassStrength,
                        Color.FromRgb(11, 16, 25)),
                    BorderBrush = HudVisuals.Brush(appearance.BorderColor, Color.FromArgb(38, 255, 255, 255)),
                    BorderThickness = HudVisuals.ShowsBorder(appearance.BackgroundMode)
                        ? new Thickness(Math.Max(0, appearance.BorderThickness))
                        : new Thickness(0),
                    CornerRadius = new CornerRadius(Math.Max(0, Math.Min(10, appearance.CornerRadius))),
                    Padding = new Thickness(8, 3, 8, 3),
                    Effect = HudVisuals.Glow(appearance.GlowStrength, appearance.BorderColor),
                };
            }
            else if (horizontal)
            {
                var inline = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(0, 0, 12, Math.Max(0, lineSpacing)),
                };
                inline.Children.Add(Label);
                if (barMode)
                {
                    Bar = MakeBar(settings);
                    Bar.Width = 90;
                    Bar.Margin = new Thickness(0, 0, 8, 0);
                    inline.Children.Add(Bar);
                }

                inline.Children.Add(valuePanel);
                Container = inline;
            }
            else
            {
                var grid = new Grid
                {
                    Margin = new Thickness(0, 0, 0, Math.Max(0, lineSpacing)),
                };

                if (barMode)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    grid.Children.Add(Label);
                    Bar = MakeBar(settings);
                    Bar.Margin = new Thickness(0, 0, 10, 0);
                    Grid.SetColumn(Bar, 1);
                    grid.Children.Add(Bar);
                    Grid.SetColumn(valuePanel, 2);
                    grid.Children.Add(valuePanel);
                }
                else
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    grid.Children.Add(Label);
                    Grid.SetColumn(valuePanel, 1);
                    grid.Children.Add(valuePanel);
                }

                Container = grid;
            }
        }

        private static ProgressBar MakeBar(HudMetricSettings settings)
        {
            var max = settings.BarMax > 0
                ? settings.BarMax
                : MetricCatalog.Get(settings.Kind).Max;

            return new ProgressBar
            {
                Height = 6,
                Minimum = 0,
                Maximum = max,
                Value = 0,
                Foreground = HudVisuals.Brush(settings.BarColor, Colors.Cyan),
                Background = HudVisuals.Background("#FFFFFF", 0.10, Colors.White),
                BorderThickness = new Thickness(0),
            };
        }

        public HudMetricSettings Settings { get; }

        public TextBlock Label { get; }

        public TextBlock Value { get; }

        public TextBlock Unit { get; }

        public ProgressBar? Bar { get; }

        public FrameworkElement Container { get; }
    }
}
