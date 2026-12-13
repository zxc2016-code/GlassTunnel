using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using GlassMonitor.Core.Configuration;

namespace GlassMonitor.Core.Monitoring;

public sealed record GameTimeStats(
    string ProcessName,
    string DisplayName,
    bool IsRunning,
    bool IsForeground,
    bool IsPaused,
    double SessionSeconds,
    double TodaySeconds,
    double TotalSeconds,
    double DailyLimitMinutes,
    bool LimitExceeded,
    bool WarningReached,
    string? LastError);

public sealed class GameTimeRecord
{
    public string ProcessName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public double TotalSeconds { get; set; }
    public Dictionary<string, double> DailySeconds { get; set; } = new();
    public DateTime LastPlayedUtc { get; set; }
}

public sealed class GameTimeStore
{
    public int SchemaVersion { get; set; } = 1;
    public Dictionary<string, GameTimeRecord> Games { get; set; } = new();
}

/// <summary>
/// Phase 2 新增：游戏时长统计。
///
/// - 轮询绑定进程是否存在（不注入、不 Hook）；
/// - 前台状态通过 GetForegroundWindow + GetWindowThreadProcessId 判断；
/// - 切后台可按设置暂停；
/// - 会话、当日、累计时长持久化到 gametime.json；
/// - 每 10 秒或会话结束时原子写入，异常退出最多丢 10 秒。
/// </summary>
public sealed class GameTimeService : IDisposable
{
    private readonly object _gate = new();
    private readonly string _storePath;
    private readonly Stopwatch _sessionWatch = new();

    private CancellationTokenSource? _cts;
    private Task? _loop;
    private GameTimeStore _store = new();
    private GameTimeSettings _settings = new();
    private HashSet<string> _trackedProcesses = new(StringComparer.OrdinalIgnoreCase);

    private string? _currentProcess;
    private string _currentDisplayName = string.Empty;
    private bool _running;
    private bool _foreground;
    private bool _paused;
    private bool _limitNotified;
    private double _sessionAccumulatedSeconds;
    private DateTime _lastSaveUtc = DateTime.MinValue;
    private string? _lastError;

    public GameTimeService(string baseDirectory)
    {
        _storePath = Path.Combine(baseDirectory, "gametime.json");
        Load();
    }

    public event Action<GameTimeStats>? Updated;

    public GameTimeStats Current { get; private set; } = new(
        string.Empty, string.Empty, false, false, false, 0, 0, 0, 0, false, false, null);

    public IReadOnlyList<GameTimeRecord> Records
    {
        get
        {
            lock (_gate)
            {
                return _store.Games.Values
                    .OrderByDescending(record => record.TotalSeconds)
                    .ToArray();
            }
        }
    }

    public void UpdateSettings(GameTimeSettings settings)
    {
        lock (_gate)
        {
            _settings = new GameTimeSettings
            {
                Enabled = settings.Enabled,
                PauseInBackground = settings.PauseInBackground,
                ContinueInBackground = settings.ContinueInBackground,
                DailyLimitMinutes = Math.Max(0, settings.DailyLimitMinutes),
                WarningMinutes = Math.Max(0, settings.WarningMinutes),
                LogSessions = settings.LogSessions,
            };
        }
    }

    public void SetTrackedProcesses(IEnumerable<string> processNames)
    {
        lock (_gate)
        {
            _trackedProcesses = new HashSet<string>(
                processNames
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Select(NormalizeProcessName),
                StringComparer.OrdinalIgnoreCase);
        }
    }

    public void Start()
    {
        if (_loop is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => LoopAsync(_cts.Token));
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
            _loop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // 退出阶段忽略。
        }

        _cts?.Dispose();
        _cts = null;
        _loop = null;
        FinalizeSession();
    }

    public void ResetGame(string processName)
    {
        lock (_gate)
        {
            if (_store.Games.TryGetValue(NormalizeProcessName(processName), out var record))
            {
                record.TotalSeconds = 0;
                record.DailySeconds.Clear();
                record.LastPlayedUtc = DateTime.UtcNow;
            }

            SaveInternal();
        }

        Updated?.Invoke(Current);
    }

    public void ResetAll()
    {
        lock (_gate)
        {
            _store.Games.Clear();
            SaveInternal();
        }

        Updated?.Invoke(Current);
    }

    public void SaveNow()
    {
        lock (_gate)
        {
            SaveInternal();
        }
    }

    private async Task LoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                Tick();
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
            }

            try
            {
                await Task.Delay(1000, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void Tick()
    {
        GameTimeSettings settings;
        string? target = null;
        string display = string.Empty;
        bool isForeground = false;

        lock (_gate)
        {
            settings = _settings;
            if (!settings.Enabled || _trackedProcesses.Count == 0)
            {
                if (_running)
                {
                    FinalizeSessionInternal();
                }

                Publish(settings);
                return;
            }

            var processes = Process.GetProcesses();
            try
            {
                var foregroundPid = GetForegroundProcessId();
                foreach (var process in processes)
                {
                    string processName;
                    try
                    {
                        processName = NormalizeProcessName(process.ProcessName);
                    }
                    catch
                    {
                        continue;
                    }

                    if (!_trackedProcesses.Contains(processName))
                    {
                        continue;
                    }

                    target = processName;
                    display = process.MainWindowTitle;
                    isForeground = foregroundPid != 0 && process.Id == foregroundPid;
                    break;
                }
            }
            finally
            {
                foreach (var process in processes)
                {
                    process.Dispose();
                }
            }

            if (target is null)
            {
                if (_running)
                {
                    FinalizeSessionInternal();
                }

                Publish(settings);
                return;
            }

            if (!_running || !string.Equals(_currentProcess, target, StringComparison.OrdinalIgnoreCase))
            {
                if (_running)
                {
                    FinalizeSessionInternal();
                }

                StartSessionInternal(target, display, settings);
            }

            _foreground = isForeground;
            if (settings.PauseInBackground && !isForeground)
            {
                PauseInternal();
            }
            else
            {
                ResumeInternal();
            }

            if ((DateTime.UtcNow - _lastSaveUtc).TotalSeconds >= 10)
            {
                SaveInternal();
                _lastSaveUtc = DateTime.UtcNow;
            }

            Publish(settings);
        }
    }

    private void StartSessionInternal(string processName, string display, GameTimeSettings settings)
    {
        _currentProcess = processName;
        _currentDisplayName = string.IsNullOrWhiteSpace(display) ? processName : display;
        _running = true;
        _paused = false;
        _limitNotified = false;
        _sessionAccumulatedSeconds = 0;
        _sessionWatch.Restart();

        if (!_store.Games.TryGetValue(processName, out var record))
        {
            record = new GameTimeRecord
            {
                ProcessName = processName,
                DisplayName = _currentDisplayName,
            };
            _store.Games[processName] = record;
        }

        record.DisplayName = _currentDisplayName;
        record.LastPlayedUtc = DateTime.UtcNow;
    }

    private void PauseInternal()
    {
        if (!_running || _paused)
        {
            return;
        }

        _sessionWatch.Stop();
        _sessionAccumulatedSeconds += _sessionWatch.Elapsed.TotalSeconds;
        _paused = true;
    }

    private void ResumeInternal()
    {
        if (!_running || !_paused)
        {
            return;
        }

        _sessionWatch.Restart();
        _paused = false;
    }

    private void FinalizeSession()
    {
        lock (_gate)
        {
            FinalizeSessionInternal();
            SaveInternal();
        }
    }

    private void FinalizeSessionInternal()
    {
        if (!_running || _currentProcess is null)
        {
            return;
        }

        _sessionWatch.Stop();
        if (!_paused)
        {
            _sessionAccumulatedSeconds += _sessionWatch.Elapsed.TotalSeconds;
        }

        if (_store.Games.TryGetValue(_currentProcess, out var record))
        {
            var delta = Math.Max(0, _sessionAccumulatedSeconds);
            record.TotalSeconds += delta;
            var day = DateTime.Now.ToString("yyyy-MM-dd");
            record.DailySeconds.TryGetValue(day, out var today);
            record.DailySeconds[day] = today + delta;
            record.LastPlayedUtc = DateTime.UtcNow;
        }

        _running = false;
        _paused = false;
        _foreground = false;
        _sessionAccumulatedSeconds = 0;
        _sessionWatch.Reset();
        _currentProcess = null;
        _currentDisplayName = string.Empty;
        SaveInternal();
    }

    private void Publish(GameTimeSettings settings)
    {
        var process = _currentProcess ?? string.Empty;
        var today = 0.0;
        var total = 0.0;

        if (process.Length > 0 && _store.Games.TryGetValue(process, out var record))
        {
            var day = DateTime.Now.ToString("yyyy-MM-dd");
            record.DailySeconds.TryGetValue(day, out today);
            total = record.TotalSeconds;
        }

        var session = _running
            ? _sessionAccumulatedSeconds + (_paused ? 0 : _sessionWatch.Elapsed.TotalSeconds)
            : 0;

        // HUD 的“今日 / 累计”包含正在进行的本次会话，而不是等退出后才更新。
        var todayLive = today + session;
        var totalLive = total + session;

        var limitSeconds = settings.DailyLimitMinutes * 60;
        var warningSeconds = settings.WarningMinutes * 60;
        var limitExceeded = limitSeconds > 0 && todayLive >= limitSeconds;
        var warningReached = warningSeconds > 0 && todayLive >= warningSeconds;

        Current = new GameTimeStats(
            process,
            _currentDisplayName,
            _running,
            _foreground,
            _paused,
            session,
            todayLive,
            totalLive,
            settings.DailyLimitMinutes,
            limitExceeded,
            warningReached,
            _lastError);

        if (limitExceeded && !_limitNotified)
        {
            _limitNotified = true;
        }

        Updated?.Invoke(Current);
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_storePath))
            {
                _store = new GameTimeStore();
                return;
            }

            var json = File.ReadAllText(_storePath);
            _store = JsonSerializer.Deserialize<GameTimeStore>(json, SettingsService.JsonOptions)
                     ?? new GameTimeStore();
            _store.Games ??= new Dictionary<string, GameTimeRecord>();

            foreach (var record in _store.Games.Values)
            {
                record.DailySeconds ??= new Dictionary<string, double>();
            }
        }
        catch (Exception ex)
        {
            _lastError = $"读取时长记录失败: {ex.Message}";
            _store = new GameTimeStore();
        }
    }

    private void SaveInternal()
    {
        try
        {
            var directory = Path.GetDirectoryName(_storePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tmp = _storePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_store, SettingsService.JsonOptions));
            File.Move(tmp, _storePath, overwrite: true);
            _lastSaveUtc = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            _lastError = $"保存时长记录失败: {ex.Message}";
        }
    }

    private static string NormalizeProcessName(string name)
    {
        var value = (name ?? string.Empty).Trim();
        return value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? value[..^4]
            : value;
    }

    private static int GetForegroundProcessId()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return 0;
        }

        _ = GetWindowThreadProcessId(hwnd, out var pid);
        return (int)pid;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    public void Dispose() => Stop();
}
