using System.Diagnostics;
using System.Runtime.InteropServices;
using GlassMonitor.Core.Configuration;

namespace GlassMonitor.App.Services;

public sealed record GameProcessInfo(
    int ProcessId,
    string ProcessName,
    string DisplayName,
    string PresetId,
    bool IsForeground);

/// <summary>
/// Phase 2 新增：轮询绑定进程，检测游戏启动/退出/前后台切换。
/// 只使用 Process API + GetForegroundWindow，不注入、不 Hook。
/// </summary>
public sealed class GameProcessWatcher : IDisposable
{
    private readonly Func<IReadOnlyList<HudPreset>> _presetsProvider;
    private readonly Func<bool>? _enabledProvider;
    private readonly Timer _timer;
    private readonly object _gate = new();
    private GameProcessInfo? _current;
    private long _workingSetBytes;
    private int _polling;

    public GameProcessWatcher(Func<IReadOnlyList<HudPreset>> presetsProvider, Func<bool>? enabledProvider = null)
    {
        _presetsProvider = presetsProvider;
        _enabledProvider = enabledProvider;
        _timer = new Timer(_ => Poll(), null, 1000, 1000);
    }

    public GameProcessInfo? Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>【新增】当前绑定进程的工作集字节数（用于 Java 内存监控）。</summary>
    public long CurrentWorkingSetBytes
    {
        get
        {
            lock (_gate)
            {
                return _workingSetBytes;
            }
        }
    }

    public event Action<GameProcessInfo?>? Changed;

    public static int GetForegroundProcessId()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return 0;
        }

        _ = GetWindowThreadProcessId(hwnd, out var pid);
        return (int)pid;
    }

    private void Poll()
    {
        // 上一次枚举还没结束就跳过本次，避免 Timer 重入。
        if (Interlocked.Exchange(ref _polling, 1) == 1)
        {
            return;
        }

        try
        {
            // 【Phase 4】游戏识别库总开关关闭时停止识别、清空当前游戏。
            if (_enabledProvider is not null && !_enabledProvider())
            {
                Publish(null);
                return;
            }

            var presets = _presetsProvider();
            var lookup = new Dictionary<string, HudPreset>(StringComparer.OrdinalIgnoreCase);

            foreach (var preset in presets)
            {
                foreach (var name in preset.ProcessNames)
                {
                    var normalized = Normalize(name);
                    if (normalized.Length > 0)
                    {
                        lookup.TryAdd(normalized, preset);
                    }
                }
            }

            if (lookup.Count == 0)
            {
                Publish(null);
                return;
            }

            var foregroundPid = GetForegroundProcessId();
            GameProcessInfo? best = null;
            long bestWorkingSet = 0;

            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    var name = Normalize(process.ProcessName);
                    if (!lookup.TryGetValue(name, out var preset))
                    {
                        continue;
                    }

                    string title;
                    try
                    {
                        title = process.MainWindowTitle;
                    }
                    catch
                    {
                        title = string.Empty;
                    }

                    // java.exe 是通用进程名：只有窗口标题含 Minecraft 时才当作 MC，避免误识别。
                    if (name.Equals("java", StringComparison.OrdinalIgnoreCase) &&
                        !title.Contains("minecraft", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var info = new GameProcessInfo(
                        process.Id,
                        name,
                        string.IsNullOrWhiteSpace(title) ? name : title,
                        preset.Id,
                        process.Id == foregroundPid);

                    if (best is null || info.IsForeground)
                    {
                        best = info;
                        try
                        {
                            bestWorkingSet = process.WorkingSet64;
                        }
                        catch
                        {
                            bestWorkingSet = 0;
                        }
                    }

                    if (info.IsForeground)
                    {
                        break;
                    }
                }
                catch
                {
                    // 进程已退出或拒绝访问，跳过。
                }
                finally
                {
                    process.Dispose();
                }
            }

            lock (_gate)
            {
                _workingSetBytes = best is null ? 0 : bestWorkingSet;
            }

            Publish(best);
        }
        catch
        {
            // 轮询失败保留上一次状态，避免 HUD 闪断。
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    private void Publish(GameProcessInfo? info)
    {
        GameProcessInfo? previous;
        lock (_gate)
        {
            previous = _current;

            var same = previous is null && info is null;
            if (previous is not null && info is not null)
            {
                same = previous.ProcessId == info.ProcessId &&
                       string.Equals(previous.PresetId, info.PresetId, StringComparison.OrdinalIgnoreCase) &&
                       previous.IsForeground == info.IsForeground;
            }

            if (same)
            {
                return;
            }

            _current = info;
        }

        Changed?.Invoke(info);
    }

    private static string Normalize(string name)
    {
        var value = (name ?? string.Empty).Trim();
        return value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? value[..^4]
            : value;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    public void Dispose()
    {
        _timer.Dispose();
    }
}
