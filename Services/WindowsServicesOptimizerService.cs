using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using GamerCP.Models;
using Microsoft.Win32;

namespace GamerCP.Services;

/// <summary>
/// Manages Win32 Service Control Manager (SCM), Windows 10/11 / 3rd-party service enumeration,
/// startup configuration, Registry ACL lock protection, ESO .ini import/export, .reg export, and CLI execution.
/// </summary>
public class WindowsServicesOptimizerService
{
    private const uint SC_MANAGER_CONNECT = 0x0001;
    private const uint SC_MANAGER_ENUMERATE_SERVICE = 0x0004;
    private const uint SERVICE_QUERY_CONFIG = 0x0001;
    private const uint SERVICE_CHANGE_CONFIG = 0x0002;
    private const uint SERVICE_QUERY_STATUS = 0x0004;
    private const uint SERVICE_START = 0x0010;
    private const uint SERVICE_STOP = 0x0020;

    private const uint SC_ENUM_PROCESS_INFO = 0;
    private const uint SERVICE_WIN32 = 0x00000030;
    private const uint SERVICE_STATE_ALL = 0x00000003;

    private const uint SERVICE_AUTO_START = 0x00000002;
    private const uint SERVICE_DEMAND_START = 0x00000003;
    private const uint SERVICE_DISABLED = 0x00000004;
    private const uint SERVICE_NO_CHANGE = 0xFFFFFFFF;
    private const uint SERVICE_CONFIG_DELAYED_AUTO_START_INFO = 3;

    private const uint SERVICE_CONTROL_STOP = 0x00000001;
    private const uint SC_STATUS_PROCESS_INFO = 0;

    private const int ERROR_MORE_DATA = 234;
    private const int ERROR_INSUFFICIENT_BUFFER = 122;

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_STATUS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_STATUS_PROCESS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
        public uint dwProcessId;
        public uint dwServiceFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ENUM_SERVICE_STATUS_PROCESS
    {
        public IntPtr lpServiceName;
        public IntPtr lpDisplayName;
        public SERVICE_STATUS_PROCESS ServiceStatusProcess;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_DELAYED_AUTO_START_INFO
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool fDelayedAutostart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID Luid;
        public uint Attributes;
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenSCManagerW(string? lpMachineName, string? lpDatabaseName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseServiceHandle(IntPtr hSCObject);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumServicesStatusExW(
        IntPtr hSCManager,
        uint infoLevel,
        uint dwServiceType,
        uint dwServiceState,
        IntPtr lpServices,
        uint cbBufSize,
        out uint pcbBytesNeeded,
        out uint lpServicesReturned,
        ref uint lpResumeHandle,
        string? pszGroupName);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenServiceW(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChangeServiceConfigW(
        IntPtr hService,
        uint dwServiceType,
        uint dwStartType,
        uint dwErrorControl,
        string? lpBinaryPathName,
        string? lpLoadOrderGroup,
        IntPtr lpdwTagId,
        string? lpDependencies,
        string? lpServiceStartName,
        string? lpPassword,
        string? lpDisplayName);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChangeServiceConfig2W(
        IntPtr hService,
        uint dwInfoLevel,
        ref SERVICE_DELAYED_AUTO_START_INFO lpInfo);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool StartServiceW(IntPtr hService, uint dwNumServiceArgs, IntPtr lpServiceArgVectors);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ControlService(IntPtr hService, uint dwControl, out SERVICE_STATUS lpServiceStatus);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryServiceStatusEx(
        IntPtr hService,
        uint infoLevel,
        IntPtr lpBuffer,
        uint cbBufSize,
        out uint pcbBytesNeeded);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int SHLoadIndirectString(
        string pszSource,
        StringBuilder pszOutBuf,
        uint cchOutBuf,
        IntPtr ppvReserved);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValueW(string? lpSystemName, string lpName, out LUID lpLuid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr TokenHandle,
        [MarshalAs(UnmanagedType.Bool)] bool DisableAllPrivileges,
        ref TOKEN_PRIVILEGES NewState,
        uint BufferLength,
        IntPtr PreviousState,
        IntPtr ReturnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    public sealed record ScannedSystemService(
        string ServiceName,
        string DisplayName,
        string Description,
        string Vendor,
        string BinaryPath,
        ServiceRunState RunState,
        ServiceStartModeOption StartMode,
        bool IsProtected);

    /// <summary>
    /// Ensures compiled catalog rules, default built-in feature groups, and any imported rules exist in persisted state.
    /// </summary>
    public static void EnsureInitializedState(ServicesOptimizerState state)
    {
        state.CustomRules ??= new Dictionary<string, PersistedServiceRule>(StringComparer.OrdinalIgnoreCase);
        state.InitialBackups ??= new Dictionary<string, ServiceStartModeOption>(StringComparer.OrdinalIgnoreCase);
        state.CustomGroups ??= new List<ServiceCustomGroup>();

        if (!state.HasImportedCatalog || state.CustomRules.Count == 0)
        {
            foreach (var entry in WindowsServicesCatalog.DefaultCatalog)
            {
                if (!state.CustomRules.ContainsKey(entry.ServiceName))
                {
                    state.CustomRules[entry.ServiceName] = new PersistedServiceRule
                    {
                        ServiceName = entry.ServiceName,
                        DisplayNameHint = entry.DisplayName,
                        DescriptionHint = entry.Description,
                        Vendor = entry.Vendor,
                        IsMarked = entry.MarkedByDefault,
                        DefaultStart = entry.DefaultMode,
                        SafeStart = entry.SafeMode,
                        TweakedStart = entry.TweakedMode,
                        ExtremeStart = entry.ExtremeMode,
                        BackupStart = ServiceStartModeOption.KeepCurrent,
                        IsCriticalWarning = WindowsServicesCatalog.CriticalServiceNames.Contains(entry.ServiceName)
                    };
                }
            }
            state.HasImportedCatalog = true;
        }
        else
        {
            // Backfill newly added compiled Windows 10/11 25H2 or OEM entries without overwriting user customizations
            foreach (var entry in WindowsServicesCatalog.DefaultCatalog)
            {
                if (!state.CustomRules.ContainsKey(entry.ServiceName))
                {
                    state.CustomRules[entry.ServiceName] = new PersistedServiceRule
                    {
                        ServiceName = entry.ServiceName,
                        DisplayNameHint = entry.DisplayName,
                        DescriptionHint = entry.Description,
                        Vendor = entry.Vendor,
                        IsMarked = entry.MarkedByDefault,
                        DefaultStart = entry.DefaultMode,
                        SafeStart = entry.SafeMode,
                        TweakedStart = entry.TweakedMode,
                        ExtremeStart = entry.ExtremeMode,
                        BackupStart = ServiceStartModeOption.KeepCurrent,
                        IsCriticalWarning = WindowsServicesCatalog.CriticalServiceNames.Contains(entry.ServiceName)
                    };
                }
            }
        }

        if (state.CustomGroups.Count == 0)
        {
            state.CustomGroups = WindowsServicesCatalog.CreateDefaultBuiltInGroups();
        }
    }

    public List<ScannedSystemService> ScanAllInstalledServices()
    {
        var results = new List<ScannedSystemService>();
        var liveStates = EnumerateWin32ServiceStates();

        using var servicesRoot = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services", false);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var kv in liveStates)
        {
            visited.Add(kv.Key);
            var item = BuildScannedService(servicesRoot, kv.Key, kv.Value.DisplayName, kv.Value.RunState);
            if (item != null) results.Add(item);
        }

        if (servicesRoot != null)
        {
            foreach (var subName in servicesRoot.GetSubKeyNames())
            {
                if (visited.Contains(subName)) continue;
                try
                {
                    using var sub = servicesRoot.OpenSubKey(subName, false);
                    if (sub == null) continue;
                    int typeVal = Convert.ToInt32(sub.GetValue("Type", 0));
                    // Strictly Win32 / User-Service types (0x10..0xF0 contain bit 0x10 or 0x20), never kernel drivers (0x1, 0x2, 0x4, 0x8)
                    if ((typeVal & (int)SERVICE_WIN32) == 0) continue;

                    string disp = sub.GetValue("DisplayName")?.ToString() ?? subName;
                    var item = BuildScannedService(servicesRoot, subName, disp, ServiceRunState.Stopped);
                    if (item != null) results.Add(item);
                }
                catch { }
            }
        }

        return results;
    }

    private ScannedSystemService? BuildScannedService(
        RegistryKey? servicesRoot,
        string serviceName,
        string scmDisplayName,
        ServiceRunState runState)
    {
        try
        {
            using var sub = servicesRoot?.OpenSubKey(serviceName, false);
            if (sub != null)
            {
                int typeVal = Convert.ToInt32(sub.GetValue("Type", 0));
                if (typeVal != 0 && (typeVal & (int)SERVICE_WIN32) == 0)
                    return null;
            }

            var catalog = WindowsServicesCatalog.FindEntry(serviceName);
            string rawDisplay = sub?.GetValue("DisplayName")?.ToString() ?? scmDisplayName;
            string resolvedDisplay = ResolveIndirectString(rawDisplay);
            if (string.IsNullOrWhiteSpace(resolvedDisplay))
                resolvedDisplay = ResolveIndirectString(scmDisplayName);
            if (string.IsNullOrWhiteSpace(resolvedDisplay))
                resolvedDisplay = catalog?.DisplayName ?? serviceName;

            string rawDesc = sub?.GetValue("Description")?.ToString() ?? string.Empty;
            string resolvedDesc = ResolveIndirectString(rawDesc);

            if (string.IsNullOrWhiteSpace(resolvedDesc) && catalog != null)
                resolvedDesc = catalog.Description;

            string imagePath = sub?.GetValue("ImagePath")?.ToString() ?? string.Empty;
            string vendor = WindowsServicesCatalog.InferVendorTag(serviceName, resolvedDisplay, imagePath);
            var startMode = ReadStartModeFromRegistryKey(sub);
            bool isProtected = CheckRegistryProtection(sub);

            return new ScannedSystemService(
                serviceName,
                resolvedDisplay,
                resolvedDesc,
                vendor,
                imagePath,
                runState,
                startMode,
                isProtected);
        }
        catch
        {
            return null;
        }
    }

    private static Dictionary<string, (string DisplayName, ServiceRunState RunState)> EnumerateWin32ServiceStates()
    {
        var dict = new Dictionary<string, (string, ServiceRunState)>(StringComparer.OrdinalIgnoreCase);
        IntPtr scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT | SC_MANAGER_ENUMERATE_SERVICE);
        if (scm == IntPtr.Zero) return dict;

        try
        {
            uint resumeHandle = 0;
            uint bytesNeeded = 0;
            uint servicesReturned = 0;

            EnumServicesStatusExW(scm, SC_ENUM_PROCESS_INFO, SERVICE_WIN32, SERVICE_STATE_ALL,
                IntPtr.Zero, 0, out bytesNeeded, out servicesReturned, ref resumeHandle, null);

            if (bytesNeeded == 0) return dict;

            uint bufSize = bytesNeeded + 4096;
            IntPtr buffer = Marshal.AllocHGlobal((int)bufSize);
            try
            {
                while (true)
                {
                    bool ok = EnumServicesStatusExW(scm, SC_ENUM_PROCESS_INFO, SERVICE_WIN32, SERVICE_STATE_ALL,
                        buffer, bufSize, out bytesNeeded, out servicesReturned, ref resumeHandle, null);

                    int err = Marshal.GetLastWin32Error();
                    int structSize = Marshal.SizeOf<ENUM_SERVICE_STATUS_PROCESS>();

                    for (int i = 0; i < servicesReturned; i++)
                    {
                        IntPtr itemPtr = IntPtr.Add(buffer, i * structSize);
                        var entry = Marshal.PtrToStructure<ENUM_SERVICE_STATUS_PROCESS>(itemPtr);
                        string? name = Marshal.PtrToStringUni(entry.lpServiceName);
                        if (string.IsNullOrWhiteSpace(name)) continue;

                        string display = Marshal.PtrToStringUni(entry.lpDisplayName) ?? name;
                        dict[name] = (display, MapCurrentState(entry.ServiceStatusProcess.dwCurrentState));
                    }

                    if (ok || err != ERROR_MORE_DATA)
                        break;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            CloseServiceHandle(scm);
        }

        return dict;
    }

    public static ServiceStartModeOption ReadStartMode(string serviceName)
    {
        using var sub = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}", false);
        return ReadStartModeFromRegistryKey(sub);
    }

    private static ServiceStartModeOption ReadStartModeFromRegistryKey(RegistryKey? sub)
    {
        if (sub == null) return ServiceStartModeOption.KeepCurrent;
        object? startObj = sub.GetValue("Start");
        if (startObj == null) return ServiceStartModeOption.KeepCurrent;
        int start = Convert.ToInt32(startObj);
        if (start == 2)
        {
            bool delayed = Convert.ToInt32(sub.GetValue("DelayedAutostart", 0)) == 1;
            return delayed ? ServiceStartModeOption.AutomaticDelayed : ServiceStartModeOption.Automatic;
        }
        return start switch
        {
            3 => ServiceStartModeOption.Manual,
            4 => ServiceStartModeOption.Disabled,
            0 or 1 => ServiceStartModeOption.Automatic,
            _ => ServiceStartModeOption.Manual
        };
    }

    public bool IsServiceProtected(string serviceName)
    {
        try
        {
            using var sub = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}", false);
            return CheckRegistryProtection(sub);
        }
        catch
        {
            return false;
        }
    }

    private static bool CheckRegistryProtection(RegistryKey? sub)
    {
        if (sub == null) return false;
        try
        {
            var sec = sub.GetAccessControl(AccessControlSections.Access);
            foreach (RegistryAccessRule rule in sec.GetAccessRules(true, false, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType == AccessControlType.Deny &&
                    (rule.RegistryRights & RegistryRights.SetValue) == RegistryRights.SetValue)
                {
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    public (bool Success, string Message) SetServiceProtection(string serviceName, bool enableProtection)
    {
        string keyPath = $@"SYSTEM\CurrentControlSet\Services\{serviceName}";
        try
        {
            EnablePrivilege("SeTakeOwnershipPrivilege");
            EnablePrivilege("SeSecurityPrivilege");

            RegistryKey? sub = null;
            try
            {
                sub = Registry.LocalMachine.OpenSubKey(
                    keyPath,
                    RegistryKeyPermissionCheck.ReadWriteSubTree,
                    RegistryRights.ChangePermissions | RegistryRights.ReadKey);
            }
            catch (UnauthorizedAccessException)
            {
                // TrustedInstaller-owned keys require Administrator ownership first to edit DACL
                using var ownKey = Registry.LocalMachine.OpenSubKey(
                    keyPath,
                    RegistryKeyPermissionCheck.ReadWriteSubTree,
                    RegistryRights.TakeOwnership | RegistryRights.ReadKey);
                if (ownKey != null)
                {
                    var ownerSec = ownKey.GetAccessControl(AccessControlSections.Owner);
                    ownerSec.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
                    ownKey.SetAccessControl(ownerSec);
                }

                sub = Registry.LocalMachine.OpenSubKey(
                    keyPath,
                    RegistryKeyPermissionCheck.ReadWriteSubTree,
                    RegistryRights.ChangePermissions | RegistryRights.ReadKey);
            }

            if (sub == null)
                return (false, $"Registry key not found for {serviceName}.");

            using (sub)
            {
                var sec = sub.GetAccessControl(AccessControlSections.Access);
                var adminSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                var worldSid = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
                var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

                // Always guarantee Administrators keep ChangePermissions & TakeOwnership rights
                sec.AddAccessRule(new RegistryAccessRule(
                    adminSid,
                    RegistryRights.ReadKey | RegistryRights.ChangePermissions | RegistryRights.TakeOwnership,
                    InheritanceFlags.None,
                    PropagationFlags.None,
                    AccessControlType.Allow));

                const RegistryRights lockRights = RegistryRights.SetValue | RegistryRights.CreateSubKey | RegistryRights.Delete;
                var worldDeny = new RegistryAccessRule(worldSid, lockRights, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny);
                var systemDeny = new RegistryAccessRule(systemSid, lockRights, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny);

                if (enableProtection)
                {
                    sec.AddAccessRule(worldDeny);
                    sec.AddAccessRule(systemDeny);
                }
                else
                {
                    // Remove any SetValue/Write deny rules previously added for locking
                    foreach (RegistryAccessRule existing in sec.GetAccessRules(true, false, typeof(SecurityIdentifier)))
                    {
                        if (existing.AccessControlType == AccessControlType.Deny)
                            sec.RemoveAccessRuleSpecific(existing);
                    }
                    sec.RemoveAccessRuleAll(worldDeny);
                    sec.RemoveAccessRuleAll(systemDeny);
                }

                sub.SetAccessControl(sec);
                return (true, enableProtection ? $"Protected {serviceName} ACL." : $"Unprotected {serviceName} ACL.");
            }
        }
        catch (Exception ex)
        {
            return (false, $"ACL change failed for {serviceName}: {ex.Message}");
        }
    }

    public (bool Success, string Message) ApplyStartupType(
        string serviceName,
        ServiceStartModeOption mode,
        ServicesOptimizerState? stateToCaptureBackup = null,
        bool preserveProtectionLock = true)
    {
        if (mode == ServiceStartModeOption.KeepCurrent)
            return (true, "Kept current startup type.");

        bool wasProtected = IsServiceProtected(serviceName);
        if (wasProtected)
        {
            var unlock = SetServiceProtection(serviceName, false);
            if (!unlock.Success)
                return unlock;
        }

        try
        {
            if (stateToCaptureBackup != null)
                CaptureBackupIfNeeded(serviceName, stateToCaptureBackup);

            uint startCode = mode switch
            {
                ServiceStartModeOption.Automatic or ServiceStartModeOption.AutomaticDelayed => SERVICE_AUTO_START,
                ServiceStartModeOption.Manual => SERVICE_DEMAND_START,
                ServiceStartModeOption.Disabled => SERVICE_DISABLED,
                _ => SERVICE_DEMAND_START
            };

            bool delayed = mode == ServiceStartModeOption.AutomaticDelayed;
            bool scmOk = false;
            int lastErr = 0;

            IntPtr scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT);
            if (scm != IntPtr.Zero)
            {
                try
                {
                    IntPtr svc = OpenServiceW(scm, serviceName, SERVICE_CHANGE_CONFIG | SERVICE_QUERY_CONFIG);
                    if (svc != IntPtr.Zero)
                    {
                        try
                        {
                            scmOk = ChangeServiceConfigW(svc, SERVICE_NO_CHANGE, startCode, SERVICE_NO_CHANGE,
                                null, null, IntPtr.Zero, null, null, null, null);
                            lastErr = Marshal.GetLastWin32Error();

                            if (scmOk && (mode == ServiceStartModeOption.Automatic || mode == ServiceStartModeOption.AutomaticDelayed))
                            {
                                var delayedInfo = new SERVICE_DELAYED_AUTO_START_INFO { fDelayedAutostart = delayed };
                                ChangeServiceConfig2W(svc, SERVICE_CONFIG_DELAYED_AUTO_START_INFO, ref delayedInfo);
                            }
                        }
                        finally
                        {
                            CloseServiceHandle(svc);
                        }
                    }
                    else
                    {
                        lastErr = Marshal.GetLastWin32Error();
                    }
                }
                finally
                {
                    CloseServiceHandle(scm);
                }
            }

            if (!scmOk)
            {
                // Registry fallback for hardened/TrustedInstaller services (e.g. UsoSvc, WaaSMedicSvc)
                bool regOk = TryWriteStartModeToRegistry(serviceName, startCode, delayed, out string regErr);
                if (!regOk)
                    return (false, $"Failed {serviceName}: Win32={lastErr}; Reg={regErr}");
            }

            return (true, $"{serviceName} -> {mode}");
        }
        finally
        {
            if (wasProtected && preserveProtectionLock)
                SetServiceProtection(serviceName, true);
        }
    }

    private static bool TryWriteStartModeToRegistry(string serviceName, uint startCode, bool delayed, out string error)
    {
        error = string.Empty;
        string keyPath = $@"SYSTEM\CurrentControlSet\Services\{serviceName}";
        try
        {
            EnablePrivilege("SeTakeOwnershipPrivilege");
            RegistryKey? sub = null;
            try
            {
                sub = Registry.LocalMachine.OpenSubKey(keyPath, true);
            }
            catch (UnauthorizedAccessException)
            {
                using var ownKey = Registry.LocalMachine.OpenSubKey(
                    keyPath,
                    RegistryKeyPermissionCheck.ReadWriteSubTree,
                    RegistryRights.TakeOwnership | RegistryRights.ReadKey);
                if (ownKey != null)
                {
                    var adminSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                    var ownerSec = ownKey.GetAccessControl(AccessControlSections.Owner);
                    ownerSec.SetOwner(adminSid);
                    ownKey.SetAccessControl(ownerSec);

                    using var daclKey = Registry.LocalMachine.OpenSubKey(
                        keyPath,
                        RegistryKeyPermissionCheck.ReadWriteSubTree,
                        RegistryRights.ChangePermissions | RegistryRights.ReadKey);
                    if (daclKey != null)
                    {
                        var sec = daclKey.GetAccessControl(AccessControlSections.Access);
                        sec.AddAccessRule(new RegistryAccessRule(
                            adminSid,
                            RegistryRights.FullControl,
                            InheritanceFlags.ContainerInherit,
                            PropagationFlags.None,
                            AccessControlType.Allow));
                        daclKey.SetAccessControl(sec);
                    }
                }
                sub = Registry.LocalMachine.OpenSubKey(keyPath, true);
            }

            if (sub == null)
            {
                error = "Key missing";
                return false;
            }

            using (sub)
            {
                sub.SetValue("Start", (int)startCode, RegistryValueKind.DWord);
                if (startCode == SERVICE_AUTO_START)
                    sub.SetValue("DelayedAutostart", delayed ? 1 : 0, RegistryValueKind.DWord);
                else if (sub.GetValue("DelayedAutostart") != null)
                    sub.SetValue("DelayedAutostart", 0, RegistryValueKind.DWord);
                return true;
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static void CaptureBackupIfNeeded(string serviceName, ServicesOptimizerState state)
    {
        if (state.InitialBackups.ContainsKey(serviceName) &&
            state.InitialBackups[serviceName] != ServiceStartModeOption.KeepCurrent)
            return;

        var current = ReadStartMode(serviceName);
        if (current == ServiceStartModeOption.KeepCurrent) return;

        state.InitialBackups[serviceName] = current;
        if (state.CustomRules.TryGetValue(serviceName, out var rule) &&
            rule.BackupStart == ServiceStartModeOption.KeepCurrent)
        {
            rule.BackupStart = current;
        }
    }

    public (bool Success, string Message) StartService(string serviceName)
    {
        IntPtr scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero) return (false, new Win32Exception(Marshal.GetLastWin32Error()).Message);
        try
        {
            IntPtr svc = OpenServiceW(scm, serviceName, SERVICE_START | SERVICE_QUERY_STATUS);
            if (svc == IntPtr.Zero) return (false, new Win32Exception(Marshal.GetLastWin32Error()).Message);
            try
            {
                if (!StartServiceW(svc, 0, IntPtr.Zero))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err == 1056) return (true, $"{serviceName} is already running.");
                    return (false, new Win32Exception(err).Message);
                }
                WaitForState(svc, 4 /* RUNNING */, 5000);
                return (true, $"Started {serviceName}.");
            }
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    public (bool Success, string Message) StopService(string serviceName)
    {
        IntPtr scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero) return (false, new Win32Exception(Marshal.GetLastWin32Error()).Message);
        try
        {
            IntPtr svc = OpenServiceW(scm, serviceName, SERVICE_STOP | SERVICE_QUERY_STATUS);
            if (svc == IntPtr.Zero) return (false, new Win32Exception(Marshal.GetLastWin32Error()).Message);
            try
            {
                if (!ControlService(svc, SERVICE_CONTROL_STOP, out _))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err == 1062) return (true, $"{serviceName} is already stopped.");
                    return (false, new Win32Exception(err).Message);
                }
                WaitForState(svc, 1 /* STOPPED */, 5000);
                return (true, $"Stopped {serviceName}.");
            }
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    public (bool Success, string Message) RestartService(string serviceName)
    {
        var stop = StopService(serviceName);
        if (!stop.Success) return stop;
        return StartService(serviceName);
    }

    private static void WaitForState(IntPtr svc, uint desiredState, int timeoutMs)
    {
        int deadline = Environment.TickCount + timeoutMs;
        int structSize = Marshal.SizeOf<SERVICE_STATUS_PROCESS>();
        IntPtr ptr = Marshal.AllocHGlobal(structSize);
        try
        {
            while (Environment.TickCount < deadline)
            {
                if (!QueryServiceStatusEx(svc, SC_STATUS_PROCESS_INFO, ptr, (uint)structSize, out _))
                    break;
                var st = Marshal.PtrToStructure<SERVICE_STATUS_PROCESS>(ptr);
                if (st.dwCurrentState == desiredState) break;
                Thread.Sleep(150);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    /// <summary>
    /// Imports a Sordum Easy Service Optimizer (.ini) list into GamerCP persisted rules so the .ini file is never required afterward.
    /// </summary>
    public static int ImportEsoIni(string filePath, ServicesOptimizerState state)
    {
        if (!File.Exists(filePath)) return 0;

        string[] lines = File.ReadAllLines(filePath);
        var sectionEntries = new Dictionary<string, Dictionary<string, PersistedServiceRule>>(StringComparer.OrdinalIgnoreCase);
        string currentSection = string.Empty;

        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith(';') || line.StartsWith('#'))
                continue;

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                currentSection = line.Substring(1, line.Length - 2).Trim();
                if (!sectionEntries.ContainsKey(currentSection))
                    sectionEntries[currentSection] = new Dictionary<string, PersistedServiceRule>(StringComparer.OrdinalIgnoreCase);
                continue;
            }

            int eq = line.IndexOf('=');
            if (eq <= 0) continue;

            string svcName = line.Substring(0, eq).Trim();
            string rhs = line.Substring(eq + 1).Trim();
            string[] parts = rhs.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length < 5) continue;

            if (!int.TryParse(parts[0], out int markedVal)) markedVal = 1;
            if (!int.TryParse(parts[1], out int defVal)) defVal = 3;
            if (!int.TryParse(parts[2], out int safeVal)) safeVal = 3;
            if (!int.TryParse(parts[3], out int twkVal)) twkVal = 3;
            if (!int.TryParse(parts[4], out int extVal)) extVal = 4;

            var existingCatalog = WindowsServicesCatalog.FindEntry(svcName);
            var rule = new PersistedServiceRule
            {
                ServiceName = svcName,
                DisplayNameHint = existingCatalog?.DisplayName ?? svcName,
                DescriptionHint = existingCatalog?.Description ?? string.Empty,
                Vendor = existingCatalog?.Vendor ?? "Windows",
                IsMarked = markedVal != 0,
                DefaultStart = ParseEsoCode(defVal),
                SafeStart = ParseEsoCode(safeVal),
                TweakedStart = ParseEsoCode(twkVal),
                ExtremeStart = ParseEsoCode(extVal),
                BackupStart = state.InitialBackups.TryGetValue(svcName, out var bkp) ? bkp : ServiceStartModeOption.KeepCurrent,
                IsCriticalWarning = WindowsServicesCatalog.CriticalServiceNames.Contains(svcName)
            };

            string secKey = string.IsNullOrEmpty(currentSection) ? "Services_NT10.0" : currentSection;
            if (!sectionEntries.ContainsKey(secKey))
                sectionEntries[secKey] = new Dictionary<string, PersistedServiceRule>(StringComparer.OrdinalIgnoreCase);
            sectionEntries[secKey][svcName] = rule;
        }

        // Prefer [Services_NT10.0], else pick first matching Windows section
        Dictionary<string, PersistedServiceRule>? chosen = null;
        string[] preferenceOrder = { "Services_NT10.0", "Services_NT6.3", "Services_NT6.2", "Services_NT6.1", "Services_NT6.0" };
        foreach (string sec in preferenceOrder)
        {
            if (sectionEntries.TryGetValue(sec, out var found) && found.Count > 0)
            {
                chosen = found;
                break;
            }
        }
        chosen ??= sectionEntries.Values.FirstOrDefault(d => d.Count > 0);
        if (chosen == null) return 0;

        int imported = 0;
        foreach (var kv in chosen)
        {
            if (state.CustomRules.TryGetValue(kv.Key, out var existing))
            {
                kv.Value.BackupStart = existing.BackupStart;
                kv.Value.DisplayNameHint = string.IsNullOrWhiteSpace(existing.DisplayNameHint) ? kv.Value.DisplayNameHint : existing.DisplayNameHint;
                kv.Value.DescriptionHint = string.IsNullOrWhiteSpace(existing.DescriptionHint) ? kv.Value.DescriptionHint : existing.DescriptionHint;
                kv.Value.Vendor = string.IsNullOrWhiteSpace(existing.Vendor) ? kv.Value.Vendor : existing.Vendor;
            }
            kv.Value.IsHiddenByUser = false;
            state.CustomRules[kv.Key] = kv.Value;
            imported++;
        }

        state.HasImportedCatalog = true;
        return imported;
    }

    public static void ExportEsoIni(string filePath, IEnumerable<PersistedServiceRule> rules)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"; Generated ({DateTime.Now:dd.MM.yyyy HH:mm:ss}) by Gamer CP Services Optimizer");
        sb.AppendLine("; Compatible with Easy Service Optimizer (ESO) v1.2 format");
        sb.AppendLine();
        sb.AppendLine("[Services_NT10.0]");

        foreach (var r in rules.Where(r => !r.IsHiddenByUser).OrderBy(r => r.ServiceName, StringComparer.OrdinalIgnoreCase))
        {
            int marked = r.IsMarked ? 1 : 0;
            sb.AppendLine($"{r.ServiceName}={marked},{ToEsoCode(r.DefaultStart)},{ToEsoCode(r.SafeStart)},{ToEsoCode(r.TweakedStart)},{ToEsoCode(r.ExtremeStart)}");
        }

        File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(false));
    }

    public static void ExportRegBackup(string filePath, IEnumerable<ServiceItemViewModel> services)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Windows Registry Editor Version 5.00");
        sb.AppendLine();
        sb.AppendLine($"; Gamer CP Services Backup ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
        sb.AppendLine();

        foreach (var svc in services.Where(s => s.IsInstalled).OrderBy(s => s.ServiceName, StringComparer.OrdinalIgnoreCase))
        {
            var mode = svc.CurrentStartMode == ServiceStartModeOption.KeepCurrent
                ? ServiceStartModeOption.Manual
                : svc.CurrentStartMode;
            uint dword = mode switch
            {
                ServiceStartModeOption.Automatic or ServiceStartModeOption.AutomaticDelayed => 2,
                ServiceStartModeOption.Manual => 3,
                ServiceStartModeOption.Disabled => 4,
                _ => 3
            };
            uint delayed = mode == ServiceStartModeOption.AutomaticDelayed ? 1u : 0u;

            sb.AppendLine($"[HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\{svc.ServiceName}]");
            sb.AppendLine($"\"Start\"=dword:{dword:x8}");
            if (dword == 2)
                sb.AppendLine($"\"DelayedAutostart\"=dword:{delayed:x8}");
            sb.AppendLine();
        }

        File.WriteAllText(filePath, sb.ToString(), Encoding.Unicode);
    }

    /// <summary>
    /// Executes ESO-compatible silent CLI switches:
    /// /G=1 (Default), /G=2 (Safe), /G=3 (Tweaked), /G=4 (Extreme), /A (Apply marked), /R (Restore backups), [path/to/list.ini]
    /// Returns true if CLI flags were handled and GUI startup should exit.
    /// </summary>
    public static bool TryExecuteCliArgs(string[] args, ConfigService configService)
    {
        if (args == null || args.Length == 0) return false;

        bool hasApply = args.Any(a => a.Equals("/A", StringComparison.OrdinalIgnoreCase) || a.Equals("-A", StringComparison.OrdinalIgnoreCase));
        bool hasRestore = args.Any(a => a.Equals("/R", StringComparison.OrdinalIgnoreCase) || a.Equals("-R", StringComparison.OrdinalIgnoreCase));
        string? gradeArg = args.FirstOrDefault(a => a.StartsWith("/G=", StringComparison.OrdinalIgnoreCase) || a.StartsWith("-G=", StringComparison.OrdinalIgnoreCase));

        if (!hasApply && !hasRestore && gradeArg == null)
            return false;

        var state = configService.LoadState();
        EnsureInitializedState(state.ServicesOptimizer);

        string? iniPath = args.FirstOrDefault(a =>
            !a.StartsWith('/') &&
            !a.StartsWith('-') &&
            a.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(a));

        if (!string.IsNullOrEmpty(iniPath))
            ImportEsoIni(iniPath, state.ServicesOptimizer);

        if (gradeArg != null && int.TryParse(gradeArg.AsSpan(3), out int g))
        {
            state.ServicesOptimizer.ActiveProfile = g switch
            {
                1 => ServiceOptimizerProfile.Default,
                2 => ServiceOptimizerProfile.Safe,
                3 => ServiceOptimizerProfile.Tweaked,
                4 => ServiceOptimizerProfile.Extreme,
                5 => ServiceOptimizerProfile.Custom,
                _ => state.ServicesOptimizer.ActiveProfile
            };
        }

        var svc = new WindowsServicesOptimizerService();
        var installedSet = new HashSet<string>(svc.ScanAllInstalledServices().Select(s => s.ServiceName), StringComparer.OrdinalIgnoreCase);

        if (hasRestore)
        {
            foreach (var rule in state.ServicesOptimizer.CustomRules.Values)
            {
                if (!rule.IsMarked || rule.IsHiddenByUser) continue;
                var backup = state.ServicesOptimizer.InitialBackups.TryGetValue(rule.ServiceName, out var bkp)
                    ? bkp
                    : rule.BackupStart;
                if (backup == ServiceStartModeOption.KeepCurrent) continue;
                foreach (string targetName in ResolveInstalledTargetNames(rule.ServiceName, installedSet))
                    svc.ApplyStartupType(targetName, backup, null);
            }
        }
        else if (hasApply)
        {
            var profile = state.ServicesOptimizer.ActiveProfile;
            foreach (var rule in state.ServicesOptimizer.CustomRules.Values)
            {
                if (!rule.IsMarked || rule.IsHiddenByUser) continue;
                var target = rule.GetTargetFor(profile);
                if (target == ServiceStartModeOption.KeepCurrent) continue;
                foreach (string targetName in ResolveInstalledTargetNames(rule.ServiceName, installedSet))
                    svc.ApplyStartupType(targetName, target, state.ServicesOptimizer);
            }
            state.ServicesOptimizer.LastAppliedUtc = DateTime.UtcNow;
        }

        configService.SaveState(state);
        return true;
    }

    public static IEnumerable<string> ResolveInstalledTargetNames(string configuredName, IReadOnlySet<string> installedNames)
    {
        if (installedNames.Contains(configuredName))
        {
            yield return configuredName;
            yield break;
        }

        string baseName = WindowsServicesCatalog.NormalizeBaseServiceName(configuredName);
        foreach (string candidate in installedNames)
        {
            if (WindowsServicesCatalog.NormalizeBaseServiceName(candidate).Equals(baseName, StringComparison.OrdinalIgnoreCase))
                yield return candidate;
        }
    }

    private static string ResolveIndirectString(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        if (!value.StartsWith('@')) return value;

        var sb = new StringBuilder(1024);
        int hr = SHLoadIndirectString(value, sb, (uint)sb.Capacity, IntPtr.Zero);
        if (hr == 0 && sb.Length > 0 && !sb.ToString().StartsWith('@'))
            return sb.ToString();

        // Fallback if SHLoadIndirectString fails (e.g. WOW64 / OEM .inf strings): extract trailing ";fallback" if any, else return empty so SCM/catalog display name wins
        int semi = value.LastIndexOf(';');
        if (semi >= 0 && semi + 1 < value.Length)
        {
            string afterSemi = value.Substring(semi + 1).Trim();
            if (!string.IsNullOrWhiteSpace(afterSemi) && !afterSemi.StartsWith('%'))
                return afterSemi;
        }
        return string.Empty;
    }

    private static ServiceRunState MapCurrentState(uint dwState) => dwState switch
    {
        1 => ServiceRunState.Stopped,
        2 => ServiceRunState.StartPending,
        3 => ServiceRunState.StopPending,
        4 => ServiceRunState.Running,
        5 => ServiceRunState.ContinuePending,
        6 => ServiceRunState.PausePending,
        7 => ServiceRunState.Paused,
        _ => ServiceRunState.Unknown
    };

    private static ServiceStartModeOption ParseEsoCode(int code) => code switch
    {
        1 => ServiceStartModeOption.KeepCurrent,
        2 => ServiceStartModeOption.Automatic,
        3 => ServiceStartModeOption.Manual,
        4 => ServiceStartModeOption.Disabled,
        5 => ServiceStartModeOption.AutomaticDelayed,
        _ => ServiceStartModeOption.Manual
    };

    private static int ToEsoCode(ServiceStartModeOption mode) => mode switch
    {
        ServiceStartModeOption.KeepCurrent => 1,
        ServiceStartModeOption.Automatic => 2,
        ServiceStartModeOption.Manual => 3,
        ServiceStartModeOption.Disabled => 4,
        ServiceStartModeOption.AutomaticDelayed => 5,
        _ => 3
    };

    private static void EnablePrivilege(string privilegeName)
    {
        try
        {
            IntPtr proc = System.Diagnostics.Process.GetCurrentProcess().Handle;
            if (!OpenProcessToken(proc, 0x0020 | 0x0008, out IntPtr token)) return;
            try
            {
                if (!LookupPrivilegeValueW(null, privilegeName, out LUID luid)) return;
                var tp = new TOKEN_PRIVILEGES
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = 0x00000002
                };
                AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            finally
            {
                CloseHandle(token);
            }
        }
        catch { }
    }
}
