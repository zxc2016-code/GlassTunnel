using System.Collections.ObjectModel;
using System.Windows;
using GlassTunnel.App.Services;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using GlassTunnel.Core.Diagnostics;
using Microsoft.Win32;

namespace GlassTunnel.App.Windows;

/// <summary>
/// 【新增】软件内实时日志窗口。
///
/// 订阅全局 LogService.EntryAdded，实时显示异常、警告、进程事件、HUD 状态、
/// Ping 结果等；支持清空和保存/导出为 UTF-8 文本文件。
/// </summary>
public sealed class LogWindow : Window
{
    private sealed record LogRow(string Text, Brush Brush);

    private static readonly Brush DebugBrush = Freeze(new SolidColorBrush(Color.FromRgb(120, 132, 150)));
    private static readonly Brush InfoBrush = Freeze(new SolidColorBrush(Color.FromRgb(214, 224, 240)));
    private static readonly Brush WarningBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 196, 107)));
    private static readonly Brush ErrorBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 107, 129)));

    private readonly LogService _log;
    private readonly ObservableCollection<LogRow> _rows = new();
    private readonly ListBox _list;

    public LogWindow(LogService log)
    {
        _log = log;

        Title = "调试日志";
        Width = 940;
        Height = 640;
        MinWidth = 640;
        MinHeight = 420;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Color.FromRgb(11, 15, 24));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        root.Children.Add(BuildHeader());

        _list = new ListBox
        {
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            BorderThickness = new Thickness(0),
            Foreground = InfoBrush,
            Margin = new Thickness(12, 0, 12, 12),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ItemsSource = _rows,
            ItemTemplate = BuildTemplate(),
        };
        Grid.SetRow(_list, 1);
        root.Children.Add(_list);

        Content = root;
        GlassWindow.Apply(this);

        // 初始加载已有日志，再订阅增量。
        foreach (var entry in _log.Entries())
        {
            _rows.Add(Map(entry));
        }

        _log.EntryAdded += OnEntryAdded;
        Closed += (_, _) => _log.EntryAdded -= OnEntryAdded;
    }

    private Border BuildHeader()
    {
        var header = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(235, 14, 20, 32)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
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

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock
        {
            Text = "调试日志",
            FontFamily = new FontFamily("Segoe UI Variable Display, Microsoft YaHei UI"),
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
        });
        titles.Children.Add(new TextBlock
        {
            Text = $"实时查看异常 / 告警 / 进程事件 / HUD 状态 / Ping 结果（最多保留 {_log.MaxEntries} 条）",
            FontSize = 9,
            Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)),
        });
        grid.Children.Add(titles);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var clear = new Button
        {
            Content = "清空",
            Padding = new Thickness(12, 5, 12, 5),
            FontSize = 10,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)),
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
            BorderThickness = new Thickness(1),
        };
        clear.Click += (_, _) =>
        {
            _log.Clear();
            _rows.Clear();
        };

        var save = new Button
        {
            Content = "保存日志",
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(8, 0, 0, 0),
            FontSize = 10,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            Background = new SolidColorBrush(Color.FromArgb(34, 94, 231, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 94, 231, 255)),
            BorderThickness = new Thickness(1),
        };
        save.Click += (_, _) => SaveLog();

        var close = new Button
        {
            Content = "✕",
            Width = 34,
            Height = 30,
            Margin = new Thickness(8, 0, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
        };
        close.Click += (_, _) => Close();

        actions.Children.Add(clear);
        actions.Children.Add(save);
        actions.Children.Add(close);
        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);

        header.Child = grid;
        return header;
    }

    private void SaveLog()
    {
        var dialog = new SaveFileDialog
        {
            Title = "保存日志",
            Filter = "文本文件 (*.txt)|*.txt|日志文件 (*.log)|*.log|所有文件 (*.*)|*.*",
            FileName = $"glassmonitor-log-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var path = _log.Export(dialog.FileName);
            MessageBox.Show($"日志已保存：\n{path}", "GlassTunnel",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败：{ex.Message}", "GlassTunnel",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnEntryAdded(LogEntry entry)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => Append(entry)));
            return;
        }

        Append(entry);
    }

    private void Append(LogEntry entry)
    {
        _rows.Add(Map(entry));
        if (_rows.Count > 0)
        {
            _list.ScrollIntoView(_rows[^1]);
        }
    }

    private static LogRow Map(LogEntry entry)
    {
        var brush = entry.Level switch
        {
            LogLevel.Debug => DebugBrush,
            LogLevel.Warning => WarningBrush,
            LogLevel.Error => ErrorBrush,
            _ => InfoBrush,
        };

        var time = entry.TimestampUtc.ToLocalTime().ToString("HH:mm:ss.fff");
        return new LogRow($"{time}  [{entry.Level.ToString().ToUpperInvariant()}]  [{entry.Category}]  {entry.Message}", brush);
    }

    private static DataTemplate BuildTemplate()
    {
        var factory = new FrameworkElementFactory(typeof(TextBlock));
        factory.SetBinding(TextBlock.TextProperty, new Binding(nameof(LogRow.Text)));
        factory.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(LogRow.Brush)));
        factory.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Cascadia Mono, Consolas"));
        factory.SetValue(TextBlock.FontSizeProperty, 11.0);
        factory.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        factory.SetValue(TextBlock.MarginProperty, new Thickness(0, 1, 0, 1));
        return new DataTemplate(typeof(LogRow)) { VisualTree = factory };
    }

    private static SolidColorBrush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
