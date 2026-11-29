using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace GamerCP.Services;

/// <summary>
/// Zero-injection Windows ETW (Event Tracing for Windows) FPS &amp; Frame-Time tracker.
/// Subscribes to Microsoft-Windows-DXGI (DX10/11/12/Vulkan), Microsoft-Windows-D3D9 (DX9),
/// and Microsoft-Windows-DxgKrnl (OpenGL/Vulkan/DirectDraw kernel fallback) —
/// the same anti-cheat-safe mechanism used by Intel PresentMon and NVIDIA FrameView.
/// </summary>
public sealed class FpsMonitorEtw : IDisposable
{
    private const string SessionName = "GamerCP_FpsTrace_Session";

    // Microsoft-Windows-DXGI {CA11C036-0102-4A2D-A6AD-F03CFED5D3C9} — DX10/11/12/Vulkan
    private static readonly Guid DxgiProviderGuid = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    // Microsoft-Windows-D3D9 {783ACA0A-790E-4D7F-8451-AA850511C6B9} — DirectX 9
    private static readonly Guid D3d9ProviderGuid = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    // Microsoft-Windows-DxgKrnl {802EC45A-1E99-4B83-9920-87C98277BA9D} — Kernel Present fallback (OpenGL/Vulkan/DX9-12)
    private static readonly Guid DxgKrnlProviderGuid = new("802EC45A-1E99-4B83-9920-87C98277BA9D");

    private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
    private const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
    private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
    private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
    private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
    private const uint EVENT_TRACE_CONTROL_STOP = 1;
    private const byte TRACE_LEVEL_INFORMATION = 4;

    // Separate primary (DXGI/D3D9) and kernel fallback (DxgKrnl) queues so frames are never double-counted
    private readonly ConcurrentDictionary<uint, ConcurrentQueue<long>> _pidPrimaryFrames = new();
    private readonly ConcurrentDictionary<uint, ConcurrentQueue<long>> _pidKernelFrames = new();
    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private readonly long _qpcFreq = Stopwatch.Frequency;

    private ulong _sessionHandle;
    private ulong _traceHandle = ulong.MaxValue;
    private Thread? _processingThread;
    private volatile bool _running;

    // Keep unmanaged callback delegate pinned for session lifetime
    private EventRecordCallback? _eventCallback;

    public bool IsActive => _running;

    public (double Fps, double FrameTimeMs, double OnePercentLow, string ProcessName) GetForegroundStats()
    {
        try
        {
            IntPtr fg = GetForegroundWindow();
            uint fgPid = 0;
            if (fg != IntPtr.Zero)
                GetWindowThreadProcessId(fg, out fgPid);

            string fgProcName = GetProcessNameSafe(fgPid);

            long now = Stopwatch.GetTimestamp();
            long retentionCutoff = now - (_qpcFreq * 22 / 10); // 2.2s retention (survives 1s ETW flush cleanly)

            // 1. Exact foreground PID in primary DXGI / D3D9 queues
            if (TryComputeFromQueue(_pidPrimaryFrames, fgPid, retentionCutoff, out double fps, out double ms, out double low1))
                return (fps, ms, low1, fgProcName);

            // 2. Exact foreground PID in kernel DxgKrnl queue (OpenGL, Vulkan, older wrappers)
            if (TryComputeFromQueue(_pidKernelFrames, fgPid, retentionCutoff, out fps, out ms, out low1))
                return (fps, ms, low1, fgProcName);

            // 3. Highest-activity non-system/non-self process in primary DXGI / D3D9 queues
            //    (handles borderless/launcher child processes or while Gamer CP itself is focused during testing)
            if (TryComputeBestActive(_pidPrimaryFrames, retentionCutoff, out uint bestPid, out fps, out ms, out low1))
                return (fps, ms, low1, string.IsNullOrEmpty(fgProcName) || fgPid == _ownPid ? GetProcessNameSafe(bestPid) : fgProcName);

            // 4. Highest-activity non-system/non-self process in kernel DxgKrnl queue
            if (TryComputeBestActive(_pidKernelFrames, retentionCutoff, out bestPid, out fps, out ms, out low1))
                return (fps, ms, low1, string.IsNullOrEmpty(fgProcName) || fgPid == _ownPid ? GetProcessNameSafe(bestPid) : fgProcName);

            return (0, 0, 0, fgProcName);
        }
        catch
        {
            return (0, 0, 0, string.Empty);
        }
    }

    private bool TryComputeFromQueue(
        ConcurrentDictionary<uint, ConcurrentQueue<long>> map, uint pid, long retentionCutoff,
        out double fps, out double avgMs, out double onePctLow)
    {
        fps = avgMs = onePctLow = 0;
        if (pid <= 4 || pid == _ownPid) return false;
        if (!map.TryGetValue(pid, out var q)) return false;

        PruneOld(q, retentionCutoff);
        return ComputeMetrics(q, out fps, out avgMs, out onePctLow);
    }

    private bool TryComputeBestActive(
        ConcurrentDictionary<uint, ConcurrentQueue<long>> map, long retentionCutoff,
        out uint bestPid, out double fps, out double avgMs, out double onePctLow)
    {
        bestPid = 0;
        fps = avgMs = onePctLow = 0;
        ConcurrentQueue<long>? bestQueue = null;
        int bestCount = 0;

        foreach (var kv in map)
        {
            if (kv.Key <= 4 || kv.Key == _ownPid) continue;
            PruneOld(kv.Value, retentionCutoff);
            int c = kv.Value.Count;
            if (c >= 2 && c > bestCount)
            {
                string name = GetProcessNameSafe(kv.Key);
                if (string.Equals(name, "dwm.exe", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "csrss.exe", StringComparison.OrdinalIgnoreCase))
                    continue;

                bestCount = c;
                bestPid = kv.Key;
                bestQueue = kv.Value;
            }
        }

        if (bestQueue == null) return false;
        return ComputeMetrics(bestQueue, out fps, out avgMs, out onePctLow);
    }

    private bool ComputeMetrics(ConcurrentQueue<long> queue, out double fps, out double avgMs, out double onePctLow)
    {
        fps = avgMs = onePctLow = 0;
        long[] allStamps = queue.ToArray();
        if (allStamps.Length < 2) return false;

        // Use the most recent ~1.0 second window ending at the newest frame timestamp
        long newest = allStamps[^1];
        long windowStart = newest - _qpcFreq;
        int startIdx = 0;
        while (startIdx < allStamps.Length - 2 && allStamps[startIdx] < windowStart)
            startIdx++;

        int count = allStamps.Length - startIdx;
        if (count < 2) return false;

        double elapsedSec = (newest - allStamps[startIdx]) / (double)_qpcFreq;
        if (elapsedSec <= 0.005) return false;

        fps = Math.Clamp((count - 1) / elapsedSec, 1, 999);
        avgMs = Math.Clamp(1000.0 / fps, 0.1, 999);

        var deltasMs = new List<double>(count - 1);
        for (int i = startIdx + 1; i < allStamps.Length; i++)
        {
            double dt = (allStamps[i] - allStamps[i - 1]) * 1000.0 / _qpcFreq;
            if (dt > 0.05 && dt < 1000.0)
                deltasMs.Add(dt);
        }

        onePctLow = fps;
        if (deltasMs.Count >= 5)
        {
            deltasMs.Sort();
            int idx99 = Math.Clamp((int)Math.Floor(deltasMs.Count * 0.99), 0, deltasMs.Count - 1);
            double p99Ms = deltasMs[idx99];
            if (p99Ms > 0.1)
                onePctLow = Math.Clamp(Math.Min(fps, 1000.0 / p99Ms), 1, 999);
        }

        return true;
    }

    private static string GetProcessNameSafe(uint pid)
    {
        if (pid <= 4) return string.Empty;
        try
        {
            string path = ProcessBlockerEngine.TryGetProcessPathFast((int)pid);
            if (!string.IsNullOrEmpty(path))
                return Path.GetFileName(path);
        }
        catch { }
        return string.Empty;
    }

    private static void PruneOld(ConcurrentQueue<long> q, long cutoff)
    {
        while (q.TryPeek(out long oldest) && oldest < cutoff)
            q.TryDequeue(out _);
    }

    public void Start()
    {
        if (_running) return;
        _running = true;

        _processingThread = new Thread(RunTraceLoop)
        {
            IsBackground = true,
            Name = "GamerCP_EtwFpsMonitor",
            Priority = ThreadPriority.BelowNormal
        };
        _processingThread.Start();
    }

    private void RunTraceLoop()
    {
        IntPtr loggerNamePtr = IntPtr.Zero;
        try
        {
            StopExistingSessionByName();

            int nameBytes = (SessionName.Length + 1) * 2;
            int structSize = Marshal.SizeOf<EVENT_TRACE_PROPERTIES>(); // 120 bytes on x64
            int bufferSize = structSize + nameBytes;
            IntPtr propsPtr = Marshal.AllocHGlobal(bufferSize);

            try
            {
                ZeroMemory(propsPtr, bufferSize);
                var props = new EVENT_TRACE_PROPERTIES
                {
                    Wnode = new WNODE_HEADER
                    {
                        BufferSize = (uint)bufferSize,
                        Guid = Guid.NewGuid(),
                        ClientContext = 1, // QPC high-resolution clock
                        Flags = WNODE_FLAG_TRACED_GUID
                    },
                    BufferSize = 64,
                    MinimumBuffers = 4,
                    MaximumBuffers = 32,
                    LogFileMode = EVENT_TRACE_REAL_TIME_MODE,
                    FlushTimer = 1,
                    LoggerNameOffset = (uint)structSize
                };

                Marshal.StructureToPtr(props, propsPtr, false);
                uint startErr = StartTraceW(out _sessionHandle, SessionName, propsPtr);
                if (startErr != 0)
                {
                    _running = false;
                    return;
                }

                // 1. DXGI (DX10 / DX11 / DX12 / Vulkan DXGI)
                Guid dxgi = DxgiProviderGuid;
                EnableTraceEx2(_sessionHandle, ref dxgi, EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                    TRACE_LEVEL_INFORMATION, 0xFFFFFFFFFFFFFFFF, 0, 0, IntPtr.Zero);

                // 2. Direct3D 9 (DX9 games)
                Guid d3d9 = D3d9ProviderGuid;
                EnableTraceEx2(_sessionHandle, ref d3d9, EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                    TRACE_LEVEL_INFORMATION, 0xFFFFFFFFFFFFFFFF, 0, 0, IntPtr.Zero);

                // 3. DxgKrnl Base keyword (0x1 = Present_Info kernel fallback for OpenGL / Vulkan / DirectDraw)
                Guid dxgKrnl = DxgKrnlProviderGuid;
                EnableTraceEx2(_sessionHandle, ref dxgKrnl, EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                    TRACE_LEVEL_INFORMATION, 0x1, 0, 0, IntPtr.Zero);

                _eventCallback = OnEventRecord;
                loggerNamePtr = Marshal.StringToHGlobalUni(SessionName);

                var logFile = new EVENT_TRACE_LOGFILEW_X64
                {
                    LogFileName = IntPtr.Zero,
                    LoggerName = loggerNamePtr,
                    ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD,
                    EventRecordCallback = Marshal.GetFunctionPointerForDelegate(_eventCallback)
                };

                _traceHandle = OpenTraceW(ref logFile);
                if (_traceHandle == ulong.MaxValue)
                {
                    _running = false;
                    return;
                }

                ulong[] handles = [_traceHandle];
                ProcessTrace(handles, 1, IntPtr.Zero, IntPtr.Zero);
            }
            finally
            {
                Marshal.FreeHGlobal(propsPtr);
            }
        }
        catch
        {
            _running = false;
        }
        finally
        {
            if (loggerNamePtr != IntPtr.Zero)
                Marshal.FreeHGlobal(loggerNamePtr);
        }
    }

    private void OnEventRecord(ref EVENT_RECORD record)
    {
        if (!_running) return;

        uint pid = record.EventHeader.ProcessId;
        if (pid <= 4 || pid == _ownPid) return;

        ushort eventId = record.EventHeader.EventDescriptor.Id;
        Guid provider = record.EventHeader.ProviderId;

        bool isPrimary =
            (provider == DxgiProviderGuid && (eventId == 42 || eventId == 55)) ||
            (provider == D3d9ProviderGuid && eventId == 1);

        bool isKernel = !isPrimary && (provider == DxgKrnlProviderGuid && eventId == 184);

        if (!isPrimary && !isKernel) return;

        // EventHeader.TimeStamp is the exact QPC timestamp captured when Present() was called
        long ts = record.EventHeader.TimeStamp > 0 ? record.EventHeader.TimeStamp : Stopwatch.GetTimestamp();

        var map = isPrimary ? _pidPrimaryFrames : _pidKernelFrames;
        var queue = map.GetOrAdd(pid, _ => new ConcurrentQueue<long>());
        queue.Enqueue(ts);

        while (queue.Count > 1500)
            queue.TryDequeue(out _);
    }

    private static void StopExistingSessionByName()
    {
        try
        {
            int nameBytes = (SessionName.Length + 1) * 2;
            int structSize = Marshal.SizeOf<EVENT_TRACE_PROPERTIES>();
            int bufferSize = structSize + nameBytes;
            IntPtr ptr = Marshal.AllocHGlobal(bufferSize);
            try
            {
                ZeroMemory(ptr, bufferSize);
                var props = new EVENT_TRACE_PROPERTIES
                {
                    Wnode = new WNODE_HEADER { BufferSize = (uint)bufferSize },
                    LoggerNameOffset = (uint)structSize
                };
                Marshal.StructureToPtr(props, ptr, false);
                ControlTraceW(0, SessionName, ptr, EVENT_TRACE_CONTROL_STOP);
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        catch { }
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;

        try
        {
            if (_traceHandle != ulong.MaxValue)
            {
                CloseTrace(_traceHandle);
                _traceHandle = ulong.MaxValue;
            }
        }
        catch { }

        StopExistingSessionByName();
        _pidPrimaryFrames.Clear();
        _pidKernelFrames.Clear();
    }

    public void Dispose() => Stop();

    private static void ZeroMemory(IntPtr ptr, int length)
    {
        byte[] zeros = new byte[length];
        Marshal.Copy(zeros, 0, ptr, length);
    }

    #region Native Win32 ETW Interop (Verified Win64 evntrace.h Layouts)

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint StartTraceW(out ulong sessionHandle, string sessionName, IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ControlTraceW(ulong sessionHandle, string sessionName, IntPtr properties, uint controlCode);

    [DllImport("advapi32.dll")]
    private static extern uint EnableTraceEx2(
        ulong traceHandle, ref Guid providerId, uint controlCode, byte level,
        ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILEW_X64 logFile);

    [DllImport("advapi32.dll")]
    private static extern uint ProcessTrace(ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

    [DllImport("advapi32.dll")]
    private static extern uint CloseTrace(ulong traceHandle);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void EventRecordCallback(ref EVENT_RECORD eventRecord);

    [StructLayout(LayoutKind.Sequential)]
    private struct WNODE_HEADER
    {
        public uint BufferSize;
        public uint ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE_PROPERTIES
    {
        public WNODE_HEADER Wnode;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_DESCRIPTOR
    {
        public ushort Id;
        public byte Version;
        public byte Channel;
        public byte Level;
        public byte Opcode;
        public ushort Task;
        public ulong Keyword;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_HEADER
    {
        public ushort Size;
        public ushort HeaderType;
        public ushort Flags;
        public ushort EventProperty;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid ProviderId;
        public EVENT_DESCRIPTOR EventDescriptor;
        public ulong ProcessorTime;
        public Guid ActivityId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ETW_BUFFER_CONTEXT
    {
        public byte ProcessorNumber;
        public byte Alignment;
        public ushort LoggerId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_RECORD
    {
        public EVENT_HEADER EventHeader;
        public ETW_BUFFER_CONTEXT BufferContext;
        public ushort ExtendedDataCount;
        public ushort UserDataLength;
        public IntPtr ExtendedData;
        public IntPtr UserData;
        public IntPtr UserContext;
    }

    // Exact Windows SDK x64 EVENT_TRACE_LOGFILEW layout (448 bytes total):
    //   +0   LogFileName (8)
    //   +8   LoggerName (8)
    //   +16  CurrentTime (8)
    //   +24  BuffersRead (4)
    //   +28  ProcessTraceMode (4)
    //   +32  CurrentEvent (EVENT_TRACE = 88 bytes)
    //   +120 LogfileHeader (TRACE_LOGFILE_HEADER = 280 bytes)
    //   +400 BufferCallback (8)
    //   +408 BufferSize (4)
    //   +412 Filled (4)
    //   +416 EventsLost (4) + 4 bytes alignment padding
    //   +424 EventRecordCallback (8)
    //   +432 IsKernelTrace (4) + 4 bytes alignment padding
    //   +440 Context (8)
    [StructLayout(LayoutKind.Explicit, Size = 448)]
    private struct EVENT_TRACE_LOGFILEW_X64
    {
        [FieldOffset(0)] public IntPtr LogFileName;
        [FieldOffset(8)] public IntPtr LoggerName;
        [FieldOffset(28)] public uint ProcessTraceMode;
        [FieldOffset(424)] public IntPtr EventRecordCallback;
        [FieldOffset(440)] public IntPtr Context;
    }

    #endregion
}
