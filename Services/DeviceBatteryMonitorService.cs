using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace GamerCP.Services;

public sealed class ConnectedBatteryInfo
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    /// <summary>system | controller | headset | mouse | keyboard | peripheral</summary>
    public string Type { get; init; } = "peripheral";
    public int Percentage { get; init; } = -1;
    public bool IsCharging { get; init; }
    public bool IsAcOnline { get; init; }
}

/// <summary>
/// Multi-layer native Windows battery monitor for laptop + connected wireless/Bluetooth/HID peripherals
/// (Xbox XInput, Sony DualSense/DualShock 4, Logitech/Astro HID++ 2.0, Windows Battery Class,
/// Bluetooth PnP DEVPKEY_Device_BatteryPercentage, and HID Battery Strength/Power Usage reports).
/// Runs asynchronously in the background so System Tray hover and context menu rendering never blocks.
/// </summary>
public sealed class DeviceBatteryMonitorService : IDisposable
{
    private readonly object _cacheLock = new();
    private List<ConnectedBatteryInfo> _cached = new();
    private CancellationTokenSource? _cts;
    private Task? _pollTask;
    private bool _disposed;

    public event Action<IReadOnlyList<ConnectedBatteryInfo>>? BatteriesUpdated;

    public void Start()
    {
        if (_cts != null || _disposed) return;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _pollTask = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var list = QueryAllBatteries();
                    lock (_cacheLock)
                    {
                        _cached = list;
                    }
                    BatteriesUpdated?.Invoke(list);
                }
                catch
                {
                    // Never crash background battery polling
                }

                try { await Task.Delay(TimeSpan.FromSeconds(12), token); }
                catch (OperationCanceledException) { break; }
            }
        }, token);
    }

    public IReadOnlyList<ConnectedBatteryInfo> GetCachedBatteries()
    {
        lock (_cacheLock)
        {
            return _cached.Count > 0 ? _cached.ToList() : Array.Empty<ConnectedBatteryInfo>();
        }
    }

    public void TriggerRefreshAsync()
    {
        if (_disposed) return;
        _ = Task.Run(() =>
        {
            try
            {
                var list = QueryAllBatteries();
                lock (_cacheLock)
                {
                    _cached = list;
                }
                BatteriesUpdated?.Invoke(list);
            }
            catch { }
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts?.Cancel(); } catch { }
        try { _cts?.Dispose(); } catch { }
        _cts = null;
    }

    // ==================== MULTI-LAYER BATTERY DISCOVERY ====================

    private static List<ConnectedBatteryInfo> QueryAllBatteries()
    {
        var result = new List<ConnectedBatteryInfo>();

        // 1. System / Laptop Battery
        try { QuerySystemBattery(result); } catch { }

        // 2. XInput Wireless Controllers & Headsets
        try { QueryXInputBatteries(result); } catch { }

        // 3. Sony DualSense / DualShock 4 & Logitech / Astro HID++ 2.0 Wireless Devices
        try { QuerySonyAndHidppBatteries(result); } catch { }

        // 4. Windows Battery Class Devices (HID Battery Minidriver / BLE / Wireless Receiver)
        try { QueryBatteryClassDevices(result); } catch { }

        // 5. Connected Bluetooth / Wireless PnP Devices with DEVPKEY_Device_BatteryPercentage
        try { QueryPnpBatteryDevices(result); } catch { }

        // 6. Generic HID Battery Strength / Power Device Usage (0x06/0x20, 0x85/0x64..0x68)
        try { QueryGenericHidBatteries(result); } catch { }

        return result;
    }

    private static void QuerySystemBattery(List<ConnectedBatteryInfo> result)
    {
        if (GetSystemPowerStatus(out var sps) && sps.BatteryFlag != 128 && sps.BatteryLifePercent <= 100)
        {
            result.Add(new ConnectedBatteryInfo
            {
                Id = "system-battery",
                Name = "System Battery",
                Type = "system",
                Percentage = sps.BatteryLifePercent,
                IsCharging = (sps.BatteryFlag & 8) != 0,
                IsAcOnline = sps.ACLineStatus == 1
            });
        }
    }

    private static void QueryXInputBatteries(List<ConnectedBatteryInfo> result)
    {
        IntPtr hXInput = IntPtr.Zero;
        if (!NativeLibrary.TryLoad("Xinput1_4.dll", out hXInput))
            NativeLibrary.TryLoad("Xinput9_1_0.dll", out hXInput);
        if (hXInput == IntPtr.Zero) return;

        try
        {
            if (!NativeLibrary.TryGetExport(hXInput, "XInputGetState", out var pGetState) ||
                !NativeLibrary.TryGetExport(hXInput, "XInputGetBatteryInformation", out var pGetBattery))
                return;

            var getState = Marshal.GetDelegateForFunctionPointer<XInputGetStateDelegate>(pGetState);
            var getBattery = Marshal.GetDelegateForFunctionPointer<XInputGetBatteryDelegate>(pGetBattery);

            for (uint userIdx = 0; userIdx < 4; userIdx++)
            {
                if (getState(userIdx, out _) != 0) continue;

                if (getBattery(userIdx, 0x00 /* GAMEPAD */, out var bi) == 0 && bi.BatteryType != 0x00)
                {
                    int pct = -1;
                    bool charging = false;
                    if (bi.BatteryType == 0x01 /* WIRED */)
                    {
                        pct = 100;
                        charging = true;
                    }
                    else if (bi.BatteryType == 0x02 || bi.BatteryType == 0x03)
                    {
                        pct = bi.BatteryLevel switch
                        {
                            0 => 10,
                            1 => 30,
                            2 => 65,
                            3 => 100,
                            _ => -1
                        };
                    }

                    if (pct >= 0)
                    {
                        AddUniqueBattery(result, new ConnectedBatteryInfo
                        {
                            Id = $"xinput-pad-{userIdx}",
                            Name = $"Xbox Controller #{userIdx + 1}",
                            Type = "controller",
                            Percentage = pct,
                            IsCharging = charging,
                            IsAcOnline = charging
                        });
                    }
                }

                if (getBattery(userIdx, 0x01 /* HEADSET */, out var hi) == 0 &&
                    (hi.BatteryType == 0x02 || hi.BatteryType == 0x03))
                {
                    int pct = hi.BatteryLevel switch
                    {
                        0 => 10,
                        1 => 30,
                        2 => 65,
                        3 => 100,
                        _ => -1
                    };
                    if (pct >= 0)
                    {
                        AddUniqueBattery(result, new ConnectedBatteryInfo
                        {
                            Id = $"xinput-hs-{userIdx}",
                            Name = $"Xbox Headset #{userIdx + 1}",
                            Type = "headset",
                            Percentage = pct
                        });
                    }
                }
            }
        }
        finally
        {
            NativeLibrary.Free(hXInput);
        }
    }

    private static void QuerySonyAndHidppBatteries(List<ConnectedBatteryInfo> result)
    {
        HidD_GetHidGuid(out var hidGuid);
        IntPtr hHidInfo = SetupDiGetClassDevsW(ref hidGuid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (hHidInfo == INVALID_HANDLE_VALUE) return;

        try
        {
            var ifData = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (uint idx = 0; SetupDiEnumDeviceInterfaces(hHidInfo, IntPtr.Zero, ref hidGuid, idx, ref ifData); idx++)
            {
                if (!TryGetInterfaceDetail(hHidInfo, ref ifData, out string devPath, out var devData))
                    continue;

                // Fast metadata-only open first (supports Windows 11 Bluetooth HID paths & third-party PS4 VIDs)
                IntPtr hMeta = CreateFileW(devPath, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                if (hMeta == INVALID_HANDLE_VALUE) continue;

                bool hasAttrs;
                bool hasCaps = false;
                var attrs = new HIDD_ATTRIBUTES { Size = (uint)Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                HIDP_CAPS caps = default;
                string devName;

                try
                {
                    hasAttrs = HidD_GetAttributes(hMeta, ref attrs);
                    if (HidD_GetPreparsedData(hMeta, out var prep) && prep != IntPtr.Zero)
                    {
                        try { hasCaps = HidP_GetCaps(prep, out caps) == HIDP_STATUS_SUCCESS; }
                        finally { HidD_FreePreparsedData(prep); }
                    }
                    devName = GetHidProductString(hMeta);
                }
                finally
                {
                    CloseHandle(hMeta);
                }

                if (!hasAttrs || !hasCaps) continue;
                if (string.IsNullOrWhiteSpace(devName))
                    devName = ResolveParentUsbName(devData.DevInst);

                string nameLow = devName.ToLowerInvariant();
                bool isGamepad = caps.UsagePage == 0x01 && (caps.Usage == 0x05 || caps.Usage == 0x04);
                bool isDS5 = attrs.VendorID == 0x054C && (attrs.ProductID == 0x0CE6 || attrs.ProductID == 0x0DF2);
                bool isOfficialDS4 = attrs.VendorID == 0x054C && (attrs.ProductID == 0x05C4 || attrs.ProductID == 0x09CC || attrs.ProductID == 0x0BA0);
                bool isKnownThirdPartyPs4Vid = attrs.VendorID is
                    0x0F0D or 0x146B or 0x1532 or 0x20D6 or 0x2563 or 0x7545 or
                    0x0C12 or 0x11C0 or 0x2C22 or 0x0E6F or 0x24C6;
                bool isGenericPS4 = isGamepad && caps.InputReportByteLength >= 64 && !isDS5 && !isOfficialDS4 &&
                    (attrs.VendorID == 0x054C ||
                     nameLow.Contains("wireless controller") ||
                     nameLow.Contains("dualshock") ||
                     nameLow.Contains("ps4") ||
                     nameLow.Contains("playstation") ||
                     isKnownThirdPartyPs4Vid);
                bool isLogiAstro = (attrs.VendorID == 0x046D || attrs.VendorID == 0x9886) &&
                    caps.UsagePage == 0xFF00 &&
                    caps.OutputReportByteLength >= 20 && caps.InputReportByteLength >= 20;

                if (!isDS5 && !isOfficialDS4 && !isGenericPS4 && !isLogiAstro) continue;

                IntPtr hDev = CreateFileW(devPath, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                    IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                bool canRW = hDev != INVALID_HANDLE_VALUE;
                if (!canRW)
                {
                    hDev = CreateFileW(devPath, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE,
                        IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                }
                if (hDev == INVALID_HANDLE_VALUE) continue;

                try
                {
                    if ((isDS5 || isOfficialDS4 || isGenericPS4) && caps.InputReportByteLength >= 64)
                    {
                        bool isBt = caps.InputReportByteLength > 64 || devPath.Contains("bth", StringComparison.OrdinalIgnoreCase);
                        if (isBt && caps.FeatureReportByteLength > 0)
                        {
                            var feat = new byte[Math.Max((int)caps.FeatureReportByteLength, 64)];
                            feat[0] = (byte)(isDS5 ? 0x05 : 0x02);
                            HidD_GetFeature(hDev, feat, (uint)feat.Length);
                        }

                        int pct = -1;
                        bool charging = false;
                        bool cableConnected = !isBt;

                        for (int attempt = 0; attempt < 4; attempt++)
                        {
                            var rpt = new byte[caps.InputReportByteLength];
                            rpt[0] = (byte)(isBt ? (isDS5 ? 0x31 : 0x11) : 0x01);
                            if (!OverlappedReadOnce(hDev, rpt, 65)) break;

                            if (isDS5)
                            {
                                if (isBt && rpt[0] != 0x31) continue;
                                int off = rpt[0] == 0x31 ? 54 : 53;
                                if (off < rpt.Length)
                                {
                                    int raw = rpt[off] & 0x0F;
                                    int st = (rpt[off] >> 4) & 0x0F;
                                    charging = st == 0x01;
                                    cableConnected = st == 0x01 || st == 0x02 || !isBt;
                                    pct = st == 0x02 ? 100 : Math.Clamp(raw * 10 + 5, 5, 100);
                                    break;
                                }
                            }
                            else
                            {
                                if (isBt && rpt[0] != 0x11) continue;
                                int off = rpt[0] == 0x11 ? 32 : 30;
                                if (off < rpt.Length)
                                {
                                    byte status = rpt[off];
                                    bool cable = (status & 0x10) != 0;
                                    int raw = status & 0x0F;
                                    if (cable)
                                    {
                                        charging = raw < 10;
                                        cableConnected = true;
                                        pct = raw >= 10 ? 100 : Math.Clamp(raw * 10, 0, 100);
                                    }
                                    else
                                    {
                                        charging = false;
                                        cableConnected = false;
                                        pct = raw >= 9 ? 100 : Math.Clamp((raw + 1) * 10, 10, 100);
                                    }
                                    break;
                                }
                            }
                        }

                        if (pct >= 0)
                        {
                            if (string.IsNullOrWhiteSpace(devName))
                                devName = isDS5 ? "Sony DualSense Controller" : "PS4 Controller";
                            else if (nameLow == "wireless controller")
                                devName = isDS5 ? "DualSense Wireless Controller" : "PS4 Wireless Controller";

                            AddUniqueBattery(result, new ConnectedBatteryInfo
                            {
                                Id = $"ps-{attrs.VendorID}-{attrs.ProductID}",
                                Name = devName,
                                Type = "controller",
                                Percentage = pct,
                                IsCharging = charging,
                                IsAcOnline = cableConnected
                            });
                        }
                    }
                    else if (isLogiAstro && canRW)
                    {
                        ReadOnlySpan<byte> devIndices = [0xFF, 0x01, 0x02];
                        ReadOnlySpan<ushort> features = [0x1004, 0x1000];
                        foreach (byte dIdx in devIndices)
                        {
                            bool foundForDev = false;
                            foreach (ushort featId in features)
                            {
                                var req = new byte[caps.OutputReportByteLength];
                                var resp = new byte[caps.InputReportByteLength];
                                req[0] = 0x11; req[1] = dIdx; req[2] = 0x00; req[3] = 0x0F;
                                req[4] = (byte)(featId >> 8);
                                req[5] = (byte)(featId & 0xFF);
                                if (!OverlappedWriteAndRead(hDev, req, resp, 25)) continue;

                                if (resp[0] == 0x11 && resp[1] == dIdx && resp[2] == 0x00 && resp[4] > 0)
                                {
                                    byte fIdx = resp[4];
                                    Array.Clear(req);
                                    Array.Clear(resp);
                                    req[0] = 0x11; req[1] = dIdx; req[2] = fIdx;
                                    req[3] = (byte)(featId == 0x1004 ? 0x1F : 0x0F);
                                    if (OverlappedWriteAndRead(hDev, req, resp, 25) &&
                                        resp[0] == 0x11 && resp[1] == dIdx && resp[2] == fIdx && resp[4] <= 100)
                                    {
                                        int pct = resp[4];
                                        bool charging = featId == 0x1004
                                            ? (resp[6] >= 1 && resp[6] <= 4)
                                            : (resp[6] == 1 || resp[6] == 3);
                                        string label = !string.IsNullOrWhiteSpace(devName)
                                            ? devName
                                            : (attrs.VendorID == 0x9886 ? "Astro Wireless Headset" : "Logitech Wireless Device");

                                        AddUniqueBattery(result, new ConnectedBatteryInfo
                                        {
                                            Id = $"hidpp-{attrs.VendorID}-{attrs.ProductID}-{dIdx}",
                                            Name = label,
                                            Type = ClassifyDeviceType(label),
                                            Percentage = pct,
                                            IsCharging = charging
                                        });
                                        foundForDev = true;
                                        break;
                                    }
                                }
                            }
                            if (foundForDev) break;
                        }
                    }
                }
                finally
                {
                    CloseHandle(hDev);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(hHidInfo);
        }
    }

    private static void QueryBatteryClassDevices(List<ConnectedBatteryInfo> result)
    {
        Guid battGuid = GUID_DEVICE_BATTERY;
        IntPtr hBattInfo = SetupDiGetClassDevsW(ref battGuid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (hBattInfo == INVALID_HANDLE_VALUE) return;

        try
        {
            var ifData = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (uint bi = 0; SetupDiEnumDeviceInterfaces(hBattInfo, IntPtr.Zero, ref battGuid, bi, ref ifData); bi++)
            {
                if (!TryGetInterfaceDetail(hBattInfo, ref ifData, out string devPath, out var devData))
                    continue;

                IntPtr hBatt = CreateFileW(devPath, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                    IntPtr.Zero, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
                if (hBatt == INVALID_HANDLE_VALUE) continue;

                try
                {
                    uint waitZero = 0;
                    if (!DeviceIoControl(hBatt, IOCTL_BATTERY_QUERY_TAG, ref waitZero, 4, out uint battTag, 4, out _, IntPtr.Zero) || battTag == 0)
                        continue;

                    var bqi = new BATTERY_QUERY_INFORMATION { BatteryTag = battTag, InformationLevel = 4 /* BatteryDeviceName */ };
                    var nameBytes = new byte[256];
                    string battName = string.Empty;
                    if (DeviceIoControl(hBatt, IOCTL_BATTERY_QUERY_INFORMATION, ref bqi, Marshal.SizeOf<BATTERY_QUERY_INFORMATION>(),
                        nameBytes, nameBytes.Length, out uint outBytes, IntPtr.Zero) && outBytes >= 2)
                    {
                        battName = Encoding.Unicode.GetString(nameBytes, 0, (int)outBytes).TrimEnd('\0');
                    }
                    if (string.IsNullOrWhiteSpace(battName))
                        battName = ResolveParentUsbName(devData.DevInst);
                    if (string.IsNullOrWhiteSpace(battName))
                        battName = "Wireless Battery Device";

                    bqi.InformationLevel = 0 /* BatteryInformation */;
                    if (!DeviceIoControl(hBatt, IOCTL_BATTERY_QUERY_INFORMATION, ref bqi, Marshal.SizeOf<BATTERY_QUERY_INFORMATION>(),
                        out BATTERY_INFORMATION bInfo, Marshal.SizeOf<BATTERY_INFORMATION>(), out _, IntPtr.Zero) || bInfo.FullChargedCapacity == 0)
                        continue;

                    bool isMainAcpi = (bInfo.Capabilities & BATTERY_SYSTEM_BATTERY) != 0 ||
                                      battName.Contains("ACPI", StringComparison.OrdinalIgnoreCase) ||
                                      battName.Contains("Control Method", StringComparison.OrdinalIgnoreCase);

                    if (isMainAcpi && result.Any(r => r.Type == "system"))
                        continue;

                    var bws = new BATTERY_WAIT_STATUS { BatteryTag = battTag };
                    if (DeviceIoControl(hBatt, IOCTL_BATTERY_QUERY_STATUS, ref bws, Marshal.SizeOf<BATTERY_WAIT_STATUS>(),
                        out BATTERY_STATUS bStatus, Marshal.SizeOf<BATTERY_STATUS>(), out _, IntPtr.Zero) &&
                        bStatus.Capacity != BATTERY_UNKNOWN_CAPACITY)
                    {
                        int pct = Math.Clamp((int)((ulong)bStatus.Capacity * 100UL / bInfo.FullChargedCapacity), 0, 100);
                        AddUniqueBattery(result, new ConnectedBatteryInfo
                        {
                            Id = $"batt-{bi}",
                            Name = battName,
                            Type = ClassifyDeviceType(battName),
                            Percentage = pct,
                            IsCharging = (bStatus.PowerState & BATTERY_CHARGING) != 0,
                            IsAcOnline = (bStatus.PowerState & BATTERY_POWER_ON_LINE) != 0
                        });
                    }
                }
                finally
                {
                    CloseHandle(hBatt);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(hBattInfo);
        }
    }

    private static void QueryPnpBatteryDevices(List<ConnectedBatteryInfo> result)
    {
        IntPtr hDevInfo = SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, DIGCF_ALLCLASSES | DIGCF_PRESENT);
        if (hDevInfo == INVALID_HANDLE_VALUE) return;

        try
        {
            var devInfo = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            var buf = new byte[8];
            var pkeyBatt = PKEY_BatteryPercentage;

            for (uint i = 0; SetupDiEnumDeviceInfo(hDevInfo, i, ref devInfo); i++)
            {
                if (!SetupDiGetDevicePropertyW(hDevInfo, ref devInfo, ref pkeyBatt, out _, buf, (uint)buf.Length, out uint reqSize, 0))
                    continue;

                uint batteryVal = 255;
                if (reqSize == 1) batteryVal = buf[0];
                else if (reqSize >= 4) batteryVal = BitConverter.ToUInt32(buf, 0);

                if (batteryVal > 100) continue;

                string devName = GetDevPropertyString(hDevInfo, ref devInfo, DEVPKEY_Device_FriendlyName);
                if (string.IsNullOrWhiteSpace(devName))
                    devName = GetDevPropertyString(hDevInfo, ref devInfo, DEVPKEY_Device_DeviceDesc);
                if (string.IsNullOrWhiteSpace(devName))
                    devName = GetDevPropertyString(hDevInfo, ref devInfo, DEVPKEY_NAME);

                if (string.IsNullOrWhiteSpace(devName) || devName.StartsWith("HID", StringComparison.OrdinalIgnoreCase))
                {
                    string pName = ResolveParentUsbName(devInfo.DevInst);
                    if (!string.IsNullOrWhiteSpace(pName)) devName = pName;
                }
                if (string.IsNullOrWhiteSpace(devName)) devName = "Wireless Device";

                string instId = $"pnp-{i}";
                var instChars = new char[256];
                if (SetupDiGetDeviceInstanceIdW(hDevInfo, ref devInfo, instChars, (uint)instChars.Length, out _))
                {
                    int nul = Array.IndexOf(instChars, '\0');
                    instId = nul >= 0 ? new string(instChars, 0, nul) : new string(instChars);
                }

                AddUniqueBattery(result, new ConnectedBatteryInfo
                {
                    Id = instId,
                    Name = devName,
                    Type = ClassifyDeviceType(devName),
                    Percentage = (int)batteryVal
                });
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(hDevInfo);
        }
    }

    private static void QueryGenericHidBatteries(List<ConnectedBatteryInfo> result)
    {
        HidD_GetHidGuid(out var hidGuid);
        IntPtr hHidInfo = SetupDiGetClassDevsW(ref hidGuid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (hHidInfo == INVALID_HANDLE_VALUE) return;

        try
        {
            var ifData = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (uint idx = 0; SetupDiEnumDeviceInterfaces(hHidInfo, IntPtr.Zero, ref hidGuid, idx, ref ifData); idx++)
            {
                if (!TryGetInterfaceDetail(hHidInfo, ref ifData, out string devPath, out var devData))
                    continue;

                IntPtr hDev = CreateFileW(devPath, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                if (hDev == INVALID_HANDLE_VALUE)
                    hDev = CreateFileW(devPath, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                if (hDev == INVALID_HANDLE_VALUE) continue;

                try
                {
                    if (!HidD_GetPreparsedData(hDev, out var preparsed) || preparsed == IntPtr.Zero)
                        continue;

                    try
                    {
                        if (HidP_GetCaps(preparsed, out var caps) == HIDP_STATUS_SUCCESS)
                        {
                            string fallbackName = ResolveParentUsbName(devData.DevInst);
                            if (!TryReadHidBatteryReport(hDev, preparsed, caps, HidP_Feature, fallbackName, idx, result))
                                TryReadHidBatteryReport(hDev, preparsed, caps, HidP_Input, fallbackName, idx, result);
                        }
                    }
                    finally
                    {
                        HidD_FreePreparsedData(preparsed);
                    }
                }
                finally
                {
                    CloseHandle(hDev);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(hHidInfo);
        }
    }

    private static bool TryReadHidBatteryReport(
        IntPtr hDev,
        IntPtr preparsed,
        HIDP_CAPS caps,
        int reportType,
        string fallbackName,
        uint idx,
        List<ConnectedBatteryInfo> result)
    {
        ushort numCaps = reportType == HidP_Input ? caps.NumberInputValueCaps : caps.NumberFeatureValueCaps;
        ushort reportLen = reportType == HidP_Input ? caps.InputReportByteLength : caps.FeatureReportByteLength;
        if (numCaps == 0 || reportLen == 0) return false;

        var vCaps = new HIDP_VALUE_CAPS[numCaps];
        if (HidP_GetValueCaps(reportType, vCaps, ref numCaps, preparsed) != HIDP_STATUS_SUCCESS)
            return false;

        for (int c = 0; c < numCaps; c++)
        {
            if (!IsBatteryUsage(vCaps[c])) continue;

            var report = new byte[reportLen];
            report[0] = vCaps[c].ReportID;
            bool readOk = reportType == HidP_Input
                ? HidD_GetInputReport(hDev, report, (uint)report.Length)
                : HidD_GetFeature(hDev, report, (uint)report.Length);
            if (!readOk) continue;

            if (HidP_GetUsageValue(reportType, vCaps[c].UsagePage, vCaps[c].LinkCollection,
                vCaps[c].Usage, out uint rawVal, preparsed, report, (uint)report.Length) != HIDP_STATUS_SUCCESS)
                continue;

            int pct = NormalizeHidPercent(rawVal, vCaps[c]);
            if (pct < 0 || pct > 100) continue;

            string prod = GetHidProductString(hDev);
            string pname = !string.IsNullOrWhiteSpace(prod)
                ? prod
                : (!string.IsNullOrWhiteSpace(fallbackName) ? fallbackName : "HID Wireless Device");

            AddUniqueBattery(result, new ConnectedBatteryInfo
            {
                Id = (reportType == HidP_Input ? "hid-in-" : "hid-feat-") + idx,
                Name = pname,
                Type = ClassifyDeviceType(pname),
                Percentage = pct
            });
            return true;
        }
        return false;
    }

    // ==================== HELPERS ====================

    private static string ClassifyDeviceType(string name)
    {
        string lower = name.ToLowerInvariant();
        if (lower.Contains("mouse") || lower.Contains("raton") || lower.Contains("ratón") ||
            lower.Contains("aw6") || lower.Contains("aw7") || lower.Contains("aw3") ||
            lower.Contains("pro wireless") || lower.Contains("superlight") || lower.Contains("viper") ||
            lower.Contains("deathadder") || lower.Contains("basilisk") || lower.Contains("mx master"))
            return "mouse";
        if (lower.Contains("keyboard") || lower.Contains("teclado") ||
            lower.Contains("aw5") || lower.Contains("aw9") || lower.Contains("aw4") ||
            lower.Contains("keychron") || lower.Contains("blackwidow") || lower.Contains("g915"))
            return "keyboard";
        if (lower.Contains("xbox") || lower.Contains("dualsense") || lower.Contains("dualshock") ||
            lower.Contains("controller") || lower.Contains("gamepad") || lower.Contains("mando") ||
            lower.Contains("joystick") || lower.Contains("joy-con") || lower.Contains("8bitdo") ||
            lower.Contains("ps4") || lower.Contains("ps5") || lower.Contains("bluetooth hid device"))
            return "controller";
        if (lower.Contains("headset") || lower.Contains("audio") || lower.Contains("headphone") ||
            lower.Contains("aw920") || lower.Contains("aw720h") || lower.Contains("astro") ||
            lower.Contains("a50") || lower.Contains("a30") || lower.Contains("a20") ||
            lower.Contains("arctis") || lower.Contains("airpods") || lower.Contains("earbud") ||
            lower.Contains("buds") || lower.Contains("audifono") || lower.Contains("audífono") ||
            lower.Contains("wh-1000") || lower.Contains("wf-1000") || lower.Contains("hyperx") ||
            lower.Contains("cloud "))
            return "headset";
        return "peripheral";
    }

    private static void AddUniqueBattery(List<ConnectedBatteryInfo> result, ConnectedBatteryInfo info)
    {
        for (int i = 0; i < result.Count; i++)
        {
            if (string.Equals(result[i].Name, info.Name, StringComparison.OrdinalIgnoreCase))
            {
                if (result[i].Percentage < 0 && info.Percentage >= 0)
                    result[i] = info;
                return;
            }
        }
        result.Add(info);
    }

    private static bool IsBatteryUsage(HIDP_VALUE_CAPS vc)
    {
        if (vc.IsRange != 0) return false;
        if (vc.UsagePage == 0x06 && vc.Usage == 0x20) return true;
        if (vc.UsagePage == 0x85 && vc.Usage is 0x64 or 0x65 or 0x66 or 0x68) return true;
        return false;
    }

    private static int NormalizeHidPercent(uint raw, HIDP_VALUE_CAPS vc)
    {
        if (vc.LogicalMax > vc.LogicalMin)
        {
            double ratio = (double)((int)raw - vc.LogicalMin) / (vc.LogicalMax - vc.LogicalMin);
            return Math.Clamp((int)Math.Round(ratio * 100.0), 0, 100);
        }
        return raw <= 100 ? (int)raw : -1;
    }

    private static string ResolveParentUsbName(uint devInst)
    {
        uint cur = devInst;
        var buf = new byte[512];
        for (int depth = 0; depth < 3; depth++)
        {
            if (CM_Get_Parent(out uint parent, cur, 0) != CR_SUCCESS || parent == 0) break;

            uint sz = (uint)buf.Length;
            if (CM_Get_DevNode_Registry_PropertyW(parent, CM_DRP_FRIENDLYNAME, out _, buf, ref sz, 0) == CR_SUCCESS && sz >= 2)
            {
                string s = Encoding.Unicode.GetString(buf, 0, (int)sz).TrimEnd('\0');
                if (!string.IsNullOrWhiteSpace(s)) return s;
            }

            sz = (uint)buf.Length;
            if (CM_Get_DevNode_Registry_PropertyW(parent, CM_DRP_DEVICEDESC, out _, buf, ref sz, 0) == CR_SUCCESS && sz >= 2)
            {
                string desc = Encoding.Unicode.GetString(buf, 0, (int)sz).TrimEnd('\0');
                if (!string.IsNullOrWhiteSpace(desc) &&
                    !desc.Contains("USB Input Device", StringComparison.OrdinalIgnoreCase) &&
                    !desc.Contains("HID-compliant", StringComparison.OrdinalIgnoreCase))
                {
                    return desc;
                }
            }
            cur = parent;
        }
        return string.Empty;
    }

    private static string GetHidProductString(IntPtr hDev)
    {
        var buf = new byte[256];
        if (!HidD_GetProductString(hDev, buf, (uint)buf.Length)) return string.Empty;
        int end = 0;
        for (int i = 0; i + 1 < buf.Length; i += 2)
        {
            if (buf[i] == 0 && buf[i + 1] == 0) { end = i; break; }
            end = i + 2;
        }
        return end > 0 ? Encoding.Unicode.GetString(buf, 0, end).Trim() : string.Empty;
    }

    private static string GetDevPropertyString(IntPtr hDevInfo, ref SP_DEVINFO_DATA devInfo, DEVPROPKEY key)
    {
        var buf = new byte[512];
        if (!SetupDiGetDevicePropertyW(hDevInfo, ref devInfo, ref key, out _, buf, (uint)buf.Length, out uint reqSize, 0) || reqSize < 2)
            return string.Empty;
        return Encoding.Unicode.GetString(buf, 0, (int)Math.Min(reqSize, buf.Length)).TrimEnd('\0').Trim();
    }

    private static bool TryGetInterfaceDetail(
        IntPtr hDevInfo,
        ref SP_DEVICE_INTERFACE_DATA ifData,
        out string devicePath,
        out SP_DEVINFO_DATA devData)
    {
        devicePath = string.Empty;
        devData = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };

        SetupDiGetDeviceInterfaceDetailW(hDevInfo, ref ifData, IntPtr.Zero, 0, out uint reqLen, IntPtr.Zero);
        if (reqLen < 8) return false;

        IntPtr detailPtr = Marshal.AllocHGlobal((int)reqLen);
        try
        {
            int cbSize = IntPtr.Size == 8 ? 8 : 6;
            Marshal.WriteInt32(detailPtr, 0, cbSize);
            if (!SetupDiGetDeviceInterfaceDetailW(hDevInfo, ref ifData, detailPtr, reqLen, out _, ref devData))
                return false;

            devicePath = Marshal.PtrToStringUni(IntPtr.Add(detailPtr, 4)) ?? string.Empty;
            return !string.IsNullOrWhiteSpace(devicePath);
        }
        finally
        {
            Marshal.FreeHGlobal(detailPtr);
        }
    }

    private static bool OverlappedReadOnce(IntPtr hDev, byte[] inBuf, uint timeoutMs)
    {
        if (hDev == INVALID_HANDLE_VALUE || inBuf.Length == 0) return false;
        IntPtr hEvt = CreateEventW(IntPtr.Zero, true, false, null);
        if (hEvt == IntPtr.Zero) return false;

        var bufHandle = GCHandle.Alloc(inBuf, GCHandleType.Pinned);
        IntPtr ovPtr = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
        try
        {
            var ov = new NativeOverlapped { EventHandle = hEvt };
            Marshal.StructureToPtr(ov, ovPtr, false);

            bool ok = ReadFile(hDev, bufHandle.AddrOfPinnedObject(), (uint)inBuf.Length, out uint readBytes, ovPtr);
            if (!ok && Marshal.GetLastWin32Error() == ERROR_IO_PENDING)
            {
                if (WaitForSingleObject(hEvt, timeoutMs) == WAIT_OBJECT_0)
                {
                    ok = GetOverlappedResult(hDev, ovPtr, out readBytes, false);
                }
                else
                {
                    CancelIoEx(hDev, ovPtr);
                    GetOverlappedResult(hDev, ovPtr, out readBytes, true);
                    ok = false;
                }
            }
            return ok && readBytes > 0;
        }
        finally
        {
            Marshal.FreeHGlobal(ovPtr);
            bufHandle.Free();
            CloseHandle(hEvt);
        }
    }

    private static bool OverlappedWriteAndRead(IntPtr hDev, byte[] outBuf, byte[] inBuf, uint timeoutMs)
    {
        if (hDev == INVALID_HANDLE_VALUE || outBuf.Length == 0 || inBuf.Length == 0) return false;
        IntPtr hEvt = CreateEventW(IntPtr.Zero, true, false, null);
        if (hEvt == IntPtr.Zero) return false;

        var outHandle = GCHandle.Alloc(outBuf, GCHandleType.Pinned);
        var inHandle = GCHandle.Alloc(inBuf, GCHandleType.Pinned);
        IntPtr ovPtr = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
        try
        {
            var ov = new NativeOverlapped { EventHandle = hEvt };
            Marshal.StructureToPtr(ov, ovPtr, false);

            bool wOk = WriteFile(hDev, outHandle.AddrOfPinnedObject(), (uint)outBuf.Length, out uint written, ovPtr);
            if (!wOk && Marshal.GetLastWin32Error() == ERROR_IO_PENDING)
            {
                if (WaitForSingleObject(hEvt, timeoutMs) == WAIT_OBJECT_0)
                {
                    wOk = GetOverlappedResult(hDev, ovPtr, out written, false);
                }
                else
                {
                    CancelIoEx(hDev, ovPtr);
                    GetOverlappedResult(hDev, ovPtr, out written, true);
                    wOk = false;
                }
            }
            if (!wOk) return false;

            ResetEvent(hEvt);
            ov = new NativeOverlapped { EventHandle = hEvt };
            Marshal.StructureToPtr(ov, ovPtr, false);

            bool rOk = ReadFile(hDev, inHandle.AddrOfPinnedObject(), (uint)inBuf.Length, out uint readBytes, ovPtr);
            if (!rOk && Marshal.GetLastWin32Error() == ERROR_IO_PENDING)
            {
                if (WaitForSingleObject(hEvt, timeoutMs) == WAIT_OBJECT_0)
                {
                    rOk = GetOverlappedResult(hDev, ovPtr, out readBytes, false);
                }
                else
                {
                    CancelIoEx(hDev, ovPtr);
                    GetOverlappedResult(hDev, ovPtr, out readBytes, true);
                    rOk = false;
                }
            }
            return rOk && readBytes > 0;
        }
        finally
        {
            Marshal.FreeHGlobal(ovPtr);
            inHandle.Free();
            outHandle.Free();
            CloseHandle(hEvt);
        }
    }

    // ==================== WIN32 CONSTANTS, STRUCTS & P/INVOKES ====================

    private static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);
    private const uint DIGCF_PRESENT = 0x00000002;
    private const uint DIGCF_ALLCLASSES = 0x00000004;
    private const uint DIGCF_DEVICEINTERFACE = 0x00000010;
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
    private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
    private const int ERROR_IO_PENDING = 997;
    private const uint WAIT_OBJECT_0 = 0x00000000;
    private const uint CR_SUCCESS = 0;
    private const uint CM_DRP_DEVICEDESC = 0x00000001;
    private const uint CM_DRP_FRIENDLYNAME = 0x0000000D;
    private const int HIDP_STATUS_SUCCESS = 0x00110000;
    private const int HidP_Input = 0;
    private const int HidP_Feature = 2;

    private const uint IOCTL_BATTERY_QUERY_TAG = 0x00294040;
    private const uint IOCTL_BATTERY_QUERY_INFORMATION = 0x00294044;
    private const uint IOCTL_BATTERY_QUERY_STATUS = 0x0029404C;
    private const uint BATTERY_SYSTEM_BATTERY = 0x80000000;
    private const uint BATTERY_POWER_ON_LINE = 0x00000001;
    private const uint BATTERY_CHARGING = 0x00000004;
    private const uint BATTERY_UNKNOWN_CAPACITY = 0xFFFFFFFF;

    private static readonly Guid GUID_DEVICE_BATTERY = new(0x72631E54, 0x78A4, 0x11D0, 0xBC, 0xF7, 0x00, 0xAA, 0x00, 0xB7, 0xB3, 0x2A);

    private static readonly DEVPROPKEY PKEY_BatteryPercentage = new(
        new Guid(0x104EA319, 0x6EE2, 0x4701, 0xBD, 0x47, 0x8D, 0xDB, 0xF4, 0x25, 0xBB, 0xE5), 2);
    private static readonly DEVPROPKEY DEVPKEY_Device_FriendlyName = new(
        new Guid(0xA45C254E, 0xDF1C, 0x4EFD, 0x80, 0x20, 0x67, 0xD1, 0x46, 0xA8, 0x50, 0xE0), 14);
    private static readonly DEVPROPKEY DEVPKEY_Device_DeviceDesc = new(
        new Guid(0xA45C254E, 0xDF1C, 0x4EFD, 0x80, 0x20, 0x67, 0xD1, 0x46, 0xA8, 0x50, 0xE0), 2);
    private static readonly DEVPROPKEY DEVPKEY_NAME = new(
        new Guid(0xB725F130, 0x47EF, 0x101A, 0xA5, 0xF1, 0x02, 0x60, 0x8C, 0x9E, 0xEB, 0xAC), 10);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_BATTERY_INFORMATION
    {
        public byte BatteryType;
        public byte BatteryLevel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE
    {
        public uint dwPacketNumber;
        public XINPUT_GAMEPAD Gamepad;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint XInputGetStateDelegate(uint dwUserIndex, out XINPUT_STATE pState);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint XInputGetBatteryDelegate(uint dwUserIndex, byte devType, out XINPUT_BATTERY_INFORMATION pBatteryInformation);

    [StructLayout(LayoutKind.Sequential)]
    private struct DEVPROPKEY
    {
        public Guid fmtid;
        public uint pid;
        public DEVPROPKEY(Guid fmtid, uint pid) { this.fmtid = fmtid; this.pid = pid; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVINFO_DATA
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public uint cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDD_ATTRIBUTES
    {
        public uint Size;
        public ushort VendorID;
        public ushort ProductID;
        public ushort VersionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDP_CAPS
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    [StructLayout(LayoutKind.Explicit, Size = 72)]
    private struct HIDP_VALUE_CAPS
    {
        [FieldOffset(0)] public ushort UsagePage;
        [FieldOffset(2)] public byte ReportID;
        [FieldOffset(6)] public ushort LinkCollection;
        [FieldOffset(12)] public byte IsRange;
        [FieldOffset(40)] public int LogicalMin;
        [FieldOffset(44)] public int LogicalMax;
        [FieldOffset(56)] public ushort Usage;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BATTERY_QUERY_INFORMATION
    {
        public uint BatteryTag;
        public uint InformationLevel;
        public int AtRate;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BATTERY_INFORMATION
    {
        public uint Capabilities;
        public byte Technology;
        public byte Reserved0;
        public byte Reserved1;
        public byte Reserved2;
        public uint Chemistry;
        public uint DesignedCapacity;
        public uint FullChargedCapacity;
        public uint DefaultAlert1;
        public uint DefaultAlert2;
        public uint CriticalBias;
        public uint CycleCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BATTERY_WAIT_STATUS
    {
        public uint BatteryTag;
        public uint Timeout;
        public uint PowerState;
        public uint LowCapacity;
        public uint HighCapacity;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BATTERY_STATUS
    {
        public uint PowerState;
        public uint Capacity;
        public uint Voltage;
        public int Rate;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(IntPtr hFile, IntPtr lpBuffer, uint nNumberOfBytesToRead, out uint lpNumberOfBytesRead, IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(IntPtr hFile, IntPtr lpBuffer, uint nNumberOfBytesToWrite, out uint lpNumberOfBytesWritten, IntPtr lpOverlapped);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateEventW(IntPtr lpEventAttributes, bool bManualReset, bool bInitialState, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ResetEvent(IntPtr hEvent);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetOverlappedResult(IntPtr hFile, IntPtr lpOverlapped, out uint lpNumberOfBytesTransferred, bool bWait);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CancelIoEx(IntPtr hFile, IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice, uint dwIoControlCode, ref uint lpInBuffer, int nInBufferSize,
        out uint lpOutBuffer, int nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice, uint dwIoControlCode, ref BATTERY_QUERY_INFORMATION lpInBuffer, int nInBufferSize,
        [Out] byte[] lpOutBuffer, int nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice, uint dwIoControlCode, ref BATTERY_QUERY_INFORMATION lpInBuffer, int nInBufferSize,
        out BATTERY_INFORMATION lpOutBuffer, int nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice, uint dwIoControlCode, ref BATTERY_WAIT_STATUS lpInBuffer, int nInBufferSize,
        out BATTERY_STATUS lpOutBuffer, int nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(
        IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex,
        ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetailW(
        IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData,
        uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetailW(
        IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData,
        uint deviceInterfaceDetailDataSize, out uint requiredSize, ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDevicePropertyW(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, ref DEVPROPKEY propertyKey,
        out uint propertyType, [Out] byte[] propertyBuffer, uint propertyBufferSize, out uint requiredSize, uint flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInstanceIdW(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, [Out] char[] deviceInstanceId,
        uint deviceInstanceIdSize, out uint requiredSize);

    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_DevNode_Registry_PropertyW(
        uint dnDevInst, uint ulProperty, out uint pulRegDataType, [Out] byte[] buffer, ref uint pulLength, uint ulFlags);

    [DllImport("hid.dll")]
    private static extern void HidD_GetHidGuid(out Guid hidGuid);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetAttributes(IntPtr hidDeviceObject, ref HIDD_ATTRIBUTES attributes);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetPreparsedData(IntPtr hidDeviceObject, out IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetProductString(IntPtr hidDeviceObject, [Out] byte[] buffer, uint bufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetFeature(IntPtr hidDeviceObject, [In, Out] byte[] reportBuffer, uint reportBufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetInputReport(IntPtr hidDeviceObject, [In, Out] byte[] reportBuffer, uint reportBufferLength);

    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

    [DllImport("hid.dll")]
    private static extern int HidP_GetValueCaps(int reportType, [Out] HIDP_VALUE_CAPS[] valueCaps, ref ushort valueCapsLength, IntPtr preparsedData);

    [DllImport("hid.dll")]
    private static extern int HidP_GetUsageValue(
        int reportType, ushort usagePage, ushort linkCollection, ushort usage,
        out uint usageValue, IntPtr preparsedData, byte[] report, uint reportLength);
}
