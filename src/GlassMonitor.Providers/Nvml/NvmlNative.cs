using System.Runtime.InteropServices;

namespace GlassMonitor.Providers.Nvml;

/// <summary>
/// NVIDIA NVML 公开 C API 的最小 P/Invoke 封装。
/// 只使用文档中公开的只读查询函数，不涉及超频、电压、功耗限制。
/// nvml.dll 随 NVIDIA 驱动安装（通常位于 System32）。
/// </summary>
internal static class NvmlNative
{
    public const int NvmlSuccess = 0;
    public const int NvmlErrorNotSupported = 3;
    public const int NvmlErrorNoPermission = 4;
    public const int NvmlErrorNotFound = 6;
    public const int NvmlErrorInsufficientSize = 7;
    public const int NvmlErrorDriverNotLoaded = 9;

    public const uint NvmlTemperatureGpu = 0;

    [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2", CallingConvention = CallingConvention.Cdecl)]
    public static extern int InitV2();

    [DllImport("nvml.dll", EntryPoint = "nvmlInit", CallingConvention = CallingConvention.Cdecl)]
    public static extern int InitV1();

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    public static extern int nvmlShutdown();

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetCount_v2", CallingConvention = CallingConvention.Cdecl)]
    public static extern int GetCountV2(out uint deviceCount);

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetCount", CallingConvention = CallingConvention.Cdecl)]
    public static extern int GetCountV1(out uint deviceCount);

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2", CallingConvention = CallingConvention.Cdecl)]
    public static extern int GetHandleByIndexV2(uint index, out IntPtr device);

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex", CallingConvention = CallingConvention.Cdecl)]
    public static extern int GetHandleByIndexV1(uint index, out IntPtr device);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    public static extern int nvmlDeviceGetName(IntPtr device, [Out] byte[] name, uint length);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    public static extern int nvmlDeviceGetTemperature(
        IntPtr device,
        uint sensorType,
        out uint temperatureCelsius);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    public static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint percent);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    public static extern int nvmlDeviceGetUtilizationRates(
        IntPtr device,
        out NvmlUtilization utilization);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    public static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);

    [StructLayout(LayoutKind.Sequential)]
    public struct NvmlUtilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NvmlMemory
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }
}
