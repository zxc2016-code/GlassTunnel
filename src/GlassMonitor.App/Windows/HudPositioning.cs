namespace GlassMonitor.App.Windows;

/// <summary>
/// Phase 2：把 HUD 的对齐方式换算成画布 X 坐标。
/// X 在这里是“距锚点的偏移”：Left 从左边缘、Center 从中心、Right 从右边缘。
/// </summary>
internal static class HudPositioning
{
    public static double ResolveX(
        double offset,
        double panelWidth,
        double screenWidth,
        string? alignment)
    {
        if (screenWidth <= 1 || panelWidth <= 0)
        {
            return Math.Max(0, offset);
        }

        return (alignment ?? "Left").Trim().ToLowerInvariant() switch
        {
            "center" => Math.Max(0, (screenWidth - panelWidth) / 2 + offset),
            "right" => Math.Max(0, screenWidth - panelWidth - offset),
            _ => Math.Max(0, offset),
        };
    }
}
