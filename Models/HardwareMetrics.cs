namespace GamerCP.Models;

public class CoreMetric
{
    public int CoreIndex { get; set; }
    public string Label => $"Core {CoreIndex}";
    public double LoadPercent { get; set; }
    public double ClockMhz { get; set; }
    public string LoadText => $"{LoadPercent:F0}%";
    public string ClockText => ClockMhz > 0 ? $"{ClockMhz:F0} MHz" : "—";
}

public class DriveMetric
{
    public string Mount { get; set; } = string.Empty;
    public string VolumeLabel { get; set; } = string.Empty;
    public string DriveFormat { get; set; } = string.Empty;
    public double TotalGb { get; set; }
    public double UsedGb { get; set; }
    public double FreeGb { get; set; }
    public double UsedPercent { get; set; }
    public double? TemperatureC { get; set; }
    public string HeaderText => string.IsNullOrWhiteSpace(VolumeLabel) ? Mount : $"{Mount} ({VolumeLabel})";
    public string UsageSummary => $"{UsedGb:F1} / {TotalGb:F1} GB ({UsedPercent:F0}%)";
    public string FreeSummary => $"{FreeGb:F1} GB free";
    public string TempText => TemperatureC.HasValue ? $"{TemperatureC.Value:F0}°C" : "";
}

public class HardwareSnapshot
{
    public DateTime Timestamp { get; set; } = DateTime.Now;

    // CPU
    public string CpuName { get; set; } = "Detecting CPU...";
    public double CpuLoadPercent { get; set; }
    public double? CpuTempC { get; set; }
    public double CpuClockMhz { get; set; }
    public int PhysicalCores { get; set; }
    public int LogicalCores { get; set; } = Environment.ProcessorCount;
    public List<CoreMetric> Cores { get; set; } = new();

    // Memory
    public double RamUsedGb { get; set; }
    public double RamTotalGb { get; set; }
    public double RamAvailableGb => Math.Max(0, RamTotalGb - RamUsedGb);
    public double RamPercent { get; set; }

    // GPU
    public string GpuName { get; set; } = "Detecting GPU...";
    public double GpuLoadPercent { get; set; }
    public double? GpuTempC { get; set; }
    public double GpuClockMhz { get; set; }
    public double GpuVramUsedGb { get; set; }
    public double GpuVramTotalGb { get; set; }
    public double GpuVramPercent => GpuVramTotalGb > 0 ? Math.Clamp((GpuVramUsedGb / GpuVramTotalGb) * 100.0, 0, 100) : 0;

    // Storage
    public double DiskReadMbPerSec { get; set; }
    public double DiskWriteMbPerSec { get; set; }
    public List<DriveMetric> Drives { get; set; } = new();

    // Real-Time FPS / Frame Time (from ETW DXGI/DWM)
    public double Fps { get; set; }
    public double FrameTimeMs { get; set; }
    public double FpsOnePercentLow { get; set; }
    public string ActiveForegroundProcess { get; set; } = string.Empty;

    // System
    public TimeSpan Uptime { get; set; }
}
