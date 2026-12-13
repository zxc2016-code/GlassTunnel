using System.Text;
using GlassMonitor.Core.Metrics;
using GlassMonitor.Core.Providers;

namespace GlassMonitor.Providers.Nvml;

/// <summary>
/// 通过 NVIDIA 官方 NVML 读取显卡遥测：利用率、温度、显存、风扇转速。
/// 优点：不需要管理员权限，读取路径与 nvidia-smi 相同，兼容性和稳定性最好。
/// 限制：只支持 NVIDIA 显卡；笔记本 dGPU 休眠/被 Optimus 关闭时可能暂时不可用。
/// </summary>
public sealed class NvmlProvider : IHardwareProvider
{
    private const double BytesPerMegabyte = 1024.0 * 1024.0;

    private IntPtr _device = IntPtr.Zero;
    private bool _initialized;
    private bool _fanSupported = true;
    private bool _memorySupported = true;
    private string? _deviceName;

    public string Name => "NVML (NVIDIA)";

    public bool IsAvailable { get; private set; }

    public string? LastError { get; private set; }

    /// <summary>方便 UI 显示具体显卡型号。</summary>
    public string? DeviceName => _deviceName;

    public void Initialize()
    {
        try
        {
            var initResult = TryInit();
            if (initResult != NvmlNative.NvmlSuccess)
            {
                LastError = $"nvmlInit 失败 (code {initResult})";
                return;
            }

            _initialized = true;

            var countResult = TryGetCount(out var count);
            if (countResult != NvmlNative.NvmlSuccess || count == 0)
            {
                LastError = countResult == NvmlNative.NvmlSuccess
                    ? "未检测到 NVIDIA 设备"
                    : $"nvmlDeviceGetCount 失败 (code {countResult})";
                return;
            }

            var handleResult = TryGetHandle(0, out var device);
            if (handleResult != NvmlNative.NvmlSuccess)
            {
                LastError = $"nvmlDeviceGetHandleByIndex 失败 (code {handleResult})";
                return;
            }

            _device = device;
            _deviceName = ReadName(device);
            IsAvailable = true;
            LastError = null;
        }
        catch (DllNotFoundException)
        {
            LastError = "未安装 NVIDIA 驱动或找不到 nvml.dll";
        }
        catch (EntryPointNotFoundException)
        {
            LastError = "NVIDIA 驱动版本过旧，缺少 NVML 入口点";
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }

    public IReadOnlyDictionary<MetricKind, double> Poll()
    {
        if (!IsAvailable || _device == IntPtr.Zero)
        {
            return Empty;
        }

        var result = new Dictionary<MetricKind, double>();

        var utilizationResult = NvmlNative.nvmlDeviceGetUtilizationRates(
            _device,
            out var utilization);
        if (utilizationResult == NvmlNative.NvmlSuccess)
        {
            result[MetricKind.GpuUsage] = utilization.Gpu;
        }

        var temperatureResult = NvmlNative.nvmlDeviceGetTemperature(
            _device,
            NvmlNative.NvmlTemperatureGpu,
            out var temperature);
        if (temperatureResult == NvmlNative.NvmlSuccess)
        {
            result[MetricKind.GpuTemperature] = temperature;
        }

        if (_memorySupported)
        {
            var memoryResult = NvmlNative.nvmlDeviceGetMemoryInfo(_device, out var memory);
            if (memoryResult == NvmlNative.NvmlSuccess)
            {
                result[MetricKind.GpuMemoryUsed] = memory.Used / BytesPerMegabyte;
                result[MetricKind.GpuMemoryTotal] = memory.Total / BytesPerMegabyte;
            }
            else if (memoryResult == NvmlNative.NvmlErrorNotSupported)
            {
                _memorySupported = false;
            }
        }

        if (_fanSupported)
        {
            var fanResult = NvmlNative.nvmlDeviceGetFanSpeed(_device, out var fanPercent);
            if (fanResult == NvmlNative.NvmlSuccess)
            {
                result[MetricKind.GpuFanPercent] = fanPercent;
            }
            else if (fanResult == NvmlNative.NvmlErrorNotSupported)
            {
                // 笔记本/被动散热卡常见：NVML 不暴露风扇，后续不再重复查询。
                _fanSupported = false;
            }
        }

        return result;
    }

    public void Dispose()
    {
        if (_initialized)
        {
            try
            {
                NvmlNative.nvmlShutdown();
            }
            catch
            {
                // 驱动卸载过程中可能失败，忽略即可。
            }

            _initialized = false;
        }

        _device = IntPtr.Zero;
        IsAvailable = false;
    }

    private static IReadOnlyDictionary<MetricKind, double> Empty =
        new Dictionary<MetricKind, double>();

    private static int TryInit()
    {
        try
        {
            return NvmlNative.InitV2();
        }
        catch (EntryPointNotFoundException)
        {
            return NvmlNative.InitV1();
        }
    }

    private static int TryGetCount(out uint count)
    {
        try
        {
            return NvmlNative.GetCountV2(out count);
        }
        catch (EntryPointNotFoundException)
        {
            return NvmlNative.GetCountV1(out count);
        }
    }

    private static int TryGetHandle(uint index, out IntPtr device)
    {
        try
        {
            return NvmlNative.GetHandleByIndexV2(index, out device);
        }
        catch (EntryPointNotFoundException)
        {
            return NvmlNative.GetHandleByIndexV1(index, out device);
        }
    }

    private static string? ReadName(IntPtr device)
    {
        var buffer = new byte[96];
        var result = NvmlNative.nvmlDeviceGetName(device, buffer, (uint)buffer.Length);
        if (result != NvmlNative.NvmlSuccess)
        {
            return null;
        }

        var length = Array.IndexOf(buffer, (byte)0);
        if (length < 0)
        {
            length = buffer.Length;
        }

        return Encoding.ASCII.GetString(buffer, 0, length);
    }
}
