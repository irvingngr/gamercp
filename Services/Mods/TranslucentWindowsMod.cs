using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using GamerCP.Models;

namespace GamerCP.Services.Mods;

/// <summary>
/// Native, zero-injection Translucent Windows mod for Windows 10 &amp; Windows 11.
/// Uses SetWinEventHook + DwmSetWindowAttribute (DWMWA_SYSTEMBACKDROP_TYPE) / SetWindowCompositionAttribute
/// to apply Acrylic, Mica, Tabbed, or Blur translucency to open desktop/Explorer/Win32 windows
/// and cleanly restores every modified HWND when toggled OFF or on app exit.
/// </summary>
public sealed class TranslucentWindowsMod : IDisposable
{
    private const uint EVENT_OBJECT_SHOW = 0x8002;
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    private const uint DWMSBT_AUTO = 0;
    private const uint DWMSBT_NONE = 1;
    private const uint DWMSBT_MAINWINDOW = 2;       // Mica
    private const uint DWMSBT_TRANSIENTWINDOW = 3;  // Acrylic
    private const uint DWMSBT_TABBEDWINDOW = 4;     // Tabbed Mica

    private const int GWL_STYLE = -16;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_CHILD = 0x40000000;

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private WinEventDelegate? _winEventDelegate;
    private IntPtr _hookForeground;
    private IntPtr _hookShow;
    private readonly ConcurrentDictionary<IntPtr, byte> _modifiedWindows = new();
    private WindowsModsSettings _settings = new();
    private HashSet<string> _exclusions = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _isEnabled;

    public bool IsEnabled => _isEnabled;

    public void Configure(WindowsModsSettings settings)
    {
        _settings = settings;
        _exclusions = new HashSet<string>(
            (settings.TranslucentExclusions ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            StringComparer.OrdinalIgnoreCase);

        if (_isEnabled)
            ApplyToAllOpenWindows();
    }

    public void SetEnabled(bool enable, WindowsModsSettings settings)
    {
        _settings = settings;
        Configure(settings);

        if (enable && !_isEnabled)
        {
            _isEnabled = true;
            InstallHooks();
            ApplyToAllOpenWindows();
        }
        else if (!enable && _isEnabled)
        {
            _isEnabled = false;
            UninstallHooks();
            RestoreAllWindows();
        }
    }

    private void InstallHooks()
    {
        try
        {
            _winEventDelegate = OnWinEvent;
            _hookForeground = SetWinEventHook(
                EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _winEventDelegate, 0, 0,
                WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            _hookShow = SetWinEventHook(
                EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW,
                IntPtr.Zero, _winEventDelegate, 0, 0,
                WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        }
        catch { }
    }

    private void UninstallHooks()
    {
        try
        {
            if (_hookForeground != IntPtr.Zero) { UnhookWinEvent(_hookForeground); _hookForeground = IntPtr.Zero; }
            if (_hookShow != IntPtr.Zero) { UnhookWinEvent(_hookShow); _hookShow = IntPtr.Zero; }
            _winEventDelegate = null;
        }
        catch { }
    }

    private void OnWinEvent(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (!_isEnabled || hwnd == IntPtr.Zero || idObject != 0) return;
        TryApplyToWindow(hwnd);
    }

    private void ApplyToAllOpenWindows()
    {
        try
        {
            EnumWindows((hWnd, _) =>
            {
                if (_isEnabled)
                    TryApplyToWindow(hWnd);
                return true;
            }, IntPtr.Zero);
        }
        catch { }
    }

    private void TryApplyToWindow(IntPtr hwnd)
    {
        try
        {
            if (!IsWindow(hwnd) || !IsWindowVisible(hwnd)) return;

            int style = GetWindowLong(hwnd, GWL_STYLE);
            if ((style & WS_CHILD) != 0 || (style & WS_CAPTION) == 0) return;

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == Environment.ProcessId) return;

            // Skip shell desktop/taskbar classes
            var cls = new StringBuilder(64);
            GetClassNameW(hwnd, cls, cls.Capacity);
            string className = cls.ToString();
            if (className is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW" or "Windows.UI.Core.CoreWindow")
                return;

            // Skip fullscreen apps/games if configured
            if (_settings.TranslucentExcludeFullscreen && IsWindowFullscreen(hwnd))
                return;

            // Check process exclusions
            string procPath = ProcessBlockerEngine.TryGetProcessPathFast((int)pid);
            if (!string.IsNullOrEmpty(procPath))
            {
                string exe = Path.GetFileName(procPath);
                if (_exclusions.Contains(exe))
                    return;
            }

            // Apply Windows 11 DWM System Backdrop (Acrylic / Mica / Tabbed)
            uint dark = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(uint));

            uint backdrop = _settings.TranslucentEffect switch
            {
                "Mica" => DWMSBT_MAINWINDOW,
                "Tabbed" => DWMSBT_TABBEDWINDOW,
                "Blur" => DWMSBT_NONE,
                _ => DWMSBT_TRANSIENTWINDOW // Acrylic
            };

            if (backdrop != DWMSBT_NONE)
            {
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(uint));
            }

            // Also apply subtle SetWindowCompositionAttribute for Win10 & classic Win32 windows
            byte alpha = (byte)Math.Clamp((int)(_settings.TranslucentOpacity * 2.55), 35, 235);
            uint accentState = _settings.TranslucentEffect == "Blur" ? 3u : 4u; // 3=BlurBehind, 4=AcrylicBlurBehind
            ApplyAccentPolicy(hwnd, accentState, ((uint)alpha << 24) | 0x201814u);

            _modifiedWindows.TryAdd(hwnd, 0);
        }
        catch { }
    }

    private void RestoreAllWindows()
    {
        foreach (var hwnd in _modifiedWindows.Keys.ToList())
        {
            try
            {
                if (!IsWindow(hwnd)) continue;
                uint autoBackdrop = DWMSBT_AUTO;
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref autoBackdrop, sizeof(uint));
                ApplyAccentPolicy(hwnd, 0, 0); // ACCENT_DISABLED
            }
            catch { }
        }
        _modifiedWindows.Clear();
    }

    private static bool IsWindowFullscreen(IntPtr hwnd)
    {
        try
        {
            if (!GetWindowRect(hwnd, out var rect)) return false;
            IntPtr mon = MonitorFromWindow(hwnd, 2); // MONITOR_DEFAULTTONEAREST
            if (mon == IntPtr.Zero) return false;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfoW(mon, ref mi)) return false;

            return rect.Left <= mi.rcMonitor.Left &&
                   rect.Top <= mi.rcMonitor.Top &&
                   rect.Right >= mi.rcMonitor.Right &&
                   rect.Bottom >= mi.rcMonitor.Bottom;
        }
        catch { return false; }
    }

    private static void ApplyAccentPolicy(IntPtr hwnd, uint state, uint gradientColor)
    {
        var accent = new AccentPolicy
        {
            AccentState = state,
            AccentFlags = state == 0 ? 0u : 2u,
            GradientColor = gradientColor
        };
        int size = Marshal.SizeOf<AccentPolicy>();
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = 19,
                Data = ptr,
                SizeOfData = size
            };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    public void Dispose()
    {
        if (_isEnabled)
            SetEnabled(false, _settings);
    }

    #region Native Win32 Interop

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy { public uint AccentState, AccentFlags, GradientColor, AnimationId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData { public int Attribute; public IntPtr Data; public int SizeOfData; }

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc,
        uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref uint attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    #endregion
}
