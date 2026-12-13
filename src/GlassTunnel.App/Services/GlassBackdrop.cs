using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GlassTunnel.App.Services;

/// <summary>
/// 【真实液态玻璃】抓取窗口背后的桌面，做高斯模糊后作为玻璃背景。
/// Windows 11 26200 已禁用 WPF 分层窗口的 DWM Acrylic，因此用“桌面采样 + 模糊”。
/// 采样时通过 WDA_EXCLUDEFROMCAPTURE 把本窗口排除在屏幕捕获之外，避免闪烁；
/// 捕获分辨率减半再模糊，降低 GPU 开销。
/// </summary>
internal sealed class GlassBackdrop
{
    private const uint WdaExcludeFromCapture = 0x11;

    private readonly Window _window;
    private readonly Image _target;
    private readonly DispatcherTimer _debounce;
    private bool _capturing;

    public GlassBackdrop(Window window, Image target)
    {
        _window = window;
        _target = target;
        _target.Effect = new BlurEffect { Radius = 18, KernelType = KernelType.Gaussian };
        _target.Stretch = Stretch.UniformToFill;

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            Refresh();
        };

        window.LocationChanged += (_, _) => Queue();
        window.SizeChanged += (_, _) => Queue();
        window.StateChanged += (_, _) => Queue();
        window.Activated += (_, _) => Queue();
    }

    public void Refresh()
    {
        if (_capturing || !_window.IsLoaded || !_window.IsVisible ||
            _window.Opacity < 0.99 ||
            _window.ActualWidth < 2 || _window.ActualHeight < 2)
        {
            // 入场动画期间不采样，避免把“动画中的半透明”当成最终值恢复。
            return;
        }

        _capturing = true;
        var handle = new WindowInteropHelper(_window).Handle;
        var excluded = handle != IntPtr.Zero && SetWindowDisplayAffinity(handle, WdaExcludeFromCapture);

        try
        {
            if (!excluded)
            {
                // 老系统不支持捕获排除：退回“瞬间透明”采样。
                _window.Opacity = 0;
                _window.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
            }

            var bitmap = Capture();
            if (bitmap is not null)
            {
                _target.Source = bitmap;
            }
        }
        catch
        {
            // 屏幕捕获失败时保持上一次背景，不影响使用。
        }
        finally
        {
            if (excluded)
            {
                _ = SetWindowDisplayAffinity(handle, 0);
            }
            else
            {
                _window.Opacity = 1;
            }

            _capturing = false;
        }
    }

    private void Queue()
    {
        if (_window.IsLoaded && _window.IsVisible)
        {
            _debounce.Stop();
            _debounce.Start();
        }
    }

    private BitmapSource? Capture()
    {
        if (PresentationSource.FromVisual(_window) is not HwndSource source ||
            source.CompositionTarget is null)
        {
            return null;
        }

        var dpi = VisualTreeHelper.GetDpi(_window);
        var origin = _window.PointToScreen(new Point(0, 0));
        var width = (int)Math.Round(_window.ActualWidth * dpi.DpiScaleX);
        var height = (int)Math.Round(_window.ActualHeight * dpi.DpiScaleY);
        if (width < 2 || height < 2)
        {
            return null;
        }

        using var full = new System.Drawing.Bitmap(width, height);
        using (var graphics = System.Drawing.Graphics.FromImage(full))
        {
            graphics.CopyFromScreen(
                (int)Math.Round(origin.X),
                (int)Math.Round(origin.Y),
                0,
                0,
                new System.Drawing.Size(width, height));
        }

        // 半分辨率足够做模糊，显著降低每帧开销。
        using var half = new System.Drawing.Bitmap(
            full,
            new System.Drawing.Size(Math.Max(1, width / 2), Math.Max(1, height / 2)));

        // 降饱和 + 压暗：避免桌面图标/彩色窗口在玻璃上形成脏色块，同时保证文字对比度。
        using var muted = new System.Drawing.Bitmap(half.Width, half.Height);
        using (var graphics = System.Drawing.Graphics.FromImage(muted))
        using (var attributes = new System.Drawing.Imaging.ImageAttributes())
        {
            attributes.SetColorMatrix(BuildMutedMatrix());
            graphics.DrawImage(
                half,
                new System.Drawing.Rectangle(0, 0, half.Width, half.Height),
                0,
                0,
                half.Width,
                half.Height,
                System.Drawing.GraphicsUnit.Pixel,
                attributes);
        }

        using var stream = new MemoryStream();
        muted.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        stream.Position = 0;

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static System.Drawing.Imaging.ColorMatrix BuildMutedMatrix()
    {
        const float saturation = 0.32f;
        const float brightness = 0.82f;
        const float lr = 0.2126f, lg = 0.7152f, lb = 0.0722f;
        var sr = (1 - saturation) * lr;
        var sg = (1 - saturation) * lg;
        var sb = (1 - saturation) * lb;

        return new System.Drawing.Imaging.ColorMatrix(new[]
        {
            new[] { (sr + saturation) * brightness, sg * brightness, sb * brightness, 0f, 0f },
            new[] { sr * brightness, (sg + saturation) * brightness, sb * brightness, 0f, 0f },
            new[] { sr * brightness, sg * brightness, (sb + saturation) * brightness, 0f, 0f },
            new[] { 0f, 0f, 0f, 1f, 0f },
            new[] { 0f, 0f, 0f, 0f, 1f },
        });
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
}
