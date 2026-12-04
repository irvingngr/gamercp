using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using GamerCP.Models;
using LibreHardwareMonitor.Hardware;

namespace GamerCP.Services;

/// <summary>
/// PulseMonitor-grade native hardware telemetry engine using LibreHardwareMonitorLib + native Windows
/// Thermal Zone / ACPI WMI CPU temperature &amp; ProcessorInformation clock fallbacks + Win32 GlobalMemoryStatusEx
/// + PerformanceCounter Disk I/O + zero-injection ETW FPS tracing, with threshold alerts and CSV export.
/// </summary>
public sealed class HardwareMonitorService : IDisposable
{
    private readonly object _sensorLock = new();
    private Computer? _computer;
    private readonly FpsMonitorEtw _fpsMonitor = new();
    private PerformanceCounter? _cpuFallbackCounter;
    private PerformanceCounter? _diskReadCounter;
    private PerformanceCounter? _diskWriteCounter;
    private bool _thermalPerfUnavailable;
    private bool _acpiWmiUnavailable;
    private bool _procFreqWmiUnavailable;

    private CancellationTokenSource? _cts;
    private AppPreferences _prefs = new();
    private readonly Dictionary<string, DateTime> _alertCooldowns = new();

    public HardwareSnapshot LatestSnapshot { get; private set; } = new();
    public List<double> CpuHistory { get; } = new(60);
    public List<double> GpuHistory { get; } = new(60);
    public List<double> RamHistory { get; } = new(60);
    public List<double> FpsHistory { get; } = new(60);

    public event Action<HardwareSnapshot>? MetricsUpdated;
    public event Action<string>? AlertTriggered;

    /// <summary>
    /// Checks whether the Microsoft-signed PawnIO kernel driver (used by LibreHardwareMonitor 0.9.6+
    /// for direct CPU Package MSR temperatures &amp; per-core clocks) is installed on Windows.
    /// </summary>
    public static bool IsPawnIoInstalled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
            return key != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Hot-reloads LibreHardwareMonitor sensors (e.g. immediately after installing PawnIO).
    /// </summary>
    public void ReinitializeSensors()
    {
        lock (_sensorLock)
        {
            try { _computer?.Close(); } catch { }
            _computer = null;
            _thermalPerfUnavailable = false;
            _acpiWmiUnavailable = false;
            _procFreqWmiUnavailable = false;
            OpenLibreHardwareMonitorLocked();
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    public void Configure(AppPreferences preferences)
    {
        _prefs = preferences;
    }

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        _ = Task.Run(async () =>
        {
            try { InitializeSensors(); } catch { }
            try { _fpsMonitor.Start(); } catch { }

            while (!token.IsCancellationRequested)
            {
                try
                {
                    var snap = ReadSnapshot();
                    LatestSnapshot = snap;

                    lock (CpuHistory)
                    {
                        AppendRolling(CpuHistory, snap.CpuLoadPercent);
                        AppendRolling(GpuHistory, snap.GpuLoadPercent);
                        AppendRolling(RamHistory, snap.RamPercent);
                        AppendRolling(FpsHistory, snap.Fps);
                    }

                    EvaluateAlerts(snap);
                    MetricsUpdated?.Invoke(snap);
                }
                catch { }

                int pollMs = Math.Clamp(_prefs.MonitorPollMs, 250, 5000);
                try { await Task.Delay(pollMs, token); }
                catch (OperationCanceledException) { break; }
            }
        }, token);
    }

    private void OpenLibreHardwareMonitorLocked()
    {
        try
        {
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true,
                IsStorageEnabled = true,
                IsMotherboardEnabled = true,
                IsControllerEnabled = false,
                IsNetworkEnabled = false
            };
            _computer.Open();
        }
        catch
        {
            _computer = null;
        }
    }

    private void InitializeSensors()
    {
        lock (_sensorLock)
        {
            OpenLibreHardwareMonitorLocked();
        }

        try
        {
            _cpuFallbackCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
            _ = _cpuFallbackCounter.NextValue();
        }
        catch { }

        try
        {
            _diskReadCounter = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total");
            _diskWriteCounter = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total");
            _ = _diskReadCounter.NextValue();
            _ = _diskWriteCounter.NextValue();
        }
        catch { }
    }

    private HardwareSnapshot ReadSnapshot()
    {
        var snap = new HardwareSnapshot
        {
            Timestamp = DateTime.Now,
            LogicalCores = Environment.ProcessorCount,
            Uptime = TimeSpan.FromMilliseconds(Environment.TickCount64)
        };

        var storageTemps = new List<double>();
        double? moboCpuTempFallback = null;

        lock (_sensorLock)
        {
            if (_computer != null)
            {
                try
                {
                    foreach (IHardware hw in _computer.Hardware)
                    {
                        try { hw.Update(); } catch { continue; }
                        foreach (var sub in hw.SubHardware)
                        {
                            try { sub.Update(); } catch { }
                        }

                        if (hw.HardwareType == HardwareType.Cpu)
                        {
                            snap.CpuName = CleanHardwareName(hw.Name);
                            var coreLoads = new SortedDictionary<int, double>();
                            var coreClocks = new SortedDictionary<int, double>();
                            double? bestCpuTemp = null;
                            int bestCpuTempRank = -1;

                            foreach (var sensor in hw.Sensors)
                            {
                                if (!sensor.Value.HasValue) continue;
                                float val = sensor.Value.Value;

                                if (sensor.SensorType == SensorType.Load)
                                {
                                    if (sensor.Name.Contains("Total", StringComparison.OrdinalIgnoreCase))
                                        snap.CpuLoadPercent = Math.Clamp(val, 0, 100);
                                    else if (TryParseCoreIndex(sensor.Name, out int coreIdx))
                                        coreLoads[coreIdx] = Math.Clamp(val, 0, 100);
                                }
                                else if (sensor.SensorType == SensorType.Temperature && val > 5 && val < 130)
                                {
                                    int rank = sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) ? 4
                                             : sensor.Name.Contains("Tdie", StringComparison.OrdinalIgnoreCase) ? 4
                                             : sensor.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ? 3
                                             : sensor.Name.Contains("Core Max", StringComparison.OrdinalIgnoreCase) ? 3
                                             : sensor.Name.Contains("Core Average", StringComparison.OrdinalIgnoreCase) ? 2
                                             : 1;
                                    if (rank > bestCpuTempRank)
                                    {
                                        bestCpuTempRank = rank;
                                        bestCpuTemp = val;
                                    }
                                }
                                else if (sensor.SensorType == SensorType.Clock && val > 100)
                                {
                                    if (TryParseCoreIndex(sensor.Name, out int coreIdx))
                                        coreClocks[coreIdx] = val;
                                }
                            }

                            if (bestCpuTemp.HasValue)
                                snap.CpuTempC = bestCpuTemp;

                            if (coreLoads.Count > 0)
                            {
                                snap.PhysicalCores = coreLoads.Count;
                                foreach (var kv in coreLoads)
                                {
                                    coreClocks.TryGetValue(kv.Key, out double clk);
                                    snap.Cores.Add(new CoreMetric
                                    {
                                        CoreIndex = kv.Key,
                                        LoadPercent = kv.Value,
                                        ClockMhz = clk
                                    });
                                }
                                if (snap.CpuLoadPercent <= 0.01)
                                    snap.CpuLoadPercent = coreLoads.Values.Average();
                            }

                            if (coreClocks.Count > 0)
                                snap.CpuClockMhz = coreClocks.Values.Average();
                        }
                        else if (hw.HardwareType == HardwareType.Motherboard)
                        {
                            // Check Motherboard & SuperIO/EC SubHardware for CPU temperature sensor fallback
                            IEnumerable<ISensor> allMoboSensors = hw.Sensors.Concat(hw.SubHardware.SelectMany(s => s.Sensors));
                            foreach (var sensor in allMoboSensors)
                            {
                                if (sensor.SensorType != SensorType.Temperature || !sensor.Value.HasValue) continue;
                                float val = sensor.Value.Value;
                                if (val <= 15 || val >= 120) continue;
                                if (sensor.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase) ||
                                    sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase) ||
                                    sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase))
                                {
                                    moboCpuTempFallback = val;
                                    break;
                                }
                            }
                        }
                        else if (hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                        {
                            // Prefer discrete NVIDIA/AMD GPU over integrated Intel if multiple GPUs exist
                            bool isBetterGpu = string.IsNullOrWhiteSpace(snap.GpuName) ||
                                               snap.GpuName.StartsWith("Detecting", StringComparison.OrdinalIgnoreCase) ||
                                               (hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd &&
                                                snap.GpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase));

                            if (!isBetterGpu) continue;

                            snap.GpuName = CleanHardwareName(hw.Name);
                            foreach (var sensor in hw.Sensors)
                            {
                                if (!sensor.Value.HasValue) continue;
                                float val = sensor.Value.Value;

                                if (sensor.SensorType == SensorType.Load &&
                                    (sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase) ||
                                     sensor.Name.Contains("D3D 3D", StringComparison.OrdinalIgnoreCase)))
                                {
                                    snap.GpuLoadPercent = Math.Clamp(val, 0, 100);
                                }
                                else if (sensor.SensorType == SensorType.Temperature &&
                                         (sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase) || !snap.GpuTempC.HasValue))
                                {
                                    if (val > 5 && val < 130)
                                        snap.GpuTempC = val;
                                }
                                else if (sensor.SensorType == SensorType.Clock &&
                                         sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                                {
                                    snap.GpuClockMhz = val;
                                }
                                else if (sensor.SensorType == SensorType.SmallData)
                                {
                                    if (sensor.Name.Contains("Memory Used", StringComparison.OrdinalIgnoreCase))
                                        snap.GpuVramUsedGb = val / 1024.0;
                                    else if (sensor.Name.Contains("Memory Total", StringComparison.OrdinalIgnoreCase))
                                        snap.GpuVramTotalGb = val / 1024.0;
                                }
                            }
                        }
                        else if (hw.HardwareType == HardwareType.Storage)
                        {
                            foreach (var sensor in hw.Sensors)
                            {
                                if (sensor.SensorType == SensorType.Temperature && sensor.Value.HasValue && sensor.Value.Value > 5 && sensor.Value.Value < 110)
                                {
                                    storageTemps.Add(sensor.Value.Value);
                                    break;
                                }
                            }
                        }
                    }
                }
                catch { }
            }
        }

        // Multi-layer zero-driver CPU temperature fallback cascade (Motherboard EC -> Windows ThermalZoneInformation -> ACPI WMI)
        if (!snap.CpuTempC.HasValue && moboCpuTempFallback.HasValue)
            snap.CpuTempC = moboCpuTempFallback;
        if (!snap.CpuTempC.HasValue)
            snap.CpuTempC = TryReadThermalZonePerfTempC();
        if (!snap.CpuTempC.HasValue)
            snap.CpuTempC = TryReadAcpiThermalZoneTempC();

        // Zero-driver CPU Clock MHz fallback via Win32_PerfFormattedData_Counters_ProcessorInformation
        if (snap.CpuClockMhz <= 10 || snap.Cores.Any(c => c.ClockMhz <= 10))
            PopulateFallbackCpuClocks(snap);

        // Fallback CPU load via PerformanceCounter if LibreHardwareMonitor couldn't read CPU
        if (snap.CpuLoadPercent <= 0.01 && _cpuFallbackCounter != null)
        {
            try { snap.CpuLoadPercent = Math.Clamp(_cpuFallbackCounter.NextValue(), 0, 100); } catch { }
        }

        if (string.IsNullOrWhiteSpace(snap.GpuName) || snap.GpuName.StartsWith("Detecting", StringComparison.OrdinalIgnoreCase))
            snap.GpuName = "Standard Display Adapter";

        // Memory via GlobalMemoryStatusEx (always exact & fast)
        try
        {
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem))
            {
                const double gb = 1024.0 * 1024.0 * 1024.0;
                snap.RamTotalGb = mem.ullTotalPhys / gb;
                snap.RamUsedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / gb;
                snap.RamPercent = mem.dwMemoryLoad;
            }
        }
        catch { }

        // Disk Read/Write MB/s
        try
        {
            if (_diskReadCounter != null)
                snap.DiskReadMbPerSec = Math.Max(0, _diskReadCounter.NextValue() / (1024.0 * 1024.0));
            if (_diskWriteCounter != null)
                snap.DiskWriteMbPerSec = Math.Max(0, _diskWriteCounter.NextValue() / (1024.0 * 1024.0));
        }
        catch { }

        // Logical Fixed Drives
        try
        {
            int idx = 0;
            foreach (var d in DriveInfo.GetDrives())
            {
                if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                const double gb = 1024.0 * 1024.0 * 1024.0;
                double total = d.TotalSize / gb;
                double free = d.AvailableFreeSpace / gb;
                double used = Math.Max(0, total - free);
                double pct = total > 0 ? (used / total) * 100.0 : 0;

                snap.Drives.Add(new DriveMetric
                {
                    Mount = d.Name.TrimEnd('\\'),
                    VolumeLabel = d.VolumeLabel,
                    DriveFormat = d.DriveFormat,
                    TotalGb = total,
                    UsedGb = used,
                    FreeGb = free,
                    UsedPercent = pct,
                    TemperatureC = idx < storageTemps.Count ? storageTemps[idx] : null
                });
                idx++;
            }
        }
        catch { }

        // Real-Time FPS via ETW
        var (fps, frameMs, low1, fgProc) = _fpsMonitor.GetForegroundStats();
        snap.Fps = fps;
        snap.FrameTimeMs = frameMs;
        snap.FpsOnePercentLow = low1;
        snap.ActiveForegroundProcess = fgProc;

        return snap;
    }

    private void EvaluateAlerts(HardwareSnapshot m)
    {
        bool es = LocalizationService.Instance.IsSpanish;

        if (m.CpuTempC.HasValue && m.CpuTempC.Value >= _prefs.AlertTempC)
            RaiseAlert("cpu_temp", es ? $"⚠ Temperatura CPU alta: {m.CpuTempC:F0}°C" : $"⚠ High CPU Temp: {m.CpuTempC:F0}°C");

        if (m.GpuTempC.HasValue && m.GpuTempC.Value >= _prefs.AlertTempC)
            RaiseAlert("gpu_temp", es ? $"⚠ Temperatura GPU alta: {m.GpuTempC:F0}°C" : $"⚠ High GPU Temp: {m.GpuTempC:F0}°C");

        if (m.CpuLoadPercent >= _prefs.AlertCpuPct)
            RaiseAlert("cpu_pct", es ? $"⚠ Uso de CPU alto: {m.CpuLoadPercent:F0}%" : $"⚠ High CPU Usage: {m.CpuLoadPercent:F0}%");

        if (m.GpuLoadPercent >= _prefs.AlertGpuPct)
            RaiseAlert("gpu_pct", es ? $"⚠ Uso de GPU alto: {m.GpuLoadPercent:F0}%" : $"⚠ High GPU Usage: {m.GpuLoadPercent:F0}%");

        if (m.RamPercent >= _prefs.AlertRamPct)
            RaiseAlert("ram_pct", es ? $"⚠ Uso de RAM alto: {m.RamPercent:F0}%" : $"⚠ High RAM Usage: {m.RamPercent:F0}%");

        foreach (var drive in m.Drives)
        {
            double freePct = 100.0 - drive.UsedPercent;
            if (freePct <= _prefs.AlertDiskFreePct)
                RaiseAlert($"disk_{drive.Mount}", es ? $"⚠ Poco espacio en {drive.Mount}: {freePct:F0}% libre" : $"⚠ Low disk space on {drive.Mount}: {freePct:F0}% free");
        }
    }

    private void RaiseAlert(string key, string message)
    {
        var now = DateTime.Now;
        if (_alertCooldowns.TryGetValue(key, out var last) && (now - last).TotalSeconds < 60)
            return;
        _alertCooldowns[key] = now;

        if (string.Equals(_prefs.AlertSound, "beep", StringComparison.OrdinalIgnoreCase))
        {
            try { Console.Beep(880, 120); } catch { }
        }

        AlertTriggered?.Invoke(message);
    }

    public static void ExportSnapshotToCsv(HardwareSnapshot m, string filePath)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Timestamp,{m.Timestamp:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine();
        sb.AppendLine("Metric,Value");
        sb.AppendLine($"CPU Name,\"{m.CpuName}\"");
        sb.AppendLine($"CPU Usage %,{m.CpuLoadPercent:F1}");
        sb.AppendLine($"CPU Temp C,{(m.CpuTempC.HasValue ? m.CpuTempC.Value.ToString("F1") : "N/A")}");
        sb.AppendLine($"CPU Clock MHz,{m.CpuClockMhz:F0}");
        sb.AppendLine($"GPU Name,\"{m.GpuName}\"");
        sb.AppendLine($"GPU Usage %,{m.GpuLoadPercent:F1}");
        sb.AppendLine($"GPU Temp C,{(m.GpuTempC.HasValue ? m.GpuTempC.Value.ToString("F1") : "N/A")}");
        sb.AppendLine($"GPU VRAM Used GB,{m.GpuVramUsedGb:F2}");
        sb.AppendLine($"GPU VRAM Total GB,{m.GpuVramTotalGb:F2}");
        sb.AppendLine($"RAM Usage %,{m.RamPercent:F1}");
        sb.AppendLine($"RAM Used GB,{m.RamUsedGb:F2}");
        sb.AppendLine($"RAM Total GB,{m.RamTotalGb:F2}");
        sb.AppendLine($"Disk Read MB/s,{m.DiskReadMbPerSec:F2}");
        sb.AppendLine($"Disk Write MB/s,{m.DiskWriteMbPerSec:F2}");
        sb.AppendLine($"FPS,{m.Fps:F0}");
        sb.AppendLine($"Frame Time ms,{m.FrameTimeMs:F2}");
        sb.AppendLine($"Uptime Seconds,{m.Uptime.TotalSeconds:F0}");
        sb.AppendLine();
        sb.AppendLine("Drive,Total GB,Used GB,Free GB,Used %");
        foreach (var dr in m.Drives)
            sb.AppendLine($"{dr.Mount},{dr.TotalGb:F1},{dr.UsedGb:F1},{dr.FreeGb:F1},{dr.UsedPercent:F0}");
        sb.AppendLine();
        sb.AppendLine("Core,Load %,Clock MHz");
        foreach (var c in m.Cores)
            sb.AppendLine($"{c.Label},{c.LoadPercent:F1},{c.ClockMhz:F0}");

        File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
    }

    private static void AppendRolling(List<double> list, double value)
    {
        if (list.Count >= 60) list.RemoveAt(0);
        list.Add(value);
    }

    private static string CleanHardwareName(string raw) =>
        string.IsNullOrWhiteSpace(raw) ? "Unknown" : raw.Replace("(R)", "").Replace("(TM)", "").Trim();

    private static bool TryParseCoreIndex(string sensorName, out int index)
    {
        index = 0;
        if (!sensorName.Contains("Core #", StringComparison.OrdinalIgnoreCase)) return false;
        int hash = sensorName.IndexOf('#');
        if (hash < 0 || hash + 1 >= sensorName.Length) return false;
        int end = hash + 1;
        while (end < sensorName.Length && char.IsDigit(sensorName[end])) end++;
        return int.TryParse(sensorName[(hash + 1)..end], out index);
    }

    private double? TryReadThermalZonePerfTempC()
    {
        if (_thermalPerfUnavailable) return null;
        try
        {
            var candidates = new List<(string Name, double TempC)>();
            using var searcher = new ManagementObjectSearcher(
                @"\\.\root\CIMV2",
                "SELECT Name, HighPrecisionTemperature, Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
            foreach (ManagementObject obj in searcher.Get())
            {
                string name = obj["Name"]?.ToString() ?? string.Empty;
                double? tempC = null;

                if (obj["HighPrecisionTemperature"] != null &&
                    double.TryParse(obj["HighPrecisionTemperature"].ToString(), out double hp) && hp > 2000)
                {
                    tempC = (hp / 10.0) - 273.15;
                }
                else if (obj["Temperature"] != null &&
                         double.TryParse(obj["Temperature"].ToString(), out double k) && k > 200)
                {
                    tempC = k - 273.15;
                }

                if (tempC.HasValue && tempC.Value >= 18.0 && tempC.Value <= 115.0)
                    candidates.Add((name, tempC.Value));
            }

            if (candidates.Count == 0)
            {
                _thermalPerfUnavailable = true;
                return null;
            }
            return PickBestThermalZoneTemp(candidates);
        }
        catch
        {
            _thermalPerfUnavailable = true;
            return null;
        }
    }

    private double? TryReadAcpiThermalZoneTempC()
    {
        if (_acpiWmiUnavailable) return null;
        try
        {
            var candidates = new List<(string Name, double TempC)>();
            using var searcher = new ManagementObjectSearcher(
                @"\\.\root\WMI",
                "SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            foreach (ManagementObject obj in searcher.Get())
            {
                string name = obj["InstanceName"]?.ToString() ?? string.Empty;
                if (obj["CurrentTemperature"] != null &&
                    double.TryParse(obj["CurrentTemperature"].ToString(), out double raw) && raw > 2000)
                {
                    double c = (raw / 10.0) - 273.15;
                    if (c >= 18.0 && c <= 115.0)
                        candidates.Add((name, c));
                }
            }

            if (candidates.Count == 0)
            {
                _acpiWmiUnavailable = true;
                return null;
            }
            return PickBestThermalZoneTemp(candidates);
        }
        catch
        {
            _acpiWmiUnavailable = true;
            return null;
        }
    }

    private static double? PickBestThermalZoneTemp(List<(string Name, double TempC)> candidates)
    {
        if (candidates.Count == 0) return null;

        static bool IsNonCpuZone(string n) =>
            n.Contains("BAT", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("CHG", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("SKN", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("SKIN", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("GFX", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("GPU", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("AMB", StringComparison.OrdinalIgnoreCase);

        static int CpuZonePriority(string n)
        {
            if (IsNonCpuZone(n)) return -1;
            if (n.Contains("TCPU", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("CPU", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("PKG", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("DTS", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("PROC", StringComparison.OrdinalIgnoreCase))
                return 3;
            if (n.Contains("THRM", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("TZ00", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("TZ01", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("SEN1", StringComparison.OrdinalIgnoreCase))
                return 2;
            return 1;
        }

        var filtered = candidates.Where(c => !IsNonCpuZone(c.Name)).ToList();
        if (filtered.Count == 0) filtered = candidates;

        // Ignore flat 27.85°C (3010 tenths Kelvin) placeholder zones if any warmer real zone exists
        var active = filtered.Where(c => Math.Abs(c.TempC - 27.85) > 0.25 && c.TempC > 28.5).ToList();
        var pool = active.Count > 0 ? active : filtered;

        return pool
            .OrderByDescending(c => CpuZonePriority(c.Name))
            .ThenByDescending(c => c.TempC)
            .First()
            .TempC;
    }

    private void PopulateFallbackCpuClocks(HardwareSnapshot snap)
    {
        if (_procFreqWmiUnavailable) return;
        try
        {
            double totalMhz = 0;
            var perCoreMhz = new Dictionary<int, double>();

            using var searcher = new ManagementObjectSearcher(
                @"\\.\root\CIMV2",
                "SELECT Name, ProcessorFrequency, PercentProcessorPerformance FROM Win32_PerfFormattedData_Counters_ProcessorInformation");
            foreach (ManagementObject obj in searcher.Get())
            {
                string name = obj["Name"]?.ToString() ?? string.Empty;
                if (obj["ProcessorFrequency"] == null || obj["PercentProcessorPerformance"] == null) continue;
                if (!double.TryParse(obj["ProcessorFrequency"].ToString(), out double baseMhz) || baseMhz <= 100) continue;
                if (!double.TryParse(obj["PercentProcessorPerformance"].ToString(), out double perfPct) || perfPct <= 0) continue;

                double currentMhz = baseMhz * (perfPct / 100.0);
                if (string.Equals(name, "_Total", StringComparison.OrdinalIgnoreCase))
                {
                    totalMhz = currentMhz;
                }
                else
                {
                    int comma = name.IndexOf(',');
                    if (comma > 0 && int.TryParse(name[(comma + 1)..], out int logicalIdx))
                        perCoreMhz[logicalIdx + 1] = currentMhz; // 1-based to match Core #1..N
                }
            }

            if (totalMhz > 100 && snap.CpuClockMhz <= 10)
                snap.CpuClockMhz = totalMhz;

            if (perCoreMhz.Count > 0)
            {
                foreach (var core in snap.Cores)
                {
                    if (core.ClockMhz <= 10)
                    {
                        if (perCoreMhz.TryGetValue(core.CoreIndex, out double clk) && clk > 100)
                            core.ClockMhz = clk;
                        else if (totalMhz > 100)
                            core.ClockMhz = totalMhz;
                    }
                }
            }
            else if (totalMhz > 100)
            {
                foreach (var core in snap.Cores)
                {
                    if (core.ClockMhz <= 10)
                        core.ClockMhz = totalMhz;
                }
            }
        }
        catch
        {
            _procFreqWmiUnavailable = true;
        }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); _cts?.Dispose(); _cts = null; } catch { }
        try { _fpsMonitor.Stop(); } catch { }
        lock (_sensorLock)
        {
            try { _computer?.Close(); _computer = null; } catch { }
        }
        try { _cpuFallbackCounter?.Dispose(); _diskReadCounter?.Dispose(); _diskWriteCounter?.Dispose(); } catch { }
    }

    public void Dispose() => Stop();
}
