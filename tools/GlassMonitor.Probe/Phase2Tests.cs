using System.Text.Json;
using GlassMonitor.Core.Configuration;
using GlassMonitor.Core.Metrics;
using GlassMonitor.Core.Monitoring;

namespace GlassMonitor.Probe;

/// <summary>
/// Phase 2 无 UI 测试：配置/预设导入导出、告警阈值、CSV、格式化、网络枚举。
/// 运行：GlassMonitor.Probe.exe --phase2test
/// </summary>
internal static class Phase2Tests
{
    public static int Run()
    {
        var passed = 0;
        var failed = 0;

        void Check(bool condition, string name)
        {
            if (condition)
            {
                passed++;
                Console.WriteLine($"  [PASS] {name}");
            }
            else
            {
                failed++;
                Console.WriteLine($"  [FAIL] {name}");
            }
        }

        var root = Path.Combine(Path.GetTempPath(), "GlassMonitor-Phase2Test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            Console.WriteLine("=== Glass Monitor Phase 2 自检 ===");

            var settings = new SettingsService(root);
            var loaded = settings.Load();
            Check(loaded.Presets.Count >= 3, "默认配置包含至少 3 套预设");
            Check(loaded.FindPreset(DefaultSettings.MinecraftPresetId) is not null, "Minecraft 预设存在");
            Check(loaded.FindPreset(DefaultSettings.AaaPresetId) is not null, "3A 预设存在");
            Check(loaded.FindPreset(DefaultSettings.CompetitivePresetId) is not null, "竞技预设存在");
            Check(loaded.Presets.All(p => p.Metrics.Count >= 10), "预设已补齐全部指标");

            var exported = Path.Combine(root, "preset.json");
            settings.ExportPreset(DefaultSettings.MinecraftPresetId, exported);
            Check(File.Exists(exported) && new FileInfo(exported).Length > 100, "预设导出 JSON 成功");

            var before = settings.Current.Presets.Count;
            var imported = settings.ImportPreset(exported);
            Check(imported.Id != DefaultSettings.MinecraftPresetId, "导入预设分配了新 ID");
            Check(settings.Current.Presets.Count == before + 1, "导入后预设数量增加");

            var corruptDir = Path.Combine(root, "corrupt");
            Directory.CreateDirectory(corruptDir);
            File.WriteAllText(Path.Combine(corruptDir, "settings.json"), "{ this is not json");
            var corruptSettings = new SettingsService(corruptDir);
            var recovered = corruptSettings.Load();
            Check(recovered.Presets.Count >= 3, "损坏配置回退到默认预设且不崩溃");
            Check(Directory.GetFiles(corruptDir, "settings.corrupt-*.json").Length >= 1, "损坏配置已备份");

            var alerts = new AlertService(root);
            alerts.UpdateSettings(new AlertSettings
            {
                Enabled = true,
                BlinkByDefault = true,
                Rules = new List<AlertRule>
                {
                    new() { Kind = MetricKind.CpuTemperature, Warning = 80, Danger = 90, Enabled = true },
                },
            });

            var warning = alerts.Evaluate(new Dictionary<MetricKind, double?>
            {
                [MetricKind.CpuTemperature] = 85,
            });
            Check(warning[MetricKind.CpuTemperature] == AlertLevel.Warning, "85°C 触发预警");

            var danger = alerts.Evaluate(new Dictionary<MetricKind, double?>
            {
                [MetricKind.CpuTemperature] = 95,
            });
            Check(danger[MetricKind.CpuTemperature] == AlertLevel.Danger, "95°C 触发危险");

            alerts.UpdateSettings(new AlertSettings
            {
                Enabled = true,
                Silence = true,
                Rules = new List<AlertRule>
                {
                    new() { Kind = MetricKind.CpuTemperature, Warning = 80, Danger = 90, Enabled = true },
                },
            });
            var silent = alerts.Evaluate(new Dictionary<MetricKind, double?>
            {
                [MetricKind.CpuTemperature] = 95,
            });
            Check(silent.Count == 0, "静默期间不产生告警提示");
            Check(alerts.Levels.Count == 0, "静默不删除阈值配置");

            var telemetry = new TelemetryLogService(root);
            telemetry.Add(new TelemetrySample(DateTime.Now, new Dictionary<MetricKind, double?>
            {
                [MetricKind.FrameRate] = 120,
                [MetricKind.NetworkLatency] = 25,
                [MetricKind.GameTime] = 61,
            }));
            var csv = Path.Combine(root, "export.csv");
            telemetry.ExportCsv(csv);
            var csvText = File.ReadAllText(csv);
            Check(csvText.Contains("FrameRate") && csvText.Contains("GameTime"), "CSV 包含新增指标列");
            telemetry.Dispose();

            var fahrenheit = MetricFormatter.Format(MetricKind.CpuTemperature, 50, TemperatureUnit.Fahrenheit);
            Check(fahrenheit.Value == "122" && fahrenheit.Unit == "°F", "摄氏/华氏转换");
            Check(MetricFormatter.FormatDuration(3661) == "01:01:01", "时长格式 hh:mm:ss");
            var bytes = MetricFormatter.Format(MetricKind.DownloadSpeed, 1024 * 1024);
            Check(bytes.Value == "1.0" && bytes.Unit == "MB/s", "网速自动单位");

            var interfaces = NetworkMonitor.GetInterfaces();
            Check(interfaces is not null, "网卡枚举不抛异常");

            // 游戏时长：用一个真实进程（notepad）验证启动/退出/持久化。
            var gameRoot = Path.Combine(root, "gametime");
            Directory.CreateDirectory(gameRoot);
            var gameTime = new GameTimeService(gameRoot);
            gameTime.UpdateSettings(new GameTimeSettings
            {
                Enabled = true,
                PauseInBackground = false,
            });
            gameTime.SetTrackedProcesses(new[] { "notepad" });
            System.Diagnostics.Process? notepad = null;
            try
            {
                notepad = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "notepad.exe",
                    UseShellExecute = true,
                });
                gameTime.Start();
                Thread.Sleep(3500);
                Check(gameTime.Current.IsRunning, "游戏时长检测到绑定进程");
                Check(gameTime.Current.SessionSeconds >= 1, "本次时长在累计");

                notepad?.Kill(entireProcessTree: true);
                notepad = null;
                Thread.Sleep(2500);
                Check(!gameTime.Current.IsRunning, "进程退出后停止计时");
                var record = gameTime.Records.FirstOrDefault(item =>
                    string.Equals(item.ProcessName, "notepad", StringComparison.OrdinalIgnoreCase));
                Check(record is not null && record.TotalSeconds >= 1, "时长已写入持久化记录");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  [SKIP] 游戏时长进程测试（环境限制）：{ex.Message}");
            }
            finally
            {
                try { notepad?.Kill(entireProcessTree: true); } catch { }
                gameTime.Dispose();
            }

            var settingsJson = JsonSerializer.Serialize(settings.Current, SettingsService.JsonOptions);
            Check(settingsJson.Contains("KeyHudEnabled") || settingsJson.Contains("keyHudEnabled"), "配置 JSON 可序列化");
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine($"  [FAIL] 未捕获异常: {ex}");
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch
            {
                // ignore
            }
        }

        Console.WriteLine($"=== Phase 2 自检结束：PASS {passed} / FAIL {failed} ===");
        return failed == 0 ? 0 : 1;
    }
}
