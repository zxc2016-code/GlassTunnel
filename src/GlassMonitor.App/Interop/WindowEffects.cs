using System.Runtime.InteropServices;

namespace GlassMonitor.App.Interop;

/// <summary>
/// 液态玻璃窗口效果。
/// 优先使用 Windows 11 官方 DWM SystemBackdrop（Acrylic）；
/// 在 Windows 10 上退回 SetWindowCompositionAttribute 的 Acrylic 兼容实现；
/// 两者都不可用时保持暗色半透明面板，不影响功能。
/// </summary>
internal static class WindowEffects
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaSystemBackdropType = 38;

    private const int DwmsbtTransientWindow = 3; // Acrylic
    private const int DwmwcpRound = 2;

    private const int WcaAccentPolicy = 19;
    private const int AccentEnableAcrylicBlurBehind = 4;

    public static string Apply(IntPtr hwnd)
    {
        try
        {
            var dark = 1;
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

            var corner = DwmwcpRound;
            _ = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));

            var backdrop = DwmsbtTransientWindow;
            var result = DwmSetWindowAttribute(
                hwnd,
                DwmwaSystemBackdropType,
                ref backdrop,
                sizeof(int));

            if (result == 0)
            {
                return "Windows 11 Acrylic";
            }
        }
        catch (DllNotFoundException)
        {
            // 极旧系统没有 dwmapi.dll，继续走兼容路径。
        }
        catch (EntryPointNotFoundException)
        {
            // 旧版 dwmapi 没有 SystemBackdrop 属性。
        }

        if (TryEnableLegacyAcrylic(hwnd))
        {
            return "Acrylic（兼容模式）";
        }

        return "暗色玻璃（无系统模糊）";
    }

    private static bool TryEnableLegacyAcrylic(IntPtr hwnd)
    {
        try
        {
            var policy = new AccentPolicy
            {
                AccentState = AccentEnableAcrylicBlurBehind,
                AccentFlags = 2,

                // AABBGGRR：深海军蓝，约 80% 不透明度。
                GradientColor = unchecked((int)0xCC170F0B),
            };

            var size = Marshal.SizeOf<AccentPolicy>();
            var pointer = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(policy, pointer, false);
                var data = new WindowCompositionAttributeData
                {
                    Attribute = WcaAccentPolicy,
                    Data = pointer,
                    SizeOfData = size,
                };

                return SetWindowCompositionAttribute(hwnd, ref data) != 0;
            }
            finally
            {
                Marshal.FreeHGlobal(pointer);
            }
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attribute,
        ref int value,
        int size);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(
        IntPtr hwnd,
        ref WindowCompositionAttributeData data);

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }
}
