using LibreHardwareMonitor.Hardware;

namespace GlassMonitor.Probe;

internal static class LhmDiagnostics
{
    public static void Dump()
    {
        var computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMotherboardEnabled = true,
        };

        Console.WriteLine("=== LHM 传感器转储 ===");
        computer.Open();

        foreach (var hardware in computer.Hardware)
        {
            DumpHardware(hardware, 0);
        }

        computer.Close();
    }

    private static void DumpHardware(IHardware hardware, int depth)
    {
        var indent = new string(' ', depth * 2);
        Console.WriteLine($"{indent}[{hardware.HardwareType}] {hardware.Name}");

        try
        {
            hardware.Update();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{indent}  update error: {ex.Message}");
        }

        foreach (var sensor in hardware.Sensors)
        {
            Console.WriteLine(
                $"{indent}  {sensor.SensorType,-12} {sensor.Name,-32} " +
                $"value={sensor.Value?.ToString("F2") ?? "--",-8} min={sensor.Min?.ToString("F2") ?? "--",-8} max={sensor.Max?.ToString("F2") ?? "--"}");
        }

        foreach (var sub in hardware.SubHardware)
        {
            DumpHardware(sub, depth + 1);
        }
    }
}
