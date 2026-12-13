using System.Diagnostics;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace GlassMonitor.Providers.Etw;

public sealed record FrameStats(
    bool IsAvailable,
    int TargetProcessId,
    string TargetProcessName,
    double Fps,
    double FrameTimeMs,
    double AverageFps,
    double MinFps,
    double OnePercentLow,
    double PointOnePercentLow,
    int FrameCount,
    double[] FpsHistory,
    string? LastError)
{
    public static FrameStats Empty { get; } = new(
        false, 0, string.Empty, 0, 0, 0, 0, 0, 0, 0, Array.Empty<double>(), null);
}

/// <summary>
/// Phase 2 新增：ETW Present 事件帧率统计（实验性）。
///
/// 原理：
/// - 使用 Microsoft.Diagnostics.Tracing.TraceEvent 创建实时 ETW 会话；
/// - 订阅 Microsoft-Windows-DxgKrnl 的 Present 事件（ID 178）；
/// - 不注入游戏、不 Hook Present/D3D/DXGI，因此比全局 Hook 安全；
/// - 按事件头里的 ProcessId 过滤目标游戏进程。
///
/// 已知限制（必须在 UI/文档中标注）：
/// - 需要管理员权限启动 ETW 会话；受限令牌下会返回 UnauthorizedAccessException，
///   本类会优雅降级为 IsAvailable=false；
/// - 只覆盖 DxgKrnl Present；极少数老 D3D9 游戏、部分反作弊/受保护进程可能没有事件；
/// - 帧生成（DLSS FG / FSR FG）统计到的是 Presented FPS，可能高于渲染 FPS；
/// - ETW 事件量大，默认只在有目标进程时启动，停止时释放会话；
/// - 不同 Windows 版本的 Present 事件 ID 可能不同，当前按 178 过滤，需实机验证。
/// </summary>
public sealed class EtwFrameMonitor : IDisposable
{
    private static readonly Guid DxgKrnlProvider = new("802ec45a-1e99-4b83-9920-87c98277ba9d");
    private const int PresentEventId = 178;
    private const int MaxFrameSamples = 1000;
    private const int HistoryLength = 300;

    private readonly object _gate = new();
    private readonly Queue<DateTime> _recentPresents = new();
    private readonly Queue<double> _frameTimes = new();
    private readonly Queue<double> _fpsHistory = new();

    private TraceEventSession? _session;
    private Task? _consumeTask;
    private Timer? _publishTimer;
    private int _targetPid;
    private string _targetName = string.Empty;
    private bool _running;
    private bool _available;
    private string? _lastError;

    private DateTime _sessionStartUtc = DateTime.UtcNow;
    private int _sessionFrameCount;
    private double _minFps = double.MaxValue;

    public event Action<FrameStats>? Updated;

    public FrameStats Current { get; private set; } = FrameStats.Empty;

    public bool IsAvailable => _available;

    public string? LastError => _lastError;

    public void SetTargetProcess(int processId, string processName)
    {
        lock (_gate)
        {
            if (_targetPid == processId &&
                string.Equals(_targetName, processName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _targetPid = processId;
            _targetName = processName ?? string.Empty;
            ResetStatistics();
        }
    }

    public void Start(int processId, string processName)
    {
        if (_running)
        {
            SetTargetProcess(processId, processName);
            return;
        }

        SetTargetProcess(processId, processName);

        try
        {
            _session = new TraceEventSession("GlassMonitor-FPS")
            {
                StopOnDispose = true,
            };

            // 注意：这里开启 Verbose 以保证 Present 事件被发出。事件量较大，
            // 只在有目标游戏时启动；停止后立即 Dispose。
            _session.EnableProvider(
                DxgKrnlProvider,
                TraceEventLevel.Verbose,
                ulong.MaxValue);

            _session.Source.Dynamic.All += OnEvent;
            _running = true;
            _available = true;
            _lastError = null;
            _sessionStartUtc = DateTime.UtcNow;
            _publishTimer = new Timer(_ => Publish(), null, 250, 250);
            _consumeTask = Task.Run(() =>
            {
                try
                {
                    _session.Source.Process();
                }
                catch (Exception ex)
                {
                    _lastError = $"ETW 消费失败: {ex.Message}";
                    _available = false;
                    _running = false;
                    _publishTimer?.Dispose();
                    _publishTimer = null;
                }
            });
        }
        catch (Exception ex)
        {
            _lastError = $"ETW 启动失败（需要管理员权限）: {ex.Message}";
            _available = false;
            _running = false;
            StopSession();
        }
    }

    public void Stop()
    {
        _running = false;
        _publishTimer?.Dispose();
        _publishTimer = null;
        StopSession();
        _available = false;
    }

    private void StopSession()
    {
        try
        {
            _session?.Stop();
        }
        catch
        {
            // 停止阶段忽略。
        }

        try
        {
            _session?.Dispose();
        }
        catch
        {
            // 停止阶段忽略。
        }

        _session = null;

        try
        {
            _consumeTask?.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // 停止阶段忽略。
        }

        _consumeTask = null;
    }

    private void OnEvent(TraceEvent data)
    {
        try
        {
            // 不同 Windows 版本的 Present 事件 ID 可能变化；ID 178 是主流值，
            // 同时用事件名兜底，避免只依赖单一版本号。
            if ((int)data.ID != PresentEventId &&
                !string.Equals(data.EventName, "Present", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            lock (_gate)
            {
                if (!_running || _targetPid == 0 || data.ProcessID != _targetPid)
                {
                    return;
                }

                var timestamp = data.TimeStamp;
                _recentPresents.Enqueue(timestamp);
                while (_recentPresents.Count > 0 &&
                       (timestamp - _recentPresents.Peek()).TotalSeconds > 2)
                {
                    _recentPresents.Dequeue();
                }

                if (_recentPresents.Count >= 2)
                {
                    var times = _recentPresents.ToArray();
                    var intervalMs = (times[^1] - times[^2]).TotalMilliseconds;
                    if (intervalMs is > 0.05 and < 2000)
                    {
                        _frameTimes.Enqueue(intervalMs);
                        while (_frameTimes.Count > MaxFrameSamples)
                        {
                            _frameTimes.Dequeue();
                        }

                        _sessionFrameCount++;
                    }
                }

                var fps = CountFpsInLastSecond(timestamp);
                if (fps > 0 && fps < _minFps)
                {
                    _minFps = fps;
                }
            }
        }
        catch
        {
            // 单条事件解析失败不影响会话。
        }
    }

    private void Publish()
    {
        if (!_running)
        {
            return;
        }

        try
        {
            FrameStats stats;
            lock (_gate)
            {
                var now = DateTime.UtcNow;
                var fps = CountFpsInLastSecond(now);
                var frameTimes = _frameTimes.ToArray();
                var avgFrameTime = frameTimes.Length > 0 ? frameTimes.Average() : 0;
                var averageFps = _sessionFrameCount > 0
                    ? _sessionFrameCount / Math.Max(0.001, (now - _sessionStartUtc).TotalSeconds)
                    : 0;
                var onePercent = CalculateLowFps(frameTimes, 0.99);
                var pointOne = CalculateLowFps(frameTimes, 0.999);
                var minFps = _minFps == double.MaxValue ? 0 : _minFps;

                _fpsHistory.Enqueue(fps);
                while (_fpsHistory.Count > HistoryLength)
                {
                    _fpsHistory.Dequeue();
                }

                stats = new FrameStats(
                    true,
                    _targetPid,
                    _targetName,
                    fps,
                    avgFrameTime,
                    averageFps,
                    minFps,
                    onePercent,
                    pointOne,
                    _sessionFrameCount,
                    _fpsHistory.ToArray(),
                    _lastError);
            }

            Current = stats;
            Updated?.Invoke(stats);
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
        }
    }

    private double CountFpsInLastSecond(DateTime now)
    {
        if (_recentPresents.Count == 0)
        {
            return 0;
        }

        var cutoff = now.AddSeconds(-1);
        var count = _recentPresents.Count(timestamp => timestamp >= cutoff);
        return count;
    }

    private static double CalculateLowFps(double[] frameTimes, double percentile)
    {
        if (frameTimes.Length < 10)
        {
            return 0;
        }

        var sorted = (double[])frameTimes.Clone();
        Array.Sort(sorted);
        var index = Math.Clamp((int)(sorted.Length * percentile) - 1, 0, sorted.Length - 1);
        var frameTime = sorted[index];
        return frameTime > 0 ? 1000.0 / frameTime : 0;
    }

    private void ResetStatistics()
    {
        _recentPresents.Clear();
        _frameTimes.Clear();
        _fpsHistory.Clear();
        _sessionStartUtc = DateTime.UtcNow;
        _sessionFrameCount = 0;
        _minFps = double.MaxValue;
        Current = FrameStats.Empty with
        {
            TargetProcessId = _targetPid,
            TargetProcessName = _targetName,
            IsAvailable = _available,
        };
    }

    public void Dispose()
    {
        Stop();
    }
}
