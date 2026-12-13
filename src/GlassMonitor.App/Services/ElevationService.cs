using System.Diagnostics;
using System.Reflection;
using System.Windows;

namespace GlassMonitor.App.Services;

/// <summary>按需提权：标准权限启动后，用户可主动以管理员重启以启用 CPU 温度 / ETW。</summary>
internal static class ElevationService
{
    public static bool RelaunchAsAdmin()
    {
        try
        {
            var process = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(process))
            {
                return false;
            }

            var startInfo = new ProcessStartInfo
            {
                UseShellExecute = true,
                Verb = "runas",
            };

            if (process.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                var assembly = Assembly.GetEntryAssembly()?.Location;
                if (string.IsNullOrWhiteSpace(assembly))
                {
                    return false;
                }

                startInfo.FileName = process;
                startInfo.Arguments = $"\"{assembly}\"";
            }
            else
            {
                startInfo.FileName = process;
            }

            Process.Start(startInfo);
            Application.Current?.Shutdown();
            return true;
        }
        catch
        {
            // 用户取消 UAC 或策略禁止提权：保持当前实例继续运行。
            return false;
        }
    }
}
