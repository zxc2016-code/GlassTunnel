using System.Text.Json;
using GlassTunnel.Core.Configuration;
using GlassTunnel.Core.Metrics;

namespace GlassTunnel.Probe;

/// <summary>Deterministic regression checks for CI (no UI, no notepad, no hardware).</summary>
internal static class CiTests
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

        var root = Path.Combine(Path.GetTempPath(), "GlassTunnel-Ci-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            Console.WriteLine("=== GlassTunnel deterministic CI tests ===");

            var service = new SettingsService(root);
            var settings = service.Load();
            Check(settings.Presets.Count >= 3, "default presets >= 3");
            Check(settings.FindPreset(DefaultSettings.MinecraftPresetId) is not null, "Minecraft preset exists");
            Check(settings.FindPreset(DefaultSettings.AaaPresetId) is not null, "AAA preset exists");
            Check(settings.FindPreset(DefaultSettings.CompetitivePresetId) is not null, "Competitive preset exists");

            var allKinds = Enum.GetValues<MetricKind>();
            Check(
                settings.Presets.All(preset => allKinds.All(kind => preset.Metrics.Any(m => m.Kind == kind))),
                "every preset contains every metric kind");

            settings.Tunnel.ServerPort = 23456;
            settings.Theme.BlurStrength = 42;
            settings.Theme.Brightness = 120;
            settings.HardwareRefreshMs = 750;
            service.Save();

            var reloadService = new SettingsService(root);
            var reloaded = reloadService.Load();
            Check(reloaded.Tunnel.ServerPort == 23456, "tunnel port roundtrip");
            Check(reloaded.Theme.BlurStrength == 42, "theme blur roundtrip");
            Check(reloaded.Theme.Brightness == 120, "theme brightness roundtrip");
            Check(reloaded.HardwareRefreshMs == 750, "hardware refresh roundtrip");

            reloaded.Tunnel.ServerPort = 70000;
            reloaded.Theme.BlurStrength = 999;
            reloaded.Theme.Brightness = -20;
            reloaded.HardwareRefreshMs = 1;
            reloadService.Save();

            var clamped = new SettingsService(root).Load();
            Check(clamped.Tunnel.ServerPort == 65535, "tunnel port clamped");
            Check(clamped.Theme.BlurStrength == 100, "theme blur clamped");
            Check(clamped.Theme.Brightness == 0, "theme brightness clamped");
            Check(clamped.HardwareRefreshMs == 250, "hardware refresh clamped");

            var corruptDir = Path.Combine(root, "corrupt");
            Directory.CreateDirectory(corruptDir);
            File.WriteAllText(Path.Combine(corruptDir, "settings.json"), "{ not json");
            var recovered = new SettingsService(corruptDir).Load();
            Check(recovered.Presets.Count >= 3, "corrupt settings fall back to defaults");
            Check(Directory.GetFiles(corruptDir, "settings.corrupt-*.json").Length >= 1, "corrupt settings backed up");

            var plugin = new PluginManifest
            {
                Id = "ci-plugin",
                Name = "CI Plugin",
                Enabled = true,
                Actions = new List<PluginAction>
                {
                    new() { Type = "OpenUrl", Label = "site", Target = "https://example.com" },
                },
            };
            var json = JsonSerializer.Serialize(plugin);
            var back = JsonSerializer.Deserialize<PluginManifest>(json);
            Check(back is not null && back.Actions.Count == 1 && back.Actions[0].Type == "OpenUrl", "plugin JSON roundtrip");

            var defaults = DefaultSettings.Create();
            Check(defaults.ScreenshotDirectory.Contains("GlassTunnel", StringComparison.OrdinalIgnoreCase), "screenshot directory branded");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }

        Console.WriteLine($"=== CI tests: PASS {passed} / FAIL {failed} ===");
        return failed == 0 ? 0 : 1;
    }
}
