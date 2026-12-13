namespace GlassMonitor.Core.Configuration;

/// <summary>【新增】一套 HUD 配色方案（液态玻璃风格）。</summary>
public sealed record ThemePalette(
    string Id,
    string Name,
    string BackgroundColor,
    string TextColor,
    string BorderColor,
    string AccentColor,
    double GlassStrength);

/// <summary>
/// 【新增】内置多套 macOS 风格配色方案，样式配色面板一键套用到 HUD。
/// 只改颜色/玻璃强度，不改变布局与指标开关。
/// </summary>
public static class ThemePaletteCatalog
{
    public static IReadOnlyList<ThemePalette> All { get; } = new List<ThemePalette>
    {
        new("deep-glass", "深玻璃", "#0B1019", "#F4F8FF", "#26FFFFFF", "#5EE7FF", 70),
        new("light-glass", "浅玻璃", "#F2F6FA", "#12202E", "#2E5A73FF", "#3B82F6", 55),
        new("cold-blue", "冷蓝玻璃", "#0A1224", "#E8F4FF", "#2E5EE7FF", "#4FC3F7", 75),
        new("warm-white", "暖白玻璃", "#FBF6F0", "#3A2A1A", "#33C9A05A", "#E8965A", 50),
        new("dark-black", "暗黑玻璃", "#05070B", "#E6EBF2", "#22FFFFFF", "#8B5CF6", 85),
    };

    public static ThemePalette? Find(string? id) =>
        All.FirstOrDefault(palette => string.Equals(palette.Id, id, StringComparison.OrdinalIgnoreCase));
}
