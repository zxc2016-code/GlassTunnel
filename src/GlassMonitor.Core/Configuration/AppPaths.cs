namespace GlassMonitor.Core.Configuration;

/// <summary>
/// 统一解析可写的数据目录。
///
/// 典型安装：%LOCALAPPDATA%\GlassMonitor。
/// 受限环境（如本项目的开发沙箱/只读用户配置）依次回退到：
/// %APPDATA% → 程序目录\GlassMonitorData → %TEMP%\GlassMonitor。
///
/// 每个候选目录都会实际写入一个探针文件来确认可写，避免出现
/// “Directory.CreateDirectory 成功但后续写 settings.json 失败”的情况。
/// </summary>
public static class AppPaths
{
    public static string ResolveDataDirectory() => ResolveDataDirectory(out _);

    public static string ResolveDataDirectory(out bool writable)
    {
        var candidates = new[]
        {
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GlassMonitor"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "GlassMonitor"),
            Path.Combine(AppContext.BaseDirectory, "GlassMonitorData"),
            Path.Combine(Path.GetTempPath(), "GlassMonitor"),
            Path.Combine(Directory.GetCurrentDirectory(), "GlassMonitorData"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "GlassMonitorData"),
        };

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            if (IsWritable(candidate))
            {
                writable = true;
                return candidate;
            }
        }

        // 全部失败：返回首选路径，但明确告知不可持久化。
        writable = false;
        return candidates[0];
    }

    public static bool IsWritable(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
