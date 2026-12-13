using System.Net.NetworkInformation;

namespace GlassMonitor.Core.Monitoring;

/// <summary>MC 服务器延迟统计。</summary>
public sealed record MinecraftServerStats(
    double? LatencyMs,
    string? Error,
    bool HighLatency);

/// <summary>
/// 【新增】Minecraft 服务器单独 Ping（只读）。
///
/// 与通用 NetworkMonitor 分开，便于单独填写 MC 服务器地址、单独统计延迟，
/// 延迟超过阈值时把 HUD 该项标记为“服务器高延迟”。
/// 失败只更新 Error，不中断线程、不弹窗。
/// </summary>
public sealed class MinecraftServerPingService : IDisposable
{
    private readonly object _gate = new();
    private string _address = string.Empty;
    private double _highLatencyMs = 150;
    private int _intervalSeconds = 2;

    private CancellationTokenSource? _cts;
    private Task? _loop;
    private DateTime _lastPingUtc = DateTime.MinValue;

    public event Action<MinecraftServerStats>? Updated;

    public MinecraftServerStats Current { get; private set; } =
        new(null, "未设置 MC 服务器地址", false);

    public void UpdateSettings(string? address, double highLatencyMs, int intervalSeconds)
    {
        lock (_gate)
        {
            _address = (address ?? string.Empty).Trim();
            _highLatencyMs = Math.Clamp(highLatencyMs, 1, 5000);
            _intervalSeconds = Math.Clamp(intervalSeconds, 1, 60);
            _lastPingUtc = DateTime.MinValue;
            // 地址变更后清掉旧延迟，避免 UI 短暂显示上一次服务器的值。
            Current = new MinecraftServerStats(null, "等待首次 Ping", false);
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
    }

    private async Task LoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var stats = await SampleAsync(token).ConfigureAwait(false);
                Current = stats;
                Updated?.Invoke(stats);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // 单次失败不中断。
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task<MinecraftServerStats> SampleAsync(CancellationToken token)
    {
        string address;
        double highLatency;
        int interval;
        lock (_gate)
        {
            address = _address;
            highLatency = _highLatencyMs;
            interval = _intervalSeconds;
        }

        if (string.IsNullOrWhiteSpace(address))
        {
            return new MinecraftServerStats(null, "未设置 MC 服务器地址", false);
        }

        // MC 地址常见写法是 host:port；ICMP Ping 不支持端口，这里只取主机名。
        var host = NormalizeHost(address);
        if (string.IsNullOrWhiteSpace(host))
        {
            return new MinecraftServerStats(null, "MC 服务器地址无效", false);
        }

        if ((DateTime.UtcNow - _lastPingUtc).TotalSeconds < interval)
        {
            return Current;
        }

        _lastPingUtc = DateTime.UtcNow;

        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, 1500).ConfigureAwait(false);
            if (reply.Status == IPStatus.Success)
            {
                return new MinecraftServerStats(
                    reply.RoundtripTime,
                    null,
                    reply.RoundtripTime >= highLatency);
            }

            return new MinecraftServerStats(null, $"Ping: {reply.Status}", false);
        }
        catch (Exception ex)
        {
            return new MinecraftServerStats(null, $"Ping 异常: {ex.Message}", false);
        }
    }

    /// <summary>把 host / host:port / http://host/path 归一化成可 Ping 的主机名。</summary>
    private static string NormalizeHost(string address)
    {
        var value = address.Trim();
        var scheme = value.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0)
        {
            value = value[(scheme + 3)..];
        }

        var slash = value.IndexOf('/');
        if (slash >= 0)
        {
            value = value[..slash];
        }

        if (value.StartsWith('['))
        {
            var end = value.IndexOf(']');
            if (end > 0)
            {
                value = value[1..end];
            }
        }
        else
        {
            var firstColon = value.IndexOf(':');
            var lastColon = value.LastIndexOf(':');
            if (firstColon > 0 && firstColon == lastColon)
            {
                value = value[..lastColon];
            }
        }

        return value.Trim();
    }

    public void Dispose() => Stop();
}
