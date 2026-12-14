using System.Diagnostics;
using System.IO;
using System.Windows;
using GlassTunnel.App.Services;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassTunnel.App.ViewModels;

namespace GlassTunnel.App.Windows;

/// <summary>
/// 【Phase 4】其他游戏通用辅助（液态玻璃）。
/// 游戏识别库/当前进程信息/单游戏时长记录/游戏目录快速跳转。
/// 只做信息展示与辅助，不做作弊/内存修改/脚本。
/// </summary>
public sealed class GamesWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly ListBox _records;
    private readonly TextBlock _current;
    private readonly TextBox _dirBox;

    public GamesWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;

        Title = "其他游戏辅助";
        Width = 780;
        Height = 560;
        MinWidth = 640;
        MinHeight = 460;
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

        body.Children.Add(Section("当前识别游戏"));
        _current = new TextBlock
        {
            Text = "未识别到游戏进程",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(214, 224, 240)),
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            Margin = new Thickness(0, 0, 0, 12),
        };
        body.Children.Add(_current);

        body.Children.Add(Section("单游戏时长记录"));
        _records = new ListBox
        {
            Height = 190,
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            BorderThickness = new Thickness(0),
        };
        body.Children.Add(_records);

        body.Children.Add(Section("游戏目录快速跳转"));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        _dirBox = new TextBox
        {
            Width = 520,
            Height = 30,
            VerticalContentAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            ToolTip = "填写游戏安装目录",
        };
        var open = new Button
        {
            Content = "打开目录",
            Height = 30,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(8, 0, 0, 0),
            FontSize = 10,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            Background = new SolidColorBrush(Color.FromArgb(34, 94, 231, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 94, 231, 255)),
            BorderThickness = new Thickness(1),
        };
        open.Click += (_, _) => OpenDir();
        row.Children.Add(_dirBox);
        row.Children.Add(open);
        body.Children.Add(row);

        body.Children.Add(new TextBlock
        {
            Text = "红线：不做游戏作弊、内存修改、透视、脚本；仅信息展示与辅助。",
            FontSize = 9,
            Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)),
            Margin = new Thickness(0, 10, 0, 0),
        });

        Grid.SetRow(body, 1);
        root.Children.Add(body);
        Content = root;
        GlassWindow.Apply(this);

        Refresh();
        _viewModel.TelemetryUpdated += OnTick;
        Closed += (_, _) => _viewModel.TelemetryUpdated -= OnTick;
    }

    private void OnTick()
    {
        Dispatcher.BeginInvoke(new Action(Refresh));
    }

    private void Refresh()
    {
        var game = _viewModel.CurrentGame;
        _current.Text = game is null
            ? "未识别到游戏进程"
            : $"进程：{game.ProcessName}\nPID：{game.ProcessId}\n窗口：{game.DisplayName}\n前台：{(game.IsForeground ? "是" : "否")}\n本次时长：{_viewModel.GameSessionText} · 今日：{_viewModel.GameTodayText} · 累计：{_viewModel.GameTotalText}";

        _records.Items.Clear();
        foreach (var record in _viewModel.Services.GameTime.Records.Take(20))
        {
            _records.Items.Add($"{record.DisplayName}  ·  累计 {record.TotalSeconds / 60.0:F1} 分钟  ·  最近 {record.LastPlayedUtc.ToLocalTime():MM-dd HH:mm}");
        }
    }

    private void OpenDir()
    {
        var path = _dirBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            MessageBox.Show("目录不存在，请填写有效路径。", "其他游戏辅助", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch
        {
            // 打开失败忽略。
        }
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
        titles.Children.Add(new TextBlock { Text = "🟦 其他游戏辅助", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(94, 231, 255)) });
        titles.Children.Add(new TextBlock { Text = "只读信息展示 · 无作弊/内存修改/脚本", FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)) });
        grid.Children.Add(titles);
        var close = new Button { Content = "✕", Width = 34, Height = 30, Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 1);
        grid.Children.Add(close);
        header.Child = grid;
        return header;
    }

    private static TextBlock Section(string text) => new()
    {
        Text = text,
        FontSize = 13,
        FontWeight = FontWeights.SemiBold,
        Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
        Margin = new Thickness(0, 6, 0, 8),
    };
}
