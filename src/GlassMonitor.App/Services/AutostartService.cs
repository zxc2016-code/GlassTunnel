using System.IO;
using Microsoft.Win32;

namespace GlassMonitor.App.Services;

/// <summary>
/// Phase 2 新增：开机自启。
/// 使用 HKCU Run（不需要管理员），值为 "GlassMonitor.exe" --minimized。
/// 只写当前用户的启动项，不修改系统服务/计划任务。
/// </summary>
public static class AutostartService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "GlassMonitor";

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (key is null)
            {
                return;
            }

            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return;
            }

            var exe = ResolveExecutable();
            if (string.IsNullOrWhiteSpace(exe))
            {
                return;
            }

            key.SetValue(ValueName, $"\"{exe}\" --minimized");
        }
        catch
        {
            // 注册表被策略限制时静默失败，用户仍可手动创建启动项。
        }
    }

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
            return key?.GetValue(ValueName) is string value && value.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private static string ResolveExecutable()
    {
        var process = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(process) &&
            process.EndsWith("GlassMonitor.exe", StringComparison.OrdinalIgnoreCase))
        {
            return process;
        }

        var candidate = Path.Combine(AppContext.BaseDirectory, "GlassMonitor.exe");
        return File.Exists(candidate) ? candidate : process ?? string.Empty;
    }
}
