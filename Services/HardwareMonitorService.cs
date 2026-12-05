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
    private readonly Dictionary<string, DateTime> _alertConditionStartUtc = new();
    private readonly Queue<double> _cpuTempWindow = new(3);
    private readonly Queue<double> _gpuTempWindow = new(3);
    private double? _lastValidDirectCpuTemp;
    private DateTime _lastDirectCpuTempUtc = DateTime.MinValue;
    private string _lastCpuTempSource = "Sensor";
    private int _warmupSamplesRemaining = 3;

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
            _cpuTempWindow.Clear();
            _gpuTempWindow.Clear();
            _alertConditionStartUtc.Clear();
            _lastValidDirectCpuTemp = null;
            _lastDirectCpuTempUtc = DateTime.MinValue;
            _lastCpuTempSource = "Sensor";
            _warmupSamplesRemaining = 3;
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
        _warmupSamplesRemaining = 3;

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
                            double? packageOrTdieTemp = null;
                            int packageOrTdieRank = -1;
                            double? tctlOrMaxTemp = null;
                            double? coreAverageTemp = null;
                            var perCoreTemps = new List<double>();

                            foreach (var sensor in hw.Sensors)
                            {
                                if (!sensor.Value.HasValue) continue;
                                float val = sensor.Value.Value;

                                if (sensor.SensorType == SensorType.Load)
                                {
                                    if (!float.IsFinite(val)) continue;
                                    if (sensor.Name.Contains("Total", StringComparison.OrdinalIgnoreCase))
                                        snap.CpuLoadPercent = Math.Clamp(val, 0, 100);
                                    else if (TryParseCoreIndex(sensor.Name, out int coreIdx))
                                        coreLoads[coreIdx] = Math.Clamp(val, 0, 100);
                                }
                                else if (sensor.SensorType == SensorType.Temperature &&
                                         float.IsFinite(val) && val > 5 && val < 125 &&
                                         !IsNonActualTemperatureSensor(sensor.Name))
                                {
                                    string sName = sensor.Name;
                                    if (sName.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                                        sName.Contains("Tdie", StringComparison.OrdinalIgnoreCase))
                                    {
                                        int rank = sName.Contains("CPU Package", StringComparison.OrdinalIgnoreCase) ||
                                                   sName.Contains("Tctl/Tdie", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
                                        if (rank > packageOrTdieRank)
                                        {
                                            packageOrTdieRank = rank;
                                            packageOrTdieTemp = val;
                                        }
                                    }
                                    else if (sName.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
                                             sName.Contains("Core Max", StringComparison.OrdinalIgnoreCase))
                                    {
                                        tctlOrMaxTemp ??= val;
                                    }
                                    else if (sName.Contains("Core Average", StringComparison.OrdinalIgnoreCase) ||
                                             sName.Contains("CCDs Average", StringComparison.OrdinalIgnoreCase) ||
                                             sName.Contains("Weighted", StringComparison.OrdinalIgnoreCase))
                                    {
                                        coreAverageTemp ??= val;
                                    }
                                    else
                                    {
                                        perCoreTemps.Add(val);
                                    }
                                }
                                else if (sensor.SensorType == SensorType.Clock && float.IsFinite(val) && val > 100)
                                {
                                    if (TryParseCoreIndex(sensor.Name, out int coreIdx))
                                        coreClocks[coreIdx] = val;
                                }
                            }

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

                            double? coreAvg = coreAverageTemp ?? (perCoreTemps.Count >= 2 ? perCoreTemps.Average() : null);
                            double? primaryTemp = packageOrTdieTemp ?? tctlOrMaxTemp ?? coreAvg ??
                                                  (perCoreTemps.Count > 0 ? perCoreTemps.Average() : null);

                            // Single-Core Idle Micro-Boost Guard (prevents 1ms P-Core turbo spike from misreporting whole CPU as 95°C)
                            if (primaryTemp.HasValue && coreAvg.HasValue &&
                                (primaryTemp.Value - coreAvg.Value) >= 18.0 && snap.CpuLoadPercent < 40.0)
                            {
                                primaryTemp = (coreAvg.Value * 0.75) + (primaryTemp.Value * 0.25);
                            }

                            if (primaryTemp.HasValue)
                            {
                                snap.CpuTempC = primaryTemp.Value;
                                _lastValidDirectCpuTemp = primaryTemp.Value;
                                _lastDirectCpuTempUtc = DateTime.UtcNow;
                                _lastCpuTempSource = "MSR";
                            }
                            else if (_lastValidDirectCpuTemp.HasValue &&
                                     (DateTime.UtcNow - _lastDirectCpuTempUtc).TotalSeconds <= 10.0)
                            {
                                snap.CpuTempC = _lastValidDirectCpuTemp.Value;
                                _lastCpuTempSource = "MSR";
                            }
                        }
                        else if (hw.HardwareType == HardwareType.Motherboard)
                        {
                            // Check Motherboard & SuperIO/EC SubHardware for CPU temperature sensor fallback
                            IEnumerable<ISensor> allMoboSensors = hw.Sensors.Concat(hw.SubHardware.SelectMany(s => s.Sensors));
                            foreach (var sensor in allMoboSensors)
                            {
                                if (sensor.SensorType != SensorType.Temperature || !sensor.Value.HasValue) continue;
                                if (IsNonActualTemperatureSensor(sensor.Name)) continue;

                                string sName = sensor.Name;
                                if (sName.Contains("PCH", StringComparison.OrdinalIgnoreCase) ||
                                    sName.Contains("VRM", StringComparison.OrdinalIgnoreCase) ||
                                    sName.Contains("MOS", StringComparison.OrdinalIgnoreCase) ||
                                    sName.Contains("System", StringComparison.OrdinalIgnoreCase) ||
                                    sName.Contains("Chipset", StringComparison.OrdinalIgnoreCase))
                                    continue;

                                float val = sensor.Value.Value;
                                if (!float.IsFinite(val) || val <= 16 || val >= 108) continue;
                                if (Math.Abs(val - 100f) < 0.1f || Math.Abs(val - 127f) < 0.5f) continue;

                                if (sName.Contains("CPU", StringComparison.OrdinalIgnoreCase) ||
                                    sName.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                                    sName.Contains("PECI", StringComparison.OrdinalIgnoreCase) ||
                                    sName.Contains("Socket", StringComparison.OrdinalIgnoreCase))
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
                            int bestGpuTempRank = -1;
                            double? bestGpuTemp = null;

                            foreach (var sensor in hw.Sensors)
                            {
                                if (!sensor.Value.HasValue) continue;
                                float val = sensor.Value.Value;
                                if (!float.IsFinite(val)) continue;

                                if (sensor.SensorType == SensorType.Load &&
                                    (sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase) ||
                                     sensor.Name.Contains("D3D 3D", StringComparison.OrdinalIgnoreCase)))
                                {
                                    snap.GpuLoadPercent = Math.Clamp(val, 0, 100);
                                }
                                else if (sensor.SensorType == SensorType.Temperature &&
                                         val > 5 && val < 120 &&
                                         !IsNonActualTemperatureSensor(sensor.Name))
                                {
                                    string sName = sensor.Name;
                                    bool isHotSpot = sName.Contains("Hot Spot", StringComparison.OrdinalIgnoreCase);
                                    bool isMem = sName.Contains("Memory", StringComparison.OrdinalIgnoreCase);
                                    int rank = (sName.Contains("GPU Core", StringComparison.OrdinalIgnoreCase) ||
                                                (sName.Contains("Core", StringComparison.OrdinalIgnoreCase) && !isHotSpot)) ? 3
                                             : ((sName.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                                                 sName.Contains("GPU", StringComparison.OrdinalIgnoreCase)) && !isHotSpot && !isMem) ? 2
                                             : 1;
                                    if (rank > bestGpuTempRank)
                                    {
                                        bestGpuTempRank = rank;
                                        bestGpuTemp = val;
                                    }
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

                            if (bestGpuTemp.HasValue)
                                snap.GpuTempC = bestGpuTemp.Value;
                        }
                        else if (hw.HardwareType == HardwareType.Storage)
                        {
                            int bestStorageRank = -1;
                            double? bestStorageTemp = null;
                            foreach (var sensor in hw.Sensors)
                            {
                                if (sensor.SensorType != SensorType.Temperature || !sensor.Value.HasValue) continue;
                                if (IsNonActualTemperatureSensor(sensor.Name)) continue;

                                float val = sensor.Value.Value;
                                if (!float.IsFinite(val) || val <= 5 || val >= 95) continue;

                                string sName = sensor.Name.Trim();
                                int rank = sName.Contains("Composite", StringComparison.OrdinalIgnoreCase) ||
                                           sName.Equals("Temperature", StringComparison.OrdinalIgnoreCase) ? 3
                                         : sName.Contains("Temperature 1", StringComparison.OrdinalIgnoreCase) ||
                                           sName.Contains("Assembly", StringComparison.OrdinalIgnoreCase) ? 2
                                         : 1;
                                if (rank > bestStorageRank)
                                {
                                    bestStorageRank = rank;
                                    bestStorageTemp = val;
                                }
                            }
                            if (bestStorageTemp.HasValue)
                                storageTemps.Add(bestStorageTemp.Value);
                        }
                    }
                }
                catch { }
            }
        }

        // Fallback CPU load via PerformanceCounter BEFORE thermal zone filtering so idle CPU load is accurate
        if (snap.CpuLoadPercent <= 0.01 && _cpuFallbackCounter != null)
        {
            try { snap.CpuLoadPercent = Math.Clamp(_cpuFallbackCounter.NextValue(), 0, 100); } catch { }
        }

        // Multi-layer zero-driver CPU temperature fallback cascade (Motherboard EC -> Windows ThermalZoneInformation -> ACPI WMI)
        if (!snap.CpuTempC.HasValue && moboCpuTempFallback.HasValue)
        {
            snap.CpuTempC = moboCpuTempFallback;
            _lastCpuTempSource = "EC";
        }
        if (!snap.CpuTempC.HasValue)
        {
            snap.CpuTempC = TryReadThermalZonePerfTempC(snap.CpuLoadPercent);
            if (snap.CpuTempC.HasValue) _lastCpuTempSource = "ACPI";
        }
        if (!snap.CpuTempC.HasValue)
        {
            snap.CpuTempC = TryReadAcpiThermalZoneTempC(snap.CpuLoadPercent);
            if (snap.CpuTempC.HasValue) _lastCpuTempSource = "ACPI";
        }

        // 3-sample median smoothing to reject isolated 1-tick spikes
        if (snap.CpuTempC.HasValue)
            snap.CpuTempC = SmoothMedian3(_cpuTempWindow, snap.CpuTempC.Value);
        if (snap.GpuTempC.HasValue)
            snap.GpuTempC = SmoothMedian3(_gpuTempWindow, snap.GpuTempC.Value);

        // Zero-driver CPU Clock MHz fallback via Win32_PerfFormattedData_Counters_ProcessorInformation
        if (snap.CpuClockMhz <= 10 || snap.Cores.Any(c => c.ClockMhz <= 10))
            PopulateFallbackCpuClocks(snap);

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
        if (_warmupSamplesRemaining > 0)
        {
            _warmupSamplesRemaining--;
            return;
        }

        bool es = LocalizationService.Instance.IsSpanish;

        if (IsSustained("cpu_temp", m.CpuTempC.HasValue && m.CpuTempC.Value >= _prefs.AlertTempC, 5.0))
            RaiseAlert("cpu_temp", es ? $"⚠ Temperatura CPU alta: {m.CpuTempC:F0}°C ({_lastCpuTempSource})" : $"⚠ High CPU Temp: {m.CpuTempC:F0}°C ({_lastCpuTempSource})");

        if (IsSustained("gpu_temp", m.GpuTempC.HasValue && m.GpuTempC.Value >= _prefs.AlertTempC, 5.0))
            RaiseAlert("gpu_temp", es ? $"⚠ Temperatura GPU alta: {m.GpuTempC:F0}°C" : $"⚠ High GPU Temp: {m.GpuTempC:F0}°C");

        if (IsSustained("cpu_pct", m.CpuLoadPercent >= _prefs.AlertCpuPct, 5.0))
            RaiseAlert("cpu_pct", es ? $"⚠ Uso de CPU alto: {m.CpuLoadPercent:F0}%" : $"⚠ High CPU Usage: {m.CpuLoadPercent:F0}%");

        if (IsSustained("gpu_pct", m.GpuLoadPercent >= _prefs.AlertGpuPct, 5.0))
            RaiseAlert("gpu_pct", es ? $"⚠ Uso de GPU alto: {m.GpuLoadPercent:F0}%" : $"⚠ High GPU Usage: {m.GpuLoadPercent:F0}%");

        if (IsSustained("ram_pct", m.RamPercent >= _prefs.AlertRamPct, 5.0))
            RaiseAlert("ram_pct", es ? $"⚠ Uso de RAM alto: {m.RamPercent:F0}%" : $"⚠ High RAM Usage: {m.RamPercent:F0}%");

        foreach (var drive in m.Drives)
        {
            double freePct = 100.0 - drive.UsedPercent;
            if (freePct <= _prefs.AlertDiskFreePct)
                RaiseAlert($"disk_{drive.Mount}", es ? $"⚠ Poco espacio en {drive.Mount}: {freePct:F0}% libre" : $"⚠ Low disk space on {drive.Mount}: {freePct:F0}% free");
        }
    }

    private bool IsSustained(string key, bool conditionMet, double requiredSeconds = 5.0)
    {
        if (!conditionMet)
        {
            _alertConditionStartUtc.Remove(key);
            return false;
        }
        var now = DateTime.UtcNow;
        if (!_alertConditionStartUtc.TryGetValue(key, out var since))
        {
            _alertConditionStartUtc[key] = now;
            return false;
        }
        return (now - since).TotalSeconds >= requiredSeconds;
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

    private static bool IsNonActualTemperatureSensor(string name) =>
        name.Contains("Distance", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("TjMax", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Warning", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Critical", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Limit", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Alarm", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Target", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Offset", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Resolution", StringComparison.OrdinalIgnoreCase);

    private static double SmoothMedian3(Queue<double> window, double sample)
    {
        window.Enqueue(sample);
        while (window.Count > 3)
            window.Dequeue();

        if (window.Count == 1)
            return sample;

        if (window.Count == 2)
        {
            using var e = window.GetEnumerator();
            e.MoveNext();
            double a = e.Current;
            e.MoveNext();
            double b = e.Current;
            // Hold off a sudden 1-tick upward jump until confirmed by a third sample
            return (b - a > 18.0) ? a : (a + b) * 0.5;
        }

        Span<double> arr = stackalloc double[3];
        int i = 0;
        foreach (double v in window)
        {
            if (i < 3) arr[i++] = v;
        }
        arr.Sort();
        return arr[1];
    }

    private double? TryReadThermalZonePerfTempC(double cpuLoadPercent)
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
            return PickBestThermalZoneTemp(candidates, cpuLoadPercent);
        }
        catch
        {
            _thermalPerfUnavailable = true;
            return null;
        }
    }

    private double? TryReadAcpiThermalZoneTempC(double cpuLoadPercent)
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
            return PickBestThermalZoneTemp(candidates, cpuLoadPercent);
        }
        catch
        {
            _acpiWmiUnavailable = true;
            return null;
        }
    }

    private static double? PickBestThermalZoneTemp(List<(string Name, double TempC)> candidates, double cpuLoadPercent)
    {
        if (candidates.Count == 0) return null;

        static bool IsNonCpuZone(string n) =>
            n.Contains("BAT", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("CHG", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("SKN", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("SKIN", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("GFX", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("GPU", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("AMB", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("PCH", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("VRM", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("MEM", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("DIMM", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("SSD", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("NVME", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("WIFI", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("WLAN", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("WWAN", StringComparison.OrdinalIgnoreCase);

        static bool IsTripPointSentinel(double t) =>
            Math.Abs(t - 27.85) <= 0.25 ||
            Math.Abs(t - 95.05) <= 0.25 ||
            Math.Abs(t - 100.05) <= 0.25 ||
            Math.Abs(t - 105.05) <= 0.25;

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

        // Ignore static Kelvin trip-point / placeholder constants whenever another zone exists
        var noSentinels = filtered.Where(c => !IsTripPointSentinel(c.TempC)).ToList();
        if (noSentinels.Count > 0)
            filtered = noSentinels;

        // Reject virtual DPTF/ACPI zones pinned >= 88°C while CPU is idle/light (< 45%) if a normal zone exists
        if (cpuLoadPercent < 45.0 && filtered.Any(c => c.TempC < 82.0))
        {
            var plausible = filtered.Where(c => c.TempC < 88.0).ToList();
            if (plausible.Count > 0)
                filtered = plausible;
        }

        var active = filtered.Where(c => c.TempC > 28.5).ToList();
        var pool = active.Count > 0 ? active : filtered;

        int maxPriority = pool.Max(c => CpuZonePriority(c.Name));
        var topGroup = pool
            .Where(c => CpuZonePriority(c.Name) == maxPriority)
            .OrderBy(c => c.TempC)
            .ToList();

        return topGroup[topGroup.Count / 2].TempC;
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
