using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using GlassMonitor.App.Controls;
using GlassMonitor.App.Services;
using GlassMonitor.App.ViewModels;
using GlassMonitor.Core.Configuration;
using Screen = System.Windows.Forms.Screen;

namespace GlassMonitor.App.Windows;

/// <summary>
/// Phase 2 新增：透明、置顶、点击穿透的桌面 HUD 覆盖层。
///
/// 风险说明：
/// - 这是普通 TOPMOST 分层窗口，不注入游戏进程、不 Hook D3D；
/// - 对“无边框/窗口化”游戏可见；对独占全屏通常不可见（Windows 合成器限制）；
/// - 部分反作弊可能把“置顶透明窗口”视为可疑，因此设置里默认关闭，
///   并提供更安全的“桌面预览”模式；两种模式共用同一套渲染控件。
/// </summary>
public sealed class HudOverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;

    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpFrameChanged = 0x0020;

    private readonly Canvas _canvas;
    private readonly MetricHudView _metricView;
    private readonly KeyHudView _keyView;
    private readonly MainViewModel _viewModel;
    private HudPreset? _preset;
    private readonly System.Windows.Threading.DispatcherTimer _topmostTimer;

    public HudOverlayWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _canvas = new Canvas
        {
            IsHitTestVisible = false,
            Background = System.Windows.Media.Brushes.Transparent,
        };

        _metricView = new MetricHudView { IsHitTestVisible = false };
        _keyView = new KeyHudView { IsHitTestVisible = false };
        _canvas.Children.Add(_metricView);
        _canvas.Children.Add(_keyView);
        Content = _canvas;

        SourceInitialized += (_, _) => ApplyWindowStyles();

        // 某些远程桌面/多屏组合不会保留 WPF Topmost，定时再置顶一次（开销极低）。
        _topmostTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _topmostTimer.Tick += (_, _) => KeepTopmost();
        _topmostTimer.Start();
    }

    public void ApplyPreset(HudPreset preset, int monitorIndex)
    {
        _preset = preset;
        _metricView.IsInteractionEnabled = false; // 覆盖层不可交互，交互只在桌面预览。
        _metricView.ApplyPreset(preset);
        _keyView.ApplyPreset(preset);

        var screenWidth = GetSelectedScreenWidthInDips(monitorIndex);

        if (_metricView.IsFreeLayout)
        {
            // Free 布局：指标芯片坐标即屏幕坐标，因此整块控件铺满屏幕左上角。
            _metricView.SetFreeCanvasSize(screenWidth, GetSelectedScreenHeightInDips(monitorIndex));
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
        _keyView.Visibility = _viewModel.Settings.KeyHudEnabled
            ? Visibility.Visible
            : Visibility.Collapsed;

        PositionOnMonitor(monitorIndex);
        SetTopmostLevel(_viewModel.Settings.Overlay.TopmostLevel);
        _metricView.UpdateValues(_viewModel);
        _keyView.Update(_viewModel);
    }

    /// <summary>【新增】Normal=普通置顶（停用高频重试）；Aggressive=尽量顶层（每秒重新置顶）。</summary>
    private void SetTopmostLevel(string? level)
    {
        var aggressive = !string.Equals(level, "Normal", StringComparison.OrdinalIgnoreCase);
        if (aggressive)
        {
            if (!_topmostTimer.IsEnabled)
            {
                _topmostTimer.Start();
            }
        }
        else
        {
            _topmostTimer.Stop();
        }
    }

    public void UpdateValues()
    {
        _metricView.UpdateValues(_viewModel);
        _keyView.Update(_viewModel);
    }

    public void CaptureToFile(string path)
    {
        var width = (int)Math.Max(1, _canvas.ActualWidth);
        var height = (int)Math.Max(1, _canvas.ActualHeight);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(_canvas);

        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = System.IO.File.Create(path);
        encoder.Save(stream);
    }

    public void SetVisible(bool visible)
    {
        if (visible)
        {
            if (!IsVisible)
            {
                Show();
            }

            Topmost = true;
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0,
                    SwpNoActivate | SwpNoMove | SwpNoSize | SwpShowWindow);
            }
        }
        else if (IsVisible)
        {
            Hide();
        }
    }

    private void KeepTopmost()
    {
        if (!IsVisible)
        {
            return;
        }

        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0,
                    SwpNoActivate | SwpNoMove | SwpNoSize);
            }
        }
        catch
        {
            // 忽略。
        }
    }

    private double GetSelectedScreenWidthInDips(int monitorIndex)
    {
        if (_canvas.ActualWidth > 1)
        {
            return _canvas.ActualWidth;
        }

        try
        {
            var screens = Screen.AllScreens;
            if (screens.Length == 0)
            {
                return SystemParameters.PrimaryScreenWidth;
            }

            var bounds = screens[Math.Clamp(monitorIndex, 0, screens.Length - 1)].Bounds;
            var handle = new WindowInteropHelper(this).Handle;
            var dpi = handle == IntPtr.Zero ? 96 : GetDpiForWindow(handle);
            return bounds.Width / (dpi <= 0 ? 1.0 : dpi / 96.0);
        }
        catch
        {
            return SystemParameters.PrimaryScreenWidth;
        }
    }

    private double GetSelectedScreenHeightInDips(int monitorIndex)
    {
        if (_canvas.ActualHeight > 1)
        {
            return _canvas.ActualHeight;
        }

        try
        {
            var screens = Screen.AllScreens;
            if (screens.Length == 0)
            {
                return SystemParameters.PrimaryScreenHeight;
            }

            var bounds = screens[Math.Clamp(monitorIndex, 0, screens.Length - 1)].Bounds;
            var handle = new WindowInteropHelper(this).Handle;
            var dpi = handle == IntPtr.Zero ? 96 : GetDpiForWindow(handle);
            return bounds.Height / (dpi <= 0 ? 1.0 : dpi / 96.0);
        }
        catch
        {
            return SystemParameters.PrimaryScreenHeight;
        }
    }

    private void PositionOnMonitor(int monitorIndex)
    {
        try
        {
            var screens = Screen.AllScreens;
            if (screens.Length == 0)
            {
                return;
            }

            var screen = screens[Math.Clamp(monitorIndex, 0, screens.Length - 1)];
            var bounds = screen.Bounds;

            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero)
            {
                // 窗口还没有句柄时先按 96 DPI 估算，SourceInitialized 后会再校正。
                Left = bounds.Left;
                Top = bounds.Top;
                Width = bounds.Width;
                Height = bounds.Height;
                return;
            }

            var dpi = GetDpiForWindow(handle);
            var scale = dpi <= 0 ? 1.0 : dpi / 96.0;
            Left = bounds.Left / scale;
            Top = bounds.Top / scale;
            Width = bounds.Width / scale;
            Height = bounds.Height / scale;

            // 直接按物理像素覆盖整块屏幕，避免 WPF 在跨 DPI 显示器上留下边框。
            SetWindowPos(handle, new IntPtr(-1),
                bounds.Left, bounds.Top, bounds.Width, bounds.Height,
                SwpNoActivate | SwpNoMove | SwpNoSize | SwpShowWindow | SwpFrameChanged);
        }
        catch
        {
            // 多显示器枚举失败时保留默认位置。
        }
    }

    private void ApplyWindowStyles()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            var style = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
            style |= WsExTransparent | WsExNoActivate | WsExToolWindow;
            SetWindowLongPtr(handle, GwlExStyle, new IntPtr(style));

            var source = HwndSource.FromHwnd(handle);
            source?.AddHook(WndProc);

            SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0,
                SwpNoActivate | SwpNoMove | SwpNoSize | SwpShowWindow | SwpFrameChanged);

        }
        catch
        {
            // 覆盖层样式失败时仍可作为普通透明窗口显示。
        }
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3
        if (msg == 0x0021)
        {
            handled = true;
            return new IntPtr(3);
        }

        return IntPtr.Zero;
    }

    protected override void OnClosed(EventArgs e)
    {
        _topmostTimer.Stop();
        base.OnClosed(e);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);
}
