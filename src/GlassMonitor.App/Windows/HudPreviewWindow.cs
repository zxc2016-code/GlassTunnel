using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassMonitor.App.Controls;
using GlassMonitor.App.ViewModels;
using GlassMonitor.Core.Configuration;
using Screen = System.Windows.Forms.Screen;

namespace GlassMonitor.App.Windows;

/// <summary>
/// Phase 2 新增：HUD 桌面预览 / 编辑窗口（安全替代方案）。
///
/// 它是一个普通窗口，不需要覆盖游戏、不需要注入、不会被反作弊当成覆盖层；
/// 用户在这里拖动主 HUD / 按键 HUD，保存后的坐标直接供游戏内覆盖层使用。
/// </summary>
public sealed class HudPreviewWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Canvas _canvas;
    private readonly MetricHudView _metricView;
    private readonly KeyHudView _keyView;
    private readonly TextBlock _status;

    private HudPreset? _preset;
    private FrameworkElement? _dragTarget;
    private Point _dragOffset;
    private bool _dragging;
    private bool _editMode;
    private readonly System.Windows.Threading.DispatcherTimer _topmostTimer;

    public HudPreviewWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;

        Title = "HUD 桌面预览";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(115, 4, 8, 14));
        Topmost = true;
        ShowInTaskbar = true;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = 1000;
        Height = 700;

        // Canvas 与窗口同尺寸，保证预览坐标 (0,0) 就是屏幕左上角，
        // 和游戏内覆盖层使用同一套坐标；工具栏浮在 Canvas 上方。
        var root = new Grid();

        var toolbar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(220, 10, 16, 26)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 8, 10, 8),
        };

        var toolbarGrid = new Grid();
        toolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _status = new TextBlock
        {
            Text = "HUD 桌面预览 · 拖动面板调整位置 · 松开后自动吸附屏幕边缘",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        toolbarGrid.Children.Add(_status);

        var editButton = new Button
        {
            Content = "布局编辑",
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(8, 0, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(244, 248, 255)),
            Background = new SolidColorBrush(Color.FromArgb(34, 94, 231, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 94, 231, 255)),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
        };
        editButton.Click += (_, _) => ToggleEditMode();

        var resetButton = new Button
        {
            Content = "重置全部位置",
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(8, 0, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(168, 182, 204)),
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
        };
        resetButton.Click += (_, _) => ResetAllPositions();

        var closeButton = new Button
        {
            Content = "保存并关闭",
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(8, 0, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(6, 18, 26)),
            Background = new SolidColorBrush(Color.FromRgb(94, 231, 255)),
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
        };
        closeButton.Click += (_, _) => Close();

        var rightActions = new StackPanel { Orientation = Orientation.Horizontal };
        rightActions.Children.Add(editButton);
        rightActions.Children.Add(resetButton);
        rightActions.Children.Add(closeButton);
        Grid.SetColumn(rightActions, 1);
        toolbarGrid.Children.Add(rightActions);

        toolbar.Child = toolbarGrid;
        toolbar.VerticalAlignment = VerticalAlignment.Top;
        Panel.SetZIndex(toolbar, 10);

        _canvas = new Canvas();
        root.Children.Add(_canvas);
        root.Children.Add(toolbar);

        _metricView = new MetricHudView();
        _metricView.ItemMoved += OnItemMoved;
        _keyView = new KeyHudView();
        _canvas.Children.Add(_metricView);
        _canvas.Children.Add(_keyView);

        AttachDrag(_metricView);
        AttachDrag(_keyView);

        Content = root;
        SourceInitialized += (_, _) =>
        {
            PositionOnMonitor(_viewModel.Settings.Overlay.MonitorIndex);
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                // 某些远程/多屏组合下 WPF Topmost 会被普通窗口覆盖，显式再置顶一次。
                SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0010);
            }
        };
        Closing += (_, _) => SavePositions();
        Closed += (_, _) => _topmostTimer?.Stop();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };

        _topmostTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _topmostTimer.Tick += (_, _) => KeepTopmost();
        _topmostTimer.Start();
    }

    private void KeepTopmost()
    {
        if (!IsVisible)
        {
            return;
        }

        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0010);
            }
        }
        catch
        {
            // ignore
        }
    }

    public void ApplyPreset(HudPreset preset)
    {
        _preset = preset;
        _metricView.IsInteractionEnabled = _editMode;
        _metricView.ApplyPreset(preset);
        _keyView.ApplyPreset(preset);
        _keyView.Visibility = _viewModel.Settings.KeyHudEnabled
            ? Visibility.Visible
            : Visibility.Collapsed;

        var screenWidth = Math.Max(1, _canvas.ActualWidth > 1 ? _canvas.ActualWidth : SystemParameters.PrimaryScreenWidth);
        var screenHeight = Math.Max(1, _canvas.ActualHeight > 1 ? _canvas.ActualHeight : SystemParameters.PrimaryScreenHeight);

        if (_metricView.IsFreeLayout)
        {
            _metricView.SetFreeCanvasSize(screenWidth, screenHeight);
            Canvas.SetLeft(_metricView, 0);
            Canvas.SetTop(_metricView, 0);
        }
        else
        {
            _metricView.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(_metricView, HudPositioning.ResolveX(
                preset.Appearance.X,
                _metricView.DesiredSize.Width,
                screenWidth,
                preset.Appearance.Alignment));
            Canvas.SetTop(_metricView, preset.Appearance.Y);
        }

        Canvas.SetLeft(_keyView, preset.KeyHud.X);
        Canvas.SetTop(_keyView, preset.KeyHud.Y);
        UpdateValues();
    }

    public void UpdateValues()
    {
        _metricView.UpdateValues(_viewModel);
        _keyView.Update(_viewModel);
    }

    private void AttachDrag(FrameworkElement element)
    {
        element.Cursor = Cursors.SizeAll;
        element.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left)
            {
                return;
            }

            // Free 布局下整块面板不可拖动，单项芯片由 MetricHudView 内部处理拖动。
            if (element == _metricView && _metricView.IsFreeLayout)
            {
                return;
            }

            _dragTarget = element;
            var position = e.GetPosition(_canvas);
            _dragOffset = new Point(
                position.X - Canvas.GetLeft(element),
                position.Y - Canvas.GetTop(element));
            _dragging = true;
            element.CaptureMouse();
            e.Handled = true;
        };

        element.MouseMove += (_, e) =>
        {
            if (!_dragging || _dragTarget != element || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            var position = e.GetPosition(_canvas);
            Canvas.SetLeft(element, Math.Max(0, position.X - _dragOffset.X));
            Canvas.SetTop(element, Math.Max(0, position.Y - _dragOffset.Y));
            _status.Text = $"X={Canvas.GetLeft(element):F0}  Y={Canvas.GetTop(element):F0}  ·  松开自动吸附";
        };

        element.MouseLeftButtonUp += (_, _) =>
        {
            if (!_dragging || _dragTarget != element)
            {
                return;
            }

            _dragging = false;
            element.ReleaseMouseCapture();
            Snap(element);
            SavePositions();
        };
    }

    private void Snap(FrameworkElement element)
    {
        const double threshold = 12;
        var left = Canvas.GetLeft(element);
        var top = Canvas.GetTop(element);
        var width = element.ActualWidth;
        var height = element.ActualHeight;

        if (left < threshold)
        {
            left = 0;
        }
        else if (left + width > _canvas.ActualWidth - threshold)
        {
            left = Math.Max(0, _canvas.ActualWidth - width);
        }

        if (top < threshold)
        {
            top = 0;
        }
        else if (top + height > _canvas.ActualHeight - threshold)
        {
            top = Math.Max(0, _canvas.ActualHeight - height);
        }

        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
    }

    private void SavePositions()
    {
        if (_preset is null)
        {
            return;
        }

        // Free 布局：单项位置已经由 ItemMoved 写回 HudMetricSettings，这里只保存按键 HUD。
        if (_metricView.IsFreeLayout)
        {
            _preset.KeyHud.X = Canvas.GetLeft(_keyView);
            _preset.KeyHud.Y = Canvas.GetTop(_keyView);
            _viewModel.Services.Settings.Save();
            return;
        }

        var x = Canvas.GetLeft(_metricView);
        var panelWidth = _metricView.ActualWidth;
        var screenWidth = Math.Max(1, _canvas.ActualWidth);
        x = (_preset.Appearance.Alignment ?? "Left").ToLowerInvariant() switch
        {
            "center" => x - Math.Max(0, (screenWidth - panelWidth) / 2),
            "right" => screenWidth - panelWidth - x,
            _ => x,
        };

        _preset.Appearance.X = Math.Max(0, x);
        _preset.Appearance.Y = Canvas.GetTop(_metricView);
        _preset.KeyHud.X = Canvas.GetLeft(_keyView);
        _preset.KeyHud.Y = Canvas.GetTop(_keyView);
        _viewModel.Services.Settings.Save();
    }

    private void OnItemMoved(HudMetricSettings metric)
    {
        _viewModel.Services.Settings.Save();
    }

    public void SetEditMode(bool enabled)
    {
        _editMode = enabled;
        _metricView.IsInteractionEnabled = enabled;
        _status.Text = enabled
            ? "布局编辑模式 · 拖动单项调整位置（锁定项不可拖动）· 松开自动吸附并保存"
            : "HUD 桌面预览 · 拖动面板调整位置 · 松开后自动吸附屏幕边缘";
    }

    private void ToggleEditMode()
    {
        SetEditMode(!_editMode);
    }

    private void ResetAllPositions()
    {
        _metricView.ResetAllPositions();
        _viewModel.Services.Settings.Save();
    }

    public void CaptureToFile(string path)
    {
        var width = (int)Math.Max(1, _canvas.ActualWidth);
        var height = (int)Math.Max(1, _canvas.ActualHeight);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(_canvas);

        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = System.IO.File.Create(path);
        encoder.Save(stream);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    private void PositionOnMonitor(int monitorIndex)
    {
        try
        {
            var screens = Screen.AllScreens;
            if (screens.Length == 0)
            {
                return;
            }

            var bounds = screens[Math.Clamp(monitorIndex, 0, screens.Length - 1)].Bounds;
            var dpi = VisualTreeHelper.GetDpi(this);
            Left = bounds.Left / dpi.DpiScaleX;
            Top = bounds.Top / dpi.DpiScaleY;
            Width = bounds.Width / dpi.DpiScaleX;
            Height = bounds.Height / dpi.DpiScaleY;
        }
        catch
        {
            // 多屏枚举失败时保留默认尺寸。
        }
    }
}
