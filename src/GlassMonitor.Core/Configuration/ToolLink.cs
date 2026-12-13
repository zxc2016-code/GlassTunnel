namespace GlassMonitor.Core.Configuration;

/// <summary>【新增】一个游戏工具官方跳转链接。</summary>
public sealed class ToolLink
{
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = "其他";
}

/// <summary>
/// 【新增】内置的“游戏必备工具官方链接”目录。
/// 只做浏览器跳转，不下载、不捆绑任何第三方程序。
/// </summary>
public static class ToolLinksCatalog
{
    public static IReadOnlyList<ToolLink> BuiltIn { get; } = new List<ToolLink>
    {
        // 游戏运行组件
        new() { Category = "游戏运行组件", Name = "VC++ 可再发行组件", Url = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist", Description = "解决 MSVCP/VC 运行库缺失导致的 DLL 报错（微软官方）" },
        new() { Category = "游戏运行组件", Name = ".NET Framework", Url = "https://dotnet.microsoft.com/download/dotnet-framework", Description = "部分老游戏需要 .NET Framework 运行时（微软官方）" },
        new() { Category = "游戏运行组件", Name = "DirectX 运行时", Url = "https://www.microsoft.com/download/details.aspx?id=35", Description = "DirectX End-User Runtime 官方页面" },
        new() { Category = "游戏运行组件", Name = "Vulkan 运行时", Url = "https://vulkan.lunarg.com/", Description = "LunarG Vulkan SDK（含运行时）官方页面" },

        // 主流游戏平台
        new() { Category = "游戏平台", Name = "Steam", Url = "https://store.steampowered.com/", Description = "Valve 官方游戏平台" },
        new() { Category = "游戏平台", Name = "WeGame", Url = "https://www.wegame.com.cn/", Description = "腾讯官方游戏平台" },
        new() { Category = "游戏平台", Name = "Epic Games", Url = "https://store.epicgames.com/", Description = "Epic 官方游戏商城" },

        // Minecraft 专属
        new() { Category = "Minecraft 专属", Name = "Minecraft 官方启动器", Url = "https://www.minecraft.net/", Description = "Mojang 官方站点与启动器" },
        new() { Category = "Minecraft 专属", Name = "Fabric", Url = "https://fabricmc.net/", Description = "Fabric 模组加载器官网" },
        new() { Category = "Minecraft 专属", Name = "Forge", Url = "https://files.minecraftforge.net/", Description = "Minecraft Forge 模组加载器官网" },
        new() { Category = "Minecraft 专属", Name = "Modrinth", Url = "https://modrinth.com/", Description = "Modrinth 模组平台官网" },

        // 模组 / 画质增强
        new() { Category = "模组与画质", Name = "CurseForge", Url = "https://www.curseforge.com/", Description = "CurseForge 模组/整合包平台官网" },
        new() { Category = "模组与画质", Name = "ReShade", Url = "https://reshade.me/", Description = "ReShade 后处理画质增强官网" },

        // 辅助工具
        new() { Category = "辅助工具", Name = "OBS Studio", Url = "https://obsproject.com/", Description = "开源录屏/直播软件官网" },
        new() { Category = "辅助工具", Name = "NVIDIA 驱动", Url = "https://www.nvidia.com/drivers", Description = "NVIDIA 显卡驱动官方页面" },
        new() { Category = "辅助工具", Name = "网络测速", Url = "https://www.speedtest.net/", Description = "Speedtest 网络延迟/带宽测试" },
    };

    public static string[] Categories { get; } =
    {
        "游戏运行组件", "游戏平台", "Minecraft 专属", "模组与画质", "辅助工具", "自定义",
    };
}
