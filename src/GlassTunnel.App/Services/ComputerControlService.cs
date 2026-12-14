using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GlassTunnel.App.Services;

public sealed record DesktopWindowInfo(int Pid, string Process, string Title);

/// <summary>
/// 屏幕截图 + 基础桌面操作。所有“控制”动作都由 AI 聊天窗口逐条弹窗确认；
/// 这里不执行任意 shell，只做打开 URL/程序、聚焦窗口、键盘、鼠标、截图。
/// </summary>
public static class ComputerControlService
{
    public static IReadOnlyList<DesktopWindowInfo> ListWindows()
    {
        var result = new List<DesktopWindowInfo>();
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (process.MainWindowHandle == IntPtr.Zero)
                {
                    continue;
                }

                var title = process.MainWindowTitle;
                if (string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                result.Add(new DesktopWindowInfo(process.Id, process.ProcessName, title));
            }
            catch
            {
                // 进程可能已退出。
            }
        }

        return result
            .OrderBy(item => item.Process, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Title, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static bool FocusWindow(int pid)
    {
        try
        {
            var process = Process.GetProcessById(pid);
            var handle = process.MainWindowHandle;
            if (handle == IntPtr.Zero)
            {
                return false;
            }

            _ = ShowWindow(handle, SwRestore);
            return SetForegroundWindow(handle);
        }
        catch
        {
            return false;
        }
    }

    public static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("只允许 http/https URL。");
        }

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    public static void OpenApp(string command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            throw new InvalidOperationException("命令为空。");
        }

        Process.Start(new ProcessStartInfo(command) { UseShellExecute = true });
    }

    public static void TypeText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        SendKeys.SendWait(EscapeSendKeys(text));
    }

    public static void PressKeys(string combo)
    {
        if (string.IsNullOrWhiteSpace(combo))
        {
            return;
        }

        var parts = combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var prefix = string.Empty;
        var key = string.Empty;
        foreach (var part in parts)
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    prefix += "^";
                    break;
                case "ALT":
                    prefix += "%";
                    break;
                case "SHIFT":
                    prefix += "+";
                    break;
                case "WIN":
                case "WINDOWS":
                    prefix += "^%";
                    break;
                case "ENTER":
                    key = "{ENTER}";
                    break;
                case "ESC":
                case "ESCAPE":
                    key = "{ESC}";
                    break;
                case "TAB":
                    key = "{TAB}";
                    break;
                case "SPACE":
                    key = " ";
                    break;
                case "UP":
                    key = "{UP}";
                    break;
                case "DOWN":
                    key = "{DOWN}";
                    break;
                case "LEFT":
                    key = "{LEFT}";
                    break;
                case "RIGHT":
                    key = "{RIGHT}";
                    break;
                default:
                    key = part.Length == 1 ? part.ToLowerInvariant() : "{" + part.ToUpperInvariant() + "}";
                    break;
            }
        }

        SendKeys.SendWait(prefix + key);
    }

    public static void Click(int x, int y, string button = "left")
    {
        _ = SetCursorPos(x, y);
        var (down, up) = string.Equals(button, "right", StringComparison.OrdinalIgnoreCase)
            ? (0x0008u, 0x0010u)
            : (0x0002u, 0x0004u);
        mouse_event(down, 0, 0, 0, UIntPtr.Zero);
        mouse_event(up, 0, 0, 0, UIntPtr.Zero);
    }

    public static string CaptureScreenJpeg(IntPtr excludeWindow, int maxWidth = 1280, int quality = 70)
    {
        var excluded = excludeWindow != IntPtr.Zero && SetWindowDisplayAffinity(excludeWindow, 0x11);
        try
        {
            var bounds = SystemInformation.VirtualScreen;
            using var full = new Bitmap(bounds.Width, bounds.Height);
            using (var graphics = Graphics.FromImage(full))
            {
                graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size);
            }

            var scale = Math.Min(1.0, maxWidth / (double)full.Width);
            var width = Math.Max(1, (int)(full.Width * scale));
            var height = Math.Max(1, (int)(full.Height * scale));
            using var resized = new Bitmap(full, new Size(width, height));

            using var stream = new MemoryStream();
            var encoder = ImageCodecInfo.GetImageEncoders().First(codec => codec.FormatID == ImageFormat.Jpeg.Guid);
            using var parameters = new EncoderParameters(1);
            parameters.Param[0] = new EncoderParameter(Encoder.Quality, (long)quality);
            resized.Save(stream, encoder, parameters);
            return Convert.ToBase64String(stream.ToArray());
        }
        finally
        {
            if (excluded)
            {
                _ = SetWindowDisplayAffinity(excludeWindow, 0);
            }
        }
    }

    private static string EscapeSendKeys(string text)
    {
        var builder = new System.Text.StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            if ("+^%~(){}[]".Contains(c))
            {
                builder.Append('{').Append(c).Append('}');
            }
            else if (c == '\n')
            {
                builder.Append("{ENTER}");
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private const int SwRestore = 9;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
}
