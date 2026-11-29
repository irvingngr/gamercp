using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GamerCP.Services;

/// <summary>
/// Zero-injection Windows ETW (Event Tracing for Windows) FPS &amp; Frame-Time tracker.
/// Subscribes to Microsoft-Windows-DXGI and Microsoft-Windows-Dwm-Core Present events —
/// the exact same anti-cheat-safe mechanism used by Intel PresentMon and NVIDIA FrameView.
/// </summary>
public sealed class FpsMonitorEtw : IDisposable
{
    private const string SessionName = "GamerCP_FpsTrace_Session";

    // Microsoft-Windows-DXGI {CA11C036-0102-4A2D-A6AD-F03CFED5D3C9}
    private static readonly Guid DxgiProviderGuid = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    // Microsoft-Windows-Dwm-Core {9E9BBA3C-2E38-40CB-99F4-9E8281425164}
    private static readonly Guid DwmCoreProviderGuid = new("9E9BBA3C-2E38-40CB-99F4-9E8281425164");

    private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
    private const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
    private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
    private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
    private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
    private const uint EVENT_TRACE_CONTROL_STOP = 1;
    private const byte TRACE_LEVEL_INFORMATION = 4;

    private readonly ConcurrentDictionary<uint, ConcurrentQueue<long>> _pidFrameTimestamps = new();
    private readonly long _qpcFreq = Stopwatch.Frequency;
    private ulong _sessionHandle;
    private ulong _traceHandle = ulong.MaxValue;
    private Thread? _processingThread;
    private volatile bool _running;

    // Keep delegate alive for unmanaged callback lifetime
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

            string procName = string.Empty;
            if (fgPid > 4)
            {
                try
                {
                    string path = ProcessBlockerEngine.TryGetProcessPathFast((int)fgPid);
                    if (!string.IsNullOrEmpty(path))
                        procName = System.IO.Path.GetFileName(path);
                }
                catch { }
            }

            long now = Stopwatch.GetTimestamp();
            long windowTicks = _qpcFreq; // 1 second sliding window

            // Prefer foreground PID's DXGI presents; fallback to the highest-activity PID (e.g. DWM or game child process)
            ConcurrentQueue<long>? chosenQueue = null;
            if (fgPid > 0 && _pidFrameTimestamps.TryGetValue(fgPid, out var fgQueue))
            {
                PruneOld(fgQueue, now - windowTicks);
                if (fgQueue.Count >= 2)
                    chosenQueue = fgQueue;
            }

            if (chosenQueue == null)
            {
                int bestCount = 0;
                foreach (var kv in _pidFrameTimestamps)
                {
                    PruneOld(kv.Value, now - windowTicks);
                    int c = kv.Value.Count;
                    if (c > bestCount)
                    {
                        bestCount = c;
                        chosenQueue = kv.Value;
                    }
                }
            }

            if (chosenQueue == null)
                return (0, 0, 0, procName);

            long[] stamps = chosenQueue.ToArray();
            if (stamps.Length < 2)
                return (0, 0, 0, procName);

            // Compute FPS from timestamps inside the last 1.0s
            double elapsedSec = (stamps[^1] - stamps[0]) / (double)_qpcFreq;
            if (elapsedSec <= 0.001)
                return (0, 0, 0, procName);

            double fps = (stamps.Length - 1) / elapsedSec;
            double avgMs = 1000.0 / Math.Max(fps, 0.1);

            // Compute 1% low from frame deltas
            var deltasMs = new List<double>(stamps.Length - 1);
            for (int i = 1; i < stamps.Length; i++)
            {
                double dt = (stamps[i] - stamps[i - 1]) * 1000.0 / _qpcFreq;
                if (dt > 0.1 && dt < 1000.0)
                    deltasMs.Add(dt);
            }

            double onePctLow = fps;
            if (deltasMs.Count >= 5)
            {
                deltasMs.Sort();
                int idx99 = Math.Clamp((int)Math.Floor(deltasMs.Count * 0.99), 0, deltasMs.Count - 1);
                double p99Ms = deltasMs[idx99];
                if (p99Ms > 0.1)
                    onePctLow = Math.Min(fps, 1000.0 / p99Ms);
            }

            return (Math.Clamp(fps, 0, 999), Math.Clamp(avgMs, 0, 999), Math.Clamp(onePctLow, 0, 999), procName);
        }
        catch
        {
            return (0, 0, 0, string.Empty);
        }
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
        try
        {
            // Stop any orphaned session from a previous crash
            StopExistingSessionByName();

            int nameBytes = (SessionName.Length + 1) * 2;
            int structSize = Marshal.SizeOf<EVENT_TRACE_PROPERTIES>();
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
                        ClientContext = 1, // QPC clock
                        Flags = WNODE_FLAG_TRACED_GUID
                    },
                    BufferSize = 64,
                    MinimumBuffers = 4,
                    MaximumBuffers = 16,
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

                // Enable DXGI Present events (Event IDs 42 = Present_Start, 43 = Present_Stop)
                Guid dxgi = DxgiProviderGuid;
                EnableTraceEx2(_sessionHandle, ref dxgi, EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                    TRACE_LEVEL_INFORMATION, 0xFFFFFFFFFFFFFFFF, 0, 0, IntPtr.Zero);

                // Enable DWM Core frame events as fallback for non-DXGI / desktop apps
                Guid dwm = DwmCoreProviderGuid;
                EnableTraceEx2(_sessionHandle, ref dwm, EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                    TRACE_LEVEL_INFORMATION, 0x2, 0, 0, IntPtr.Zero);

                _eventCallback = OnEventRecord;

                var logFile = new EVENT_TRACE_LOGFILEW
                {
                    LoggerName = SessionName,
                    ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD,
                    EventRecordCallback = _eventCallback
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
    }

    private void OnEventRecord(ref EVENT_RECORD record)
    {
        if (!_running) return;
        ushort eventId = record.EventHeader.EventDescriptor.Id;
        Guid provider = record.EventHeader.ProviderId;

        bool isFramePresent =
            (provider == DxgiProviderGuid && (eventId == 42 || eventId == 55)) ||
            (provider == DwmCoreProviderGuid && (eventId == 15 || eventId == 16));

        if (!isFramePresent) return;

        uint pid = record.EventHeader.ProcessId;
        if (pid <= 4) return;

        var queue = _pidFrameTimestamps.GetOrAdd(pid, _ => new ConcurrentQueue<long>());
        queue.Enqueue(Stopwatch.GetTimestamp());

        // Keep queue bounded even at 500+ FPS
        while (queue.Count > 1200)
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
        _pidFrameTimestamps.Clear();
    }

    public void Dispose() => Stop();

    private static void ZeroMemory(IntPtr ptr, int length)
    {
        byte[] zeros = new byte[length];
        Marshal.Copy(zeros, 0, ptr, length);
    }

    #region Native Win32 ETW Interop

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
    private static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILEW logFile);

    [DllImport("advapi32.dll")]
    private static extern uint ProcessTrace(ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

    [DllImport("advapi32.dll")]
    private static extern uint CloseTrace(ulong traceHandle);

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

    [StructLayout(LayoutKind.Sequential)]
    private struct TIME_ZONE_INFORMATION
    {
        public int Bias;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public short[] StandardName;
        public SYSTEMTIME StandardDate;
        public int StandardBias;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public short[] DaylightName;
        public SYSTEMTIME DaylightDate;
        public int DaylightBias;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME
    {
        public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TRACE_LOGFILE_HEADER
    {
        public uint BufferSize;
        public uint Version;
        public uint ProviderVersion;
        public uint NumberOfProcessors;
        public long EndTime;
        public uint TimerResolution;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint BuffersWritten;
        public Guid LogInstanceGuid;
        public IntPtr LoggerName;
        public IntPtr LogFileName;
        public TIME_ZONE_INFORMATION TimeZone;
        public long BootTime;
        public long PerfFreq;
        public long StartTime;
        public uint ReservedFlags;
        public uint BuffersLost;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct EVENT_TRACE_LOGFILEW
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string? LogFileName;
        [MarshalAs(UnmanagedType.LPWStr)] public string? LoggerName;
        public long CurrentTime;
        public uint BuffersRead;
        public uint ProcessTraceMode;
        public EVENT_RECORD CurrentEvent;
        public TRACE_LOGFILE_HEADER LogfileHeader;
        public IntPtr BufferCallback;
        public uint BufferSize;
        public uint Filled;
        public uint EventsLost;
        public EventRecordCallback EventRecordCallback;
        public uint IsKernelTrace;
        public IntPtr Context;
    }

    #endregion
}
