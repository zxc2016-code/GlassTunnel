namespace GlassMonitor.Core.Configuration;

/// <summary>
/// 统一解析可写的数据目录。
///
/// 典型安装：%LOCALAPPDATA%\GlassTunnel。
/// 受限环境（如本项目的开发沙箱/只读用户配置）依次回退到：
/// %APPDATA% → 程序目录\GlassTunnelData → %TEMP%\GlassTunnel。
///
/// 每个候选目录都会实际写入一个探针文件来确认可写，避免出现
/// “Directory.CreateDirectory 成功但后续写 settings.json 失败”的情况。
///
/// 旧版本使用 GlassMonitor 目录；首次启动时会把旧目录里的配置文件复制到新目录。
/// </summary>
public static class AppPaths
{
    private const string AppName = "GlassTunnel";
    private const string LegacyName = "GlassMonitor";
    private static bool _migrationChecked;

    public static string ResolveDataDirectory() => ResolveDataDirectory(out _);

    public static string ResolveDataDirectory(out bool writable)
    {
        TryMigrateLegacy();

        var candidates = new[]
        {
            Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName),
            Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName),
            Path.Combine(AppContext.BaseDirectory, AppName + "Data"),
            Path.Combine(Path.GetTempPath(), AppName),
            Path.Combine(Directory.GetCurrentDirectory(), AppName + "Data"),
            Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), AppName + "Data"),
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

    private static string Combine(string root, string name) =>
        string.IsNullOrWhiteSpace(root) ? string.Empty : Path.Combine(root, name);

    /// <summary>把旧 GlassMonitor 目录的配置文件复制到 GlassTunnel 目录（仅在目标还没有 settings.json 时）。</summary>
    private static void TryMigrateLegacy()
    {
        if (_migrationChecked)
        {
            return;
        }

        _migrationChecked = true;

        var pairs = new[]
        {
            (Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName),
             Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LegacyName)),
            (Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName),
             Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyName)),
            (Path.Combine(AppContext.BaseDirectory, AppName + "Data"),
             Path.Combine(AppContext.BaseDirectory, LegacyName + "Data")),
            (Path.Combine(Path.GetTempPath(), AppName),
             Path.Combine(Path.GetTempPath(), LegacyName)),
        };

        foreach (var (target, legacy) in pairs)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(legacy))
                {
                    continue;
                }

                if (File.Exists(Path.Combine(target, "settings.json")) ||
                    !File.Exists(Path.Combine(legacy, "settings.json")))
                {
                    continue;
                }

                Directory.CreateDirectory(target);
                foreach (var file in Directory.GetFiles(legacy))
                {
                    File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
                }
            }
            catch
            {
                // 迁移失败时继续使用回退目录，不影响启动。
            }
        }
    }
}
