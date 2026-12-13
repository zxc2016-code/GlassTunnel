namespace GlassMonitor.Core.Diagnostics;

public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error,
}

/// <summary>一条日志记录。</summary>
public sealed record LogEntry(
    DateTime TimestampUtc,
    LogLevel Level,
    string Category,
    string Message);

/// <summary>
/// 【新增】进程内日志中枢：内存环形缓冲 + 订阅事件 + 导出文件。
///
/// 各采集模块（网络、HUD、进程、告警等）只向这里写日志，UI 的“调试日志”
/// 面板订阅事件实时显示，避免每个模块各自维护一份列表。
/// 只保留最近 MaxEntries 条，防止长时间运行内存持续上涨。
/// </summary>
public sealed class LogService
{
    private readonly object _gate = new();
    private readonly List<LogEntry> _entries = new();

    public const int DefaultMaxEntries = 2000;

    public LogService(int maxEntries = DefaultMaxEntries)
    {
        MaxEntries = Math.Max(100, maxEntries);
    }

    public int MaxEntries { get; }

    /// <summary>每次新增一条日志时触发（可能在后台线程触发，订阅方需自行切 UI 线程）。</summary>
    public event Action<LogEntry>? EntryAdded;

    public void Debug(string category, string message) => Write(LogLevel.Debug, category, message);

    public void Info(string category, string message) => Write(LogLevel.Info, category, message);

    public void Warning(string category, string message) => Write(LogLevel.Warning, category, message);

    public void Error(string category, string message) => Write(LogLevel.Error, category, message);

    public void Write(LogLevel level, string category, string message)
    {
        var entry = new LogEntry(
            DateTime.UtcNow,
            level,
            string.IsNullOrWhiteSpace(category) ? "General" : category,
            message ?? string.Empty);

        lock (_gate)
        {
            _entries.Add(entry);
            while (_entries.Count > MaxEntries)
            {
                _entries.RemoveAt(0);
            }
        }

        try
        {
            EntryAdded?.Invoke(entry);
        }
        catch
        {
            // 订阅方异常不能影响日志写入。
        }
    }

    /// <summary>返回当前日志快照（最近的在最后）。</summary>
    public IReadOnlyList<LogEntry> Entries()
    {
        lock (_gate)
        {
            return _entries.ToArray();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
        }
    }

    /// <summary>导出为 UTF-8 文本文件；返回写入的文件路径。</summary>
    public string Export(string path)
    {
        var snapshot = Entries();
        using var writer = new StreamWriter(path, append: false, System.Text.Encoding.UTF8);
        writer.WriteLine($"# Glass Monitor 日志导出 {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        writer.WriteLine($"# 条数：{snapshot.Count}");
        foreach (var entry in snapshot)
        {
            writer.WriteLine(
                $"{entry.TimestampUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff} " +
                $"[{entry.Level.ToString().ToUpperInvariant()}] " +
                $"[{entry.Category}] {entry.Message}");
        }

        return path;
    }
}
