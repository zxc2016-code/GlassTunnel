using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace GlassMonitor.Core.Networking;

public enum DownloadState
{
    Queued,
    Downloading,
    Verifying,
    Completed,
    Failed,
    Paused,
}

/// <summary>一条下载任务。</summary>
public sealed class DownloadTask
{
    public string Id { get; } = Guid.NewGuid().ToString("N")[..8];
    public string Url { get; init; } = string.Empty;
    public string SavePath { get; init; } = string.Empty;
    public string? ExpectedSha256 { get; init; }
    public string? Error { get; set; }
    public DownloadState State { get; set; } = DownloadState.Queued;
    public long TotalBytes { get; set; }
    public long DownloadedBytes { get; set; }
    public double Progress => TotalBytes > 0
        ? Math.Clamp(DownloadedBytes / (double)TotalBytes, 0, 1)
        : 0;
}

/// <summary>
/// 【Phase 4】内置高速下载器：多分片并发 + 断点续传 + 队列 + SHA256 校验 + 限速。
/// 使用 System.Net.Http.HttpClient + Range；文件合并到最终路径后校验哈希。
/// </summary>
public sealed class DownloaderService : IDisposable
{
    private const int PartCount = 4;

    private readonly ConcurrentQueue<DownloadTask> _queue = new();
    private readonly List<DownloadTask> _tasks = new();
    private readonly object _gate = new();
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly SemaphoreSlim _workerSignal = new(0);

    private CancellationTokenSource? _cts;
    private Task? _worker;
    private long _limitBytesPerSecond;
    private bool _limitWhenGameRunning;
    private bool _gameRunning;
    private bool _disposed;

    public event Action<DownloadTask>? Updated;
    public event Action<DownloadTask>? Completed; // 下载完成（用于弹窗提示）

    public IReadOnlyList<DownloadTask> Tasks
    {
        get
        {
            lock (_gate)
            {
                return _tasks.ToArray();
            }
        }
    }

    public void Configure(long limitBytesPerSecond, bool limitWhenGameRunning)
    {
        _limitBytesPerSecond = Math.Max(0, limitBytesPerSecond);
        _limitWhenGameRunning = limitWhenGameRunning;
    }

    public void SetGameRunning(bool running)
    {
        _gameRunning = running;
    }

    public void Start()
    {
        if (_worker is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        _worker = Task.Run(() => WorkerLoopAsync(_cts.Token));
    }

    public DownloadTask Enqueue(string url, string savePath, string? expectedSha256 = null)
    {
        var task = new DownloadTask
        {
            Url = url,
            SavePath = savePath,
            ExpectedSha256 = expectedSha256,
        };
        lock (_gate)
        {
            _tasks.Add(task);
        }

        _queue.Enqueue(task);
        _workerSignal.Release();
        Updated?.Invoke(task);
        return task;
    }

    public void Pause(string id) => SetState(id, DownloadState.Paused);

    public void Resume(string id)
    {
        var task = Find(id);
        if (task is not null && task.State == DownloadState.Paused)
        {
            task.State = DownloadState.Queued;
            _queue.Enqueue(task);
            _workerSignal.Release();
            Updated?.Invoke(task);
        }
    }

    public void Remove(string id)
    {
        var task = Find(id);
        if (task is null)
        {
            return;
        }

        lock (_gate)
        {
            _tasks.Remove(task);
        }

        try
        {
            DeletePartFiles(task);
        }
        catch
        {
            // 清理失败忽略。
        }

        Updated?.Invoke(task);
    }

    private async Task WorkerLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            await _workerSignal.WaitAsync(token).ConfigureAwait(false);
            if (!_queue.TryDequeue(out var task))
            {
                continue;
            }

            if (task.State == DownloadState.Paused)
            {
                continue;
            }

            await DownloadAsync(task, token).ConfigureAwait(false);
        }
    }

    private async Task DownloadAsync(DownloadTask task, CancellationToken token)
    {
        task.State = DownloadState.Downloading;
        task.Error = null;
        Updated?.Invoke(task);

        try
        {
            long total = 0;
            var supportsRanges = false;

            using (var head = new HttpRequestMessage(HttpMethod.Head, task.Url))
            {
                var resp = await _http.SendAsync(head, token).ConfigureAwait(false);
                supportsRanges = resp.Headers.AcceptRanges.Contains("bytes");
                total = resp.Content.Headers.ContentLength ?? 0;
            }

            if (!supportsRanges || total <= 0)
            {
                await DownloadSingleAsync(task, token).ConfigureAwait(false);
            }
            else
            {
                task.TotalBytes = total;
                await DownloadPartsAsync(task, total, token).ConfigureAwait(false);
            }

            if (task.State == DownloadState.Paused)
            {
                return;
            }

            task.State = DownloadState.Verifying;
            Updated?.Invoke(task);
            VerifyHash(task);

            task.State = DownloadState.Completed;
            Updated?.Invoke(task);
            Completed?.Invoke(task);
        }
        catch (OperationCanceledException)
        {
            task.State = DownloadState.Paused;
        }
        catch (Exception ex)
        {
            task.State = DownloadState.Failed;
            task.Error = ex.Message;
            Updated?.Invoke(task);
        }
    }

    private async Task DownloadSingleAsync(DownloadTask task, CancellationToken token)
    {
        var partFile = task.SavePath + ".part0";
        var existing = File.Exists(partFile) ? new FileInfo(partFile).Length : 0;

        using var request = new HttpRequestMessage(HttpMethod.Get, task.Url);
        if (existing > 0)
        {
            request.Headers.Range = new RangeHeaderValue(existing, null);
        }

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        task.TotalBytes = existing + (response.Content.Headers.ContentLength ?? 0);

        await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var output = new FileStream(partFile, FileMode.Append, FileAccess.Write, FileShare.None);
        await CopyWithThrottleAsync(input, output, task, token).ConfigureAwait(false);

        File.Move(partFile, task.SavePath, overwrite: true);
    }

    private async Task DownloadPartsAsync(DownloadTask task, long total, CancellationToken token)
    {
        var partSize = (long)Math.Ceiling(total / (double)PartCount);
        var tasks = new List<Task>();
        for (var i = 0; i < PartCount; i++)
        {
            var start = i * partSize;
            if (start >= total)
            {
                break;
            }

            var end = Math.Min(start + partSize - 1, total - 1);
            tasks.Add(DownloadPartAsync(task, i, start, end, token));
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);

        // 合并分片
        await using var output = new FileStream(task.SavePath, FileMode.Create, FileAccess.Write, FileShare.None);
        for (var i = 0; i < PartCount; i++)
        {
            var partFile = $"{task.SavePath}.part{i}";
            if (!File.Exists(partFile))
            {
                continue;
            }

            await using var input = File.OpenRead(partFile);
            await input.CopyToAsync(output, token).ConfigureAwait(false);
        }

        DeletePartFiles(task);
    }

    private async Task DownloadPartAsync(DownloadTask task, int index, long start, long end, CancellationToken token)
    {
        var partFile = $"{task.SavePath}.part{index}";
        var existing = File.Exists(partFile) ? new FileInfo(partFile).Length : 0;
        var from = start + existing;

        if (from > end)
        {
            return; // 该分片已完成
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, task.Url);
        request.Headers.Range = new RangeHeaderValue(from, end);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var output = new FileStream(partFile, FileMode.Append, FileAccess.Write, FileShare.None);
        await CopyWithThrottleAsync(input, output, task, token).ConfigureAwait(false);
    }

    private async Task CopyWithThrottleAsync(Stream input, Stream output, DownloadTask task, CancellationToken token)
    {
        var buffer = new byte[128 * 1024];
        long throttleBytes = 0;
        var throttleStart = System.Diagnostics.Stopwatch.StartNew();
        var limit = _limitWhenGameRunning && _gameRunning ? Math.Max(64 * 1024, _limitBytesPerSecond) : _limitBytesPerSecond;

        int read;
        while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            task.DownloadedBytes += read;
            Updated?.Invoke(task);

            if (limit > 0)
            {
                throttleBytes += read;
                var expectedMs = throttleBytes * 1000.0 / limit;
                var elapsedMs = throttleStart.ElapsedMilliseconds;
                if (expectedMs > elapsedMs)
                {
                    await Task.Delay((int)(expectedMs - elapsedMs), token).ConfigureAwait(false);
                }
            }
        }
    }

    private void VerifyHash(DownloadTask task)
    {
        if (string.IsNullOrWhiteSpace(task.ExpectedSha256))
        {
            return;
        }

        using var stream = File.OpenRead(task.SavePath);
        var actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        if (!string.Equals(actual, task.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"哈希校验失败：期望 {task.ExpectedSha256}，实际 {actual}");
        }
    }

    private DownloadTask? Find(string id)
    {
        lock (_gate)
        {
            return _tasks.FirstOrDefault(task => task.Id == id);
        }
    }

    private void SetState(string id, DownloadState state)
    {
        var task = Find(id);
        if (task is null)
        {
            return;
        }

        task.State = state;
        Updated?.Invoke(task);
    }

    private void DeletePartFiles(DownloadTask task)
    {
        for (var i = 0; i < PartCount; i++)
        {
            var path = $"{task.SavePath}.part{i}";
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _cts?.Cancel();
        }
        catch
        {
            // 忽略。
        }

        _workerSignal.Dispose();
        _http.Dispose();
        _cts?.Dispose();
    }
}
