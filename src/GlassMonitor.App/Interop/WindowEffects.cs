using System.Runtime.InteropServices;

namespace GlassMonitor.App.Interop;

/// <summary>
/// 窗口系统效果：暗色模式 + Win11 圆角。
/// 真正的“液态玻璃”背景由 GlassBackdrop 通过桌面采样 + 高斯模糊实现
/// （Windows 11 26200 已禁用 WPF 分层窗口的 DWM Acrylic）。
/// </summary>
internal static class WindowEffects
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpRound = 2;

    public static string Apply(IntPtr hwnd)
    {
        try
        {
            var dark = 1;
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

            var corner = DwmwcpRound;
            _ = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }

        return "实时磨砂（桌面采样）";
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attribute,
        ref int value,
        int size);
}
