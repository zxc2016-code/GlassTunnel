using System.Windows;
using System.Windows.Media;

namespace GlassMonitor.App.Controls;

/// <summary>
/// 轻量级 Sparkline 曲线控件：不依赖任何第三方图表库，直接使用 WPF DrawingContext。
/// 支持双序列（CPU/GPU）、NaN 断点、渐变填充、光晕和网格线。
/// 后续 HUD 的迷你曲线也可以复用它。
/// </summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values),
        typeof(IReadOnlyList<double>),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SecondaryValuesProperty = DependencyProperty.Register(
        nameof(SecondaryValues),
        typeof(IReadOnlyList<double>),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke),
        typeof(Brush),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.DeepSkyBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SecondaryStrokeProperty = DependencyProperty.Register(
        nameof(SecondaryStroke),
        typeof(Brush),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.MediumPurple, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum),
        typeof(double),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum),
        typeof(double),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(100d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AutoScaleProperty = DependencyProperty.Register(
        nameof(AutoScale),
        typeof(bool),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowGridProperty = DependencyProperty.Register(
        nameof(ShowGrid),
        typeof(bool),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GridOpacityProperty = DependencyProperty.Register(
        nameof(GridOpacity),
        typeof(double),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(0.08d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowFillProperty = DependencyProperty.Register(
        nameof(ShowFill),
        typeof(bool),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LineThicknessProperty = DependencyProperty.Register(
        nameof(LineThickness),
        typeof(double),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(1.8d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowLastPointProperty = DependencyProperty.Register(
        nameof(ShowLastPoint),
        typeof(bool),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public IReadOnlyList<double>? SecondaryValues
    {
        get => (IReadOnlyList<double>?)GetValue(SecondaryValuesProperty);
        set => SetValue(SecondaryValuesProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public Brush SecondaryStroke
    {
        get => (Brush)GetValue(SecondaryStrokeProperty);
        set => SetValue(SecondaryStrokeProperty, value);
    }

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public bool AutoScale
    {
        get => (bool)GetValue(AutoScaleProperty);
        set => SetValue(AutoScaleProperty, value);
    }

    public bool ShowGrid
    {
        get => (bool)GetValue(ShowGridProperty);
        set => SetValue(ShowGridProperty, value);
    }

    public double GridOpacity
    {
        get => (double)GetValue(GridOpacityProperty);
        set => SetValue(GridOpacityProperty, value);
    }

    public bool ShowFill
    {
        get => (bool)GetValue(ShowFillProperty);
        set => SetValue(ShowFillProperty, value);
    }

    public double LineThickness
    {
        get => (double)GetValue(LineThicknessProperty);
        set => SetValue(LineThicknessProperty, value);
    }

    public bool ShowLastPoint
    {
        get => (bool)GetValue(ShowLastPointProperty);
        set => SetValue(ShowLastPointProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 2 || height <= 2)
        {
            return;
        }

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height)));

        if (ShowGrid)
        {
            DrawGrid(dc, width, height);
        }

        var min = Minimum;
        var max = Maximum;
        if (AutoScale)
        {
            (min, max) = CalculateRange(min, max);
        }

        // 先画次要序列，再画主序列，保证 CPU 曲线处于视觉上层。
        DrawSeries(dc, SecondaryValues, SecondaryStroke, min, max, width, height, drawLastPoint: false);
        DrawSeries(dc, Values, Stroke, min, max, width, height, drawLastPoint: ShowLastPoint);

        dc.Pop();
    }

    private void DrawGrid(DrawingContext dc, double width, double height)
    {
        var alpha = (byte)Math.Clamp((int)Math.Round(255 * GridOpacity), 0, 255);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255)), 1);
        pen.Freeze();

        for (var i = 1; i <= 3; i++)
        {
            var y = Math.Round(height * i / 4.0) + 0.5;
            dc.DrawLine(pen, new Point(0, y), new Point(width, y));
        }
    }

    private (double Min, double Max) CalculateRange(double fallbackMin, double fallbackMax)
    {
        var min = double.MaxValue;
        var max = double.MinValue;

        Scan(Values);
        Scan(SecondaryValues);

        if (min > max)
        {
            return (fallbackMin, fallbackMax);
        }

        if (Math.Abs(max - min) < 0.001)
        {
            return (min - 1, max + 1);
        }

        var padding = (max - min) * 0.08;
        return (min - padding, max + padding);

        void Scan(IReadOnlyList<double>? series)
        {
            if (series is null)
            {
                return;
            }

            for (var i = 0; i < series.Count; i++)
            {
                var value = series[i];
                if (double.IsNaN(value) || double.IsInfinity(value))
                {
                    continue;
                }

                if (value < min) min = value;
                if (value > max) max = value;
            }
        }
    }

    private void DrawSeries(
        DrawingContext dc,
        IReadOnlyList<double>? series,
        Brush brush,
        double min,
        double max,
        double width,
        double height,
        bool drawLastPoint)
    {
        if (series is null || series.Count == 0)
        {
            return;
        }

        var color = ExtractColor(brush);
        var linePen = new Pen(brush, LineThickness)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        linePen.Freeze();

        var glowPen = new Pen(new SolidColorBrush(Color.FromArgb(38, color.R, color.G, color.B)), LineThickness * 4.2)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        glowPen.Freeze();

        var span = Math.Max(0.0001, max - min);

        var segment = new List<Point>(series.Count);
        Point? lastPoint = null;

        for (var i = 0; i < series.Count; i++)
        {
            var value = series[i];
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                FlushSegment(segment);
                segment.Clear();
                continue;
            }

            var x = series.Count <= 1 ? width / 2 : i * width / (series.Count - 1);
            var y = height - (value - min) / span * height;
            y = Math.Clamp(y, 0, height);

            segment.Add(new Point(x, y));
            lastPoint = new Point(x, y);
        }

        FlushSegment(segment);

        if (drawLastPoint && lastPoint is { } point)
        {
            var outer = new Pen(new SolidColorBrush(Color.FromArgb(80, color.R, color.G, color.B)), 6);
            outer.Freeze();
            dc.DrawEllipse(null, outer, point, 2.4, 2.4);
            dc.DrawEllipse(Brushes.White, null, point, 2.1, 2.1);
        }

        void FlushSegment(List<Point> points)
        {
            if (points.Count < 2)
            {
                return;
            }

            var line = new StreamGeometry();
            using (var ctx = line.Open())
            {
                ctx.BeginFigure(points[0], isFilled: false, isClosed: false);
                for (var i = 1; i < points.Count; i++)
                {
                    ctx.LineTo(points[i], isStroked: true, isSmoothJoin: true);
                }
            }

            line.Freeze();

            if (ShowFill)
            {
                var fill = new StreamGeometry();
                using (var ctx = fill.Open())
                {
                    ctx.BeginFigure(new Point(points[0].X, height), isFilled: true, isClosed: true);
                    foreach (var p in points)
                    {
                        ctx.LineTo(p, isStroked: false, isSmoothJoin: false);
                    }

                    ctx.LineTo(new Point(points[^1].X, height), isStroked: false, isSmoothJoin: false);
                }

                fill.Freeze();

                var gradient = new LinearGradientBrush(
                    Color.FromArgb(52, color.R, color.G, color.B),
                    Color.FromArgb(0, color.R, color.G, color.B),
                    new Point(0, 0),
                    new Point(0, 1));
                gradient.Freeze();

                dc.DrawGeometry(gradient, null, fill);
            }

            dc.DrawGeometry(null, glowPen, line);
            dc.DrawGeometry(null, linePen, line);
        }
    }

    private static Color ExtractColor(Brush brush)
    {
        return brush switch
        {
            SolidColorBrush solid => solid.Color,
            GradientBrush gradient when gradient.GradientStops.Count > 0 => gradient.GradientStops[^1].Color,
            _ => Colors.White,
        };
    }
}
