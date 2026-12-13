using GlassMonitor.Core.Metrics;
using GlassMonitor.Core.Providers;
using LibreHardwareMonitor.Hardware;

namespace GlassMonitor.Providers.LibreHardwareMonitor;

/// <summary>
/// LibreHardwareMonitor 数据源：负责 CPU 温度、CPU 风扇、主板风扇，
/// 以及 NVML 不可用时的 GPU 兜底数据。
///
/// 说明：
/// - LHM 是 MPL-2.0 开源库，通过官方 NuGet 包引用；
/// - CPU 温度依赖 LHM 自带的内核驱动，需要管理员权限；
/// - 驱动加载失败不会导致程序崩溃，UI 会显示 “--”，CPU 占用/内存/NVML 仍可用。
/// </summary>
public sealed class LhmProvider : IHardwareProvider
{
    private Computer? _computer;
    private ISensor? _cpuLoadSensor;
    private ISensor? _cpuTemperatureSensor;
    private ISensor? _cpuFanSensor;
    private ISensor? _systemFanSensor;
    private ISensor? _gpuLoadSensor;
    private ISensor? _gpuTemperatureSensor;
    private ISensor? _gpuMemoryUsedSensor;
    private ISensor? _gpuMemoryTotalSensor;
    private ISensor? _gpuFanSensor;

    public string Name => "LibreHardwareMonitor";

    public bool IsAvailable { get; private set; }

    public string? LastError { get; private set; }

    /// <summary>主板/CPU 风扇的展示名，例如 “Fan #2”。</summary>
    public string? FanLabel { get; private set; }

    public void Initialize()
    {
        try
        {
            var computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMotherboardEnabled = true,
                IsMemoryEnabled = false,
                IsStorageEnabled = false,
                IsNetworkEnabled = false,
                IsControllerEnabled = false,
                IsPsuEnabled = false,
                IsBatteryEnabled = false,
            };

            computer.Open();
            _computer = computer;
            UpdateAll();

            if (computer.Hardware.Count == 0)
            {
                LastError = "LibreHardwareMonitor 未枚举到硬件";
                return;
            }

            CacheSensors();
            IsAvailable = true;
            LastError = null;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            IsAvailable = false;
            try
            {
                _computer?.Close();
            }
            catch
            {
                // 忽略驱动清理阶段的异常。
            }

            _computer = null;
        }
    }

    public IReadOnlyDictionary<MetricKind, double> Poll()
    {
        if (!IsAvailable || _computer is null)
        {
            return Empty;
        }

        try
        {
            UpdateAll();

            // 初始化时可能驱动还没就绪，后续采样时再尝试一次。
            if (_cpuTemperatureSensor is null || _cpuFanSensor is null)
            {
                CacheSensors();
            }

            var result = new Dictionary<MetricKind, double>(8);
            Add(result, _cpuLoadSensor, MetricKind.CpuUsage);
            Add(result, _cpuTemperatureSensor, MetricKind.CpuTemperature);
            Add(result, _cpuFanSensor, MetricKind.CpuFanRpm);
            Add(result, _systemFanSensor, MetricKind.SystemFanRpm);
            Add(result, _gpuLoadSensor, MetricKind.GpuUsage);
            Add(result, _gpuTemperatureSensor, MetricKind.GpuTemperature);
            Add(result, _gpuMemoryUsedSensor, MetricKind.GpuMemoryUsed);
            Add(result, _gpuMemoryTotalSensor, MetricKind.GpuMemoryTotal);

            if (_gpuFanSensor?.Value is float fan && fan is >= 0 and <= 100)
            {
                result[MetricKind.GpuFanPercent] = fan;
            }

            return result;
        }
        catch (Exception ex)
        {
            // 单次采样失败（例如设备休眠、驱动重启）不永久禁用数据源，下一帧继续尝试。
            LastError = ex.Message;
            return Empty;
        }
    }

    public void Dispose()
    {
        try
        {
            _computer?.Close();
        }
        catch
        {
            // 退出阶段忽略驱动卸载异常。
        }

        _computer = null;
        IsAvailable = false;
    }

    private static readonly IReadOnlyDictionary<MetricKind, double> Empty =
        new Dictionary<MetricKind, double>();

    private static void Add(
        IDictionary<MetricKind, double> target,
        ISensor? sensor,
        MetricKind kind)
    {
        if (sensor?.Value is float value && !float.IsNaN(value) && !float.IsInfinity(value))
        {
            target[kind] = value;
        }
    }

    private void UpdateAll()
    {
        if (_computer is null)
        {
            return;
        }

        foreach (var hardware in _computer.Hardware)
        {
            UpdateRecursive(hardware);
        }
    }

    private static void UpdateRecursive(IHardware hardware)
    {
        try
        {
            hardware.Update();
            foreach (var subHardware in hardware.SubHardware)
            {
                UpdateRecursive(subHardware);
            }
        }
        catch
        {
            // 某个子设备失败不应影响其它传感器。
        }
    }

    private void CacheSensors()
    {
        if (_computer is null)
        {
            return;
        }

        var cpu = _computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
        if (cpu is not null)
        {
            _cpuLoadSensor ??= FindSensor(cpu, SensorType.Load, "CPU Total", "Total");
            _cpuTemperatureSensor ??= FindCpuTemperature(cpu);
        }

        if (_cpuFanSensor is null || _systemFanSensor is null)
        {
            FindFans();
        }

        var gpu = _computer.Hardware.FirstOrDefault(h =>
            h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel);
        if (gpu is not null)
        {
            _gpuLoadSensor ??= FindSensor(gpu, SensorType.Load, "GPU Core", "GPU");
            _gpuTemperatureSensor ??= FindSensor(gpu, SensorType.Temperature, "GPU Core", "GPU");
            _gpuMemoryUsedSensor ??= FindSensor(gpu, SensorType.SmallData, "GPU Memory Used");
            _gpuMemoryTotalSensor ??= FindSensor(gpu, SensorType.SmallData, "GPU Memory Total");

            // Control 传感器通常是百分比（NVAPI 的 Fan 传感器可能固定为 0），优先使用；
            // 若只有 Fan 传感器，则要求数值在 0-100 之间才按百分比处理。
            _gpuFanSensor ??= FindSensor(gpu, SensorType.Control, "GPU Fan")
                              ?? FindSensor(gpu, SensorType.Fan, "GPU Fan");
        }
    }

    private void FindFans()
    {
        foreach (var hardware in EnumerateHardware())
        {
            // GPU 风扇由 NVML / 显卡自身传感器提供，不能混进“系统风扇”。
            if (hardware.HardwareType is HardwareType.GpuNvidia
                or HardwareType.GpuAmd
                or HardwareType.GpuIntel)
            {
                continue;
            }

            foreach (var sensor in hardware.Sensors)
            {
                if (sensor.SensorType != SensorType.Fan ||
                    sensor.Value is not float value ||
                    value < 0 ||
                    value > 8000)
                {
                    continue;
                }

                if (sensor.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase))
                {
                    _cpuFanSensor ??= sensor;
                }
                else
                {
                    _systemFanSensor ??= sensor;
                    FanLabel ??= sensor.Name;
                }
            }

            if (_cpuFanSensor is not null && _systemFanSensor is not null)
            {
                return;
            }
        }
    }

    private IEnumerable<IHardware> EnumerateHardware()
    {
        if (_computer is null)
        {
            yield break;
        }

        foreach (var hardware in _computer.Hardware)
        {
            yield return hardware;
            foreach (var subHardware in hardware.SubHardware)
            {
                yield return subHardware;
            }
        }
    }

    private static ISensor? FindCpuTemperature(IHardware cpu)
    {
        ISensor? best = null;
        var bestScore = 0;

        foreach (var sensor in cpu.Sensors)
        {
            if (sensor.SensorType != SensorType.Temperature ||
                sensor.Value is not float value ||
                value <= 0.1f ||
                value >= 120f)
            {
                continue;
            }

            var name = sensor.Name;
            var score = name switch
            {
                _ when name.Contains("Package", StringComparison.OrdinalIgnoreCase) => 100,
                _ when name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) => 95,
                _ when name.Contains("Tdie", StringComparison.OrdinalIgnoreCase) => 90,
                _ when name.Contains("Core Max", StringComparison.OrdinalIgnoreCase) => 80,
                _ when name.Contains("CPU", StringComparison.OrdinalIgnoreCase) => 60,
                _ when name.Contains("Core", StringComparison.OrdinalIgnoreCase) => 40,
                _ => 10,
            };

            if (score > bestScore)
            {
                best = sensor;
                bestScore = score;
            }
        }

        return best;
    }

    private static ISensor? FindSensor(
        IHardware hardware,
        SensorType type,
        params string[] preferredNames)
    {
        foreach (var preferred in preferredNames)
        {
            var match = hardware.Sensors.FirstOrDefault(sensor =>
                sensor.SensorType == type &&
                sensor.Name.Contains(preferred, StringComparison.OrdinalIgnoreCase) &&
                sensor.Value is float);
            if (match is not null)
            {
                return match;
            }
        }

        return hardware.Sensors.FirstOrDefault(sensor =>
            sensor.SensorType == type && sensor.Value is float);
    }
}
