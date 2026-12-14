using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using GlassTunnel.App.Interop;

namespace GlassTunnel.App.Services;

/// <summary>把普通窗口包成“桌面采样 + 高斯模糊”的液态玻璃窗口。</summary>
internal static class GlassWindow
{
    public static void Apply(Window window, double tintOpacity = 0.80, double corner = 18)
    {
        if (window.Tag as string == "glass" || window.Content is not UIElement content)
        {
            return;
        }

        window.Tag = "glass";

        // WindowChrome 与 AllowsTransparency 同时存在会冲突；去掉 chrome，保留无边框。
        if (WindowChrome.GetWindowChrome(window) is not null)
        {
            WindowChrome.SetWindowChrome(window, null);
        }

        window.WindowStyle = WindowStyle.None;
        window.AllowsTransparency = true;
        window.Background = Brushes.Transparent;

        // 先断开 Window.Content 的逻辑父级，否则不能再加入新的 Grid。
        window.Content = null;

        if (content is Panel panel && panel.Background is SolidColorBrush { Color.A: 255 })
        {
            panel.Background = Brushes.Transparent;
        }

        var backdrop = new Image
        {
            Stretch = Stretch.UniformToFill,
            IsHitTestVisible = false,
            Opacity = 0.95,
        };
        var tint = new Border
        {
            CornerRadius = new CornerRadius(corner),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.FromArgb(
                (byte)Math.Clamp((int)(tintOpacity * 255), 0, 255), 7, 11, 18)),
            IsHitTestVisible = false,
        };

        var root = new Grid();
        root.Children.Add(backdrop);
        root.Children.Add(tint);
        root.Children.Add(content);
        window.Content = root;

        void UpdateClip()
        {
            if (root.ActualWidth > 0 && root.ActualHeight > 0)
            {
                root.Clip = new RectangleGeometry(
                    new Rect(0, 0, root.ActualWidth, root.ActualHeight), corner, corner);
            }
        }

        root.SizeChanged += (_, _) => UpdateClip();
        window.Loaded += (_, _) => UpdateClip();

        var glass = new GlassBackdrop(window, backdrop);
        window.Loaded += (_, _) => glass.Refresh();
        window.SourceInitialized += (_, _) =>
            WindowEffects.Apply(new WindowInteropHelper(window).Handle);
    }
}
