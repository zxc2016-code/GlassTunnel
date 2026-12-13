using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GlassMonitor.Core.Networking;

/// <summary>隧道内一个节点。</summary>
public sealed record TunnelNode(
    string Id,
    string VirtualIp,
    string Endpoint,
    double LatencyMs,
    DateTime OnlineSinceUtc);

/// <summary>
/// 【Phase 4】局域网组网隧道（应用层，星型拓扑）。
///
/// 说明：这是“服务端中转 + 客户端接入”的应用层组网框架，用于合法游戏联机；
/// 它不等同于内核级 TUN/TAP 虚拟网卡，不能把游戏当成真正物理局域网来透明发现。
/// 是否能用取决于游戏是否支持手动填写联机地址/端口。
///
/// 协议：TCP + 4 字节长度前缀 + JSON；可选 AES-CBC 加密（密钥由连接密钥 SHA256 派生）。
/// 能力：密钥校验、虚拟 IP 分配、节点列表、节点间消息、ping 延迟、踢人。
/// </summary>
public sealed class TunnelService : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, ClientConnection> _clients = new();
    private readonly List<TunnelNode> _nodes = new();

    private TcpListener? _listener;
    private TcpClient? _clientTcp;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private string _key = string.Empty;
    private string _myVirtualIp = "—";
    private bool _encrypt;
    private int _nextIp = 2;

    public bool IsRunning { get; private set; }
    public bool IsServer { get; private set; }
    public string LocalVirtualIp => _myVirtualIp;
    public string LastError { get; private set; } = string.Empty;

    public event Action<IReadOnlyList<TunnelNode>>? NodesChanged;
    public event Action<string, string>? MessageReceived; // (from, text)
    public event Action<string>? StatusChanged;

    public IReadOnlyList<TunnelNode> Nodes
    {
        get
        {
            lock (_gate)
            {
                return _nodes.ToArray();
            }
        }
    }

    public void StartServer(int port, string key, bool encrypt)
    {
        Stop();
        _key = key ?? string.Empty;
        _encrypt = encrypt;
        IsServer = true;
        _myVirtualIp = "10.8.0.1";
        _nextIp = 2;

        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Any, port);
        _listener.Start();
        _loop = Task.Run(() => ServerLoopAsync(_cts.Token));
        IsRunning = true;
        SetStatus("服务端已启动，等待接入…");
    }

    public void Connect(string host, int port, string key, bool encrypt)
    {
        Stop();
        _key = key ?? string.Empty;
        _encrypt = encrypt;
        IsServer = false;
        _myVirtualIp = "—";

        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => ClientLoopAsync(host, port, _cts.Token));
    }

    public void SendMessage(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (IsServer)
        {
            Broadcast(new TunnelMessage("chat", LocalVirtualIp, null, text));
        }
        else
        {
            SendToServer(new TunnelMessage("chat", null, null, text));
        }
    }

    public void KickNode(string id)
    {
        if (!IsServer)
        {
            return;
        }

        ClientConnection? target;
        lock (_gate)
        {
            _clients.TryGetValue(id, out target);
        }

        try
        {
            _ = target?.Stream.WriteMessage(new TunnelMessage("kick", null, null, null), _encrypt, _key);
        }
        catch
        {
            // 客户端可能已断开。
        }

        RemoveClient(id);
    }

    public void PingNode(string id)
    {
        if (!IsServer)
        {
            return;
        }

        ClientConnection? target;
        lock (_gate)
        {
            _clients.TryGetValue(id, out target);
        }

        try
        {
            _ = target?.Stream.WriteMessage(new TunnelMessage("ping", LocalVirtualIp, null, null), _encrypt, _key);
        }
        catch
        {
            // 忽略。
        }
    }

    public void Stop()
    {
        IsRunning = false;
        IsServer = false;

        try
        {
            _cts?.Cancel();
        }
        catch
        {
            // 忽略。
        }

        try
        {
            _listener?.Stop();
        }
        catch
        {
            // 忽略。
        }

        try
        {
            _clientTcp?.Close();
        }
        catch
        {
            // 忽略。
        }

        try
        {
            _loop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // 忽略。
        }

        _cts?.Dispose();
        _cts = null;
        _listener = null;
        _clientTcp = null;
        _loop = null;

        lock (_gate)
        {
            _clients.Clear();
            _nodes.Clear();
        }

        _myVirtualIp = "—";
        SetStatus("已停止");
    }

    private async Task ServerLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener!.AcceptTcpClientAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                if (!token.IsCancellationRequested)
                {
                    await Task.Delay(200, token).ConfigureAwait(false);
                }

                continue;
            }

            _ = Task.Run(() => HandleServerClientAsync(client, token), token);
        }
    }

    private async Task HandleServerClientAsync(TcpClient client, CancellationToken token)
    {
        var stream = client.GetStream();
        var id = Guid.NewGuid().ToString("N")[..8];
        try
        {
            var hello = await stream.ReadMessageAsync(_encrypt, _key, token).ConfigureAwait(false);
            if (hello is null || hello.Type != "hello" || !string.Equals(hello.Payload, _key, StringComparison.Ordinal))
            {
                try { await stream.WriteMessage(new TunnelMessage("welcome", null, null, "denied"), _encrypt, _key, token).ConfigureAwait(false); } catch { }
                return;
            }

            string virtualIp;
            lock (_gate)
            {
                virtualIp = $"10.8.0.{_nextIp++}";
            }

            var endpoint = client.Client.RemoteEndPoint?.ToString() ?? "未知";
            var conn = new ClientConnection(id, stream, virtualIp, endpoint);
            lock (_gate)
            {
                _clients[id] = conn;
            }

            await stream.WriteMessage(new TunnelMessage("welcome", null, id, virtualIp), _encrypt, _key, token).ConfigureAwait(false);
            BroadcastNodes();

            while (!token.IsCancellationRequested)
            {
                var msg = await stream.ReadMessageAsync(_encrypt, _key, token).ConfigureAwait(false);
                if (msg is null)
                {
                    break;
                }

                switch (msg.Type)
                {
                    case "chat":
                        MessageReceived?.Invoke(msg.From ?? virtualIp, msg.Payload ?? string.Empty);
                        Broadcast(new TunnelMessage("chat", msg.From ?? virtualIp, null, msg.Payload));
                        break;
                    case "pong":
                        lock (_gate)
                        {
                            if (_clients.TryGetValue(id, out var c))
                            {
                                var sent = c.LastPingUtc;
                                c.LatencyMs = sent == DateTime.MinValue ? 0 : (DateTime.UtcNow - sent).TotalMilliseconds;
                            }
                        }

                        BroadcastNodes();
                        break;
                    case "ping":
                        await stream.WriteMessage(new TunnelMessage("pong", null, id, null), _encrypt, _key, token).ConfigureAwait(false);
                        break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 退出。
        }
        catch
        {
            // 连接异常，按掉线处理。
        }
        finally
        {
            RemoveClient(id);
            client.Dispose();
        }
    }

    private async Task ClientLoopAsync(string host, int port, CancellationToken token)
    {
        IsRunning = true;
        var reconnect = 0;
        while (!token.IsCancellationRequested)
        {
            try
            {
                _clientTcp = new TcpClient();
                await _clientTcp.ConnectAsync(host, port, token).ConfigureAwait(false);
                var stream = _clientTcp.GetStream();

                await stream.WriteMessage(new TunnelMessage("hello", null, null, _key), _encrypt, _key, token).ConfigureAwait(false);
                var welcome = await stream.ReadMessageAsync(_encrypt, _key, token).ConfigureAwait(false);
                if (welcome is null || welcome.Payload == "denied")
                {
                    LastError = "连接被拒绝（密钥错误）";
                    SetStatus("密钥错误");
                    break;
                }

                _myVirtualIp = welcome?.Payload ?? "10.8.0.x";
                SetStatus($"已接入：{_myVirtualIp}");
                reconnect = 0;

                while (!token.IsCancellationRequested)
                {
                    var msg = await stream.ReadMessageAsync(_encrypt, _key, token).ConfigureAwait(false);
                    if (msg is null)
                    {
                        break;
                    }

                    switch (msg.Type)
                    {
                        case "nodes":
                            UpdateNodes(msg.Payload);
                            break;
                        case "chat":
                            MessageReceived?.Invoke(msg.From ?? "对端", msg.Payload ?? string.Empty);
                            break;
                        case "ping":
                            await stream.WriteMessage(new TunnelMessage("pong", null, null, null), _encrypt, _key, token).ConfigureAwait(false);
                            break;
                        case "kick":
                            SetStatus("已被服务端踢出");
                            return;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // 掉线后自动重连。
            }

            if (reconnect++ >= 3)
            {
                LastError = "重连次数用尽";
                SetStatus("已断开（重连次数用尽）");
                break;
            }

            try
            {
                await Task.Delay(1500, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        IsRunning = false;
    }

    private void RemoveClient(string id)
    {
        lock (_gate)
        {
            _clients.Remove(id);
        }

        BroadcastNodes();
    }

    private void BroadcastNodes()
    {
        IReadOnlyList<TunnelNode> snapshot;
        lock (_gate)
        {
            snapshot = _clients.Values
                .Select(client => new TunnelNode(
                    client.Id,
                    client.VirtualIp,
                    client.Endpoint,
                    Math.Round(client.LatencyMs, 1),
                    client.OnlineSinceUtc))
                .ToArray();
            _nodes.Clear();
            _nodes.AddRange(snapshot);
        }

        NodesChanged?.Invoke(snapshot);

        if (IsServer)
        {
            var payload = JsonSerializer.Serialize(snapshot.Select(node => new
            {
                node.Id, node.VirtualIp, node.Endpoint, node.LatencyMs, node.OnlineSinceUtc,
            }));
            Broadcast(new TunnelMessage("nodes", null, null, payload));
        }
    }

    private void Broadcast(TunnelMessage message)
    {
        ClientConnection[] targets;
        lock (_gate)
        {
            targets = _clients.Values.ToArray();
        }

        foreach (var target in targets)
        {
            try
            {
                _ = target.Stream.WriteMessage(message, _encrypt, _key);
            }
            catch
            {
                // 单个客户端发送失败忽略。
            }
        }
    }

    private void SendToServer(TunnelMessage message)
    {
        try
        {
            _ = _clientTcp?.GetStream().WriteMessage(message, _encrypt, _key);
        }
        catch
        {
            // 发送失败忽略。
        }
    }

    private void UpdateNodes(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return;
        }

        try
        {
            var list = JsonSerializer.Deserialize<List<JsonElement>>(payload);
            if (list is null)
            {
                return;
            }

            var nodes = list.Select(item => new TunnelNode(
                item.GetProperty("Id").GetString() ?? "",
                item.GetProperty("VirtualIp").GetString() ?? "",
                item.GetProperty("Endpoint").GetString() ?? "",
                item.GetProperty("LatencyMs").GetDouble(),
                item.GetProperty("OnlineSinceUtc").GetDateTime())).ToArray();

            lock (_gate)
            {
                _nodes.Clear();
                _nodes.AddRange(nodes);
            }

            NodesChanged?.Invoke(nodes);
        }
        catch
        {
            // JSON 解析失败忽略。
        }
    }

    private void SetStatus(string status)
    {
        LastError = string.Empty;
        StatusChanged?.Invoke(status);
    }

    public void Dispose() => Stop();

    private sealed class ClientConnection
    {
        public ClientConnection(string id, NetworkStream stream, string virtualIp, string endpoint)
        {
            Id = id;
            Stream = stream;
            VirtualIp = virtualIp;
            Endpoint = endpoint;
            OnlineSinceUtc = DateTime.UtcNow;
        }

        public string Id { get; }
        public NetworkStream Stream { get; }
        public string VirtualIp { get; }
        public string Endpoint { get; }
        public DateTime OnlineSinceUtc { get; }
        public double LatencyMs { get; set; }
        public DateTime LastPingUtc { get; set; } = DateTime.MinValue;
    }

}

internal sealed record TunnelMessage(string Type, string? From, string? To, string? Payload);

/// <summary>隧道消息帧读写扩展（长度前缀 + 可选 AES）。</summary>
internal static class TunnelStreamExtensions
{
    public static async Task WriteMessage(this NetworkStream stream, object message, bool encrypt, string key, CancellationToken token = default)
    {
        var json = JsonSerializer.Serialize(message);
        var bytes = Encoding.UTF8.GetBytes(json);

        if (encrypt)
        {
            bytes = Encrypt(bytes, key);
        }

        var length = BitConverter.GetBytes(bytes.Length);
        await stream.WriteAsync(length.AsMemory(), token).ConfigureAwait(false);
        await stream.WriteAsync(bytes.AsMemory(), token).ConfigureAwait(false);
    }

    public static async Task<TunnelMessage?> ReadMessageAsync(this NetworkStream stream, bool encrypt, string key, CancellationToken token)
    {
        var lengthBuffer = new byte[4];
        if (!await ReadExactlyAsync(stream, lengthBuffer, 4, token).ConfigureAwait(false))
        {
            return null;
        }

        var length = BitConverter.ToInt32(lengthBuffer, 0);
        if (length <= 0 || length > 1024 * 1024)
        {
            return null;
        }

        var buffer = new byte[length];
        if (!await ReadExactlyAsync(stream, buffer, length, token).ConfigureAwait(false))
        {
            return null;
        }

        if (encrypt)
        {
            buffer = Decrypt(buffer, key);
        }

        try
        {
            return JsonSerializer.Deserialize<TunnelMessage>(Encoding.UTF8.GetString(buffer));
        }
        catch
        {
            return null;
        }
    }

    private static async Task<bool> ReadExactlyAsync(NetworkStream stream, byte[] buffer, int count, CancellationToken token)
    {
        var offset = 0;
        while (offset < count)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, count - offset), token).ConfigureAwait(false);
            if (read == 0)
            {
                return false;
            }

            offset += read;
        }

        return true;
    }

    private static byte[] Encrypt(byte[] plain, string key)
    {
        using var aes = Aes.Create();
        aes.Key = DeriveKey(key);
        aes.GenerateIV();
        using var enc = aes.CreateEncryptor();
        var cipher = enc.TransformFinalBlock(plain, 0, plain.Length);
        var result = new byte[aes.IV.Length + cipher.Length];
        Buffer.BlockCopy(aes.IV, 0, result, 0, aes.IV.Length);
        Buffer.BlockCopy(cipher, 0, result, aes.IV.Length, cipher.Length);
        return result;
    }

    private static byte[] Decrypt(byte[] data, string key)
    {
        using var aes = Aes.Create();
        aes.Key = DeriveKey(key);
        var iv = new byte[aes.IV.Length];
        Buffer.BlockCopy(data, 0, iv, 0, iv.Length);
        aes.IV = iv;
        using var dec = aes.CreateDecryptor();
        return dec.TransformFinalBlock(data, iv.Length, data.Length - iv.Length);
    }

    private static byte[] DeriveKey(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));
}
