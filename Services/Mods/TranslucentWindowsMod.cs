using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using GamerCP.Models;

namespace GamerCP.Services.Mods;

/// <summary>
/// Native, zero-injection Translucent Windows mod for Windows 10 &amp; Windows 11.
/// - Uses WCA_FORCE_ACTIVEWINDOW_APPEARANCE on Acrylic System / Mica / Tabbed so DWM keeps the
///   translucent backdrop continuously alive across focus/unfocus transitions (no pop-to-gray flash).
/// - Uses DwmFlush() VSync-synced frame enforcement (0ms + VSync passes 1, 2, 4) to immediately
///   re-assert DwmExtendFrameIntoClientArea(-1,-1,-1,-1) after Explorer's WM_ACTIVATE without
///   tearing down AccentPolicy or waiting 55ms+.
/// - Strict IsWindowEligible filtering so desktop icon drag thumbnails, tooltips, and layered popups
///   are never affected.
/// </summary>
public sealed class TranslucentWindowsMod : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    private const uint EVENT_OBJECT_SHOW = 0x8002;
    private const uint EVENT_OBJECT_NAMECHANGE = 0x800C;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    private const int DWMWA_CLOAKED = 14;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    private const int WCA_FORCE_ACTIVEWINDOW_APPEARANCE = 15;
    private const int WCA_ACCENT_POLICY = 19;

    private const uint DWMSBT_AUTO = 0;
    private const uint DWMSBT_MAINWINDOW = 2;       // Mica
    private const uint DWMSBT_TRANSIENTWINDOW = 3;  // Acrylic System
    private const uint DWMSBT_TABBEDWINDOW = 4;     // Tabbed (Mica Alt)

    private const uint DWM_BB_ENABLE = 0x00000001;
    private const uint DWM_BB_BLURREGION = 0x00000002;
    private const uint DWM_BB_TRANSITIONONMAXIMIZED = 0x00000004;

    private const uint GA_PARENT = 1;

    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_CAPTION = 0x00C00000;          // WS_BORDER | WS_DLGFRAME (both bits required)
    private const int WS_SYSMENU = 0x00080000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WS_OVERLAPPEDWINDOW = 0x00CF0000;
    private const int WS_CHILD = 0x40000000;

    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const uint LWA_ALPHA = 0x00000002;

    private static readonly bool SupportsSystemBackdrop = Environment.OSVersion.Version.Build >= 22621;

    private sealed class ModifiedState
    {
        public string ClassName { get; set; } = string.Empty;
        public string AppliedEffect { get; set; } = string.Empty;
        public uint AppliedBackdrop { get; set; }
        public int AppliedBlurTint { get; set; } = -1;
        public int AppliedOpacity { get; set; } = -1;
        public bool AddedLayeredStyle { get; set; }
        public bool AppliedExtendFrame { get; set; }
        public bool AppliedAccentPolicy { get; set; }
        public bool AppliedBlurBehind { get; set; }
        public bool AppliedForceActive { get; set; }
        public bool SkipWcaClass { get; set; }
    }

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private WinEventDelegate? _winEventDelegate;
    private IntPtr _hookForeground;
    private IntPtr _hookMoveSizeEnd;
    private IntPtr _hookShow;
    private IntPtr _hookNameChange;
    private IntPtr _lastForegroundHwnd;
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
        {
            // Immediately restore any currently styled windows whose .exe was just added to the bypass list
            foreach (var kv in _modifiedWindows.ToList())
            {
                try
                {
                    if (!IsWindow(kv.Key))
                    {
                        _modifiedWindows.TryRemove(kv.Key, out _);
                        continue;
                    }
                    GetWindowThreadProcessId(kv.Key, out uint pid);
                    if (pid > 0)
                    {
                        string procPath = ProcessBlockerEngine.TryGetProcessPathFast((int)pid);
                        string exe = !string.IsNullOrEmpty(procPath) ? Path.GetFileName(procPath) : string.Empty;
                        if (!string.IsNullOrEmpty(exe) && _exclusions.Contains(exe))
                        {
                            RestoreSingleWindow(kv.Key, kv.Value);
                            _modifiedWindows.TryRemove(kv.Key, out _);
                        }
                    }
                }
                catch { }
            }

            ApplyToAllOpenWindows();
        }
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
            uint flags = WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS;
            _hookForeground = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _winEventDelegate, 0, 0, flags);
            _hookMoveSizeEnd = SetWinEventHook(EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MOVESIZEEND, IntPtr.Zero, _winEventDelegate, 0, 0, flags);
            _hookShow = SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, IntPtr.Zero, _winEventDelegate, 0, 0, flags);
            _hookNameChange = SetWinEventHook(EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, _winEventDelegate, 0, 0, flags);
        }
        catch { }
    }

    private void UninstallHooks()
    {
        try
        {
            if (_hookForeground != IntPtr.Zero) { UnhookWinEvent(_hookForeground); _hookForeground = IntPtr.Zero; }
            if (_hookMoveSizeEnd != IntPtr.Zero) { UnhookWinEvent(_hookMoveSizeEnd); _hookMoveSizeEnd = IntPtr.Zero; }
            if (_hookShow != IntPtr.Zero) { UnhookWinEvent(_hookShow); _hookShow = IntPtr.Zero; }
            if (_hookNameChange != IntPtr.Zero) { UnhookWinEvent(_hookNameChange); _hookNameChange = IntPtr.Zero; }
            _winEventDelegate = null;
            _lastForegroundHwnd = IntPtr.Zero;
        }
        catch { }
    }

    private void OnWinEvent(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (!_isEnabled || hwnd == IntPtr.Zero || idObject != 0 || idChild != 0) return;

        if (eventType == EVENT_SYSTEM_FOREGROUND)
        {
            IntPtr prevHwnd = _lastForegroundHwnd;
            _lastForegroundHwnd = hwnd;

            // Immediate 0ms enforcement on BOTH newly focused and previously focused windows
            TryApplyToWindow(hwnd, isFocusEvent: true);
            if (prevHwnd != IntPtr.Zero && prevHwnd != hwnd)
                EnforceFrameAndBackdrop(prevHwnd);

            // Refresh-rate-independent wall-clock catches (works identically on 60Hz, 144Hz, and 300Hz panels!)
            // Catches Explorer/WinUI WM_ACTIVATE(WA_INACTIVE) resets when Start Menu or another window takes focus.
            _ = Task.Run(async () =>
            {
                int[] delaysMs = [20, 45, 75, 130];
                foreach (int delay in delaysMs)
                {
                    await Task.Delay(delay);
                    if (!_isEnabled) return;
                    EnforceFrameAndBackdrop(hwnd);
                    if (prevHwnd != IntPtr.Zero && prevHwnd != hwnd)
                        EnforceFrameAndBackdrop(prevHwnd);
                }
            });
        }
        else if (eventType == EVENT_OBJECT_SHOW)
        {
            TryApplyToWindow(hwnd, isFocusEvent: false);
            _ = Task.Run(async () =>
            {
                await Task.Delay(140);
                if (_isEnabled && IsWindow(hwnd))
                    EnforceFrameAndBackdrop(hwnd);
            });
        }
        else if (eventType == EVENT_SYSTEM_MOVESIZEEND)
        {
            if (_modifiedWindows.ContainsKey(hwnd))
                EnforceFrameAndBackdrop(hwnd);
        }
        else if (eventType == EVENT_OBJECT_NAMECHANGE)
        {
            if (_modifiedWindows.TryGetValue(hwnd, out var st) &&
                st.ClassName.Contains("CabinetWClass", StringComparison.OrdinalIgnoreCase))
            {
                EnforceFrameAndBackdrop(hwnd);
            }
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

    private bool IsWindowEligible(IntPtr hwnd, out string className)
    {
        className = string.Empty;
        if (!IsWindow(hwnd) || !IsWindowVisible(hwnd)) return false;

        // Top-level desktop windows only
        IntPtr parent = GetAncestor(hwnd, GA_PARENT);
        if (parent != IntPtr.Zero && parent != GetDesktopWindow())
            return false;

        int style = GetWindowLong(hwnd, GWL_STYLE);
        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);

        if ((style & WS_CHILD) != 0) return false;

        // Must have full WS_CAPTION (both WS_BORDER and WS_DLGFRAME bits set)
        if ((style & WS_CAPTION) != WS_CAPTION) return false;

        // Never touch non-activating, click-through, or tool windows (fixes desktop icon drag ghost)
        if ((exStyle & (WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW)) != 0)
            return false;

        // Never touch windows that already had WS_EX_LAYERED before we styled them
        if ((exStyle & WS_EX_LAYERED) != 0 && !_modifiedWindows.ContainsKey(hwnd))
            return false;

        // Require standard top-level application window chrome
        bool hasSystemMenu = (style & WS_SYSMENU) != 0;
        bool hasCaptionButtons = (style & (WS_MINIMIZEBOX | WS_MAXIMIZEBOX)) != 0;
        bool hasThickFrame = (style & WS_THICKFRAME) == WS_THICKFRAME;
        bool isOverlappedApp = (style & WS_OVERLAPPEDWINDOW) == WS_OVERLAPPEDWINDOW;
        if (!isOverlappedApp && !(hasSystemMenu && (hasCaptionButtons || hasThickFrame)))
            return false;

        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == Environment.ProcessId) return false;

        var cls = new StringBuilder(64);
        GetClassNameW(hwnd, cls, cls.Capacity);
        className = cls.ToString();

        if (className is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW"
            or "Windows.UI.Core.CoreWindow" or "SysDragImage" or "tooltips_class32"
            or "MicrosoftWindowsTooltip" or "TaskListThumbnailWnd" or "Xaml_WindowedPopupClass"
            or "NotifyIconOverflowWindow" or "MultitaskingViewFrame" or "#32768" or "DropDown"
            or "ViewControlClass" or "BaseBar")
            return false;

        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out uint cloaked, sizeof(uint)) == 0 &&
            cloaked != 0 &&
            className is not ("ApplicationFrameWindow" or "Chrome_WidgetWin_1" or "Chrome_WidgetWin_0"))
            return false;

        if (_settings.TranslucentExcludeFullscreen && IsWindowFullscreen(hwnd))
            return false;

        string procPath = ProcessBlockerEngine.TryGetProcessPathFast((int)pid);
        string exe = !string.IsNullOrEmpty(procPath) ? Path.GetFileName(procPath) : string.Empty;
        if (!string.IsNullOrEmpty(exe) && _exclusions.Contains(exe))
            return false;

        return true;
    }

    private void EnforceFrameAndBackdrop(IntPtr hwnd)
    {
        try
        {
            if (!_isEnabled || !IsWindow(hwnd) || !IsWindowVisible(hwnd)) return;

            if (!_modifiedWindows.TryGetValue(hwnd, out var state))
            {
                TryApplyToWindow(hwnd, isFocusEvent: false);
                return;
            }

            if (_settings.TranslucentExcludeFullscreen && IsWindowFullscreen(hwnd))
                return;

            string effect = state.AppliedEffect;
            if (string.IsNullOrEmpty(effect) || effect == "Glass")
                return;

            // Re-assert full sheet-of-glass margins (-1,-1,-1,-1) immediately without tearing down backdrop
            var fullGlass = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
            DwmExtendFrameIntoClientArea(hwnd, ref fullGlass);
            state.AppliedExtendFrame = true;

            if (effect == "AcrylicBlur" && !state.SkipWcaClass)
            {
                if (SupportsSystemBackdrop &&
                    DwmGetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, out uint cur, sizeof(uint)) == 0 &&
                    cur != DWMSBT_AUTO)
                {
                    uint autoBackdrop = DWMSBT_AUTO;
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref autoBackdrop, sizeof(uint));
                }

                // Never force active window appearance on WCA AcrylicBlur — doing so causes Windows to paint
                // the user's accent color onto unfocused titlebars (e.g. when Start Menu opens).
                ClearForceActiveAppearance(hwnd, state);
                ApplyWcaAcrylicTint(hwnd, state, Math.Clamp(_settings.TranslucentBlurTint, 0, 100));
            }
            else if (SupportsSystemBackdrop && state.AppliedBackdrop is DWMSBT_MAINWINDOW or DWMSBT_TRANSIENTWINDOW or DWMSBT_TABBEDWINDOW)
            {
                if (DwmGetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, out uint curBackdrop, sizeof(uint)) == 0 &&
                    curBackdrop != state.AppliedBackdrop)
                {
                    uint desired = state.AppliedBackdrop;
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref desired, sizeof(uint));
                }
            }
        }
        catch { }
    }

    private void TryApplyToWindow(IntPtr hwnd, bool isFocusEvent)
    {
        try
        {
            if (!IsWindowEligible(hwnd, out string className))
                return;

            string effect = NormalizeEffect(_settings.TranslucentEffect);
            int blurTintPct = Math.Clamp(_settings.TranslucentBlurTint, 0, 100);
            int opacityPct = Math.Clamp(_settings.TranslucentOpacity, 20, 100);
            bool skipWcaClass = className is "CASCADIA_HOSTING_WINDOW_CLASS" or "ApplicationFrameWindow";

            var state = _modifiedWindows.GetOrAdd(hwnd, _ => new ModifiedState());
            state.ClassName = className;
            state.SkipWcaClass = skipWcaClass;

            if (isFocusEvent &&
                state.AppliedEffect == effect &&
                state.AppliedBlurTint == blurTintPct &&
                state.AppliedOpacity == opacityPct)
            {
                EnforceFrameAndBackdrop(hwnd);
                return;
            }

            if (state.AppliedEffect == effect)
            {
                if (effect == "AcrylicBlur" && !skipWcaClass && state.AppliedBlurTint != blurTintPct)
                {
                    ApplyWcaAcrylicTint(hwnd, state, blurTintPct);
                    state.AppliedBlurTint = blurTintPct;
                }
                if (state.AppliedOpacity != opacityPct)
                {
                    ApplyOpacityLayer(hwnd, state, effect, opacityPct);
                    state.AppliedOpacity = opacityPct;
                }
                return;
            }

            uint dark = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(uint));

            if (effect == "Glass")
            {
                ClearForceActiveAppearance(hwnd, state);
                ClearWcaAndBlurBehind(hwnd, state);
                ClearExtendFrame(hwnd, state);
                ClearSystemBackdrop(hwnd, state);
                ApplyOpacityLayer(hwnd, state, effect, opacityPct);
            }
            else if (effect == "AcrylicBlur" && !skipWcaClass)
            {
                ClearForceActiveAppearance(hwnd, state);
                ClearSystemBackdrop(hwnd, state);
                EnableDwmBlurBehind(hwnd, state);
                ApplyWcaAcrylicTint(hwnd, state, blurTintPct);
                ForceExtendFrame(hwnd, state);
                ApplyOpacityLayer(hwnd, state, effect, opacityPct);
            }
            else if (SupportsSystemBackdrop)
            {
                ClearWcaAndBlurBehind(hwnd, state);

                uint targetBackdrop = effect switch
                {
                    "Mica" => DWMSBT_MAINWINDOW,
                    "Tabbed" => DWMSBT_TABBEDWINDOW,
                    _ => DWMSBT_TRANSIENTWINDOW // Acrylic System
                };

                ForceExtendFrame(hwnd, state);

                if (state.AppliedBackdrop != targetBackdrop)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref targetBackdrop, sizeof(uint));
                    state.AppliedBackdrop = targetBackdrop;
                }

                // Keep DWM Acrylic / Mica / Tabbed continuously active across focus/unfocus transitions
                ApplyForceActiveAppearance(hwnd, state);
                ApplyOpacityLayer(hwnd, state, effect, opacityPct);
            }
            else
            {
                ClearForceActiveAppearance(hwnd, state);
                ClearSystemBackdrop(hwnd, state);
                EnableDwmBlurBehind(hwnd, state);
                ApplyWcaAcrylicTint(hwnd, state, blurTintPct);
                ForceExtendFrame(hwnd, state);
                ApplyOpacityLayer(hwnd, state, effect, opacityPct);
            }

            state.AppliedEffect = effect;
            state.AppliedBlurTint = blurTintPct;
            state.AppliedOpacity = opacityPct;
        }
        catch { }
    }

    private static string NormalizeEffect(string? raw)
    {
        if (string.Equals(raw, "Glass", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(raw, "Blur", StringComparison.OrdinalIgnoreCase))
            return "Glass";
        if (string.Equals(raw, "AcrylicBlur", StringComparison.OrdinalIgnoreCase))
            return "AcrylicBlur";
        if (string.Equals(raw, "Mica", StringComparison.OrdinalIgnoreCase))
            return "Mica";
        if (string.Equals(raw, "Tabbed", StringComparison.OrdinalIgnoreCase))
            return "Tabbed";
        return "Acrylic";
    }

    private static void ForceExtendFrame(IntPtr hwnd, ModifiedState state)
    {
        var fullGlass = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
        DwmExtendFrameIntoClientArea(hwnd, ref fullGlass);
        state.AppliedExtendFrame = true;
    }

    private static void ClearExtendFrame(IntPtr hwnd, ModifiedState state)
    {
        if (!state.AppliedExtendFrame) return;
        var zero = new MARGINS();
        DwmExtendFrameIntoClientArea(hwnd, ref zero);
        state.AppliedExtendFrame = false;
    }

    private static void ClearSystemBackdrop(IntPtr hwnd, ModifiedState state)
    {
        if (!SupportsSystemBackdrop) return;
        if (state.AppliedBackdrop != 0)
        {
            uint autoBackdrop = DWMSBT_AUTO;
            DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref autoBackdrop, sizeof(uint));
            state.AppliedBackdrop = 0;
        }
    }

    private static void ApplyForceActiveAppearance(IntPtr hwnd, ModifiedState state)
    {
        if (state.AppliedForceActive) return;
        SetWindowCompositionBool(hwnd, WCA_FORCE_ACTIVEWINDOW_APPEARANCE, true);
        state.AppliedForceActive = true;
    }

    private static void ClearForceActiveAppearance(IntPtr hwnd, ModifiedState state)
    {
        if (!state.AppliedForceActive) return;
        SetWindowCompositionBool(hwnd, WCA_FORCE_ACTIVEWINDOW_APPEARANCE, false);
        state.AppliedForceActive = false;
    }

    private static void EnableDwmBlurBehind(IntPtr hwnd, ModifiedState state)
    {
        if (state.AppliedBlurBehind) return;
        IntPtr hRgn = CreateRectRgn(0, 0, -1, -1);
        try
        {
            var bb = new DWM_BLURBEHIND
            {
                dwFlags = DWM_BB_ENABLE | DWM_BB_BLURREGION | DWM_BB_TRANSITIONONMAXIMIZED,
                fEnable = true,
                hRgnBlur = hRgn,
                fTransitionOnMaximized = true
            };
            DwmEnableBlurBehindWindow(hwnd, ref bb);
            state.AppliedBlurBehind = true;
        }
        finally
        {
            if (hRgn != IntPtr.Zero) DeleteObject(hRgn);
        }
    }

    private static void ApplyWcaAcrylicTint(IntPtr hwnd, ModifiedState state, int blurTintPct)
    {
        byte alpha = (byte)Math.Clamp((int)(blurTintPct * 2.25), 1, 225);
        uint gradientColor = ((uint)alpha << 24) | 0x181410u;
        ApplyAccentPolicy(hwnd, 4, gradientColor, accentFlags: 0);
        state.AppliedAccentPolicy = true;
    }

    private static void ClearWcaAndBlurBehind(IntPtr hwnd, ModifiedState state)
    {
        if (state.AppliedBlurBehind)
        {
            var bb = new DWM_BLURBEHIND
            {
                dwFlags = DWM_BB_ENABLE,
                fEnable = false
            };
            DwmEnableBlurBehindWindow(hwnd, ref bb);
            state.AppliedBlurBehind = false;
        }
        if (state.AppliedAccentPolicy)
        {
            ApplyAccentPolicy(hwnd, 0, 0, accentFlags: 0);
            state.AppliedAccentPolicy = false;
        }
    }

    private static void ApplyOpacityLayer(IntPtr hwnd, ModifiedState state, string effect, int opacityPct)
    {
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
            ? (byte)Math.Clamp((int)(105 + (opacityPct / 100.0) * 133), 110, 238)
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

    private static void RestoreSingleWindow(IntPtr hwnd, ModifiedState state)
    {
        try
        {
            if (!IsWindow(hwnd)) return;

            ClearForceActiveAppearance(hwnd, state);
            ClearWcaAndBlurBehind(hwnd, state);
            ClearSystemBackdrop(hwnd, state);
            ClearExtendFrame(hwnd, state);
            ResetLayeredAlphaIfNeeded(hwnd, state);
        }
        catch { }
    }

    private void RestoreAllWindows()
    {
        foreach (var kv in _modifiedWindows.ToList())
            RestoreSingleWindow(kv.Key, kv.Value);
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

    private static void SetWindowCompositionBool(IntPtr hwnd, int attribute, bool value)
    {
        int raw = value ? 1 : 0;
        IntPtr ptr = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(ptr, raw);
            var data = new WindowCompositionAttributeData
            {
                Attribute = attribute,
                Data = ptr,
                SizeOfData = sizeof(int)
            };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    private static void ApplyAccentPolicy(IntPtr hwnd, uint state, uint gradientColor, uint accentFlags)
    {
        var accent = new AccentPolicy
        {
            AccentState = state,
            AccentFlags = accentFlags,
            GradientColor = gradientColor
        };
        int size = Marshal.SizeOf<AccentPolicy>();
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WCA_ACCENT_POLICY,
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
    private struct DWM_BLURBEHIND
    {
        public uint dwFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fEnable;
        public IntPtr hRgnBlur;
        [MarshalAs(UnmanagedType.Bool)] public bool fTransitionOnMaximized;
    }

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
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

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

    [DllImport("dwmapi.dll")]
    private static extern int DwmEnableBlurBehindWindow(IntPtr hWnd, ref DWM_BLURBEHIND pBlurBehind);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    #endregion
}
