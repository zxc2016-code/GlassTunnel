using System.Runtime.InteropServices;

namespace GlassMonitor.Core.Input;

public enum InputKey
{
    W,
    A,
    S,
    D,
    Space,
    Shift,
    Ctrl,
    Alt,
    Tab,
    E,
    R,
    LeftMouse,
    RightMouse,
    WheelUp,
    WheelDown,
}

public enum WheelDirection
{
    None,
    Up,
    Down,
}

public sealed record InputSnapshot(
    DateTime TimestampUtc,
    IReadOnlySet<InputKey> Pressed,
    WheelDirection Wheel);

/// <summary>
/// Phase 2 新增：按键状态采集。
///
/// 键盘/鼠标键使用 GetAsyncKeyState 轮询（30-60Hz），不使用 WH_KEYBOARD_LL /
/// WH_MOUSE_LL 全局钩子，也不注入游戏进程。
///
/// 鼠标滚轮不是“按键”，GetAsyncKeyState 无法读取；由 App 层的
/// RawInputWheelSource 通过 RegisterRawInputDevices(RIDEV_INPUTSINK) 接收，
/// 再调用 PulseWheel 注入状态。两者都不属于 Hook。
/// </summary>
public sealed class InputMonitor : IDisposable
{
    private static readonly IReadOnlyDictionary<InputKey, int> VirtualKeys =
        new Dictionary<InputKey, int>
        {
            [InputKey.W] = 0x57,
            [InputKey.A] = 0x41,
            [InputKey.S] = 0x53,
            [InputKey.D] = 0x44,
            [InputKey.Space] = 0x20,
            [InputKey.Shift] = 0x10,
            [InputKey.Ctrl] = 0x11,
            [InputKey.Alt] = 0x12,
            [InputKey.Tab] = 0x09,
            [InputKey.E] = 0x45,
            [InputKey.R] = 0x52,
            [InputKey.LeftMouse] = 0x01,
            [InputKey.RightMouse] = 0x02,
        };

    private readonly object _gate = new();
    private readonly HashSet<InputKey> _pressed = new();
    private Timer? _timer;
    private DateTime _wheelAtUtc = DateTime.MinValue;
    private WheelDirection _wheelDirection = WheelDirection.None;
    private string? _lastError;

    public InputSnapshot Current { get; private set; } =
        new(DateTime.UtcNow, new HashSet<InputKey>(), WheelDirection.None);

    public event Action<InputSnapshot>? Updated;

    public bool WheelAvailable { get; set; }

    public string? LastError => _lastError;

    public void Start()
    {
        if (_timer is not null)
        {
            return;
        }

        _timer = new Timer(_ => Poll(), null, dueTime: 0, period: 33);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>由 RawInputWheelSource 调用；保持 140ms 的视觉按下状态。</summary>
    public void PulseWheel(WheelDirection direction)
    {
        lock (_gate)
        {
            _wheelDirection = direction;
            _wheelAtUtc = DateTime.UtcNow;
        }

        Poll();
    }

    private void Poll()
    {
        try
        {
            var pressed = new HashSet<InputKey>();
            foreach (var (key, vk) in VirtualKeys)
            {
                if ((GetAsyncKeyState(vk) & 0x8000) != 0)
                {
                    pressed.Add(key);
                }
            }

            WheelDirection wheel;
            lock (_gate)
            {
                wheel = (DateTime.UtcNow - _wheelAtUtc).TotalMilliseconds <= 140
                    ? _wheelDirection
                    : WheelDirection.None;
            }

            if (wheel == WheelDirection.Up)
            {
                pressed.Add(InputKey.WheelUp);
            }
            else if (wheel == WheelDirection.Down)
            {
                pressed.Add(InputKey.WheelDown);
            }

            var changed = wheel != Current.Wheel || !pressed.SetEquals(Current.Pressed);
            if (!changed)
            {
                return;
            }

            Current = new InputSnapshot(DateTime.UtcNow, pressed, wheel);
            Updated?.Invoke(Current);
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
        }
    }

    public void Dispose() => Stop();

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);
}
