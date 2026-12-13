using GlassMonitor.Core.Metrics;
using GlassMonitor.Core.Providers;

namespace GlassMonitor.Core.Monitoring;

/// <summary>
/// 后台采样循环。初始化与每秒轮询都在线程池执行，UI 只通过事件拿结果。
/// Phase 2 的 ETW FPS Provider 可以直接注册进 SensorHub，无需改动本类。
/// </summary>
public sealed class MonitoringService : IDisposable
{
    private readonly SensorHub _hub;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public MonitoringService(SensorHub hub)
    {
        _hub = hub;
    }

    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(1);

    public event Action<MonitorFrame>? FrameReady;

    public event Action<IReadOnlyList<ProviderState>>? ProvidersReady;

    public event Action<string>? StatusChanged;

    public async Task StartAsync()
    {
        StatusChanged?.Invoke("正在初始化传感器…");

        await Task.Run(_hub.Initialize).ConfigureAwait(false);

        ProvidersReady?.Invoke(_hub.Providers.ToArray());
        StatusChanged?.Invoke("实时监测中");

        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => LoopAsync(_cts.Token));
    }

    private async Task LoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var frame = _hub.Poll();
                FrameReady?.Invoke(frame);
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"采样异常：{ex.Message}");
            }

            try
            {
                await Task.Delay(Interval, token).ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    public void Dispose()
    {
        try
        {
            _cts?.Cancel();
            _loop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // 退出阶段忽略取消异常。
        }

        _cts?.Dispose();
        _hub.Dispose();
    }
}
