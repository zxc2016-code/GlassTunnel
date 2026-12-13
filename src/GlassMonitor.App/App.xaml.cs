using System.IO;
using System.Windows;
using System.Windows.Threading;
using GlassMonitor.App.Services;

namespace GlassMonitor.App;

public partial class App : Application
{
    public AppServices Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            // Phase 2：在 StartupUri 创建 MainWindow 之前初始化服务容器。
            Services = new AppServices();

            // 旧版 GlassMonitor 开机启动项迁移到 GlassTunnel。
            AutostartService.MigrateLegacyEntry();
        }
        catch (Exception ex)
        {
            try
            {
                File.WriteAllText(
                    Path.Combine(Path.GetTempPath(), "GlassTunnel-startup-error.txt"),
                    $"[{DateTime.Now:O}]\n{ex}");
            }
            catch
            {
                // 忽略诊断日志失败。
            }

            MessageBox.Show(
                $"后台服务初始化失败：\n{ex.Message}\n\n" +
                "程序将退出。请查看 %TEMP%\\GlassTunnel-startup-error.txt。",
                "GlassTunnel",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
            return;
        }

        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Services?.Telemetry.Flush();
            Services?.GameTime.SaveNow();
            Services?.Dispose();
        }
        catch
        {
            // 退出阶段忽略清理异常。
        }

        base.OnExit(e);
    }

    private static void OnDispatcherUnhandledException(
        object sender,
        DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog(e.Exception);
        MessageBox.Show(
            $"发生未处理错误：\n{e.Exception.Message}\n\n详细信息已写入日志。",
            "GlassTunnel",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            WriteCrashLog(exception);
        }
    }

    private static void WriteCrashLog(Exception exception)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GlassTunnel",
                "logs");

            Directory.CreateDirectory(directory);

            var path = Path.Combine(directory, $"crash-{DateTime.Now:yyyyMMdd}.log");
            File.AppendAllText(
                path,
                $"[{DateTime.Now:O}]\n{exception}\n\n");
        }
        catch
        {
            // 日志写入失败不能影响主流程（例如只读安装目录或受限令牌）。
        }
    }
}
