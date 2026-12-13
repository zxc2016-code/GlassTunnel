using System.Diagnostics;
using System.Net.NetworkInformation;
using GlassMonitor.Core.Configuration;
using GlassMonitor.Core.Diagnostics;

namespace GlassMonitor.Core.Monitoring;

public sealed record NetworkStats(
    DateTime TimestampUtc,
    bool PingAvailable,
    double? LatencyAverageMs,
    double? LatencyMinMs,
    double? LatencyMaxMs,
    double PacketLossPercent,
    bool TrafficAvailable,
    double DownloadBytesPerSecond,
    double UploadBytesPerSecond,
    string InterfaceName,
    string? LastError)
{
    public static NetworkStats Empty { get; } = new(
        DateTime.UtcNow, false, null, null, null, 0, false, 0, 0, "未选择网卡", null);
}

public sealed record NetworkInterfaceInfo(string Id, string Name, string Description, bool IsUp);

/// <summary>
/// Phase 2 新增：网络延迟 + 网卡吞吐量监控。
///
/// 延迟使用 System.Net.NetworkInformation.Ping（ICMP，需要目标允许 ICMP；
/// 部分游戏服务器会屏蔽 ICMP，此时延迟显示 --，不崩溃）。
/// 吞吐量使用 NetworkInterface 的 IPv4 + IPv6 字节计数器差分。
/// </summary>
public sealed class NetworkMonitor : IDisposable
{
    private readonly object _gate = new();
    private readonly Queue<double> _latencyWindow = new();
    private readonly Queue<bool> _lossWindow = new();

    private CancellationTokenSource? _cts;
    private Task? _loop;
    private NetworkSettings _settings = new();

    private long _lastBytesReceived;
    private long _lastBytesSent;
    private long _lastTimestamp;
    private string _interfaceName = "未选择网卡";
    private string? _lastError;
    private DateTime _lastPingUtc = DateTime.MinValue;
    private DateTime _lastSuccessUtc = DateTime.MinValue;
    private NetworkInterface? _selectedInterface;

    public event Action<NetworkStats>? Updated;

    /// <summary>【新增】网络模块日志回调：(级别, 分类, 消息)。由 AppServices 桥接到全局 LogService。</summary>
    public event Action<LogLevel, string, string>? Logged;

    public NetworkStats Current { get; private set; } = NetworkStats.Empty;

    public void UpdateSettings(NetworkSettings settings)
    {
        lock (_gate)
        {
            _settings = Clone(settings);
            _latencyWindow.Clear();
            _lossWindow.Clear();
            _lastPingUtc = DateTime.MinValue;
            _lastSuccessUtc = DateTime.MinValue;
            _selectedInterface = null;
            _lastBytesReceived = 0;
            _lastBytesSent = 0;
            _lastTimestamp = 0;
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

    public static IReadOnlyList<NetworkInterfaceInfo> GetInterfaces()
    {
        var result = new List<NetworkInterfaceInfo>();

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                result.Add(new NetworkInterfaceInfo(
                    nic.Id,
                    nic.Name,
                    nic.Description,
                    nic.OperationalStatus == OperationalStatus.Up));
            }
        }
        catch
        {
            // 枚举失败返回空列表，由 UI 显示“无可用网卡”。
        }

        return result;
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
            catch (Exception ex)
            {
                _lastError = ex.Message;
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

    private async Task<NetworkStats> SampleAsync(CancellationToken token)
    {
        NetworkSettings settings;
        lock (_gate)
        {
            settings = Clone(_settings);
        }

        if (!settings.Enabled)
        {
            return NetworkStats.Empty with { LastError = "网络监控已关闭" };
        }

        (double? down, double? up, string name, string? error) traffic;
        if (settings.TrafficEnabled)
        {
            traffic = SampleTraffic(settings);
        }
        else
        {
            traffic = (null, null, "未启用", null);
        }

        var ping = settings.PingEnabled
            ? await SamplePingAsync(settings, token).ConfigureAwait(false)
            : (null, null, null, 0.0, "未启用", (string?)null);

        var error = ping.error ?? traffic.error;

        return new NetworkStats(
            DateTime.UtcNow,
            settings.PingEnabled && ping.avg.HasValue,
            ping.avg,
            ping.min,
            ping.max,
            ping.loss,
            settings.TrafficEnabled && traffic.down.HasValue,
            traffic.down ?? 0,
            traffic.up ?? 0,
            traffic.name ?? _interfaceName,
            error);
    }

    private async Task<(double? avg, double? min, double? max, double loss, string status, string? error)>
        SamplePingAsync(NetworkSettings settings, CancellationToken token)
    {
        var target = (settings.PingTarget ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            return (null, null, null, 0, "未设置目标", "Ping 目标为空");
        }

        // 按设置间隔发送，避免 UI 每秒都打 ICMP。
        if ((DateTime.UtcNow - _lastPingUtc).TotalSeconds < Math.Max(1, settings.PingIntervalSeconds))
        {
            return BuildPingSummary("缓存");
        }

        _lastPingUtc = DateTime.UtcNow;

        // 【修复】把“超时 / 不可达 / 请求失败 / 主机不可达”全部当作可恢复失败，
        // 按 PingRetryCount 重试；重试失败只写日志，不中断网络线程、不弹窗。
        var attempts = Math.Max(0, settings.PingRetryCount) + 1;
        string? lastFailReason = null;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            token.ThrowIfCancellationRequested();

            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(
                    target,
                    Math.Clamp(settings.PingTimeoutMs, 100, 10_000)).ConfigureAwait(false);

                if (reply.Status == IPStatus.Success)
                {
                    lock (_gate)
                    {
                        _latencyWindow.Enqueue(reply.RoundtripTime);
                        _lossWindow.Enqueue(false);
                        Trim(_latencyWindow, 30);
                        Trim(_lossWindow, 30);
                    }

                    _lastSuccessUtc = DateTime.UtcNow;
                    _lastError = null;

                    if (settings.VerbosePingLog)
                    {
                        Logged?.Invoke(LogLevel.Info, "网络",
                            $"Ping {target} 成功：{reply.RoundtripTime} ms（第 {attempt}/{attempts} 次）");
                    }

                    return BuildPingSummary("OK");
                }

                lastFailReason = $"Ping {target} 失败：{reply.Status}";
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastFailReason = $"Ping {target} 异常：{ex.Message}";
            }

            if (settings.VerbosePingLog)
            {
                Logged?.Invoke(LogLevel.Warning, "网络", $"{lastFailReason}（第 {attempt}/{attempts} 次）");
            }

            // 重试之间短暂等待，避免瞬时风暴；最后一次失败不等待。
            if (attempt < attempts)
            {
                try
                {
                    await Task.Delay(200, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
            }
        }

        // 全部尝试失败：记录丢包，并按配置决定是否保留上一次有效延迟。
        lock (_gate)
        {
            _lossWindow.Enqueue(true);
            Trim(_lossWindow, 30);

            if (!settings.KeepLastLatencyOnFailure)
            {
                _latencyWindow.Clear();
            }
            else if (_lastSuccessUtc != DateTime.MinValue &&
                     (DateTime.UtcNow - _lastSuccessUtc).TotalSeconds >=
                     Math.Max(1, settings.KeepLastLatencySeconds))
            {
                _latencyWindow.Clear();
            }
        }

        _lastError = lastFailReason;
        return BuildPingSummary("失败");
    }

    private (double? avg, double? min, double? max, double loss, string status, string? error)
        BuildPingSummary(string status)
    {
        lock (_gate)
        {
            var latencies = _latencyWindow.ToArray();
            var total = _lossWindow.Count;
            var lost = _lossWindow.Count(value => value);

            return (
                latencies.Length > 0 ? latencies.Average() : null,
                latencies.Length > 0 ? latencies.Min() : null,
                latencies.Length > 0 ? latencies.Max() : null,
                total > 0 ? lost * 100.0 / total : 0,
                status,
                _lastError);
        }
    }

    private (double? down, double? up, string name, string? error) SampleTraffic(NetworkSettings settings)
    {
        try
        {
            var nic = ResolveInterface(settings.InterfaceId);
            if (nic is null)
            {
                return (null, null, "无可用网卡", "找不到可用网络接口");
            }

            _selectedInterface = nic;
            _interfaceName = string.IsNullOrWhiteSpace(nic.Name) ? nic.Description : nic.Name;

            // .NET 的 NetworkInterface 只公开 IPv4 统计；IPv6 流量在部分系统上
            // 不会计入。这里明确说明，后续可换 GetIpStatisticsEx / IP Helper API。
            var ipv4 = nic.GetIPStatistics();
            var received = ipv4.BytesReceived;
            var sent = ipv4.BytesSent;
            var now = Stopwatch.GetTimestamp();

            if (_lastTimestamp == 0 || received < _lastBytesReceived || sent < _lastBytesSent)
            {
                _lastBytesReceived = received;
                _lastBytesSent = sent;
                _lastTimestamp = now;
                return (0, 0, _interfaceName, null);
            }

            var seconds = (now - _lastTimestamp) / (double)Stopwatch.Frequency;
            if (seconds <= 0.05)
            {
                return (0, 0, _interfaceName, null);
            }

            var down = Math.Max(0, (received - _lastBytesReceived) / seconds);
            var up = Math.Max(0, (sent - _lastBytesSent) / seconds);

            _lastBytesReceived = received;
            _lastBytesSent = sent;
            _lastTimestamp = now;
            _lastError = null;

            return (down, up, _interfaceName, null);
        }
        catch (Exception ex)
        {
            _lastError = $"网卡读取失败: {ex.Message}";
            return (null, null, _interfaceName, _lastError);
        }
    }

    private NetworkInterface? ResolveInterface(string? id)
    {
        var interfaces = NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic => nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .ToArray();

        if (!string.IsNullOrWhiteSpace(id))
        {
            var selected = interfaces.FirstOrDefault(nic =>
                string.Equals(nic.Id, id, StringComparison.OrdinalIgnoreCase));
            if (selected is not null)
            {
                return selected;
            }
        }

        static bool HasGateway(NetworkInterface nic)
        {
            try
            {
                return nic.GetIPProperties().GatewayAddresses
                    .Any(gateway => gateway.Address is not null &&
                                    gateway.Address.AddressFamily ==
                                    System.Net.Sockets.AddressFamily.InterNetwork);
            }
            catch
            {
                return false;
            }
        }

        static bool IsVirtual(NetworkInterface nic)
        {
            var text = $"{nic.Name} {nic.Description}";
            return text.Contains("vpn", StringComparison.OrdinalIgnoreCase)
                   || text.Contains("virtual", StringComparison.OrdinalIgnoreCase)
                   || text.Contains("tap", StringComparison.OrdinalIgnoreCase)
                   || text.Contains("tun", StringComparison.OrdinalIgnoreCase)
                   || text.Contains("hyper-v", StringComparison.OrdinalIgnoreCase)
                   || text.Contains("vmware", StringComparison.OrdinalIgnoreCase)
                   || text.Contains("virtualbox", StringComparison.OrdinalIgnoreCase)
                   || text.Contains("radmin", StringComparison.OrdinalIgnoreCase)
                   || text.Contains("tailscale", StringComparison.OrdinalIgnoreCase)
                   || text.Contains("zerotier", StringComparison.OrdinalIgnoreCase);
        }

        var physical = interfaces
            .Where(nic => nic.OperationalStatus == OperationalStatus.Up && !IsVirtual(nic))
            .ToArray();

        return physical.FirstOrDefault(HasGateway)
               ?? physical.FirstOrDefault(nic =>
                   nic.NetworkInterfaceType is NetworkInterfaceType.Ethernet
                       or NetworkInterfaceType.Wireless80211
                       or NetworkInterfaceType.GigabitEthernet)
               ?? physical.FirstOrDefault()
               ?? interfaces.FirstOrDefault(nic => nic.OperationalStatus == OperationalStatus.Up)
               ?? interfaces.FirstOrDefault();
    }

    private static void Trim<T>(Queue<T> queue, int max)
    {
        while (queue.Count > max)
        {
            queue.Dequeue();
        }
    }

    private static NetworkSettings Clone(NetworkSettings source) => new()
    {
        Enabled = source.Enabled,
        PingEnabled = source.PingEnabled,
        TrafficEnabled = source.TrafficEnabled,
        PingTarget = source.PingTarget,
        PingIntervalSeconds = source.PingIntervalSeconds,
        PingTimeoutMs = source.PingTimeoutMs,
        PingRetryCount = source.PingRetryCount,
        KeepLastLatencyOnFailure = source.KeepLastLatencyOnFailure,
        KeepLastLatencySeconds = source.KeepLastLatencySeconds,
        VerbosePingLog = source.VerbosePingLog,
        InterfaceId = source.InterfaceId,
        WarningLatencyMs = source.WarningLatencyMs,
        DangerLatencyMs = source.DangerLatencyMs,
        WarningPacketLossPercent = source.WarningPacketLossPercent,
        DangerPacketLossPercent = source.DangerPacketLossPercent,
        WarningDownloadBytesPerSecond = source.WarningDownloadBytesPerSecond,
        DangerDownloadBytesPerSecond = source.DangerDownloadBytesPerSecond,
    };

    public void Dispose() => Stop();
}
