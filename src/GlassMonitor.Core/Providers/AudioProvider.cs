using System.Runtime.InteropServices;
using GlassMonitor.Core.Metrics;

namespace GlassMonitor.Core.Providers;

/// <summary>
/// 【新增】系统主音量 / 静音状态（只读，CoreAudio 官方 COM 接口）。
///
/// 只调用 GetMasterVolumeLevelScalar / GetMute，不 Set、不改任何音频状态。
/// 无音频设备或 COM 不可用时 IsAvailable=false，HUD 显示 --，不崩溃。
/// </summary>
public sealed class AudioProvider : IHardwareProvider
{
    private static readonly Guid IidIAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");

    private IAudioEndpointVolume? _volume;

    public string Name => "Windows CoreAudio";

    public bool IsAvailable { get; private set; }

    public string? LastError { get; private set; }

    public void Initialize()
    {
        try
        {
#pragma warning disable CA1416
            var enumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
#pragma warning restore CA1416
            if (enumeratorType is null ||
                Activator.CreateInstance(enumeratorType) is not IMMDeviceEnumerator enumerator)
            {
                IsAvailable = false;
                LastError = "无法创建音频端点枚举器";
                return;
            }

            if (enumerator.GetDefaultAudioEndpoint(0 /*eRender*/, 1 /*eMultimedia*/, out var device) != 0)
            {
                IsAvailable = false;
                LastError = "未找到默认音频输出设备";
                return;
            }

            var iidVolume = IidIAudioEndpointVolume;
            device.Activate(ref iidVolume, 1 /*CLSCTX_INPROC_SERVER*/, IntPtr.Zero, out var iface);
            _volume = (IAudioEndpointVolume)iface;
            IsAvailable = true;
            LastError = null;
        }
        catch (Exception ex)
        {
            _volume = null;
            IsAvailable = false;
            LastError = $"音频初始化失败：{ex.Message}";
        }
    }

    public IReadOnlyDictionary<MetricKind, double> Poll()
    {
        if (!IsAvailable || _volume is null)
        {
            return Empty;
        }

        try
        {
            var result = new Dictionary<MetricKind, double>();
            if (_volume.GetMasterVolumeLevelScalar(out var scalar) == 0)
            {
                result[MetricKind.AudioVolume] = Math.Clamp(scalar * 100.0, 0, 100);
            }

            if (_volume.GetMute(out var mute) == 0)
            {
                result[MetricKind.AudioMuted] = mute ? 1 : 0;
            }

            return result;
        }
        catch (Exception ex)
        {
            LastError = $"音频读取失败：{ex.Message}";
            return Empty;
        }
    }

    public void Dispose()
    {
    }

    private static readonly IReadOnlyDictionary<MetricKind, double> Empty =
        new Dictionary<MetricKind, double>();

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, uint stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        int RegisterEndpointNotificationCallback(IntPtr client);
        int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        int OpenPropertyStore(uint access, out IntPtr properties);
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        int GetState(out uint state);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr client);
        int UnregisterControlChangeNotify(IntPtr client);
        int GetChannelCount(out uint count);
        int SetMasterVolumeLevel(float level, ref Guid eventContext);
        int SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
        int GetMasterVolumeLevel(out float level);
        int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint channel, float level, ref Guid eventContext);
        int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid eventContext);
        int GetChannelVolumeLevel(uint channel, out float level);
        int GetChannelVolumeLevelScalar(uint channel, out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        int GetVolumeStepInfo(out uint step, out uint stepCount);
        int VolumeStepUp(ref Guid eventContext);
        int VolumeStepDown(ref Guid eventContext);
        int QueryHardwareSupport(out uint support);
        int GetVolumeRange(out float minDb, out float maxDb, out float incrementDb);
    }
}
