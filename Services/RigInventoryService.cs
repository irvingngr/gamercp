using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using GamerCP.Models;

namespace GamerCP.Services;

/// <summary>
/// Queries comprehensive system hardware specifications (CPU, active/integrated GPUs,
/// individual RAM DIMM modules, Motherboard/BIOS, Storage/NVMe/SSD drives, OS, Network, Audio)
/// via WMI once and formats a shareable rig spec sheet.
/// </summary>
public static class RigInventoryService
{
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

    public static Task<MyRigInfo> CollectRigInfoAsync()
    {
        return Task.Run(CollectRigInfo);
    }

    public static MyRigInfo CollectRigInfo()
    {
        var rig = new MyRigInfo();

        // 1. Operating System
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Caption, Version, BuildNumber, OSArchitecture FROM Win32_OperatingSystem");
            foreach (ManagementObject obj in searcher.Get())
            {
                rig.OsName = obj["Caption"]?.ToString()?.Trim() ?? rig.OsName;
                string ver = obj["Version"]?.ToString()?.Trim() ?? "";
                string bld = obj["BuildNumber"]?.ToString()?.Trim() ?? "";
                rig.OsBuild = string.IsNullOrEmpty(bld) ? ver : $"Build {bld} ({ver})";
                rig.OsArchitecture = obj["OSArchitecture"]?.ToString()?.Trim() ?? rig.OsArchitecture;
                break;
            }
        }
        catch { }

        // 2. Motherboard & BIOS
        try
        {
            using var boardSearcher = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard");
            foreach (ManagementObject obj in boardSearcher.Get())
            {
                rig.MotherboardVendor = obj["Manufacturer"]?.ToString()?.Trim() ?? "Unknown";
                rig.MotherboardModel = obj["Product"]?.ToString()?.Trim() ?? "Unknown";
                break;
            }
        }
        catch { }

        try
        {
            using var biosSearcher = new ManagementObjectSearcher("SELECT Manufacturer, SMBIOSBIOSVersion FROM Win32_BIOS");
            foreach (ManagementObject obj in biosSearcher.Get())
            {
                string mfg = obj["Manufacturer"]?.ToString()?.Trim() ?? "";
                string ver = obj["SMBIOSBIOSVersion"]?.ToString()?.Trim() ?? "";
                rig.BiosInfo = $"{mfg} {ver}".Trim();
                break;
            }
        }
        catch { }

        // 3. Processor (CPU)
        try
        {
            using var cpuSearcher = new ManagementObjectSearcher("SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, SocketDesignation FROM Win32_Processor");
            foreach (ManagementObject obj in cpuSearcher.Get())
            {
                rig.CpuName = obj["Name"]?.ToString()?.Trim() ?? "Unknown CPU";
                rig.CpuManufacturer = obj["Manufacturer"]?.ToString()?.Trim() ?? "";
                string cores = obj["NumberOfCores"]?.ToString() ?? "?";
                string threads = obj["NumberOfLogicalProcessors"]?.ToString() ?? "?";
                string maxMhz = obj["MaxClockSpeed"]?.ToString() ?? "";
                string socket = obj["SocketDesignation"]?.ToString()?.Trim() ?? "";
                rig.CpuDetails = $"{cores} Cores / {threads} Threads" +
                                 (string.IsNullOrEmpty(maxMhz) ? "" : $" · Boost {maxMhz} MHz") +
                                 (string.IsNullOrEmpty(socket) ? "" : $" · Socket {socket}");
                break;
            }
        }
        catch { }

        // 4. GPUs (Discrete & Integrated)
        try
        {
            using var gpuSearcher = new ManagementObjectSearcher("SELECT Name, AdapterCompatibility, AdapterRAM, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate, Status FROM Win32_VideoController");
            foreach (ManagementObject obj in gpuSearcher.Get())
            {
                string name = obj["Name"]?.ToString()?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name)) continue;

                string vendor = obj["AdapterCompatibility"]?.ToString()?.Trim() ?? "";
                string drv = obj["DriverVersion"]?.ToString()?.Trim() ?? "—";
                string w = obj["CurrentHorizontalResolution"]?.ToString() ?? "";
                string h = obj["CurrentVerticalResolution"]?.ToString() ?? "";
                string hz = obj["CurrentRefreshRate"]?.ToString() ?? "";

                string vramText = "Shared / N/A";
                if (obj["AdapterRAM"] != null && ulong.TryParse(obj["AdapterRAM"].ToString(), out ulong ramBytes) && ramBytes > 0)
                {
                    double gb = ramBytes / (1024.0 * 1024.0 * 1024.0);
                    vramText = gb >= 1.0 ? $"{gb:F1} GB" : $"{ramBytes / (1024.0 * 1024.0):F0} MB";
                }

                bool isDiscrete = name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                                  name.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
                                  name.Contains("RTX", StringComparison.OrdinalIgnoreCase) ||
                                  name.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase) ||
                                  name.Contains("Arc ", StringComparison.OrdinalIgnoreCase);

                string disp = !string.IsNullOrEmpty(w) && !string.IsNullOrEmpty(h)
                    ? $"{w}x{h}" + (!string.IsNullOrEmpty(hz) ? $" @ {hz}Hz" : "")
                    : (obj["Status"]?.ToString() ?? "Ready");

                rig.Gpus.Add(new RigGpuItem
                {
                    Name = name,
                    Vendor = vendor,
                    RoleBadge = isDiscrete ? "Dedicated GPU" : "Integrated / Display",
                    VramText = vramText,
                    DriverVersion = drv,
                    DisplayInfo = disp
                });
            }
        }
        catch { }

        // 5. Physical RAM Modules
        ulong totalBytes = 0;
        try
        {
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem))
                totalBytes = mem.ullTotalPhys;
        }
        catch { }

        try
        {
            using var ramSearcher = new ManagementObjectSearcher("SELECT DeviceLocator, Manufacturer, PartNumber, Capacity, ConfiguredClockSpeed, Speed, SMBIOSMemoryType FROM Win32_PhysicalMemory");
            int idx = 1;
            foreach (ManagementObject obj in ramSearcher.Get())
            {
                ulong capBytes = obj["Capacity"] != null && ulong.TryParse(obj["Capacity"].ToString(), out ulong c) ? c : 0;
                double capGb = capBytes / (1024.0 * 1024.0 * 1024.0);
                string slot = obj["DeviceLocator"]?.ToString()?.Trim() ?? $"Slot {idx}";
                string mfg = obj["Manufacturer"]?.ToString()?.Trim() ?? "Unknown";
                string part = obj["PartNumber"]?.ToString()?.Trim() ?? "";
                string speed = (obj["ConfiguredClockSpeed"] ?? obj["Speed"])?.ToString() ?? "";
                string ddr = ResolveDdrLabel(obj["SMBIOSMemoryType"]);

                rig.RamModules.Add(new RigRamModuleItem
                {
                    Slot = slot,
                    Manufacturer = mfg,
                    PartNumber = part,
                    CapacityText = capGb > 0 ? $"{capGb:F0} GB {ddr}".Trim() : "Unknown",
                    SpeedText = !string.IsNullOrEmpty(speed) ? $"{speed} MT/s" : "—"
                });
                idx++;
            }
        }
        catch { }

        double totalGb = totalBytes / (1024.0 * 1024.0 * 1024.0);
        rig.TotalRamSummary = $"{totalGb:F1} GB ({rig.RamModules.Count} stick{(rig.RamModules.Count == 1 ? "" : "s")})";

        // 6. Storage Drives (Physical Disks / SSDs / NVMe)
        try
        {
            using var diskSearcher = new ManagementObjectSearcher("SELECT Model, Manufacturer, InterfaceType, MediaType, Size, PNPDeviceID FROM Win32_DiskDrive");
            foreach (ManagementObject obj in diskSearcher.Get())
            {
                string model = obj["Model"]?.ToString()?.Trim() ?? "Unknown Disk";
                string iface = obj["InterfaceType"]?.ToString()?.Trim() ?? "Disk";
                string pnp = obj["PNPDeviceID"]?.ToString() ?? "";
                string media = obj["MediaType"]?.ToString() ?? "";
                ulong sizeBytes = obj["Size"] != null && ulong.TryParse(obj["Size"].ToString(), out ulong s) ? s : 0;
                double gb = sizeBytes / (1024.0 * 1024.0 * 1024.0);
                string capStr = gb >= 1000 ? $"{gb / 1000.0:F2} TB" : $"{gb:F0} GB";

                bool isNvme = pnp.Contains("NVME", StringComparison.OrdinalIgnoreCase) || model.Contains("NVMe", StringComparison.OrdinalIgnoreCase);
                bool isSsd = isNvme || model.Contains("SSD", StringComparison.OrdinalIgnoreCase) || media.Contains("Solid", StringComparison.OrdinalIgnoreCase);
                string badge = isNvme ? "NVMe SSD" : (isSsd ? "SSD" : (iface.Equals("USB", StringComparison.OrdinalIgnoreCase) ? "USB" : "Drive"));

                rig.StorageDrives.Add(new RigStorageDriveItem
                {
                    Model = model,
                    Manufacturer = obj["Manufacturer"]?.ToString()?.Trim() ?? "",
                    InterfaceType = isNvme ? "NVMe PCIe" : iface,
                    MediaBadge = badge,
                    CapacityText = capStr
                });
            }
        }
        catch { }

        // 7. Network & Audio
        try
        {
            using var netSearcher = new ManagementObjectSearcher("SELECT Name, NetConnectionStatus FROM Win32_NetworkAdapter WHERE PhysicalAdapter = True");
            foreach (ManagementObject obj in netSearcher.Get())
            {
                string name = obj["Name"]?.ToString()?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(name) && !name.Contains("Virtual", StringComparison.OrdinalIgnoreCase))
                    rig.NetworkAdapters.Add(name);
            }
        }
        catch { }

        try
        {
            using var sndSearcher = new ManagementObjectSearcher("SELECT Name FROM Win32_SoundDevice");
            foreach (ManagementObject obj in sndSearcher.Get())
            {
                string name = obj["Name"]?.ToString()?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(name))
                    rig.AudioDevices.Add(name);
            }
        }
        catch { }

        return rig;
    }

    public static string FormatSpecsText(MyRigInfo rig)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== Gamer CP — My Rig ({rig.ComputerName}) ===");
        sb.AppendLine($"OS: {rig.OsName} {rig.OsBuild} ({rig.OsArchitecture})");
        sb.AppendLine($"Motherboard: {rig.MotherboardVendor} {rig.MotherboardModel} ({rig.BiosInfo})");
        sb.AppendLine($"CPU: {rig.CpuName} ({rig.CpuDetails})");
        sb.AppendLine($"RAM: {rig.TotalRamSummary}");
        foreach (var r in rig.RamModules)
            sb.AppendLine($"  - [{r.Slot}] {r.Summary}");
        foreach (var g in rig.Gpus)
            sb.AppendLine($"GPU ({g.RoleBadge}): {g.Name} | VRAM: {g.VramText} | Driver: {g.DriverVersion}");
        foreach (var d in rig.StorageDrives)
            sb.AppendLine($"Storage ({d.MediaBadge}): {d.Model} — {d.CapacityText}");
        return sb.ToString();
    }

    private static string ResolveDdrLabel(object? smbiosType)
    {
        if (smbiosType == null || !int.TryParse(smbiosType.ToString(), out int code)) return string.Empty;
        return code switch
        {
            20 => "DDR",
            21 => "DDR2",
            24 => "DDR3",
            26 => "DDR4",
            34 => "DDR5",
            _ => string.Empty
        };
    }
}
