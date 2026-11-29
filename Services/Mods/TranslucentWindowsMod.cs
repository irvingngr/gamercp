using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using GamerCP.Models;

namespace GamerCP.Services.Mods;

/// <summary>
/// Native, zero-injection Translucent Windows mod for Windows 10 &amp; Windows 11.
/// - Windows 11 (22621+): Uses pure native DWMWA_SYSTEMBACKDROP_TYPE for Acrylic (DWMSBT_TRANSIENTWINDOW),
///   Mica (DWMSBT_MAINWINDOW), and Tabbed (DWMSBT_TABBEDWINDOW) without conflicting SetWindowCompositionAttribute
///   calls (fixing Explorer solid accent color bugs).
/// - Zero-flicker focus transitions: Queries DwmGetWindowAttribute before modifying and avoids redundant
///   DwmExtendFrameIntoClientArea / SetWindowCompositionAttribute tear-downs on focus/unfocus.
/// - Live Opacity slider works smoothly on all 4 modes (Acrylic, Mica, Tabbed, and Translucent Glass):
///   100% keeps pure native DWM material, while 20-99% applies GPU-composited LWA_ALPHA across the full window.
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
    private const uint DWMSBT_TABBEDWINDOW = 4;     // Tabbed (Mica Alt)

    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_CHILD = 0x40000000;
    private const int WS_EX_LAYERED = 0x00080000;
    private const uint LWA_ALPHA = 0x00000002;

    private static readonly bool SupportsSystemBackdrop = Environment.OSVersion.Version.Build >= 22621;

    private sealed class ModifiedState
    {
        public string AppliedEffect { get; set; } = string.Empty;
        public uint AppliedBackdrop { get; set; }
        public int AppliedOpacity { get; set; } = -1;
        public bool AddedLayeredStyle { get; set; }
        public bool AppliedExtendFrame { get; set; }
        public bool AppliedAccentPolicy { get; set; }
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
        if (!_isEnabled || hwnd == IntPtr.Zero || idObject != 0 || idChild != 0) return;

        if (eventType == EVENT_SYSTEM_FOREGROUND)
        {
            // Lightweight check: if already configured with matching backdrop, do NOT touch DWM so
            // Windows 11 performs its native smooth focus/unfocus transition without blinking.
            TryApplyToWindow(hwnd, isFocusEvent: true);
        }
        else if (eventType == EVENT_OBJECT_SHOW)
        {
            TryApplyToWindow(hwnd, isFocusEvent: false);
            _ = Task.Run(async () =>
            {
                await Task.Delay(200);
                if (_isEnabled && IsWindow(hwnd))
                    TryApplyToWindow(hwnd, isFocusEvent: true);
            });
        }
    }

    private void ApplyToAllOpenWindows()
    {
        try
        {
            EnumWindows((hWnd, _) =>
            {
                if (_isEnabled)
                    TryApplyToWindow(hWnd, isFocusEvent: false);
                return true;
            }, IntPtr.Zero);
        }
        catch { }
    }

    private void TryApplyToWindow(IntPtr hwnd, bool isFocusEvent)
    {
        try
        {
            if (!IsWindow(hwnd) || !IsWindowVisible(hwnd)) return;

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

            string effect = NormalizeEffect(_settings.TranslucentEffect);
            int opacityPct = Math.Clamp(_settings.TranslucentOpacity, 20, 100);
            var state = _modifiedWindows.GetOrAdd(hwnd, _ => new ModifiedState());

            // Fast zero-flicker path on focus change: if we already styled this window with the
            // same effect & opacity, ONLY re-assert DWMWA_SYSTEMBACKDROP_TYPE if the app overwrote it.
            if (isFocusEvent && state.AppliedEffect == effect && state.AppliedOpacity == opacityPct)
            {
                if (SupportsSystemBackdrop && state.AppliedBackdrop is DWMSBT_MAINWINDOW or DWMSBT_TRANSIENTWINDOW or DWMSBT_TABBEDWINDOW)
                {
                    if (DwmGetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, out uint curBackdrop, sizeof(uint)) == 0 &&
                        curBackdrop != state.AppliedBackdrop)
                    {
                        uint desired = state.AppliedBackdrop;
                        DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref desired, sizeof(uint));
                    }
                }
                return;
            }

            // If only opacity changed while keeping the same effect, update alpha ONLY (zero DWM flicker!)
            if (state.AppliedEffect == effect && state.AppliedOpacity != opacityPct)
            {
                ApplyOpacityLayer(hwnd, state, effect, opacityPct);
                state.AppliedOpacity = opacityPct;
                return;
            }

            // Full effect application (first time on this window, or user switched Backdrop Effect)
            uint dark = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(uint));

            if (effect == "Glass")
            {
                // Clean up any previous DWM backdrop or WCA accent policy only if we applied them
                if (state.AppliedAccentPolicy)
                {
                    ApplyAccentPolicy(hwnd, 0, 0);
                    state.AppliedAccentPolicy = false;
                }
                if (state.AppliedExtendFrame)
                {
                    var zero = new MARGINS();
                    DwmExtendFrameIntoClientArea(hwnd, ref zero);
                    state.AppliedExtendFrame = false;
                }
                if (SupportsSystemBackdrop && state.AppliedBackdrop != 0)
                {
                    uint autoBackdrop = DWMSBT_AUTO;
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref autoBackdrop, sizeof(uint));
                    state.AppliedBackdrop = 0;
                }

                ApplyOpacityLayer(hwnd, state, effect, opacityPct);
            }
            else if (SupportsSystemBackdrop)
            {
                // Windows 11 22H2+ native DWM System Backdrop (NEVER mix with SetWindowCompositionAttribute!)
                if (state.AppliedAccentPolicy)
                {
                    ApplyAccentPolicy(hwnd, 0, 0);
                    state.AppliedAccentPolicy = false;
                }

                uint targetBackdrop = effect switch
                {
                    "Mica" => DWMSBT_MAINWINDOW,
                    "Tabbed" => DWMSBT_TABBEDWINDOW,
                    _ => DWMSBT_TRANSIENTWINDOW // Acrylic
                };

                if (!state.AppliedExtendFrame)
                {
                    var fullGlass = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
                    DwmExtendFrameIntoClientArea(hwnd, ref fullGlass);
                    state.AppliedExtendFrame = true;
                }

                if (state.AppliedBackdrop != targetBackdrop)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref targetBackdrop, sizeof(uint));
                    state.AppliedBackdrop = targetBackdrop;
                }

                ApplyOpacityLayer(hwnd, state, effect, opacityPct);
            }
            else
            {
                // Windows 10 / Win11 21H2 fallback
                if (effect == "Acrylic")
                {
                    ResetLayeredAlphaIfNeeded(hwnd, state);
                    byte alpha = (byte)Math.Clamp((int)(opacityPct * 2.3), 35, 230);
                    ApplyAccentPolicy(hwnd, 4, ((uint)alpha << 24) | 0x201610u);
                    state.AppliedAccentPolicy = true;
                }
                else
                {
                    if (state.AppliedAccentPolicy)
                    {
                        ApplyAccentPolicy(hwnd, 0, 0);
                        state.AppliedAccentPolicy = false;
                    }
                    ApplyOpacityLayer(hwnd, state, "Glass", opacityPct);
                }
            }

            state.AppliedEffect = effect;
            state.AppliedOpacity = opacityPct;
        }
        catch { }
    }

    private static string NormalizeEffect(string? raw)
    {
        if (string.Equals(raw, "Glass", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(raw, "Blur", StringComparison.OrdinalIgnoreCase))
            return "Glass";
        if (string.Equals(raw, "Mica", StringComparison.OrdinalIgnoreCase))
            return "Mica";
        if (string.Equals(raw, "Tabbed", StringComparison.OrdinalIgnoreCase))
            return "Tabbed";
        return "Acrylic";
    }

    private static void ApplyOpacityLayer(IntPtr hwnd, ModifiedState state, string effect, int opacityPct)
    {
        if (!SupportsSystemBackdrop && effect == "Acrylic")
        {
            byte alpha = (byte)Math.Clamp((int)(opacityPct * 2.3), 35, 230);
            ApplyAccentPolicy(hwnd, 4, ((uint)alpha << 24) | 0x201610u);
            state.AppliedAccentPolicy = true;
            return;
        }

        // For Acrylic / Mica / Tabbed on Windows 11:
        // At 100%, remove WS_EX_LAYERED so pure native DWM backdrop is untouched.
        // Below 100%, smoothly scale GPU window opacity (including titlebar) with zero flicker.
        if (effect != "Glass" && opacityPct >= 99)
        {
            ResetLayeredAlphaIfNeeded(hwnd, state);
            return;
        }

        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        if ((ex & WS_EX_LAYERED) == 0)
        {
            SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_LAYERED);
            state.AddedLayeredStyle = true;
        }

        byte lwaAlpha = effect == "Glass"
            ? (byte)Math.Clamp((int)(105 + (opacityPct / 100.0) * 145), 115, 250)
            : (byte)Math.Clamp((int)(120 + (opacityPct / 100.0) * 135), 130, 252);

        SetLayeredWindowAttributes(hwnd, 0, lwaAlpha, LWA_ALPHA);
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

                if (SupportsSystemBackdrop && state.AppliedBackdrop != 0)
                {
                    uint autoBackdrop = DWMSBT_AUTO;
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref autoBackdrop, sizeof(uint));
                }

                if (state.AppliedExtendFrame)
                {
                    var zero = new MARGINS();
                    DwmExtendFrameIntoClientArea(hwnd, ref zero);
                }

                if (state.AppliedAccentPolicy)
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
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out uint attrValue, int attrSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    #endregion
}
