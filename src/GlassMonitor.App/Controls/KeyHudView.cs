using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GlassMonitor.App.ViewModels;
using GlassMonitor.Core.Configuration;
using GlassMonitor.Core.Input;

namespace GlassMonitor.App.Controls;

/// <summary>
/// Phase 2 新增：按键 HUD。
/// 只读取 InputMonitor 的轮询状态；不安装键盘/鼠标 Hook。
/// 松开后的冷却淡出由本地 50ms 定时器驱动，不影响输入采集。
/// </summary>
public sealed class KeyHudView : Border
{
    private readonly Dictionary<string, KeyCap> _caps = new();
    private readonly DispatcherTimer _timer;
    private Panel _panel = new WrapPanel();
    private KeyHudSettings? _settings;
    private MainViewModel? _viewModel;

    public KeyHudView()
    {
        SnapsToDevicePixels = true;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => UpdateState();
        _timer.Start();
    }

    public void ApplyPreset(HudPreset preset)
    {
        _settings = preset.KeyHud;
        _caps.Clear();
        _panel.Children.Clear();

        var settings = preset.KeyHud;
        var vertical = settings.Orientation.Equals("Vertical", StringComparison.OrdinalIgnoreCase);
        _panel = vertical
            ? new StackPanel { Orientation = Orientation.Vertical }
            : new WrapPanel { Orientation = Orientation.Horizontal };
        Child = _panel;

        Background = HudVisuals.HUDBackground(
            settings.BackgroundMode,
            settings.BackgroundColor,
            settings.BackgroundOpacity,
            settings.GlassStrength,
            Color.FromRgb(11, 16, 25));
        BorderBrush = HudVisuals.Brush(settings.BorderColor, Color.FromArgb(38, 255, 255, 255));
        BorderThickness = HudVisuals.ShowsBorder(settings.BackgroundMode)
            ? new Thickness(Math.Max(0, settings.BorderThickness))
            : new Thickness(0);
        CornerRadius = new CornerRadius(Math.Max(0, settings.CornerRadius));
        Padding = new Thickness(settings.Compact ? 5 : 8);
        Effect = HudVisuals.Glow(settings.GlowStrength, settings.BorderColor);

        var scale = Math.Clamp(settings.Scale, 0.5, 2.0);
        RenderTransformOrigin = new Point(0, 0);
        RenderTransform = scale == 1.0 ? null : new ScaleTransform(scale, scale);

        var font = HudVisuals.Font(settings.FontFamily, new FontFamily("Microsoft YaHei UI"));
        foreach (var binding in settings.Keys
                     .Where(key => key.Enabled)
                     .Where(key => settings.ShowMouse || key.Id is not ("LMB" or "RMB"))
                     .Where(key => settings.ShowWheel || key.Id is not ("WheelUp" or "WheelDown"))
                     .OrderBy(key => key.Order))
        {
            var keyCap = new Border
            {
                Background = HudVisuals.Background("#FFFFFF", 0.08, Colors.White),
                BorderBrush = HudVisuals.Brush(settings.BorderColor, Color.FromArgb(32, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Math.Max(0, settings.CornerRadius)),
                Padding = new Thickness(settings.Compact ? 7 : 10, settings.Compact ? 3 : 5, settings.Compact ? 7 : 10, settings.Compact ? 3 : 5),
                Margin = new Thickness(0, 0, settings.Compact ? 5 : 8, settings.Compact ? 5 : 8),
                MinWidth = settings.Compact ? 26 : 32,
            };

            var text = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(binding.Label) ? binding.Id : binding.Label,
                FontFamily = font,
                FontSize = settings.FontSize,
                Foreground = HudVisuals.Brush(settings.TextColor, Colors.White),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Effect = HudVisuals.TextEffect(settings.TextOutline, settings.TextOutlineColor, 0.6, 2),
            };

            keyCap.Child = text;
            _panel.Children.Add(keyCap);
            _caps[binding.Id] = new KeyCap(keyCap, text);
        }

        UpdateState();
    }

    public void Update(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        UpdateState();
    }

    private void UpdateState()
    {
        if (_settings is null || _viewModel is null)
        {
            return;
        }

        var snapshot = _viewModel.CurrentInput;
        var now = DateTime.UtcNow;

        foreach (var (id, cap) in _caps)
        {
            var key = ParseKey(id);
            var pressed = key.HasValue && snapshot.Pressed.Contains(key.Value);

            if (pressed)
            {
                cap.LastReleasedUtc = now;
            }

            var inCooldown = !pressed &&
                             _settings.Cooldown &&
                             (now - cap.LastReleasedUtc).TotalMilliseconds < _settings.CooldownMs;
            var highlight = pressed || inCooldown;

            if (highlight)
            {
                var opacity = pressed
                    ? 1.0
                    : Math.Clamp(
                        1.0 - (now - cap.LastReleasedUtc).TotalMilliseconds / Math.Max(1, _settings.CooldownMs),
                        0,
                        1);
                cap.Border.Background = HudVisuals.Background(
                    _settings.PressedColor,
                    Math.Clamp(opacity * 0.85, 0, 1),
                    Color.FromRgb(94, 231, 255));
                cap.Border.BorderBrush = HudVisuals.Brush(_settings.PressedColor, Colors.Cyan);
                cap.Text.Foreground = HudVisuals.Brush(_settings.PressedTextColor, Colors.Black);
            }
            else
            {
                cap.Border.Background = HudVisuals.Background("#FFFFFF", 0.08, Colors.White);
                cap.Border.BorderBrush = HudVisuals.Brush(_settings.BorderColor, Color.FromArgb(32, 255, 255, 255));
                cap.Text.Foreground = HudVisuals.Brush(_settings.TextColor, Colors.White);
            }
        }
    }

    private static InputKey? ParseKey(string id) => id switch
    {
        "W" => InputKey.W,
        "A" => InputKey.A,
        "S" => InputKey.S,
        "D" => InputKey.D,
        "Space" => InputKey.Space,
        "Shift" => InputKey.Shift,
        "Ctrl" => InputKey.Ctrl,
        "Alt" => InputKey.Alt,
        "Tab" => InputKey.Tab,
        "E" => InputKey.E,
        "R" => InputKey.R,
        "LMB" => InputKey.LeftMouse,
        "RMB" => InputKey.RightMouse,
        "WheelUp" => InputKey.WheelUp,
        "WheelDown" => InputKey.WheelDown,
        _ => null,
    };

    private sealed class KeyCap
    {
        public KeyCap(Border border, TextBlock text)
        {
            Border = border;
            Text = text;
            LastReleasedUtc = DateTime.MinValue;
        }

        public Border Border { get; }

        public TextBlock Text { get; }

        public DateTime LastReleasedUtc { get; set; }
    }
}
