using System.Runtime.InteropServices;
using System.Security.Principal;

namespace GlassMonitor.App.Interop;

/// <summary>
/// 权限诊断。LHM 读取 CPU 温度 / 主板风扇需要加载内核驱动，
/// 必须具备 SeLoadDriverPrivilege；仅有“管理员组”身份但令牌被过滤时仍然会失败。
/// 这里只做检测和提示，不尝试绕过系统安全策略。
/// </summary>
internal static class PrivilegeProbe
{
    private const uint TokenQuery = 0x0008;
    private const int TokenPrivileges = 3;
    private const uint SePrivilegeRemoved = 0x00000004;

    public static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static bool HasLoadDriverPrivilege()
    {
        return HasPrivilege("SeLoadDriverPrivilege");
    }

    private static bool HasPrivilege(string privilegeName)
    {
        var token = IntPtr.Zero;
        var buffer = IntPtr.Zero;

        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), TokenQuery, out token))
            {
                return false;
            }

            _ = GetTokenInformation(token, TokenPrivileges, IntPtr.Zero, 0, out var length);
            if (length <= 0)
            {
                return false;
            }

            buffer = Marshal.AllocHGlobal((int)length);
            if (!GetTokenInformation(token, TokenPrivileges, buffer, length, out _))
            {
                return false;
            }

            if (!LookupPrivilegeValue(null, privilegeName, out var targetLuid))
            {
                return false;
            }

            var count = Marshal.ReadInt32(buffer);
            var entrySize = Marshal.SizeOf<LuidAndAttributes>();

            for (var i = 0; i < count; i++)
            {
                var entry = Marshal.PtrToStructure<LuidAndAttributes>(
                    buffer + 4 + i * entrySize);

                if (entry.Luid.LowPart != targetLuid.LowPart ||
                    entry.Luid.HighPart != targetLuid.HighPart)
                {
                    continue;
                }

                // 只要权限还在令牌中（即使未启用）LHM 就可以自行启用；
                // 被移除（REMOVED）则无法恢复。
                return (entry.Attributes & SePrivilegeRemoved) == 0;
            }

            return false;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
            }

            if (token != IntPtr.Zero)
            {
                _ = CloseHandle(token);
            }
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(
        IntPtr processHandle,
        uint desiredAccess,
        out IntPtr tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(
        IntPtr tokenHandle,
        int tokenInformationClass,
        IntPtr tokenInformation,
        uint tokenInformationLength,
        out uint returnLength);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValue(
        string? systemName,
        string name,
        out Luid luid);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LuidAndAttributes
    {
        public Luid Luid;
        public uint Attributes;
    }
}
