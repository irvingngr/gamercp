using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using GamerCP.Models;

namespace GamerCP.Services;

/// <summary>
/// Queries comprehensive system hardware specifications (CPU, active/integrated GPUs with true 64-bit VRAM,
/// individual RAM DIMM modules, Motherboard/BIOS, Storage/NVMe/SSD drives, OS, Network, Audio).
/// Uses DXGI (IDXGIAdapter1) + Display Class Registry qwMemorySize to bypass Win32_VideoController's 4 GB uint32 cap.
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

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public UIntPtr DedicatedVideoMemory;
        public UIntPtr DedicatedSystemMemory;
        public UIntPtr SharedSystemMemory;
        public long AdapterLuid;
        public uint Flags;
    }

    [ComImport]
    [Guid("770aae78-f26f-4dba-a829-253c83d1b387")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIFactory1
    {
        int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
        int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
        int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
        int GetParent(ref Guid riid, out IntPtr ppParent);
        int EnumAdapters(uint Adapter, out IntPtr ppAdapter);
        int MakeWindowAssociation(IntPtr WindowHandle, uint Flags);
        int GetWindowAssociation(out IntPtr pWindowHandle);
        int CreateSwapChain(IntPtr pDevice, IntPtr pDesc, out IntPtr ppSwapChain);
        int CreateSoftwareAdapter(IntPtr Module, out IntPtr ppAdapter);
        int EnumAdapters1(uint Adapter, out IDXGIAdapter1 ppAdapter);
        bool IsCurrent();
    }

    [ComImport]
    [Guid("29038f61-3839-4626-91fd-086879011a05")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter1
    {
        int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
        int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
        int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
        int GetParent(ref Guid riid, out IntPtr ppParent);
        int EnumOutputs(uint Output, out IntPtr ppOutput);
        int GetDesc(IntPtr pDesc);
        int CheckInterfaceSupport(ref Guid InterfaceName, out long pUMDVersion);
        int GetDesc1(out DXGI_ADAPTER_DESC1 pDesc);
    }

    private static Dictionary<string, ulong> QueryTrueGpuVramMap()
    {
        var map = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);

        // 1. Primary source: DXGI 1.1 DedicatedVideoMemory (exact 64-bit VRAM reported by WDDM)
        try
        {
            Guid factoryGuid = new("770aae78-f26f-4dba-a829-253c83d1b387");
            if (CreateDXGIFactory1(ref factoryGuid, out IntPtr factoryPtr) == 0 && factoryPtr != IntPtr.Zero)
            {
                try
                {
                    var factory = (IDXGIFactory1)Marshal.GetObjectForIUnknown(factoryPtr);
                    uint i = 0;
                    while (factory.EnumAdapters1(i++, out IDXGIAdapter1 adapter) == 0 && adapter != null)
                    {
                        try
                        {
                            if (adapter.GetDesc1(out var desc) == 0 && !string.IsNullOrWhiteSpace(desc.Description))
                            {
                                ulong vram = desc.DedicatedVideoMemory.ToUInt64();
                                string name = desc.Description.Trim();
                                if (!map.TryGetValue(name, out ulong existing) || vram > existing)
                                    map[name] = vram;
                            }
                        }
                        finally { Marshal.ReleaseComObject(adapter); }
                    }
                }
                finally { Marshal.Release(factoryPtr); }
            }
        }
        catch { }

        // 2. Fallback / Supplement: Display Adapter Registry 64-bit qwMemorySize
        try
        {
            const string displayClassKey = @"SYSTEM\ControlSet001\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            using var classKey = Registry.LocalMachine.OpenSubKey(displayClassKey);
            if (classKey != null)
            {
                foreach (var subName in classKey.GetSubKeyNames())
                {
                    if (!subName.All(char.IsDigit)) continue;
                    using var sub = classKey.OpenSubKey(subName);
                    if (sub == null) continue;

                    string? driverDesc = sub.GetValue("DriverDesc")?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(driverDesc)) continue;

                    object? qwObj = sub.GetValue("HardwareInformation.qwMemorySize");
                    if (qwObj != null && ulong.TryParse(qwObj.ToString(), out ulong qwBytes) && qwBytes > 0)
                    {
                        if (!map.TryGetValue(driverDesc, out ulong existing) || qwBytes > existing)
                            map[driverDesc] = qwBytes;
                    }
                }
            }
        }
        catch { }

        return map;
    }

    public static Task<MyRigInfo> CollectRigInfoAsync() => Task.Run(CollectRigInfo);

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

        // 4. GPUs (Discrete & Integrated) with true 64-bit DXGI/Registry VRAM
        var trueVramMap = QueryTrueGpuVramMap();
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

                ulong vramBytes = 0;
                if (!trueVramMap.TryGetValue(name, out vramBytes))
                {
                    // Try partial match if WMI vs DXGI naming differs slightly
                    var match = trueVramMap.FirstOrDefault(kv =>
                        kv.Key.Contains(name, StringComparison.OrdinalIgnoreCase) ||
                        name.Contains(kv.Key, StringComparison.OrdinalIgnoreCase));
                    vramBytes = match.Value;
                }

                if (vramBytes == 0 && obj["AdapterRAM"] != null && ulong.TryParse(obj["AdapterRAM"].ToString(), out ulong wmiBytes))
                    vramBytes = wmiBytes;

                string vramText = "Shared / N/A";
                if (vramBytes > 0)
                {
                    double gb = vramBytes / (1024.0 * 1024.0 * 1024.0);
                    vramText = gb >= 1.0 ? $"{gb:F0} GB" : $"{vramBytes / (1024.0 * 1024.0):F0} MB";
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
            using var netSearcher = new ManagementObjectSearcher("SELECT Name FROM Win32_NetworkAdapter WHERE PhysicalAdapter = True");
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
