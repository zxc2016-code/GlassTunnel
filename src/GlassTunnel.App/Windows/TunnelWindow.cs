using System.Windows;
using GlassTunnel.App.Services;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassTunnel.App.ViewModels;
using GlassTunnel.Core.Networking;

namespace GlassTunnel.App.Windows;

/// <summary>
/// 【Phase 4】局域网组网隧道工具箱（液态玻璃窗口）。
/// 应用层星型组网：服务端中转 + 客户端接入，用于合法游戏联机。
/// 不等同于内核级虚拟网卡；是否可用取决于游戏是否支持手动填写地址/端口。
/// </summary>
public sealed class TunnelWindow : Window
{
    private readonly TunnelService _tunnel = new();
    private readonly TextBox _hostBox;
    private readonly TextBox _portBox;
    private readonly TextBox _keyBox;
    private readonly TextBox _messageBox;
    private readonly ListBox _nodeList;
    private readonly ListBox _chatList;
    private readonly TextBlock _status;

    public TunnelWindow(MainViewModel viewModel)
    {
        Title = "局域网组网隧道";
        Width = 860;
        Height = 640;
        MinWidth = 680;
        MinHeight = 520;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Color.FromRgb(11, 15, 24));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        root.Children.Add(BuildHeader());

        var body = new Grid { Margin = new Thickness(16, 12, 16, 16) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // 左：模式与配置
        var left = new StackPanel();
        _hostBox = Input("服务器地址（客户端模式）", "127.0.0.1");
        _portBox = Input("端口", "25566");
        _keyBox = Input("连接密钥", "");
        _hostBox.Margin = new Thickness(0, 0, 0, 6);
        _portBox.Margin = new Thickness(0, 0, 0, 6);
        _keyBox.Margin = new Thickness(0, 0, 0, 8);

        var row1 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        row1.Children.Add(Button("启动服务端", () => StartServer(), true));
        row1.Children.Add(Button("连接", () => ConnectClient(), false));
        row1.Children.Add(Button("停止", () => _tunnel.Stop(), false));

        left.Children.Add(Section("模式"));
        left.Children.Add(_hostBox);
        left.Children.Add(_portBox);
        left.Children.Add(_keyBox);
        left.Children.Add(row1);
        left.Children.Add(new TextBlock
        {
            Text = "密钥为空表示不校验。星型组网：客户端连服务端；服务端给每个节点分配 10.8.0.x。",
            FontSize = 9,
            Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)),
            TextWrapping = TextWrapping.Wrap,
        });

        left.Children.Add(Section("节点"));
        _nodeList = new ListBox { Height = 150, Background = Glass, BorderThickness = new Thickness(0), Foreground = TextBrush };
        left.Children.Add(_nodeList);
        var nodeActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        nodeActions.Children.Add(Button("Ping", () => PingSelected(), false));
        nodeActions.Children.Add(Button("踢出", () => KickSelected(), false));
        left.Children.Add(nodeActions);

        var leftCard = new Border { Background = Glass, BorderBrush = GlassBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(14), Child = left };
        body.Children.Add(leftCard);

        // 右：消息 + 状态
        var right = new StackPanel();
        right.Children.Add(Section("节点消息"));
        _chatList = new ListBox { Height = 200, Background = Glass, BorderThickness = new Thickness(0), Foreground = TextBrush };
        right.Children.Add(_chatList);
        _messageBox = Input("消息", "");
        right.Children.Add(_messageBox);
        right.Children.Add(Button("发送", () => Send(), true));
        _status = new TextBlock { Text = "未启动", FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)), Margin = new Thickness(0, 8, 0, 0) };
        right.Children.Add(_status);

        var rightCard = new Border { Background = Glass, BorderBrush = GlassBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(14), Child = right };
        Grid.SetColumn(rightCard, 2);
        body.Children.Add(rightCard);

        Grid.SetRow(body, 1);
        root.Children.Add(body);
        Content = root;
        GlassWindow.Apply(this);

        _tunnel.NodesChanged += OnNodesChanged;
        _tunnel.MessageReceived += OnMessageReceived;
        _tunnel.StatusChanged += status => Dispatcher.BeginInvoke(new Action(() => _status.Text = status));
        Closed += (_, _) => _tunnel.Dispose();
    }

    private static readonly Brush Glass = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255));
    private static readonly Brush GlassBorder = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255));
    private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(244, 248, 255));

    private void StartServer()
    {
        var port = int.TryParse(_portBox.Text.Trim(), out var p) ? p : 25566;
        _tunnel.StartServer(port, _keyBox.Text.Trim(), encrypt: false);
    }

    private void ConnectClient()
    {
        var host = string.IsNullOrWhiteSpace(_hostBox.Text) ? "127.0.0.1" : _hostBox.Text.Trim();
        var port = int.TryParse(_portBox.Text.Trim(), out var p) ? p : 25566;
        _tunnel.Connect(host, port, _keyBox.Text.Trim(), encrypt: false);
    }

    private void Send()
    {
        _tunnel.SendMessage(_messageBox.Text.Trim());
        _messageBox.Clear();
    }

    private void PingSelected()
    {
        var id = NodeById();
        if (id is not null)
        {
            _tunnel.PingNode(id);
        }
    }

    private void KickSelected()
    {
        var id = NodeById();
        if (id is not null)
        {
            _tunnel.KickNode(id);
        }
    }

    private string? NodeById()
    {
        var text = _nodeList.SelectedItem as string;
        return string.IsNullOrWhiteSpace(text) ? null : text.Split(' ')[0];
    }

    private void OnNodesChanged(IReadOnlyList<TunnelNode> nodes)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _nodeList.Items.Clear();
            foreach (var node in nodes)
            {
                _nodeList.Items.Add($"{node.Id}  {node.VirtualIp}  {node.Endpoint}  {node.LatencyMs:F0}ms");
            }
        }));
    }

    private void OnMessageReceived(string from, string text)
    {
        Dispatcher.BeginInvoke(new Action(() => _chatList.Items.Add($"[{from}] {text}")));
    }

    private Border BuildHeader()
    {
        var header = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(235, 14, 20, 32)),
            BorderBrush = GlassBorder,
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
        titles.Children.Add(new TextBlock { Text = "🟨 局域网组网隧道", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(255, 196, 107)) });
        titles.Children.Add(new TextBlock { Text = "应用层组网 · 合法游戏联机用途 · 非内核虚拟网卡", FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)) });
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
        Foreground = TextBrush,
        Margin = new Thickness(0, 6, 0, 8),
    };

    private static TextBox Input(string tooltip, string defaultText) => new()
    {
        Height = 30,
        VerticalContentAlignment = VerticalAlignment.Center,
        Foreground = TextBrush,
        Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
        BorderBrush = GlassBorder,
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
