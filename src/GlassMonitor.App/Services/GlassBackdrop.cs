using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GlassMonitor.App.Services;

/// <summary>
/// 【真实液态玻璃】在窗口不可见的一瞬间抓取窗口背后的桌面，做高斯模糊后作为玻璃背景。
/// Windows 11 26200 已禁用 WPF 分层窗口的 DWM Acrylic，因此用“桌面采样 + 模糊”得到
/// 真实、可更新的磨砂背景；移动/缩放窗口后自动刷新。
/// </summary>
internal sealed class GlassBackdrop
{
    private readonly Window _window;
    private readonly Image _target;
    private readonly DispatcherTimer _debounce;
    private bool _capturing;

    public GlassBackdrop(Window window, Image target)
    {
        _window = window;
        _target = target;
        _target.Effect = new BlurEffect { Radius = 34, KernelType = KernelType.Gaussian };
        _target.Stretch = Stretch.UniformToFill;

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            Refresh();
        };

        window.LocationChanged += (_, _) => Queue();
        window.SizeChanged += (_, _) => Queue();
        window.StateChanged += (_, _) => Queue();
    }

    public void Refresh()
    {
        if (_capturing || !_window.IsLoaded || _window.ActualWidth < 2 || _window.ActualHeight < 2)
        {
            return;
        }

        _capturing = true;
        var previous = _window.Opacity;
        try
        {
            // 让窗口暂时不可见，截到的就是它背后的真实桌面，而不是它自己。
            _window.Opacity = 0;
            _window.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);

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
            _window.Opacity = previous <= 0.01 ? 1 : previous;
            _capturing = false;
        }
    }

    private void Queue()
    {
        if (_window.IsLoaded)
        {
            _debounce.Stop();
            _debounce.Start();
        }
    }

    private BitmapSource? Capture()
    {
        if (PresentationSource.FromVisual(_window) is not System.Windows.Interop.HwndSource source ||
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

        using var bitmap = new System.Drawing.Bitmap(width, height);
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(
                (int)Math.Round(origin.X),
                (int)Math.Round(origin.Y),
                0,
                0,
                new System.Drawing.Size(width, height));
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        stream.Position = 0;

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
