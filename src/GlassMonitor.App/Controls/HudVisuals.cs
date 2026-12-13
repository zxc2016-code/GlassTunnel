using System.Windows.Media;
using System.Windows.Media.Effects;

namespace GlassMonitor.App.Controls;

internal static class HudVisuals
{
    public static Color ParseColor(string? value, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        try
        {
            return (Color)ColorConverter.ConvertFromString(value);
        }
        catch
        {
            return fallback;
        }
    }

    public static SolidColorBrush Brush(string? value, Color fallback, double opacity = 1.0)
    {
        var color = ParseColor(value, fallback);
        var brush = new SolidColorBrush(Color.FromArgb(
            (byte)Math.Clamp((int)Math.Round(color.A * opacity), 0, 255),
            color.R,
            color.G,
            color.B));
        brush.Freeze();
        return brush;
    }

    public static Brush Background(string? color, double opacity, Color fallback)
    {
        return Brush(color, fallback, Math.Clamp(opacity, 0, 1));
    }

    public static FontFamily Font(string? family, FontFamily fallback)
    {
        if (string.IsNullOrWhiteSpace(family))
        {
            return fallback;
        }

        try
        {
            return new FontFamily(family);
        }
        catch
        {
            return fallback;
        }
    }

    public static double FontSize(double value, double fallback)
    {
        return value > 0 ? value : fallback;
    }

    /// <summary>【新增】把“玻璃强度 0-100”映射到背景不透明度。</summary>
    public static double GlassOpacity(double backgroundOpacity, double glassStrength)
    {
        var strength = Math.Clamp(glassStrength, 0, 100) / 100.0;
        return Math.Clamp(backgroundOpacity, 0, 1) * (0.25 + 0.75 * strength);
    }

    /// <summary>【新增】按背景模式生成 HUD 背景画刷。</summary>
    public static Brush HUDBackground(string? mode, string? color, double opacity, double glassStrength, Color fallback)
    {
        return (mode ?? "Glass").Trim().ToLowerInvariant() switch
        {
            "none" or "outlinetext" => Brushes.Transparent,
            "solid" => Brush(color, fallback, 1.0),
            _ => Background(color, GlassOpacity(opacity, glassStrength), fallback),
        };
    }

    /// <summary>【新增】背景模式是否显示边框（None/OutlineText 不显示）。</summary>
    public static bool ShowsBorder(string? mode) =>
        (mode ?? "Glass").Trim().ToLowerInvariant() is not ("none" or "outlinetext");

    /// <summary>【Phase 4】柔和外光晕；strength<=0 返回 null。</summary>
    public static Effect? Glow(double strength, string? color)
    {
        if (strength <= 0)
        {
            return null;
        }

        var glowColor = ParseColor(color, Color.FromRgb(94, 231, 255));
        return new DropShadowEffect
        {
            Color = glowColor,
            BlurRadius = Math.Clamp(strength, 0, 40),
            ShadowDepth = 0,
            Opacity = 0.45,
        };
    }

    /// <summary>【新增】文字描边/阴影效果；enabled=false 或 blur=0 时返回 null。</summary>
    public static Effect? TextEffect(bool enabled, string? color, double opacity, double blur)
    {
        if (!enabled || blur <= 0)
        {
            return null;
        }

        var brush = Brush(color, Colors.Black, Math.Clamp(opacity, 0, 1));
        return new DropShadowEffect
        {
            Color = brush.Color,
            Opacity = Math.Clamp(opacity, 0, 1),
            BlurRadius = Math.Clamp(blur, 0, 24),
            ShadowDepth = 0,
        };
    }
}
