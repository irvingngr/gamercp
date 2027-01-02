using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace GamerCP.Services;

/// <summary>
/// Enables Windows 10/11 Acrylic Glass Blur, rounded corners (DWM), and click-through layered window styles.
/// Fixes first-launch DWM Acrylic synchronization cleanly via Handle-ready application &amp; DWM frame flush.
/// </summary>
public static class AcrylicWindowHelper
{
    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref uint attrValue, int attrSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint GW_HWNDPREV = 3;

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint SWP_NOSENDCHANGING = 0x0400;

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;

    private const uint DWMWCP_ROUND = 2;
    private const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;

    private enum AccentState
    {
        ACCENT_DISABLED = 0,
        ACCENT_ENABLE_GRADIENT = 1,
        ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
        ACCENT_ENABLE_BLURBEHIND = 3,
        ACCENT_ENABLE_ACRYLICBLURBEHIND = 4,
        ACCENT_INVALID_STATE = 5
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public AccentState AccentState;
        public uint AccentFlags;
        public uint GradientColor;
        public uint AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    public static void EnableAcrylicBlur(Window window, byte alphaOpacity = 102, uint tintBgr = 0x56260E, bool liquidGlassMode = false)
    {
        try
        {
            var helper = new WindowInteropHelper(window);
            IntPtr hwnd = helper.Handle;
            if (hwnd == IntPtr.Zero) return;

            // Enable dark mode frame and native 8px rounded corners on Windows 11
            uint darkMode = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(uint));

            uint cornerPref = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(uint));

            // Suppress Windows 11's native outer DWM border so only our single rounded WPF border is visible
            uint noBorder = DWMWA_COLOR_NONE;
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref noBorder, sizeof(uint));

            // Keep DWM acrylic tint alpha subtle so the desktop shines through; Liquid Glass uses even clearer optical refraction
            byte dwmAlpha = liquidGlassMode
                ? (byte)Math.Clamp((int)(alphaOpacity * 0.22), 14, 72)
                : (byte)Math.Clamp((int)(alphaOpacity * 0.35), 20, 110);
            uint gradientColor = ((uint)dwmAlpha << 24) | (tintBgr & 0xFFFFFF);
            var accent = new AccentPolicy
            {
                AccentState = AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND,
                AccentFlags = 2, // ACCENT_FLAG_DRAW_ALL_BORDERS / reliable initial DWM acrylic composition
                GradientColor = gradientColor
            };

            int accentStructSize = Marshal.SizeOf(accent);
            IntPtr accentPtr = Marshal.AllocHGlobal(accentStructSize);
            try
            {
                Marshal.StructureToPtr(accent, accentPtr, false);
                var data = new WindowCompositionAttributeData
                {
                    Attribute = 19, // WCA_ACCENT_POLICY
                    SizeOfData = accentStructSize,
                    Data = accentPtr
                };
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(accentPtr);
            }

            // Force DWM to commit the accent policy on first show (fixes first-launch opacity bug!)
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            try { DwmFlush(); } catch { }
        }
        catch
        {
            // Fallback gracefully to WPF translucent glass brush if DWM API is unavailable
        }
    }

    public static void SetOverlayWindowStyles(Window window, bool clickThrough, bool noActivate = true)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            exStyle |= WS_EX_TOOLWINDOW;
            if (noActivate)
                exStyle |= WS_EX_NOACTIVATE;
            else
                exStyle &= ~WS_EX_NOACTIVATE;

            if (clickThrough)
                exStyle |= WS_EX_TRANSPARENT;
            else
                exStyle &= ~WS_EX_TRANSPARENT;

            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }
        catch { }
    }

    /// <summary>
    /// Re-asserts HWND_TOPMOST without stealing focus ONLY when another process's visible window
    /// (such as Shell_TrayWnd / the Windows Taskbar after being clicked) has slipped above our overlay.
    /// Checking Z-order first avoids flicker and prevents Gamer CP overlays from fighting each other.
    /// </summary>
    public static void EnsureAboveTaskbar(Window window)
    {
        try
        {
            if (!window.IsVisible) return;
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            uint selfPid = (uint)Environment.ProcessId;
            IntPtr prev = GetWindow(hwnd, GW_HWNDPREV);
            bool otherProcessAbove = false;
            int guard = 0;

            while (prev != IntPtr.Zero && guard++ < 256)
            {
                if (IsWindowVisible(prev))
                {
                    GetWindowThreadProcessId(prev, out uint prevPid);
                    if (prevPid != 0 && prevPid != selfPid)
                    {
                        otherProcessAbove = true;
                        break;
                    }
                }
                prev = GetWindow(prev, GW_HWNDPREV);
            }

            if (otherProcessAbove)
            {
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOSENDCHANGING);
            }
        }
        catch { }
    }
}
