using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using GamerCP.Models;

namespace GamerCP.Services.Mods;

/// <summary>
/// Native, zero-injection Translucent Windows mod for Windows 10 &amp; Windows 11.
/// Provides 4 genuinely distinct, flicker-free visual styles (Acrylic, Mica, Tabbed, Translucent Glass)
/// that also style the top titlebar/caption area (clearing Windows' opaque caption tint via DWMWA_CAPTION_COLOR
/// + DwmExtendFrameIntoClientArea) and cleanly restore every modified window when turned OFF.
/// </summary>
public sealed class TranslucentWindowsMod : IDisposable
{
    private const uint EVENT_OBJECT_SHOW = 0x8002;
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    private const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;
    private const uint DWMWA_COLOR_DEFAULT = 0xFFFFFFFF;

    private const uint DWMSBT_AUTO = 0;
    private const uint DWMSBT_NONE = 1;
    private const uint DWMSBT_MAINWINDOW = 2;       // Mica
    private const uint DWMSBT_TRANSIENTWINDOW = 3;  // Acrylic
    private const uint DWMSBT_TABBEDWINDOW = 4;     // Tabbed (Mica Alt)

    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_CHILD = 0x40000000;
    private const int WS_EX_LAYERED = 0x00080000;
    private const uint LWA_ALPHA = 0x00000002;

    private sealed class ModifiedState
    {
        public bool AddedLayeredStyle { get; set; }
        public bool AppliedExtendFrame { get; set; }
    }

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private WinEventDelegate? _winEventDelegate;
    private IntPtr _hookForeground;
    private IntPtr _hookShow;
    private readonly ConcurrentDictionary<IntPtr, ModifiedState> _modifiedWindows = new();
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
            ApplyToAllOpenWindows(forceReapply: true);
    }

    public void SetEnabled(bool enable, WindowsModsSettings settings)
    {
        _settings = settings;
        Configure(settings);

        if (enable && !_isEnabled)
        {
            _isEnabled = true;
            InstallHooks();
            ApplyToAllOpenWindows(forceReapply: true);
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
        if (!_isEnabled || hwnd == IntPtr.Zero || idObject != 0 || idChild != 0) return;

        // Avoid re-applying to already-styled HWNDs during drag/focus to prevent any flicker
        if (_modifiedWindows.ContainsKey(hwnd)) return;

        TryApplyToWindow(hwnd, forceReapply: false);
    }

    private void ApplyToAllOpenWindows(bool forceReapply)
    {
        try
        {
            EnumWindows((hWnd, _) =>
            {
                if (_isEnabled)
                    TryApplyToWindow(hWnd, forceReapply);
                return true;
            }, IntPtr.Zero);
        }
        catch { }
    }

    private void TryApplyToWindow(IntPtr hwnd, bool forceReapply)
    {
        try
        {
            if (!IsWindow(hwnd) || !IsWindowVisible(hwnd)) return;
            if (!forceReapply && _modifiedWindows.ContainsKey(hwnd)) return;

            int style = GetWindowLong(hwnd, GWL_STYLE);
            if ((style & WS_CHILD) != 0 || (style & WS_CAPTION) == 0) return;

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == Environment.ProcessId) return;

            var cls = new StringBuilder(64);
            GetClassNameW(hwnd, cls, cls.Capacity);
            string className = cls.ToString();
            if (className is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW" or "Windows.UI.Core.CoreWindow")
                return;

            if (_settings.TranslucentExcludeFullscreen && IsWindowFullscreen(hwnd))
                return;

            string procPath = ProcessBlockerEngine.TryGetProcessPathFast((int)pid);
            string exe = !string.IsNullOrEmpty(procPath) ? Path.GetFileName(procPath) : string.Empty;
            if (!string.IsNullOrEmpty(exe) && _exclusions.Contains(exe))
                return;

            var state = _modifiedWindows.GetOrAdd(hwnd, _ => new ModifiedState());
            bool isWin11 = Environment.OSVersion.Version.Build >= 22000;
            bool isExplorer = string.Equals(exe, "explorer.exe", StringComparison.OrdinalIgnoreCase) ||
                              className.Contains("CabinetWClass", StringComparison.OrdinalIgnoreCase);

            // Force dark titlebar & strip solid blue/cyan caption accent color so the top bar reflects the backdrop
            uint dark = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(uint));

            uint noColor = DWMWA_COLOR_NONE;
            DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref noColor, sizeof(uint));

            string effect = _settings.TranslucentEffect ?? "Acrylic";

            if (string.Equals(effect, "Glass", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(effect, "Blur", StringComparison.OrdinalIgnoreCase))
            {
                // Uniform flicker-free window translucency (styles entire window + top caption bar)
                uint noneBackdrop = DWMSBT_NONE;
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref noneBackdrop, sizeof(uint));
                ApplyAccentPolicy(hwnd, 0, 0); // disable buggy ACCENT_ENABLE_BLURBEHIND

                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                if ((ex & WS_EX_LAYERED) == 0)
                {
                    SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_LAYERED);
                    state.AddedLayeredStyle = true;
                }

                // Map 20..95 slider into readable uniform alpha (140..246)
                byte lwaAlpha = (byte)Math.Clamp((int)(120 + (_settings.TranslucentOpacity / 100.0) * 130), 125, 248);
                SetLayeredWindowAttributes(hwnd, 0, lwaAlpha, LWA_ALPHA);
            }
            else
            {
                // Reset any prior LWA uniform alpha if switching from Glass mode
                ResetLayeredAlphaIfNeeded(hwnd, state);

                if (string.Equals(effect, "Mica", StringComparison.OrdinalIgnoreCase))
                {
                    // Pure Windows 11 Mica (wallpaper-sampled tint — DO NOT overwrite with WCA Acrylic)
                    ApplyAccentPolicy(hwnd, 0, 0);
                    uint mica = DWMSBT_MAINWINDOW;
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref mica, sizeof(uint));
                    ExtendTopOrFullFrame(hwnd, isExplorer, state);
                }
                else if (string.Equals(effect, "Tabbed", StringComparison.OrdinalIgnoreCase))
                {
                    // Pure Windows 11 Tabbed Mica Alt (deeper high-contrast backdrop — DO NOT overwrite with WCA Acrylic)
                    ApplyAccentPolicy(hwnd, 0, 0);
                    uint tabbed = DWMSBT_TABBEDWINDOW;
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref tabbed, sizeof(uint));
                    ExtendTopOrFullFrame(hwnd, isExplorer, state);
                }
                else
                {
                    // Frosted Acrylic: DWM Transient Acrylic + subtle frosted gradient on Win10 / Explorer
                    uint acrylic = DWMSBT_TRANSIENTWINDOW;
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref acrylic, sizeof(uint));
                    ExtendTopOrFullFrame(hwnd, isExplorer, state);

                    byte alpha = (byte)Math.Clamp((int)(_settings.TranslucentOpacity * 2.3), 30, 220);
                    if (!isWin11 || isExplorer)
                    {
                        ApplyAccentPolicy(hwnd, 4, ((uint)alpha << 24) | 0x201610u);
                    }
                    else
                    {
                        ApplyAccentPolicy(hwnd, 0, 0);
                    }
                }
            }
        }
        catch { }
    }

    private static void ExtendTopOrFullFrame(IntPtr hwnd, bool isExplorer, ModifiedState state)
    {
        try
        {
            // Extending frame across top caption / full client makes the Explorer top bar translucent too
            var margins = isExplorer
                ? new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 }
                : new MARGINS { cxLeftWidth = 0, cxRightWidth = 0, cyTopHeight = 48, cyBottomHeight = 0 };
            DwmExtendFrameIntoClientArea(hwnd, ref margins);
            state.AppliedExtendFrame = true;
        }
        catch { }
    }

    private static void ResetLayeredAlphaIfNeeded(IntPtr hwnd, ModifiedState state)
    {
        try
        {
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            if ((ex & WS_EX_LAYERED) != 0 && state.AddedLayeredStyle)
            {
                SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);
                SetWindowLong(hwnd, GWL_EXSTYLE, ex & ~WS_EX_LAYERED);
                state.AddedLayeredStyle = false;
            }
        }
        catch { }
    }

    private void RestoreAllWindows()
    {
        foreach (var kv in _modifiedWindows.ToList())
        {
            IntPtr hwnd = kv.Key;
            ModifiedState state = kv.Value;
            try
            {
                if (!IsWindow(hwnd)) continue;

                uint autoBackdrop = DWMSBT_AUTO;
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref autoBackdrop, sizeof(uint));

                uint defaultColor = DWMWA_COLOR_DEFAULT;
                DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref defaultColor, sizeof(uint));

                if (state.AppliedExtendFrame)
                {
                    var zero = new MARGINS();
                    DwmExtendFrameIntoClientArea(hwnd, ref zero);
                }

                ApplyAccentPolicy(hwnd, 0, 0);
                ResetLayeredAlphaIfNeeded(hwnd, state);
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
            IntPtr mon = MonitorFromWindow(hwnd, 2);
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
    private struct MARGINS { public int cxLeftWidth, cxRightWidth, cyTopHeight, cyBottomHeight; }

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
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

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

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    #endregion
}
