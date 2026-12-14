using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GlassTunnel.App.Services;
using GlassTunnel.App.ViewModels;

namespace GlassTunnel.App.Windows;

/// <summary>
/// AI 桌面助手：OpenAI 兼容接口，支持屏幕截图 + 逐条确认的桌面操作。
/// Key 用 DPAPI 保存；所有控制动作默认弹窗确认，不存在静默执行。
/// </summary>
public sealed class AiChatWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly AiService _ai;
    private readonly List<AiChatMessage> _history = new();
    private readonly TextBox _chat;
    private readonly TextBox _input;
    private readonly TextBox _baseUrl;
    private readonly TextBox _model;
    private readonly PasswordBox _key;
    private readonly CheckBox _allowScreen;
    private readonly TextBlock _status;
    private readonly Button _send;

    public AiChatWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        _ai = new AiService(viewModel.Services.Settings);

        Title = "AI 助手";
        Width = 780;
        Height = 740;
        MinWidth = 620;
        MinHeight = 560;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        AllowsTransparency = true;
        Topmost = true;
        Background = new SolidColorBrush(Color.FromArgb(235, 7, 11, 18));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(BuildHeader());

        var body = new Grid { Margin = new Thickness(14, 10, 14, 14) };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var config = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        _baseUrl = Field(config, "Base URL", _ai.Settings.BaseUrl, 250);
        _model = Field(config, "模型", _ai.Settings.Model, 150);
        var keyPanel = new StackPanel { Width = 190, Margin = new Thickness(0, 0, 8, 6) };
        keyPanel.Children.Add(new TextBlock { Text = "API Key", FontSize = 9, Foreground = Muted });
        _key = new PasswordBox
        {
            Height = 28,
            Padding = new Thickness(6, 3, 6, 3),
            Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
            Foreground = TextBrush,
            BorderBrush = GlassBorder,
            BorderThickness = new Thickness(1),
        };
        keyPanel.Children.Add(_key);
        config.Children.Add(keyPanel);

        var save = ActionButton("保存配置", SaveConfig, true);
        save.Margin = new Thickness(0, 14, 8, 0);
        config.Children.Add(save);

        _allowScreen = new CheckBox
        {
            Content = "允许 AI 看屏幕（每次提问附带截图）",
            IsChecked = _ai.Settings.AllowScreen,
            Foreground = TextBrush,
            FontSize = 10,
            Margin = new Thickness(0, 18, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        config.Children.Add(_allowScreen);
        body.Children.Add(config);

        _chat = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = new SolidColorBrush(Color.FromArgb(35, 0, 0, 0)),
            Foreground = TextBrush,
            BorderBrush = GlassBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10),
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 8),
        };
        Grid.SetRow(_chat, 1);
        body.Children.Add(_chat);

        var bottom = new Grid();
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _input = new TextBox
        {
            Height = 64,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
            Foreground = TextBrush,
            BorderBrush = GlassBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8),
            FontSize = 12,
        };
        _input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
            {
                _ = SendAsync();
                e.Handled = true;
            }
        };
        bottom.Children.Add(_input);

        var buttons = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
        _send = ActionButton("发送", () => _ = SendAsync(), true);
        buttons.Children.Add(_send);
        var clear = ActionButton("清空", ClearChat, false);
        clear.Margin = new Thickness(0, 6, 0, 0);
        buttons.Children.Add(clear);
        Grid.SetColumn(buttons, 1);
        bottom.Children.Add(buttons);

        Grid.SetRow(bottom, 2);
        body.Children.Add(bottom);

        _status = new TextBlock
        {
            Text = "Ctrl+Enter 发送 · 控制动作会逐条确认 · 截图可能包含隐私",
            FontSize = 9,
            Foreground = Muted,
            Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetRow(_status, 3);
        body.Children.Add(_status);

        Grid.SetRow(body, 1);
        root.Children.Add(body);
        Content = root;
        GlassWindow.Apply(this);

        if (_ai.HasKey)
        {
            _key.Password = "********";
        }

        if (!_ai.Settings.Enabled)
        {
            _status.Text = "AI 功能已在设置中关闭。";
        }
    }

    private async Task SendAsync()
    {
        var text = _input.Text.Trim();
        if (string.IsNullOrWhiteSpace(text) || !_send.IsEnabled)
        {
            return;
        }

        if (!_ai.HasKey)
        {
            _status.Text = "请先填写 API Key 并保存。";
            return;
        }

        _send.IsEnabled = false;
        _input.Clear();
        Append("你", text);
        _history.Add(new AiChatMessage("user", text));

        try
        {
            string? screenshot = null;
            if (_allowScreen.IsChecked == true)
            {
                _status.Text = "截取屏幕…";
                var handle = new WindowInteropHelper(this).Handle;
                screenshot = await Task.Run(() => ComputerControlService.CaptureScreenJpeg(handle));
            }

            _status.Text = "AI 思考中…";
            var result = await _ai.SendAsync(
                _history,
                _allowScreen.IsChecked == true,
                screenshot,
                ExecuteToolAsync);

            if (!string.IsNullOrWhiteSpace(result.Text))
            {
                Append("AI", result.Text);
                _history.Add(new AiChatMessage("assistant", result.Text));
            }

            if (result.ActionLog.Count > 0)
            {
                Append("动作", string.Join("\n", result.ActionLog));
            }

            _status.Text = $"完成 · {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            Append("错误", ex.Message);
            _status.Text = "请求失败";
        }
        finally
        {
            _send.IsEnabled = true;
        }
    }

    private Task<string> ExecuteToolAsync(AiToolCall call) =>
        Dispatcher.InvokeAsync(() => ExecuteToolCore(call)).Task;

    private string ExecuteToolCore(AiToolCall call)
    {
        using var document = JsonDocument.Parse(
            string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson);
        var args = document.RootElement;

        if (call.Name == "list_windows")
        {
            var windows = ComputerControlService.ListWindows()
                .Take(30)
                .Select(item => $"{item.Pid}\t{item.Process}\t{item.Title}");
            return "当前窗口：\n" + string.Join("\n", windows);
        }

        var description = call.Name switch
        {
            "focus_window" => $"聚焦窗口 PID {GetInt(args, "pid")}",
            "open_url" => $"打开链接：{GetString(args, "url")}",
            "open_app" => $"启动程序：{GetString(args, "command")}",
            "type_text" => $"输入文本：{GetString(args, "text")}",
            "press_keys" => $"发送按键：{GetString(args, "keys")}",
            "mouse_click" => $"鼠标点击 ({GetInt(args, "x")}, {GetInt(args, "y")}) {GetString(args, "button", "left")}",
            _ => null,
        };

        if (description is null)
        {
            return "未知工具：" + call.Name;
        }

        var confirm = MessageBox.Show(
            $"AI 请求执行：\n\n{description}\n\n只在你确认这是你想要的操作时允许。",
            "AI 控制确认",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (confirm != MessageBoxResult.Yes)
        {
            return "用户拒绝执行。";
        }

        switch (call.Name)
        {
            case "focus_window":
                return ComputerControlService.FocusWindow(GetInt(args, "pid"))
                    ? "窗口已聚焦。"
                    : "窗口不存在或无法聚焦。";
            case "open_url":
                ComputerControlService.OpenUrl(GetString(args, "url"));
                return "已打开链接。";
            case "open_app":
                ComputerControlService.OpenApp(GetString(args, "command"));
                return "已启动程序。";
            case "type_text":
                ComputerControlService.TypeText(GetString(args, "text"));
                return "已输入文本。";
            case "press_keys":
                ComputerControlService.PressKeys(GetString(args, "keys"));
                return "已发送按键。";
            case "mouse_click":
                ComputerControlService.Click(
                    GetInt(args, "x"), GetInt(args, "y"), GetString(args, "button", "left"));
                return "已点击。";
            default:
                return "未知工具。";
        }
    }

    private static string GetString(JsonElement args, string name, string fallback = "")
    {
        return args.TryGetProperty(name, out var node) && node.ValueKind == JsonValueKind.String
            ? node.GetString() ?? fallback
            : fallback;
    }

    private static int GetInt(JsonElement args, string name)
    {
        return args.TryGetProperty(name, out var node) && node.TryGetInt32(out var value) ? value : 0;
    }

    private void SaveConfig()
    {
        _ai.Settings.BaseUrl = string.IsNullOrWhiteSpace(_baseUrl.Text)
            ? "https://api.openai.com/v1"
            : _baseUrl.Text.Trim().TrimEnd('/');
        _ai.Settings.Model = string.IsNullOrWhiteSpace(_model.Text) ? "gpt-4o-mini" : _model.Text.Trim();
        _ai.Settings.AllowScreen = _allowScreen.IsChecked == true;

        var key = _key.Password.Trim();
        if (key.Length > 0 && key != "********")
        {
            _ai.SaveKey(key);
            _key.Password = "********";
        }

        _viewModel.Services.Settings.Save();
        _status.Text = "配置已保存（Key 使用 Windows DPAPI 加密）。";
    }

    private void ClearChat()
    {
        _history.Clear();
        _chat.Clear();
        _status.Text = "对话已清空。";
    }

    private void Append(string role, string text)
    {
        _chat.AppendText($"[{role}] {text}\n\n");
        _chat.ScrollToEnd();
    }

    private Border BuildHeader()
    {
        var header = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(235, 12, 18, 30)),
            BorderBrush = GlassBorder,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(16, 8, 10, 8),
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
            Text = "AI 助手",
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextBrush,
        });
        titles.Children.Add(new TextBlock
        {
            Text = "OpenAI 兼容 · 可看屏幕 · 控制逐条确认",
            FontSize = 9,
            Foreground = Muted,
        });
        grid.Children.Add(titles);
        var close = new Button
        {
            Content = "✕",
            Width = 34,
            Height = 30,
            Foreground = Muted,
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

    private static TextBox Field(Panel parent, string label, string value, double width)
    {
        var panel = new StackPanel { Width = width, Margin = new Thickness(0, 0, 8, 6) };
        panel.Children.Add(new TextBlock { Text = label, FontSize = 9, Foreground = Muted });
        var box = new TextBox
        {
            Text = value,
            Height = 28,
            Padding = new Thickness(6, 3, 6, 3),
            Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
            Foreground = TextBrush,
            BorderBrush = GlassBorder,
            BorderThickness = new Thickness(1),
        };
        panel.Children.Add(box);
        parent.Children.Add(panel);
        return box;
    }

    private static Button ActionButton(string text, Action action, bool primary)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(12, 6, 12, 6),
            FontSize = 10,
            Cursor = Cursors.Hand,
            Foreground = primary ? new SolidColorBrush(Color.FromRgb(6, 18, 26)) : TextBrush,
            Background = primary ? new SolidColorBrush(Color.FromRgb(94, 231, 255)) : new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
            BorderBrush = GlassBorder,
            BorderThickness = new Thickness(1),
        };
        button.Click += (_, _) => action();
        return button;
    }

    private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(244, 248, 255));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(168, 182, 204));
    private static readonly Brush GlassBorder = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
}
