using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using GamerCP.Models;

namespace GamerCP.Services;

public record BlockEventNotification(string ProcessName, int Pid, string Reason, DateTime Timestamp, bool WasMonitorOnly);

/// <summary>
/// High-efficiency, zero-delay process monitor, fast native Win32 enumerator, and multi-stage blocker engine.
/// Evaluates both grouped apps (with unified group conditional rules) and individual ungrouped apps.
/// </summary>
public class ProcessBlockerEngine : IDisposable
{
    private CancellationTokenSource? _loopCts;
    private ManagementEventWatcher? _wmiStartWatcher;
    private volatile bool _isRunning;
    private int _isScanningFlag;

    public bool IsRunning => _isRunning;

    public event Action<BlockEventNotification>? ProcessBlocked;
    public event Action? CountsChanged;

    private IList<TaskGroup> _taskGroups = new List<TaskGroup>();
    private IList<BlockedTaskItem> _ungroupedTasks = new List<BlockedTaskItem>();
    private AppPreferences _preferences = new();
    private readonly string _logFilePath;

    // In-memory cache for fast zero-delay process description lookup
    private static readonly ConcurrentDictionary<string, string> DescriptionCache = new(StringComparer.OrdinalIgnoreCase);

    // Win32 Native APIs for SeDebugPrivilege, direct TerminateProcess, and zero-delay Toolhelp32 enumeration
    private const uint PROCESS_TERMINATE = 0x0001;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
    private const uint TOKEN_QUERY = 0x0008;
    private const uint SE_PRIVILEGE_ENABLED = 0x00000002;
    private const uint TH32CS_SNAPPROCESS = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID { public uint LowPart; public int HighPart; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES { public uint PrivilegeCount; public LUID Luid; public uint Attributes; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_MEMORY_COUNTERS
    {
        public uint cb;
        public uint PageFaultCount;
        public UIntPtr PeakWorkingSetSize;
        public UIntPtr WorkingSetSize;
        public UIntPtr QuotaPeakPagedPoolUsage;
        public UIntPtr QuotaPagedPoolUsage;
        public UIntPtr QuotaPeakNonPagedPoolUsage;
        public UIntPtr QuotaNonPagedPoolUsage;
        public UIntPtr PagefileUsage;
        public UIntPtr PeakPagefileUsage;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetProcessMemoryInfo(IntPtr hProcess, out PROCESS_MEMORY_COUNTERS ppsmemCounters, uint cb);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? lpSystemName, string lpName, out LUID lpLuid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr TokenHandle, bool DisableAllPrivileges, ref TOKEN_PRIVILEGES NewState,
        int BufferLength, IntPtr PreviousState, IntPtr ReturnLength);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    public ProcessBlockerEngine(string logFilePath)
    {
        _logFilePath = logFilePath;
        TryEnableDebugPrivilege();
    }

    private static void TryEnableDebugPrivilege()
    {
        try
        {
            if (OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out IntPtr hToken))
            {
                try
                {
                    if (LookupPrivilegeValue(null, "SeDebugPrivilege", out LUID luid))
                    {
                        var tp = new TOKEN_PRIVILEGES
                        {
                            PrivilegeCount = 1,
                            Luid = luid,
                            Attributes = SE_PRIVILEGE_ENABLED
                        };
                        AdjustTokenPrivileges(hToken, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
                    }
                }
                finally { CloseHandle(hToken); }
            }
        }
        catch { }
    }

    public void Configure(IList<TaskGroup> taskGroups, IList<BlockedTaskItem> ungroupedTasks, AppPreferences preferences)
    {
        _taskGroups = taskGroups;
        _ungroupedTasks = ungroupedTasks;
        _preferences = preferences;
    }

    public void Start()
    {
        if (_isRunning) return;
        _isRunning = true;

        _loopCts?.Cancel();
        _loopCts = new CancellationTokenSource();
        var token = _loopCts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested && _isRunning)
            {
                try { await ScanAndEnforceAsync(); } catch { }

                int delayMs = Math.Clamp(_preferences.ScanIntervalMs, 150, 2000);
                if (_preferences.FastRealtimeCheck)
                    delayMs = Math.Min(delayMs, 250);

                try { await Task.Delay(delayMs, token); }
                catch (OperationCanceledException) { break; }
            }
        }, token);

        TryStartWmiWatcher();
    }

    public void Stop()
    {
        if (!_isRunning) return;
        _isRunning = false;
        try
        {
            _loopCts?.Cancel();
            _loopCts?.Dispose();
            _loopCts = null;
        }
        catch { }
        StopWmiWatcher();
    }

    public void ForceScanNow()
    {
        if (!_isRunning) return;
        _ = Task.Run(ScanAndEnforceAsync);
    }

    private void TryStartWmiWatcher()
    {
        try
        {
            var query = new WqlEventQuery("SELECT * FROM Win32_ProcessStartTrace");
            _wmiStartWatcher = new ManagementEventWatcher(query);
            _wmiStartWatcher.EventArrived += (_, _) => ForceScanNow();
            _wmiStartWatcher.Start();
        }
        catch { }
    }

    private void StopWmiWatcher()
    {
        try
        {
            _wmiStartWatcher?.Stop();
            _wmiStartWatcher?.Dispose();
            _wmiStartWatcher = null;
        }
        catch { }
    }

    public async Task ScanAndEnforceAsync()
    {
        if (!_isRunning) return;
        if (Interlocked.CompareExchange(ref _isScanningFlag, 1, 0) != 0) return;

        try { await Task.Run(ExecuteScanPass); }
        catch { }
        finally { Interlocked.Exchange(ref _isScanningFlag, 0); }
    }

    private sealed record RunningProcRaw(int Pid, string ExeName, string CompactName, bool HasVisibleWindow);

    private static List<RunningProcRaw> SnapshotRunningProcessesFast()
    {
        var visiblePids = new HashSet<uint>();
        try
        {
            EnumWindows((hWnd, _) =>
            {
                if (IsWindowVisible(hWnd))
                {
                    GetWindowThreadProcessId(hWnd, out uint pid);
                    if (pid > 4) visiblePids.Add(pid);
                }
                return true;
            }, IntPtr.Zero);
        }
        catch { }

        var list = new List<RunningProcRaw>(256);
        IntPtr snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1))
            return list;

        try
        {
            var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            if (Process32FirstW(snap, ref entry))
            {
                do
                {
                    if (entry.th32ProcessID <= 4 || string.IsNullOrWhiteSpace(entry.szExeFile))
                        continue;

                    string exe = NormalizeExeName(entry.szExeFile);
                    list.Add(new RunningProcRaw(
                        (int)entry.th32ProcessID,
                        exe,
                        NormalizeCompactKey(exe),
                        visiblePids.Contains(entry.th32ProcessID)));
                }
                while (Process32NextW(snap, ref entry));
            }
        }
        finally
        {
            CloseHandle(snap);
        }

        return list;
    }

    private sealed record MatchedBlockTarget(BlockedTaskItem TaskItem, TaskGroup? Group, string Reason);

    private void ExecuteScanPass()
    {
        if (!_isRunning) return;

        List<TaskGroup> groupsSnapshot;
        List<BlockedTaskItem> ungroupedSnapshot;
        bool monitorOnly = _preferences.MonitorModeOnly;

        try
        {
            groupsSnapshot = _taskGroups.ToList();
            ungroupedSnapshot = _ungroupedTasks.ToList();
        }
        catch { return; }

        var runningProcs = SnapshotRunningProcessesFast();
        if (runningProcs.Count == 0) return;

        // Build lookup sets of active windowed processes (for accurate parent-app detection)
        var windowedAnchors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rp in runningProcs)
        {
            if (rp.HasVisibleWindow)
            {
                windowedAnchors.Add(rp.ExeName);
                windowedAnchors.Add(rp.CompactName);
            }
        }

        // Build effective block map: exeName/compactName -> MatchedBlockTarget
        var activeBlockMap = new Dictionary<string, MatchedBlockTarget>(StringComparer.OrdinalIgnoreCase);
        bool es = LocalizationService.Instance.IsSpanish;

        // 1. Evaluate App Groups (each group applies its rule to 1 or multiple tasks)
        foreach (var group in groupsSnapshot)
        {
            bool anyAnchorActive = group.AnchorProcesses.Any(a =>
            {
                string normA = NormalizeExeName(a);
                return windowedAnchors.Contains(normA) || windowedAnchors.Contains(NormalizeCompactKey(normA));
            });

            if (group.IsParentCurrentlyRunning != anyAnchorActive)
            {
                bool captured = anyAnchorActive;
                var capturedGroup = group;
                RunOnUiThread(() => capturedGroup.IsParentCurrentlyRunning = captured);
            }

            if (!group.IsEnabled) continue;

            bool shouldBlockGroup = group.Mode switch
            {
                TaskRuleMode.AlwaysBlock => true,
                TaskRuleMode.BlockWhenParentInactive => !anyAnchorActive,
                TaskRuleMode.BlockWhenParentActive => anyAnchorActive,
                _ => false
            };

            if (!shouldBlockGroup) continue;

            List<BlockedTaskItem> groupTasks;
            try { groupTasks = group.Tasks.ToList(); }
            catch { continue; }

            string reason = es ? $"Grupo: {group.Name}" : $"Group: {group.Name}";
            foreach (var task in groupTasks)
            {
                if (!task.IsEnabled || string.IsNullOrWhiteSpace(task.ProcessName)) continue;
                string norm = NormalizeExeName(task.ProcessName);
                var target = new MatchedBlockTarget(task, group, reason);
                activeBlockMap[norm] = target;
                activeBlockMap[NormalizeCompactKey(norm)] = target;
            }
        }

        // 2. Evaluate Individual Ungrouped Tasks (each can have its own rule or AlwaysBlock)
        foreach (var task in ungroupedSnapshot)
        {
            if (string.IsNullOrWhiteSpace(task.ProcessName)) continue;

            bool anyAnchorActive = false;
            if (task.RuleMode != TaskRuleMode.AlwaysBlock)
            {
                anyAnchorActive = task.GetParsedAnchors().Any(a =>
                    windowedAnchors.Contains(a) || windowedAnchors.Contains(NormalizeCompactKey(a)));

                if (task.IsParentCurrentlyRunning != anyAnchorActive)
                {
                    bool captured = anyAnchorActive;
                    var capturedTask = task;
                    RunOnUiThread(() => capturedTask.IsParentCurrentlyRunning = captured);
                }
            }

            if (!task.IsEnabled) continue;

            bool shouldBlock = task.RuleMode switch
            {
                TaskRuleMode.AlwaysBlock => true,
                TaskRuleMode.BlockWhenParentInactive => !anyAnchorActive,
                TaskRuleMode.BlockWhenParentActive => anyAnchorActive,
                _ => false
            };

            if (!shouldBlock) continue;

            string norm = NormalizeExeName(task.ProcessName);
            string reason = es ? "Tarea Individual" : "Individual Task";
            var target = new MatchedBlockTarget(task, null, reason);
            activeBlockMap[norm] = target;
            activeBlockMap[NormalizeCompactKey(norm)] = target;
        }

        if (activeBlockMap.Count == 0) return;

        // 3. Enforce against running processes
        int currentPid = Environment.ProcessId;
        foreach (var rp in runningProcs)
        {
            if (rp.Pid == currentPid) continue;

            if (!activeBlockMap.TryGetValue(rp.ExeName, out var matched))
                activeBlockMap.TryGetValue(rp.CompactName, out matched);

            // Preserve Adobe companion detection (CCLibrary.exe & Adobe Creative Cloud node.exe)
            if (matched == null)
            {
                if (string.Equals(rp.ExeName, "CCLibrary.exe", StringComparison.OrdinalIgnoreCase))
                {
                    if (!activeBlockMap.TryGetValue("ccxprocess.exe", out matched))
                        activeBlockMap.TryGetValue("CoreSync.exe", out matched);
                }
                else if (string.Equals(rp.ExeName, "node.exe", StringComparison.OrdinalIgnoreCase) &&
                         activeBlockMap.TryGetValue("ccxprocess.exe", out var ccxMatch))
                {
                    string modPath = TryGetProcessPathFast(rp.Pid);
                    if (!string.IsNullOrEmpty(modPath) &&
                        (modPath.Contains("Adobe Creative Cloud Experience", StringComparison.OrdinalIgnoreCase) ||
                         modPath.Contains("CCXProcess", StringComparison.OrdinalIgnoreCase)))
                    {
                        matched = ccxMatch;
                    }
                }
            }

            if (matched != null)
            {
                bool killed = monitorOnly || TryKillPidRobust(rp.Pid);
                if (killed)
                {
                    string nowStr = DateTime.Now.ToString("HH:mm:ss");
                    var capturedMatch = matched;

                    RunOnUiThread(() =>
                    {
                        capturedMatch.TaskItem.BlockedCount++;
                        capturedMatch.TaskItem.LastBlockedTimeRaw = nowStr;
                        if (capturedMatch.Group != null)
                            capturedMatch.Group.TotalBlockedByGroup++;
                    });

                    var notification = new BlockEventNotification(
                        rp.ExeName, rp.Pid, capturedMatch.Reason, DateTime.Now, monitorOnly);

                    WriteLogLineIfEnabled(notification);
                    ProcessBlocked?.Invoke(notification);
                    CountsChanged?.Invoke();
                }
            }
        }
    }

    /// <summary>
    /// Fast, zero-delay query of executable path via Win32 QueryFullProcessImageNameW (avoids slow Process.MainModule).
    /// </summary>
    public static string TryGetProcessPathFast(int pid)
    {
        IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc == IntPtr.Zero) return string.Empty;
        try
        {
            var sb = new StringBuilder(512);
            uint size = (uint)sb.Capacity;
            return QueryFullProcessImageNameW(hProc, 0, sb, ref size) ? sb.ToString() : string.Empty;
        }
        catch { return string.Empty; }
        finally { CloseHandle(hProc); }
    }

    private static bool TryKillPidRobust(int pid)
    {
        bool terminated = false;

        // Stage 1: Direct Win32 OpenProcess + TerminateProcess
        try
        {
            IntPtr hProc = OpenProcess(PROCESS_TERMINATE, false, pid);
            if (hProc != IntPtr.Zero)
            {
                try
                {
                    if (TerminateProcess(hProc, 1))
                        terminated = true;
                }
                finally { CloseHandle(hProc); }
            }
        }
        catch { }

        // Stage 2: .NET Process.Kill
        if (!terminated)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                proc.Kill(entireProcessTree: true);
                terminated = true;
            }
            catch { }
        }

        // Stage 3: Silent taskkill fallback
        if (!terminated)
        {
            try
            {
                using var tk = Process.Start(new ProcessStartInfo
                {
                    FileName = "taskkill.exe",
                    Arguments = $"/F /PID {pid} /T",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
                tk?.WaitForExit(400);
                if (tk?.ExitCode == 0)
                    terminated = true;
            }
            catch { }
        }

        return terminated;
    }

    /// <summary>
    /// Ultra-fast (&lt;15ms) snapshot of active running processes using Win32 Toolhelp32 + QueryFullProcessImageNameW
    /// + GetProcessMemoryInfo + cached descriptions and instant badge/cached icons (zero UI delay).
    /// </summary>
    public static List<ActiveProcessInfo> GetActiveProcessesSnapshot()
    {
        var result = new List<ActiveProcessInfo>(160);
        IntPtr snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1))
            return result;

        try
        {
            var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            if (Process32FirstW(snap, ref entry))
            {
                do
                {
                    int pid = (int)entry.th32ProcessID;
                    if (pid <= 4 || string.IsNullOrWhiteSpace(entry.szExeFile)) continue;

                    string exeName = NormalizeExeName(entry.szExeFile);
                    string fullPath = string.Empty;
                    double memMb = 0;

                    IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                    if (hProc != IntPtr.Zero)
                    {
                        try
                        {
                            var sb = new StringBuilder(512);
                            uint size = (uint)sb.Capacity;
                            if (QueryFullProcessImageNameW(hProc, 0, sb, ref size))
                                fullPath = sb.ToString();

                            if (GetProcessMemoryInfo(hProc, out var memCounters, (uint)Marshal.SizeOf<PROCESS_MEMORY_COUNTERS>()))
                                memMb = memCounters.WorkingSetSize.ToUInt64() / (1024.0 * 1024.0);
                        }
                        catch { }
                        finally { CloseHandle(hProc); }
                    }

                    string desc = GetCachedDescription(exeName, fullPath);
                    result.Add(new ActiveProcessInfo
                    {
                        ProcessName = exeName,
                        Id = pid,
                        Description = desc,
                        ExecutablePath = fullPath,
                        MemoryText = memMb > 0 ? $"{memMb:F1} MB" : "—",
                        Icon = IconExtractorService.GetFastBadgeOrCachedIcon(exeName, fullPath)
                    });
                }
                while (Process32NextW(snap, ref entry));
            }
        }
        finally
        {
            CloseHandle(snap);
        }

        return result.OrderBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string GetCachedDescription(string exeName, string fullPath)
    {
        string key = !string.IsNullOrWhiteSpace(fullPath) ? fullPath : exeName;
        if (DescriptionCache.TryGetValue(key, out var cached))
            return cached;

        string desc = BlockedTaskItem.InferDefaultDescription(exeName);
        if (!string.IsNullOrWhiteSpace(fullPath) && File.Exists(fullPath))
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(fullPath);
                if (!string.IsNullOrWhiteSpace(info.FileDescription))
                    desc = info.FileDescription.Trim();
            }
            catch { }
        }

        DescriptionCache[key] = desc;
        return desc;
    }

    private static void RunOnUiThread(Action action)
    {
        try
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
                dispatcher.InvokeAsync(action);
            else
                action();
        }
        catch { }
    }

    private void WriteLogLineIfEnabled(BlockEventNotification ev)
    {
        if (!_preferences.EnableLogOnFile) return;
        try
        {
            string modeTag = ev.WasMonitorOnly ? "MONITOR" : "BLOCKED";
            string line = $"[{ev.Timestamp:yyyy-MM-dd HH:mm:ss}] [{modeTag}] {ev.ProcessName} (PID {ev.Pid}) - {ev.Reason}{Environment.NewLine}";
            File.AppendAllText(_logFilePath, line);
        }
        catch { }
    }

    public static string NormalizeExeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        string trimmed = name.Trim().Trim('"');
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : trimmed + ".exe";
    }

    public static string NormalizeCompactKey(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        return NormalizeExeName(name).ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("_", "");
    }

    public void Dispose() => Stop();
}
