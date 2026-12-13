using System.Text;
using GlassTunnel.Core.Configuration;
using GlassTunnel.Core.Metrics;
using GlassTunnel.Core.Networking;
using GlassTunnel.Probe;
using GlassTunnel.Core.Monitoring;
using GlassTunnel.Core.Providers;
using GlassTunnel.Providers.LibreHardwareMonitor;
using GlassTunnel.Providers.Nvml;

Console.OutputEncoding = Encoding.UTF8;

var outputIndex = Array.FindIndex(args, arg => arg.Equals("--out", StringComparison.OrdinalIgnoreCase));
if (outputIndex >= 0 && outputIndex + 1 < args.Length)
{
    var writer = new StreamWriter(args[outputIndex + 1], append: false, Encoding.UTF8)
    {
        AutoFlush = true,
    };
    Console.SetOut(writer);
}

if (args.Contains("--dump", StringComparer.OrdinalIgnoreCase))
{
    LhmDiagnostics.Dump();
    return 0;
}

if (args.Contains("--selftest", StringComparer.OrdinalIgnoreCase))
{
    return SelfTest.Run();
}

if (args.Contains("--etw", StringComparer.OrdinalIgnoreCase))
{
    return EtwProbe.Run();
}

if (args.Contains("--phase2test", StringComparer.OrdinalIgnoreCase))
{
    return Phase2Tests.Run();
}

if (args.Contains("--ci", StringComparer.OrdinalIgnoreCase))
{
    return CiTests.Run();
}

if (args.Contains("--network", StringComparer.OrdinalIgnoreCase))
{
    using var network = new NetworkMonitor();
    network.UpdateSettings(new NetworkSettings
    {
        Enabled = true,
        PingEnabled = true,
        TrafficEnabled = true,
        PingTarget = "223.5.5.5",
        PingIntervalSeconds = 1,
        PingTimeoutMs = 600,
    });
    network.Start();
    for (var i = 0; i < 5; i++)
    {
        Thread.Sleep(1000);
        var s = network.Current;
        Console.WriteLine(
            $"latency={s.LatencyAverageMs?.ToString("F0") ?? "--"} ms " +
            $"loss={s.PacketLossPercent:F1}% down={s.DownloadBytesPerSecond:F0} B/s " +
            $"up={s.UploadBytesPerSecond:F0} B/s nic=[{s.InterfaceName}] err={s.LastError}");
    }

    return 0;
}

if (args.Contains("--tunneltest", StringComparer.OrdinalIgnoreCase))
{
    var server = new TunnelService();
    var client = new TunnelService();
    var serverNodes = 0;
    var received = 0;
    server.NodesChanged += nodes => serverNodes = nodes.Count;
    server.MessageReceived += (_, _) => received++;

    try
    {
        server.StartServer(25666, "testkey", encrypt: false);
        client.Connect("127.0.0.1", 25666, "testkey", encrypt: false);
        Thread.Sleep(2000);

        var joined = serverNodes >= 1;
        var gotIp = client.LocalVirtualIp.StartsWith("10.8.", StringComparison.Ordinal);
        client.SendMessage("hello-tunnel");
        Thread.Sleep(800);

        Console.WriteLine($"tunnel join={joined} clientIp={client.LocalVirtualIp} relayed={received >= 1}");
        Console.WriteLine(joined && gotIp && received >= 1
            ? "=== 隧道自检 PASS ==="
            : "=== 隧道自检 FAIL ===");
        return joined && gotIp && received >= 1 ? 0 : 1;
    }
    finally
    {
        client.Dispose();
        server.Dispose();
    }
}

Console.WriteLine("=== Glass Monitor · 硬件读取探针 (Demo 1) ===");
Console.WriteLine($"时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
Console.WriteLine();

// 顺序即优先级：NVML 提供 NVIDIA GPU，LHM 补 CPU/温度/风扇，Win32 兜底内存与 CPU 占用。
var hub = new SensorHub(new IHardwareProvider[]
{
    new NvmlProvider(),
    new LhmProvider(),
    new SystemMemoryProvider(),
    new CpuUsageProvider(),
});

Console.WriteLine("正在初始化传感器（LHM 首次加载驱动可能需要 1-3 秒）...");
var sw = System.Diagnostics.Stopwatch.StartNew();
hub.Initialize();
sw.Stop();
Console.WriteLine($"初始化完成，用时 {sw.ElapsedMilliseconds} ms");
Console.WriteLine();

foreach (var state in hub.Providers)
{
    var mark = state.IsAvailable ? "OK  " : "FAIL";
    Console.WriteLine($"  [{mark}] {state.Name}" +
                      (string.IsNullOrWhiteSpace(state.Error) ? string.Empty : $" — {state.Error}"));
}

Console.WriteLine();
Console.WriteLine("开始采样，共 8 帧，间隔 1 秒。");
Console.WriteLine(new string('-', 78));

for (var frameIndex = 0; frameIndex < 8; frameIndex++)
{
    var frame = hub.Poll();
    Console.WriteLine($"帧 #{frameIndex + 1}  {frame.Snapshot.TimestampUtc.ToLocalTime():HH:mm:ss.fff}");

    foreach (var definition in MetricCatalog.All)
    {
        if (definition.Category == MetricCategory.FrameRate)
        {
            continue;
        }

        if (frame.Snapshot.Values.TryGetValue(definition.Kind, out var sample))
        {
            Console.WriteLine($"  {definition.DisplayName,-10} {sample.Value,10:F1} {definition.Unit,-4}  ← {sample.Source}");
        }
        else
        {
            Console.WriteLine($"  {definition.DisplayName,-10} {"--",10} {definition.Unit,-4}  (不可用)");
        }
    }

    Console.WriteLine();
    Thread.Sleep(1000);
}

Console.WriteLine("探针结束，释放传感器驱动...");
hub.Dispose();
Console.WriteLine("OK");
return 0;
