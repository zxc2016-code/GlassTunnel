using System.Diagnostics;
using System.IO;
using System.Windows;
using GlassTunnel.App.Services;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassTunnel.App.ViewModels;
using GlassTunnel.Core.Configuration;

namespace GlassTunnel.App.Windows;

/// <summary>
/// 【Phase 4】Minecraft 独立工具箱（液态玻璃窗口）。
/// 提供快捷目录、崩溃日志解析、快捷启动配置管理。
/// 只做信息展示与辅助，不注入、不读游戏内存、不作弊。
/// </summary>
public sealed class McToolboxWindow : Window
{
    private readonly MainViewModel _viewModel;
    private ListBox _launchList = new();
    private TextBox _logBox = new();
    private TextBox _nameBox = new();
    private TextBox _commandBox = new();
    private TextBox _argsBox = new();
    private TextBlock _mcTime = new();
    private WrapPanel _packsPanel = new();

    public McToolboxWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;

        Title = "Minecraft 工具箱";
        Width = 900;
        Height = 700;
        MinWidth = 720;
        MinHeight = 560;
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
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        body.Children.Add(BuildLeftColumn());

        var right = new StackPanel();
        right.Children.Add(BuildLaunchSection());
        right.Children.Add(BuildLogSection());
        Grid.SetColumn(right, 2);
        body.Children.Add(right);

        Grid.SetRow(body, 1);
        root.Children.Add(body);
        Content = root;
        GlassWindow.Apply(this);

        Loaded += (_, _) =>
        {
            RefreshLaunchList();
            RefreshPackCounts();
            UpdateMcTime();
        };
        _viewModel.TelemetryUpdated += OnTelemetryUpdated;
        Closed += (_, _) => _viewModel.TelemetryUpdated -= OnTelemetryUpdated;
    }

    private void OnTelemetryUpdated()
    {
        Dispatcher.BeginInvoke(new Action(UpdateMcTime));
    }

    private void UpdateMcTime()
    {
        var game = _viewModel.CurrentGame;
        var isMc = game is not null &&
                   (game.ProcessName.StartsWith("javaw", StringComparison.OrdinalIgnoreCase) ||
                    game.ProcessName.StartsWith("java", StringComparison.OrdinalIgnoreCase) ||
                    game.ProcessName.StartsWith("Minecraft.Windows", StringComparison.OrdinalIgnoreCase));

        _mcTime.Text = isMc
            ? $"MC 独立时长：本次 {_viewModel.GameSessionText} · 今日 {_viewModel.GameTodayText} · 累计 {_viewModel.GameTotalText}"
            : "未检测到 Minecraft 进程（识别 javaw/java/Minecraft.Windows）";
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
            Text = "🟩 Minecraft 工具箱",
            FontFamily = new FontFamily("Segoe UI Variable Display, Microsoft YaHei UI"),
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(94, 242, 176)),
        });
        titles.Children.Add(new TextBlock
        {
            Text = "只读辅助 · 不注入 / 不读游戏内存 / 不作弊",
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

    private Border BuildLeftColumn()
    {
        var panel = new StackPanel();

        panel.Children.Add(SectionTitle("快捷目录"));
        var dirs = new[] { "saves", "mods", "resourcepacks", "shaderpacks", "logs", "crash-reports" };
        var dirNames = new[] { "存档", "Mods", "资源包", "光影", "日志", "崩溃报告" };
        var wrap = new WrapPanel();
        for (var i = 0; i < dirs.Length; i++)
        {
            wrap.Children.Add(DirButton(dirNames[i], dirs[i]));
        }

        wrap.Children.Add(DirButton("根目录", null));
        panel.Children.Add(wrap);

        var packsHeader = new Grid { Margin = new Thickness(0, 4, 0, 8) };
        packsHeader.Children.Add(new TextBlock
        {
            Text = "资源包 / 光影（只读列表）",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var refresh = new Button
        {
            Content = "刷新",
            Padding = new Thickness(10, 3, 10, 3),
            FontSize = 9,
            HorizontalAlignment = HorizontalAlignment.Right,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)),
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
            BorderThickness = new Thickness(1),
        };
        refresh.Click += (_, _) => RefreshPackCounts();
        packsHeader.Children.Add(refresh);
        panel.Children.Add(packsHeader);

        _packsPanel = new WrapPanel();
        panel.Children.Add(_packsPanel);

        _mcTime = new TextBlock
        {
            Text = "未检测到 Minecraft 进程",
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(94, 242, 176)),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0),
        };
        panel.Children.Add(_mcTime);

        var info = new TextBlock
        {
            Text = "识别：Java 版（javaw/java）· 基岩版（Minecraft.Windows）。\nJava 内存=进程工作集，可用内存=系统剩余（近似）。\nTPS / 实体 / 区块 / 维度需游戏内 Mod API 或 OCR，暂不提供。",
            FontSize = 9,
            Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 0),
        };
        panel.Children.Add(info);

        var card = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14),
            Child = panel,
        };
        return card;
    }

    private Border BuildLaunchSection()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionTitle("快捷启动配置"));

        _nameBox = InputBox("名称", 200);
        _commandBox = InputBox("程序 / 命令（例如 javaw.exe 或完整路径）", 340);
        _argsBox = InputBox("参数（可空）", 340);
        panel.Children.Add(_nameBox);
        panel.Children.Add(_commandBox);
        panel.Children.Add(_argsBox);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 8) };
        buttons.Children.Add(ActionButton("添加配置", AddLaunch, primary: true));
        buttons.Children.Add(ActionButton("启动选中", LaunchSelected, primary: false));
        buttons.Children.Add(ActionButton("删除选中", RemoveSelected, primary: false));
        panel.Children.Add(buttons);

        _launchList = new ListBox
        {
            Height = 150,
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            BorderThickness = new Thickness(0),
        };
        panel.Children.Add(_launchList);

        var card = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 0, 0, 12),
            Child = panel,
        };
        return card;
    }

    private Border BuildLogSection()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionTitle("崩溃 / 错误日志解析"));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        buttons.Children.Add(ActionButton("读取最新崩溃报告", () => ReadCrashLog(), primary: false));
        buttons.Children.Add(ActionButton("读取 latest.log 异常", () => ReadLatestLog(), primary: false));
        panel.Children.Add(buttons);

        _logBox = new TextBox
        {
            Height = 220,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(214, 224, 240)),
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255)),
            BorderThickness = new Thickness(1),
        };
        panel.Children.Add(_logBox);

        var card = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14),
            Child = panel,
        };
        return card;
    }

    private void RefreshLaunchList()
    {
        _launchList.Items.Clear();
        foreach (var config in _viewModel.Settings.McLaunchConfigs)
        {
            _launchList.Items.Add(config.Name);
        }
    }

    private void RefreshPackCounts()
    {
        try
        {
            _packsPanel.Children.Clear();
            foreach (var (label, folder) in new[] { ("资源包", "resourcepacks"), ("光影", "shaderpacks") })
            {
                var count = ListDir(folder).Count;
                _packsPanel.Children.Add(new TextBlock
                {
                    Text = $"{label}：{count} 个",
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)),
                    Margin = new Thickness(0, 0, 16, 0),
                });
            }
        }
        catch
        {
            // 计数失败不影响窗口。
        }
    }

    private void AddLaunch()
    {
        var name = _nameBox.Text.Trim();
        var command = _commandBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(command))
        {
            MessageBox.Show("请填写名称和程序/命令。", "Minecraft 工具箱", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _viewModel.Settings.McLaunchConfigs.Add(new McLaunchConfig
        {
            Name = name,
            Command = command,
            Args = _argsBox.Text.Trim(),
        });
        _viewModel.Services.Settings.Save();
        _nameBox.Clear();
        _commandBox.Clear();
        _argsBox.Clear();
        RefreshLaunchList();
    }

    private void LaunchSelected()
    {
        if (_launchList.SelectedIndex < 0 ||
            _launchList.SelectedIndex >= _viewModel.Settings.McLaunchConfigs.Count)
        {
            return;
        }

        var config = _viewModel.Settings.McLaunchConfigs[_launchList.SelectedIndex];
        try
        {
            // 容错：用户把参数也写进了“程序/命令”输入框时，自动拆分。
            var command = (config.Command ?? string.Empty).Trim();
            var args = (config.Args ?? string.Empty).Trim();
            if (command.StartsWith('"'))
            {
                var close = command.IndexOf('"', 1);
                if (close > 1)
                {
                    if (string.IsNullOrWhiteSpace(args))
                    {
                        args = command[(close + 1)..].Trim();
                    }

                    command = command[1..close];
                }
            }
            else if (string.IsNullOrWhiteSpace(args) && command.Contains(' '))
            {
                var split = command.IndexOf(' ');
                args = command[(split + 1)..].Trim();
                command = command[..split].Trim();
            }

            if (string.IsNullOrWhiteSpace(command))
            {
                MessageBox.Show("启动命令为空。", "Minecraft 工具箱", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var psi = new ProcessStartInfo(command)
            {
                Arguments = args,
                UseShellExecute = true,
            };
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"启动失败：{ex.Message}", "Minecraft 工具箱", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RemoveSelected()
    {
        if (_launchList.SelectedIndex < 0 ||
            _launchList.SelectedIndex >= _viewModel.Settings.McLaunchConfigs.Count)
        {
            return;
        }

        _viewModel.Settings.McLaunchConfigs.RemoveAt(_launchList.SelectedIndex);
        _viewModel.Services.Settings.Save();
        RefreshLaunchList();
    }

    private void ReadCrashLog()
    {
        try
        {
            if (!TryGetMcRoot(out var root))
            {
                _logBox.Text = "未找到 Minecraft 目录（Java 版 .minecraft 或基岩版 com.mojang）。";
                return;
            }

            var dir = Path.Combine(root, "crash-reports");
            if (!Directory.Exists(dir))
            {
                _logBox.Text = "未找到崩溃报告目录（crash-reports）。";
                return;
            }

            var file = Directory.GetFiles(dir, "*.txt")
                .OrderByDescending(File.GetLastWriteTime)
                .FirstOrDefault();

            if (file is null)
            {
                _logBox.Text = "未找到崩溃报告（crash-reports/*.txt）。";
                return;
            }

            _logBox.Text = ExtractErrors(File.ReadAllText(file));
        }
        catch (Exception ex)
        {
            _logBox.Text = $"读取崩溃报告失败：{ex.Message}";
        }
    }

    private void ReadLatestLog()
    {
        try
        {
            if (!TryGetMcRoot(out var root))
            {
                _logBox.Text = "未找到 Minecraft 目录（Java 版 .minecraft 或基岩版 com.mojang）。";
                return;
            }

            var file = Path.Combine(root, "logs", "latest.log");
            if (!File.Exists(file))
            {
                _logBox.Text = "未找到 logs/latest.log。";
                return;
            }

            _logBox.Text = ExtractErrors(File.ReadAllText(file));
        }
        catch (Exception ex)
        {
            _logBox.Text = $"读取 latest.log 失败：{ex.Message}";
        }
    }

    private static string ExtractErrors(string content)
    {
        var all = content.Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
        var result = new List<string>();
        for (var i = 0; i < all.Length && result.Count < 40; i++)
        {
            var trimmed = all[i].TrimStart();
            if (trimmed.StartsWith("Caused by", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("Exception", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("FATAL", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(all[i]);
                var added = 0;
                for (var j = i + 1; j < all.Length && added < 6; j++, added++)
                {
                    var next = all[j].TrimStart();
                    if (!next.StartsWith("at ", StringComparison.OrdinalIgnoreCase) &&
                        !next.StartsWith("...", StringComparison.Ordinal))
                    {
                        break;
                    }

                    result.Add(all[j]);
                    i = j;
                }
            }
        }

        return result.Count == 0
            ? "未发现明显异常（Caused by / Exception / ERROR）。"
            : string.Join(Environment.NewLine, result);
    }

    private Button DirButton(string label, string? sub)
    {
        var btn = new Button
        {
            Content = label,
            Padding = new Thickness(12, 7, 12, 7),
            Margin = new Thickness(0, 0, 8, 8),
            FontSize = 10,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
            BorderThickness = new Thickness(1),
        };
        btn.Click += (_, _) => OpenDir(sub);
        return btn;
    }

    private void OpenDir(string? sub)
    {
        try
        {
            if (!TryGetMcRoot(out var root))
            {
                MessageBox.Show(
                    "未找到 Minecraft 目录（Java 版 .minecraft 或基岩版 com.mojang）。请先安装/启动一次游戏。",
                    "Minecraft 工具箱",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var path = sub is null ? root : Path.Combine(root, sub);
            if (!Directory.Exists(path))
            {
                if (sub is null)
                {
                    MessageBox.Show("Minecraft 根目录不存在。", "Minecraft 工具箱", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                Directory.CreateDirectory(path);
            }

            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"打开目录失败：{ex.Message}", "Minecraft 工具箱", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private List<string> ListDir(string sub)
    {
        var result = new List<string>();
        try
        {
            if (!TryGetMcRoot(out var root))
            {
                return result;
            }

            var path = Path.Combine(root, sub);
            if (Directory.Exists(path))
            {
                result.AddRange(Directory.GetDirectories(path));
            }
        }
        catch
        {
            // 权限/占用失败返回空。
        }

        return result;
    }

    private static bool TryGetMcRoot(out string root)
    {
        var java = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            ".minecraft");
        if (Directory.Exists(java))
        {
            root = java;
            return true;
        }

        var bedrock = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages",
            "Microsoft.MinecraftUWP_8wekyb3d8bbwe",
            "LocalState",
            "games",
            "com.mojang");
        if (Directory.Exists(bedrock))
        {
            root = bedrock;
            return true;
        }

        root = java;
        return false;
    }

    private static TextBlock SectionTitle(string text) => new()
    {
        Text = text,
        FontSize = 13,
        FontWeight = FontWeights.SemiBold,
        Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
        Margin = new Thickness(0, 4, 0, 8),
    };

    private static TextBox InputBox(string tooltip, double width) => new()
    {
        Width = width,
        Height = 30,
        Margin = new Thickness(0, 0, 0, 6),
        VerticalContentAlignment = VerticalAlignment.Center,
        Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
        Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
        BorderThickness = new Thickness(1),
        ToolTip = tooltip,
    };

    private static Button ActionButton(string text, Action action, bool primary)
    {
        var btn = new Button
        {
            Content = text,
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 0, 8, 0),
            FontSize = 10,
            Cursor = Cursors.Hand,
            Foreground = primary
                ? new SolidColorBrush(Color.FromRgb(244, 248, 255))
                : new SolidColorBrush(Color.FromRgb(168, 182, 204)),
            Background = primary
                ? new SolidColorBrush(Color.FromArgb(34, 94, 231, 255))
                : new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            BorderBrush = primary
                ? new SolidColorBrush(Color.FromArgb(60, 94, 231, 255))
                : new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
            BorderThickness = new Thickness(1),
        };
        btn.Click += (_, _) => action();
        return btn;
    }
}
