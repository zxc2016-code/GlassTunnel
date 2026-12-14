using System.Diagnostics;
using System.Windows;
using GlassTunnel.App.Services;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassTunnel.App.ViewModels;
using GlassTunnel.Core.Configuration;

namespace GlassTunnel.App.Windows;

/// <summary>
/// 【新增】游戏必备工具官方链接面板。
///
/// 只做浏览器跳转，不下载、不捆绑任何第三方程序；内置链接全部为官方地址。
/// 用户自定义链接保存到 AppSettings.ToolLinks，随配置一起持久化。
/// </summary>
public sealed class ToolLinksWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly WrapPanel _cardsPanel;
    private readonly TextBox _customName = new();
    private readonly TextBox _customUrl = new();

    public ToolLinksWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;

        Title = "游戏工具直达";
        Width = 1080;
        Height = 780;
        MinWidth = 820;
        MinHeight = 600;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Color.FromRgb(11, 15, 24));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 安全提示
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 自定义链接输入
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        root.Children.Add(BuildHeader());

        // 安全提示
        var notice = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(24, 255, 196, 107)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 196, 107)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 9, 14, 9),
            Margin = new Thickness(16, 12, 16, 0),
        };
        notice.Child = new TextBlock
        {
            Text = "⚠ 本页只做跳转，不下载、不捆绑任何第三方程序。请优先使用官方站点，注意甄别第三方修改版 / 搬运站。",
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(255, 214, 165)),
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetRow(notice, 1);
        root.Children.Add(notice);

        root.Children.Add(BuildCustomLinkRow());

        // 卡片区（滚动）
        _cardsPanel = new WrapPanel { Margin = new Thickness(8) };
        var scroll = new ScrollViewer
        {
            Content = _cardsPanel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Grid.SetRow(scroll, 3);
        root.Children.Add(scroll);

        Content = root;
        GlassWindow.Apply(this);
        Loaded += (_, _) => Rebuild();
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
            Text = "游戏工具直达",
            FontFamily = new FontFamily("Segoe UI Variable Display, Microsoft YaHei UI"),
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
        });
        titles.Children.Add(new TextBlock
        {
            Text = "全部为官方安全地址 · 仅浏览器跳转 · 不捆绑任何程序",
            FontSize = 9,
            Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)),
        });
        grid.Children.Add(titles);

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
        grid.Children.Add(close);

        header.Child = grid;
        return header;
    }

    private Border BuildCustomLinkRow()
    {
        var row = new Border { Margin = new Thickness(16, 10, 16, 0) };

        var panel = new StackPanel { Orientation = Orientation.Horizontal };

        _customName.Width = 200;
        _customName.Height = 30;
        _customName.VerticalContentAlignment = VerticalAlignment.Center;
        _customName.Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255));
        _customName.Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255));
        _customName.BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
        _customName.BorderThickness = new Thickness(1);
        _customName.ToolTip = "名称，例如：我的加速器";

        _customUrl.Width = 400;
        _customUrl.Height = 30;
        _customUrl.VerticalContentAlignment = VerticalAlignment.Center;
        _customUrl.Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255));
        _customUrl.Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255));
        _customUrl.BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
        _customUrl.BorderThickness = new Thickness(1);
        _customUrl.Text = "https://";
        _customUrl.Margin = new Thickness(8, 0, 0, 0);
        _customUrl.ToolTip = "URL，例如：https://example.com";

        var add = new Button
        {
            Content = "添加自定义链接",
            Height = 30,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(8, 0, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            Background = new SolidColorBrush(Color.FromArgb(34, 94, 231, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 94, 231, 255)),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
        };
        add.Click += (_, _) => AddCustomLink();

        panel.Children.Add(_customName);
        panel.Children.Add(_customUrl);
        panel.Children.Add(add);

        row.Child = panel;
        Grid.SetRow(row, 2);
        return row;
    }

    private void Rebuild()
    {
        _cardsPanel.Children.Clear();

        var all = new List<ToolLink>(ToolLinksCatalog.BuiltIn);
        all.AddRange(_viewModel.Settings.ToolLinks ?? new List<ToolLink>());

        foreach (var category in ToolLinksCatalog.Categories)
        {
            var items = all
                .Where(link => string.Equals(link.Category, category, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (items.Length == 0)
            {
                continue;
            }

            _cardsPanel.Children.Add(BuildCategoryHeader(category, items.Length));
            foreach (var link in items)
            {
                _cardsPanel.Children.Add(BuildCard(link));
            }
        }
    }

    private static Border BuildCategoryHeader(string title, int count)
    {
        var header = new Border { Width = 1020, Margin = new Thickness(8, 12, 8, 4) };
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"  {count}",
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)),
        });
        header.Child = panel;
        return header;
    }

    private Border BuildCard(ToolLink link)
    {
        var card = new Border
        {
            Width = 470,
            Height = 92,
            Margin = new Thickness(8),
            Padding = new Thickness(14, 12, 12, 12),
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255)),
            BorderThickness = new Thickness(1),
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var info = new StackPanel();
        info.Children.Add(new TextBlock
        {
            Text = link.Name,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        info.Children.Add(new TextBlock
        {
            Text = link.Description,
            FontSize = 9,
            Foreground = new SolidColorBrush(Color.FromRgb(140, 154, 176)),
            Margin = new Thickness(0, 4, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 32,
        });
        grid.Children.Add(info);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var open = new Button
        {
            Content = "打开",
            Padding = new Thickness(12, 5, 12, 5),
            FontSize = 10,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            Background = new SolidColorBrush(Color.FromArgb(34, 94, 231, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 94, 231, 255)),
            BorderThickness = new Thickness(1),
        };
        open.Click += (_, _) => OpenUrl(link.Url);

        var copy = new Button
        {
            Content = "复制链接",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(8, 0, 0, 0),
            FontSize = 10,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)),
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
            BorderThickness = new Thickness(1),
        };
        copy.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(link.Url);
            }
            catch
            {
                // 剪贴板不可用时忽略。
            }
        };

        actions.Children.Add(open);
        actions.Children.Add(copy);
        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);

        card.Child = grid;
        return card;
    }

    private void AddCustomLink()
    {
        var name = _customName.Text.Trim();
        var url = _customUrl.Text.Trim();

        if (string.IsNullOrWhiteSpace(name) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            MessageBox.Show(
                "请填写有效名称和以 http/https 开头的链接。",
                "GlassTunnel",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        _viewModel.Settings.ToolLinks.Add(new ToolLink
        {
            Name = name,
            Url = url,
            Description = "自定义链接",
            Category = "自定义",
        });
        _viewModel.Services.Settings.Save();

        _customName.Clear();
        _customUrl.Text = "https://";
        Rebuild();
    }

    private static void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            MessageBox.Show(
                "无法打开浏览器，请复制链接手动访问。",
                "GlassTunnel",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}
