using System.Collections.Concurrent;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace GlassMonitor.Probe;

/// <summary>
/// ETW 诊断：订阅 Microsoft-Windows-DxgKrnl 5 秒，打印事件 ID / 名称 / PID。
/// 用于确认 Present 事件 ID，以及当前机器是否允许实时 ETW 会话。
/// </summary>
internal static class EtwProbe
{
    public static int Run()
    {
        Console.WriteLine("=== ETW DxgKrnl 诊断（5 秒）===");

        var providerGuid = TraceEventProviders.GetProviderGuidByName("Microsoft-Windows-DxgKrnl");
        if (providerGuid == Guid.Empty)
        {
            Console.WriteLine("找不到 Microsoft-Windows-DxgKrnl 提供程序 GUID。");
            return 1;
        }

        Console.WriteLine($"Provider GUID: {providerGuid}");

        try
        {
            using var session = new TraceEventSession("GlassMonitor-EtwProbe")
            {
                StopOnDispose = true,
            };

            session.EnableProvider(
                providerGuid,
                TraceEventLevel.Verbose,
                ulong.MaxValue);

            var counts = new ConcurrentDictionary<int, int>();
            var names = new ConcurrentDictionary<int, string>();
            var pids = new ConcurrentDictionary<int, int>();
            var printed = 0;

            session.Source.Dynamic.All += data =>
            {
                counts.AddOrUpdate((int)data.ID, 1, (_, value) => value + 1);
                names.TryAdd((int)data.ID, data.EventName ?? "?");
                pids.AddOrUpdate(data.ProcessID, 1, (_, value) => value + 1);

                if (Interlocked.Increment(ref printed) <= 30)
                {
                    Console.WriteLine(
                        $"  ID={(int)data.ID,-5} name={data.EventName,-40} pid={data.ProcessID,-6} time={data.TimeStamp:HH:mm:ss.fff}");
                }
            };

            var stopper = new Thread(() =>
            {
                Thread.Sleep(5000);
                try
                {
                    session.Stop();
                }
                catch
                {
                    // ignore
                }
            })
            {
                IsBackground = true,
            };
            stopper.Start();

            session.Source.Process();

            Console.WriteLine();
            Console.WriteLine("事件统计（按 ID）：");
            foreach (var (id, count) in counts.OrderByDescending(item => item.Value).Take(20))
            {
                names.TryGetValue(id, out var name);
                Console.WriteLine($"  ID={id,-5} count={count,-8} name={name}");
            }

            Console.WriteLine();
            Console.WriteLine("进程统计（按 PID）：");
            foreach (var (pid, count) in pids.OrderByDescending(item => item.Value).Take(10))
            {
                Console.WriteLine($"  pid={pid,-6} count={count}");
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ETW 启动失败: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }
}
