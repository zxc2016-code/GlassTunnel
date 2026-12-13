using System.IO;
using System.Windows.Threading;
using GlassMonitor.App.ViewModels;
using GlassMonitor.App.Windows;
using GlassMonitor.Core.Configuration;
using GlassMonitor.Core.Diagnostics;

namespace GlassMonitor.App.Services;

/// <summary>
/// Phase 2 新增：统一管理游戏内覆盖层与桌面预览窗口。
///
/// 默认安全策略：
/// - Overlay.Enabled 默认 false；
/// - Settings 里开启时弹出风险说明；
/// - 提供“桌面预览”作为反作弊风险最低的替代方案；
/// - 独占全屏无法覆盖，文档明确说明。
///
/// 【新增】Phase 3：加入“一键强制刷新 HUD”和“异常自动重试”。
/// 覆盖层丢失 / 未渲染 / 不可见时按 AutoRetryIntervalSeconds 重建；
/// 只写日志 + 状态提示，不弹窗刷屏。
/// </summary>
public sealed class HudManager : IDisposable
{
    private readonly MainViewModel _viewModel;
    private readonly LogService _log;
    private HudOverlayWindow? _overlay;
    private HudPreviewWindow? _preview;
    private bool _disposed;

    private readonly DispatcherTimer _retryTimer;
    private DateTime _nextRetryUtc = DateTime.UtcNow;
    private bool _brokenReported;
    private string _status = "未初始化";

    public HudManager(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        _log = viewModel.Services.Log;
        _viewModel.TelemetryUpdated += OnTelemetryUpdated;
        _viewModel.KeyStateUpdated += OnKeyStateUpdated;
        _viewModel.Services.SettingsApplied += OnSettingsApplied;
        _viewModel.Services.GameChanged += OnGameChanged;

        _retryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _retryTimer.Tick += (_, _) => OnRetryTick();
        _retryTimer.Start();
    }

    public bool IsPreviewOpen => _preview is { IsVisible: true };

    /// <summary>【新增】HUD 当前状态文本，供主界面状态栏/日志显示。</summary>
    public string StatusText => _status;

    /// <summary>【新增】状态变化时触发（UI 线程）。</summary>
    public event Action<string>? StatusChanged;

    public void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            var preset = _viewModel.ActivePreset;
            var settings = _viewModel.Settings;

            // 【新增】静默模式：隐藏全部 HUD，但后台采集照常。
            if (settings.SilentMode)
            {
                _overlay?.SetVisible(false);
                _preview?.Close();
                SetStatus("静默模式（后台采集中）");
                return;
            }

            if (settings.Overlay.Enabled && IsOverlayAllowed())
            {
                _overlay ??= new HudOverlayWindow(_viewModel);
                _overlay.ApplyPreset(preset, settings.Overlay.MonitorIndex);
                _overlay.SetVisible(true);
            }
            else
            {
                _overlay?.SetVisible(false);
            }

            if (_preview is { IsVisible: true })
            {
                _preview.ApplyPreset(preset);
            }

            SetStatus(Diagnose());
        }
        catch (Exception ex)
        {
            _log.Error("HUD", $"刷新覆盖层失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 【新增】一键强制刷新：销毁并重建覆盖层，强制重新渲染所有 HUD 项目，
    /// 然后把当前状态写入日志。
    /// </summary>
    public void ForceRefresh()
    {
        if (_disposed)
        {
            return;
        }

        _log.Info("HUD", "用户触发强制刷新：重新初始化覆盖层");

        try
        {
            _overlay?.Close();
        }
        catch
        {
            // 关闭旧窗口失败不影响重建。
        }

        _overlay = null;
        _brokenReported = false;
        _nextRetryUtc = DateTime.UtcNow;

        Refresh();

        var status = Diagnose();
        SetStatus(status);
        _log.Info("HUD", $"强制刷新完成，当前状态：{status}");
    }

    /// <summary>【新增】返回可读的 HUD 诊断文本。</summary>
    public string Diagnose()
    {
        if (_disposed)
        {
            return "已释放";
        }

        var settings = _viewModel.Settings;
        if (settings.SilentMode)
        {
            return "静默模式（后台采集中）";
        }

        if (!settings.Overlay.Enabled)
        {
            return "覆盖层未启用（桌面预览可用）";
        }

        if (!IsOverlayAllowed())
        {
            return "等待游戏进程/前台（已就绪）";
        }

        if (_overlay is null)
        {
            return "覆盖层未创建";
        }

        if (!_overlay.IsVisible)
        {
            return "覆盖层不可见";
        }

        return "覆盖层可见（置顶）";
    }

    public void SetOverlayEnabled(bool enabled)
    {
        _viewModel.Settings.Overlay.Enabled = enabled;
        _viewModel.Services.Settings.Save();
        _log.Info("HUD", enabled ? "开启 HUD 覆盖层" : "关闭 HUD 覆盖层");
        Refresh();
    }

    public void ShowPreview()
    {
        try
        {
            if (_preview is null)
            {
                _preview = new HudPreviewWindow(_viewModel);
                _preview.Closed += (_, _) => _preview = null;
            }

            _preview.ApplyPreset(_viewModel.ActivePreset);
            _preview.Show();
            _preview.Activate();
            _preview.UpdateValues();
            _log.Info("HUD", "桌面预览已打开（安全替代模式）");
        }
        catch (Exception ex)
        {
            _log.Warning("HUD", $"预览窗口创建失败：{ex.Message}");
        }
    }

    public void ClosePreview() => _preview?.Close();

    /// <summary>【新增】打开桌面预览并进入“布局编辑模式”（Free 布局下可逐项拖动）。</summary>
    public void ShowPreviewInEditMode()
    {
        ShowPreview();
        _preview?.SetEditMode(true);
    }

    /// <summary>把当前 HUD 渲染为带时间戳的 PNG；返回 null 表示当前没有可见 HUD。</summary>
    public string? CaptureSnapshot()
    {
        try
        {
            string directory;
            try
            {
                directory = _viewModel.Settings.ScreenshotDirectory;
                Directory.CreateDirectory(directory);
            }
            catch
            {
                // 与配置相同的可写目录回退，避免 %TEMP% 被 ACL 拒绝时截图也失败。
                directory = AppPaths.ResolveDataDirectory();
                Directory.CreateDirectory(directory);
            }

            var path = Path.Combine(directory, $"HUD-{DateTime.Now:yyyyMMdd-HHmmss}.png");

            if (_overlay is { IsVisible: true })
            {
                _overlay.CaptureToFile(path);
                _log.Info("HUD", $"已保存 HUD 快照：{path}");
                return path;
            }

            if (_preview is { IsVisible: true })
            {
                _preview.CaptureToFile(path);
                _log.Info("HUD", $"已保存 HUD 快照：{path}");
                return path;
            }
        }
        catch (Exception ex)
        {
            _log.Warning("HUD", $"截图失败：{ex.Message}");
        }

        return null;
    }

    private bool IsOverlayAllowed()
    {
        var settings = _viewModel.Settings;
        if (!settings.Overlay.Enabled)
        {
            return false;
        }

        var game = _viewModel.CurrentGame;
        var preset = _viewModel.ActivePreset;

        // 预设自身也可以要求“仅前台显示”。
        if (preset.RequireForeground && game is not null && !game.IsForeground)
        {
            return false;
        }

        if (!settings.Overlay.HideWhenGameInactive)
        {
            return true;
        }

        return game?.IsForeground == true;
    }

    /// <summary>【新增】每秒检查覆盖层健康；异常时按配置间隔自动重建。</summary>
    private void OnRetryTick()
    {
        if (_disposed)
        {
            return;
        }

        var settings = _viewModel.Settings;
        if (!settings.Overlay.Enabled || !settings.Overlay.AutoRetryEnabled)
        {
            _brokenReported = false;
            _nextRetryUtc = DateTime.UtcNow;
            return;
        }

        var shouldShow = IsOverlayAllowed();
        var healthy = _overlay is { IsVisible: true };

        if (shouldShow && !healthy)
        {
            if (DateTime.UtcNow >= _nextRetryUtc)
            {
                if (!_brokenReported)
                {
                    _log.Warning("HUD", "检测到覆盖层异常（丢失/不可见），开始自动重试");
                    _brokenReported = true;
                }

                ForceRefresh();
                _nextRetryUtc = DateTime.UtcNow +
                                TimeSpan.FromSeconds(Math.Max(1, settings.Overlay.AutoRetryIntervalSeconds));
            }
        }
        else
        {
            if (_brokenReported)
            {
                _log.Info("HUD", "覆盖层已恢复正常");
            }

            _brokenReported = false;
            _nextRetryUtc = DateTime.UtcNow;
        }
    }

    private void SetStatus(string status)
    {
        if (_status == status)
        {
            return;
        }

        _status = status;
        try
        {
            StatusChanged?.Invoke(status);
        }
        catch
        {
            // 状态订阅方异常不影响 HUD。
        }
    }

    private void OnTelemetryUpdated()
    {
        _overlay?.UpdateValues();
        _preview?.UpdateValues();
    }

    private void OnKeyStateUpdated()
    {
        _overlay?.UpdateValues();
        _preview?.UpdateValues();
    }

    private void OnSettingsApplied()
    {
        RunOnUi(Refresh);
    }

    private void OnGameChanged(GameProcessInfo? info)
    {
        RunOnUi(Refresh);
    }

    private static void RunOnUi(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _retryTimer.Stop();
        _viewModel.TelemetryUpdated -= OnTelemetryUpdated;
        _viewModel.KeyStateUpdated -= OnKeyStateUpdated;
        _viewModel.Services.SettingsApplied -= OnSettingsApplied;
        _viewModel.Services.GameChanged -= OnGameChanged;
        _preview?.Close();
        _overlay?.Close();
        _preview = null;
        _overlay = null;
    }
}
