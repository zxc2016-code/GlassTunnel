using System.IO;
using System.Windows;
using GlassTunnel.App.Services;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassTunnel.App.ViewModels;
using GlassTunnel.Core.Networking;

namespace GlassTunnel.App.Windows;

/// <summary>
/// 【Phase 4】内置高速下载器窗口（液态玻璃）。
/// 多分片并发 + 断点续传 + 队列 + SHA256 校验 + 游戏运行时自动限速 + 完成弹窗。
/// </summary>
public sealed class DownloaderWindow : Window
{
    private readonly DownloaderService _downloader;
    private readonly TextBox _urlBox;
    private readonly TextBox _pathBox;
    private readonly TextBox _hashBox;
    private readonly ListBox _list;
    private readonly Microsoft.Win32.SaveFileDialog _saveDialog = new();

    public DownloaderWindow(MainViewModel viewModel)
    {
        _downloader = viewModel.Services.Downloader;

        Title = "内置高速下载器";
        Width = 820;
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
        _urlBox = Input("下载地址（http/https）", "https://");
        _pathBox = Input("保存到（留空自动用文件名）", "");
        _hashBox = Input("期望 SHA256（可选，留空跳过校验）", "");
        body.Children.Add(_urlBox);
        body.Children.Add(_pathBox);
        body.Children.Add(_hashBox);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };
        actions.Children.Add(Button("选择保存路径", Browse, false));
        actions.Children.Add(Button("添加下载", Add, true));
        body.Children.Add(actions);

        _list = new ListBox
        {
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        body.Children.Add(_list);

        Grid.SetRow(body, 1);
        root.Children.Add(body);
        Content = root;
        GlassWindow.Apply(this);

        _downloader.Updated += OnUpdated;
        _downloader.Completed += task => Dispatcher.BeginInvoke(new Action(() =>
            MessageBox.Show($"下载完成：\n{task.SavePath}", "下载器", MessageBoxButton.OK, MessageBoxImage.Information)));
        Closed += (_, _) => _downloader.Updated -= OnUpdated;

        RefreshList();
    }

    private void OnUpdated(DownloadTask task)
    {
        Dispatcher.BeginInvoke(new Action(RefreshList));
    }

    private void RefreshList()
    {
        _list.Items.Clear();
        foreach (var task in _downloader.Tasks)
        {
            _list.Items.Add(
                $"[{task.State}] {task.Progress:P0}  {Path.GetFileName(task.SavePath)}  {task.Error ?? ""}");
        }
    }

    private void Add()
    {
        var url = _urlBox.Text.Trim();
        var path = string.IsNullOrWhiteSpace(_pathBox.Text)
            ? Path.Combine(Path.GetTempPath(), Path.GetFileName(new Uri(url).AbsolutePath))
            : _pathBox.Text.Trim();

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            MessageBox.Show("请输入有效的 http/https 下载地址。", "下载器", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _downloader.Enqueue(url, path, string.IsNullOrWhiteSpace(_hashBox.Text) ? null : _hashBox.Text.Trim());
        _urlBox.Text = "https://";
        _pathBox.Clear();
        _hashBox.Clear();
        RefreshList();
    }

    private void Browse()
    {
        _saveDialog.FileName = Path.GetFileName(_urlBox.Text.Trim());
        if (_saveDialog.ShowDialog() == true)
        {
            _pathBox.Text = _saveDialog.FileName;
        }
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
        titles.Children.Add(new TextBlock { Text = "内置高速下载器", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)) });
        titles.Children.Add(new TextBlock { Text = "多分片 · 断点续传 · SHA256 · 游戏运行时自动限速", FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)) });
        grid.Children.Add(titles);
        var close = new Button { Content = "✕", Width = 34, Height = 30, Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 1);
        grid.Children.Add(close);
        header.Child = grid;
        return header;
    }

    private static TextBox Input(string tooltip, string defaultText) => new()
    {
        Height = 30,
        Margin = new Thickness(0, 0, 0, 6),
        VerticalContentAlignment = VerticalAlignment.Center,
        Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
        Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
        BorderThickness = new Thickness(1),
        ToolTip = tooltip,
        Text = defaultText,
    };

    private static Button Button(string text, Action action, bool primary)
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
