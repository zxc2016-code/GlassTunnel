namespace GlassMonitor.Core.Metrics;

/// <summary>
/// 定长环形缓冲区，保存最近 N 个采样点。只在采样线程内读写，因此不加锁。
/// 缺失值使用 double.NaN 占位，曲线控件遇到 NaN 会断开线段。
/// </summary>
public sealed class HistoryBuffer
{
    private readonly double[] _buffer;
    private int _next;
    private int _count;

    public HistoryBuffer(int capacity = 180)
    {
        if (capacity < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        _buffer = new double[capacity];
    }

    public int Capacity => _buffer.Length;

    public int Count => _count;

    public void Add(double value)
    {
        _buffer[_next] = value;
        _next = (_next + 1) % _buffer.Length;
        if (_count < _buffer.Length)
        {
            _count++;
        }
    }

    /// <summary>按时间顺序返回当前所有点（最旧 → 最新）。</summary>
    public double[] ToArray()
    {
        var result = new double[_count];
        var start = _count == _buffer.Length ? _next : 0;
        for (var i = 0; i < _count; i++)
        {
            result[i] = _buffer[(start + i) % _buffer.Length];
        }

        return result;
    }

    public double? LastValid()
    {
        for (var i = 1; i <= _count; i++)
        {
            var value = _buffer[(_next - i + _buffer.Length) % _buffer.Length];
            if (!double.IsNaN(value))
            {
                return value;
            }
        }

        return null;
    }
}
