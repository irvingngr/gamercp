namespace GamerCP.Models;

public class RigGpuItem
{
    public string Name { get; set; } = string.Empty;
    public string Vendor { get; set; } = string.Empty;
    public string RoleBadge { get; set; } = "GPU";
    public string VramText { get; set; } = "—";
    public string DriverVersion { get; set; } = "—";
    public string DisplayInfo { get; set; } = string.Empty;
}

public class RigRamModuleItem
{
    public string Slot { get; set; } = string.Empty;
    public string Manufacturer { get; set; } = string.Empty;
    public string PartNumber { get; set; } = string.Empty;
    public string CapacityText { get; set; } = string.Empty;
    public string SpeedText { get; set; } = string.Empty;
    public string Summary => $"{Manufacturer} {(string.IsNullOrWhiteSpace(PartNumber) ? "" : PartNumber + " · ")}{CapacityText} @ {SpeedText}";
}

public class RigStorageDriveItem
{
    public string Model { get; set; } = string.Empty;
    public string Manufacturer { get; set; } = string.Empty;
    public string InterfaceType { get; set; } = string.Empty;
    public string MediaBadge { get; set; } = "DISK";
    public string CapacityText { get; set; } = string.Empty;
    public string Summary => $"{InterfaceType} · {CapacityText}";
}

public class MyRigInfo
{
    public string OsName { get; set; } = Environment.OSVersion.VersionString;
    public string OsBuild { get; set; } = string.Empty;
    public string OsArchitecture { get; set; } = Environment.Is64BitOperatingSystem ? "64-bit (x64)" : "32-bit";
    public string ComputerName { get; set; } = Environment.MachineName;

    public string MotherboardVendor { get; set; } = "Unknown";
    public string MotherboardModel { get; set; } = "Unknown";
    public string BiosInfo { get; set; } = string.Empty;

    public string CpuName { get; set; } = "Detecting...";
    public string CpuManufacturer { get; set; } = string.Empty;
    public string CpuDetails { get; set; } = string.Empty;

    public string TotalRamSummary { get; set; } = string.Empty;
    public List<RigGpuItem> Gpus { get; set; } = new();
    public List<RigRamModuleItem> RamModules { get; set; } = new();
    public List<RigStorageDriveItem> StorageDrives { get; set; } = new();
    public List<string> NetworkAdapters { get; set; } = new();
    public List<string> AudioDevices { get; set; } = new();

    // Concise sidebar MY RIG card fields
    public string SidebarCpu { get; set; } = "—";
    public string SidebarCpuTooltip { get; set; } = "—";
    public string SidebarGpu { get; set; } = "—";
    public string SidebarGpuTooltip { get; set; } = "—";
    public string SidebarRam { get; set; } = "—";
    public string SidebarRamTooltip { get; set; } = "—";
    public string SidebarStorage { get; set; } = "—";
    public string SidebarStorageTooltip { get; set; } = "—";
}
