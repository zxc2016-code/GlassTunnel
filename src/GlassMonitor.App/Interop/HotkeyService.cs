using System.Runtime.InteropServices;

namespace GlassMonitor.App.Interop;

/// <summary>
/// 【新增】全局热键（官方 RegisterHotKey，无键盘 Hook）。
///
/// 组合键格式："Ctrl+Alt+H"、"Shift+F9" 等；修饰键支持 Ctrl/Alt/Shift/Win，
/// 按键支持 A-Z / 0-9 / F1-F12。留空或解析失败则该热键不注册。
/// 同一热键可随时 UnregisterAll 后重注册（设置变更时调用）。
/// </summary>
public sealed class HotkeyService : IDisposable
{
    public const int WmHotKey = 0x0312;

    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;

    private readonly IntPtr _hwnd;
    private readonly Dictionary<int, string> _ids = new();
    private int _nextId = 1;

    public HotkeyService(IntPtr hwnd)
    {
        _hwnd = hwnd;
    }

    /// <summary>某个动作被触发（后台/消息循环线程）。</summary>
    public event Action<string>? Triggered;

    public void RegisterAll(IReadOnlyDictionary<string, string> actions)
    {
        UnregisterAll();

        foreach (var (action, combo) in actions)
        {
            if (TryParse(combo, out var mods, out var vk))
            {
                RegisterHotKey(action, mods, vk);
            }
        }
    }

    private void RegisterHotKey(string action, uint mods, uint vk)
    {
        var id = _nextId++;
        if (RegisterHotKey(_hwnd, id, mods, vk))
        {
            _ids[id] = action;
        }
    }

    public void UnregisterAll()
    {
        foreach (var id in _ids.Keys)
        {
            UnregisterHotKey(_hwnd, id);
        }

        _ids.Clear();
        _nextId = 1;
    }

    /// <summary>把 WM_HOTKEY 转发到这里；返回是否已处理。</summary>
    public bool HandleMessage(int msg, IntPtr wParam)
    {
        if (msg != WmHotKey)
        {
            return false;
        }

        var id = wParam.ToInt32();
        if (!_ids.TryGetValue(id, out var action))
        {
            return false;
        }

        try
        {
            Triggered?.Invoke(action);
        }
        catch
        {
            // 热键回调异常不能影响消息循环。
        }

        return true;
    }

    public static bool TryParse(string? combo, out uint mods, out uint vk)
    {
        mods = 0;
        vk = 0;

        if (string.IsNullOrWhiteSpace(combo))
        {
            return false;
        }

        var parts = combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        string keyPart = string.Empty;
        foreach (var part in parts)
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) mods |= ModControl;
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) mods |= ModAlt;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) mods |= ModShift;
            else if (part.Equals("Win", StringComparison.OrdinalIgnoreCase)) mods |= ModWin;
            else keyPart = part;
        }

        if (string.IsNullOrEmpty(keyPart))
        {
            return false;
        }

        if (keyPart.StartsWith("F", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(keyPart.AsSpan(1), out var fNumber) && fNumber is >= 1 and <= 24)
        {
            vk = (uint)(0x70 + fNumber - 1);
            return true;
        }

        if (keyPart.Length == 1 && char.IsLetterOrDigit(keyPart[0]))
        {
            vk = char.ToUpperInvariant(keyPart[0]);
            return true;
        }

        return false;
    }

    public void Dispose() => UnregisterAll();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
