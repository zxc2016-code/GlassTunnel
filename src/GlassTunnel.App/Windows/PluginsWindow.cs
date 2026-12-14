using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using GlassTunnel.App.Services;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassTunnel.App.ViewModels;
using GlassTunnel.Core.Configuration;
using Microsoft.Win32;

namespace GlassTunnel.App.Windows;

/// <summary>
/// 【Phase 4】插件管理中心（液态玻璃）。
/// 插件为“配置化”JSON（.gtoolplugin），不执行任意脚本：天然隔离、无沙箱逃逸。
/// 支持导入/导出/启用禁用/卸载/一键暂停/查看说明/运行安全动作。
/// </summary>
public sealed class PluginsWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Action<string> _internalAction;
    private readonly ListBox _list;
    private readonly TextBlock _detail;
    private readonly StackPanel _runPanel = new();

    public PluginsWindow(MainViewModel viewModel, Action<string> internalAction)
    {
        _viewModel = viewModel;
        _internalAction = internalAction;

        Title = "插件管理中心";
        Width = 860;
        Height = 600;
        MinWidth = 680;
        MinHeight = 500;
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

        var left = new StackPanel();
        left.Children.Add(Section("插件列表"));
        _list = new ListBox { Height = 300, Background = Glass, BorderThickness = new Thickness(0), Foreground = TextBrush };
        _list.SelectionChanged += (_, _) => RefreshDetail();
        left.Children.Add(_list);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        actions.Children.Add(Button("导入插件", Import, true));
        actions.Children.Add(Button("导出选中", Export, false));
        actions.Children.Add(Button("启用/禁用", Toggle, false));
        actions.Children.Add(Button("卸载", Remove, false));
        left.Children.Add(actions);

        var pause = new CheckBox
        {
            Content = "一键暂停全部插件",
            IsChecked = _viewModel.Settings.PluginsPaused,
            Foreground = TextBrush,
            Margin = new Thickness(0, 10, 0, 0),
        };
        pause.Checked += (_, _) => SetPaused(true);
        pause.Unchecked += (_, _) => SetPaused(false);
        left.Children.Add(pause);
        left.Children.Add(Button("导出示例插件模板", ExportSample, false));

        var leftCard = Card(left);
        body.Children.Add(leftCard);

        var right = new StackPanel();
        right.Children.Add(Section("说明与动作"));
        _detail = new TextBlock { Text = "选择左侧插件查看。", FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        right.Children.Add(_detail);

        right.Children.Add(_runPanel);

        var rightCard = Card(right);
        Grid.SetColumn(rightCard, 2);
        body.Children.Add(rightCard);

        Grid.SetRow(body, 1);
        root.Children.Add(body);
        Content = root;
        GlassWindow.Apply(this);

        RefreshList();
    }

    private static readonly Brush Glass = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255));
    private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(244, 248, 255));
    private static readonly Brush Border = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255));

    private void RefreshList()
    {
        _list.Items.Clear();
        foreach (var plugin in _viewModel.Settings.Plugins)
        {
            _list.Items.Add($"[{(plugin.Enabled ? "启用" : "禁用")}] {plugin.Name} v{plugin.Version}");
        }
    }

    private PluginManifest? Selected()
    {
        var index = _list.SelectedIndex;
        return index >= 0 && index < _viewModel.Settings.Plugins.Count
            ? _viewModel.Settings.Plugins[index]
            : null;
    }

    private void RefreshDetail()
    {
        var plugin = Selected();
        if (plugin is null)
        {
            _detail.Text = "选择左侧插件查看。";
            return;
        }

        _detail.Text = $"{plugin.Name} v{plugin.Version}\n作者：{plugin.Author}\n{plugin.Description}\n动作数：{plugin.Actions.Count} · 识别规则：{plugin.GameRules.Count}";

        _runPanel.Children.Clear();
        foreach (var action in plugin.Actions)
        {
            var btn = Button(action.Label, () => RunAction(action), false);
            _runPanel.Children.Add(btn);
        }
    }

    private void RunAction(PluginAction action)
    {
        if (_viewModel.Settings.PluginsPaused)
        {
            MessageBox.Show("插件已全局暂停。", "插件", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            switch (action.Type)
            {
                case "OpenUrl":
                    Process.Start(new ProcessStartInfo(action.Target) { UseShellExecute = true });
                    break;
                case "ShowMessage":
                    MessageBox.Show(action.Target, "插件", MessageBoxButton.OK, MessageBoxImage.Information);
                    break;
                default:
                    _internalAction(action.Type);
                    break;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"动作执行失败：{ex.Message}", "插件", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Import()
    {
        var dialog = new OpenFileDialog { Filter = "插件 (*.gtoolplugin)|*.gtoolplugin|JSON (*.json)|*.json" };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var json = File.ReadAllText(dialog.FileName);
            var plugin = JsonSerializer.Deserialize<PluginManifest>(json);
            if (plugin is null || string.IsNullOrWhiteSpace(plugin.Name))
            {
                MessageBox.Show("插件文件无效（缺少名称）。", "插件", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(plugin.Id))
            {
                plugin.Id = Guid.NewGuid().ToString("N")[..8];
            }

            _viewModel.Settings.Plugins.Add(plugin);
            _viewModel.Services.Settings.Save();
            RefreshList();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导入失败：{ex.Message}", "插件", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Export()
    {
        var plugin = Selected();
        if (plugin is null)
        {
            return;
        }

        var dialog = new SaveFileDialog { Filter = "插件 (*.gtoolplugin)|*.gtoolplugin", FileName = $"{plugin.Name}.gtoolplugin" };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(plugin, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败：{ex.Message}", "插件", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Toggle()
    {
        var plugin = Selected();
        if (plugin is null)
        {
            return;
        }

        plugin.Enabled = !plugin.Enabled;
        _viewModel.Services.Settings.Save();
        RefreshList();
    }

    private void Remove()
    {
        var plugin = Selected();
        if (plugin is null)
        {
            return;
        }

        _viewModel.Settings.Plugins.Remove(plugin);
        _viewModel.Services.Settings.Save();
        RefreshList();
        _detail.Text = "选择左侧插件查看。";
    }

    private void SetPaused(bool paused)
    {
        _viewModel.Settings.PluginsPaused = paused;
        _viewModel.Services.Settings.Save();
    }

    private void ExportSample()
    {
        var sample = new PluginManifest
        {
            Id = "sample-tools",
            Name = "示例工具插件",
            Version = "1.0",
            Author = "you",
            Description = "演示插件：一个打开官网的按钮 + 一个提示按钮。",
            Actions = new List<PluginAction>
            {
                new() { Type = "OpenUrl", Label = "打开示例官网", Target = "https://example.com" },
                new() { Type = "ShowMessage", Label = "显示提示", Target = "这是一个示例插件动作。" },
            },
            GameRules = new List<PluginGameRule>
            {
                new() { ProcessNames = "example.exe", PresetId = "" },
            },
        };

        var dialog = new SaveFileDialog { Filter = "插件 (*.gtoolplugin)|*.gtoolplugin", FileName = "sample.gtoolplugin" };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(sample, new JsonSerializerOptions { WriteIndented = true }));
    }

    private Border BuildHeader()
    {
        var header = new Border { Background = new SolidColorBrush(Color.FromArgb(235, 14, 20, 32)), BorderBrush = Border, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(18, 8, 12, 8) };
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
        titles.Children.Add(new TextBlock { Text = "🟪 插件管理中心", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(167, 139, 250)) });
        titles.Children.Add(new TextBlock { Text = "配置化插件 · 不执行脚本 · 天然沙箱隔离", FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(108, 123, 146)) });
        grid.Children.Add(titles);
        var close = new Button { Content = "✕", Width = 34, Height = 30, Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 1);
        grid.Children.Add(close);
        header.Child = grid;
        return header;
    }

    private static TextBlock Section(string text) => new() { Text = text, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = TextBrush, Margin = new Thickness(0, 4, 0, 8) };

    private static Border Card(UIElement child) => new() { Background = Glass, BorderBrush = Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(14), Child = child };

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
