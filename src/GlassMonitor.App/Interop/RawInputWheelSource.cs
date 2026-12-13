using System.Runtime.InteropServices;
using GlassMonitor.Core.Input;
using System.Windows.Interop;

namespace GlassMonitor.App.Interop;

/// <summary>
/// Phase 2 新增：用 Windows 官方 Raw Input 接收全局鼠标滚轮事件。
///
/// 为什么不用 WH_MOUSE_LL：
/// - 低级鼠标钩子是全局 Hook，容易被反作弊视为可疑行为；
/// - RegisterRawInputDevices + RIDEV_INPUTSINK 是微软公开输入 API，
///   只读取设备输入，不修改、不注入、不阻塞。
///
/// 如果注册失败（权限、远程会话、被安全软件限制），WheelAvailable=false，
/// 键盘/鼠标左右键仍可用，滚轮指示器隐藏。
/// </summary>
public sealed class RawInputWheelSource : IDisposable
{
    private const int WmInput = 0x00FF;
    private const uint RidInput = 0x10000003;
    private const ushort RiMouseWheel = 0x0400;
    private const ushort RiMouseHWheel = 0x0800;
    private const uint RidevInputSink = 0x00000100;

    private HwndSource? _source;
    private bool _registered;

    public event Action<WheelDirection>? Wheel;

    public bool IsAvailable => _registered;

    public string? LastError { get; private set; }

    public void Start()
    {
        if (_registered)
        {
            return;
        }

        try
        {
            var parameters = new HwndSourceParameters("GlassMonitorRawInput")
            {
                ParentWindow = new IntPtr(-3), // HWND_MESSAGE
                WindowStyle = 0,
                Width = 0,
                Height = 0,
            };

            _source = new HwndSource(parameters);
            _source.AddHook(WndProc);

            var devices = new[]
            {
                new RawInputDevice
                {
                    UsagePage = 0x01,
                    Usage = 0x02, // mouse
                    Flags = RidevInputSink,
                    Target = _source.Handle,
                },
            };

            if (!RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf<RawInputDevice>()))
            {
                LastError = $"RegisterRawInputDevices 失败: {Marshal.GetLastWin32Error()}";
                _registered = false;
                Stop();
                return;
            }

            _registered = true;
            LastError = null;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            _registered = false;
            Stop();
        }
    }

    public void Stop()
    {
        if (_source is not null)
        {
            try
            {
                _source.RemoveHook(WndProc);
                _source.Dispose();
            }
            catch
            {
                // 退出阶段忽略。
            }
        }

        _source = null;
        _registered = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmInput)
        {
            return IntPtr.Zero;
        }

        try
        {
            uint size = 0;
            var headerSize = (uint)Marshal.SizeOf<RawInputHeader>();
            _ = GetRawInputData(lParam, RidInput, IntPtr.Zero, ref size, headerSize);
            if (size == 0)
            {
                return IntPtr.Zero;
            }

            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (GetRawInputData(lParam, RidInput, buffer, ref size, headerSize) != size)
                {
                    return IntPtr.Zero;
                }

                // RAWINPUTHEADER 之后是 RAWMOUSE；usFlags 在 +0，usButtonFlags 在 +2。
                var mouseOffset = Marshal.SizeOf<RawInputHeader>();
                var flags = (ushort)Marshal.ReadInt16(buffer, mouseOffset + 2);
                var data = Marshal.ReadInt16(buffer, mouseOffset + 4);

                if ((flags & RiMouseWheel) != 0)
                {
                    Wheel?.Invoke(data > 0 ? WheelDirection.Up : WheelDirection.Down);
                }
                else if ((flags & RiMouseHWheel) != 0)
                {
                    Wheel?.Invoke(data > 0 ? WheelDirection.Up : WheelDirection.Down);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            // 单个输入包解析失败不影响后续输入。
        }

        return IntPtr.Zero;
    }

    public void Dispose() => Stop();

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public IntPtr Device;
        public IntPtr WParam;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(
        [In] RawInputDevice[] devices,
        uint numDevices,
        uint size);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(
        IntPtr rawInput,
        uint command,
        IntPtr data,
        ref uint size,
        uint headerSize);
}
