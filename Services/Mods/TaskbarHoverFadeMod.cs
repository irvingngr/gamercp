using System.Runtime.InteropServices;
using System.Text;
using GamerCP.Models;

namespace GamerCP.Services.Mods;

/// <summary>
/// Pure native, zero-injection Taskbar Auto-Hide (Show on Hover) mod inspired by Windhawk.
/// Uses Win32 WS_EX_LAYERED + SetLayeredWindowAttributes on Shell_TrayWnd and all Shell_SecondaryTrayWnd
/// windows to smoothly fade taskbar opacity to HiddenOpacity when idle and restore full native appearance
/// (removing WS_EX_LAYERED and forcing redraw) at 100% opacity, on hover, or when disabled.
/// </summary>
public sealed class TaskbarHoverFadeMod : IDisposable
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x00080000;
    private const uint LWA_ALPHA = 0x00000002;

    private const uint RDW_INVALIDATE = 0x0001;
    private const uint RDW_ALLCHILDREN = 0x0080;
    private const uint RDW_UPDATENOW = 0x0100;
    private const uint RDW_FRAME = 0x0400;

    private sealed class TaskbarState
    {
        public IntPtr Hwnd;
        public bool IsHovering;
        public long MouseLeaveTick;
        public double CurrentAlpha = 255.0;
        public double StartAlpha = 255.0;
        public double TargetAlpha = 255.0;
        public long AnimStartTick;
        public bool IsLayeredApplied;
    }

    private readonly Dictionary<IntPtr, TaskbarState> _taskbars = new();
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private WindowsModsSettings _settings = new();
    private volatile bool _isEnabled;

    public bool IsEnabled => _isEnabled;

    public void Configure(WindowsModsSettings settings)
    {
        _settings = settings;
        if (!_isEnabled) return;

        int pct = Math.Clamp(_settings.TaskbarHiddenOpacity, 0, 100);
        double hiddenAlpha = pct >= 100 ? 255.0 : pct * 2.55;
        long now = Environment.TickCount64;

        lock (_taskbars)
        {
            foreach (var tb in _taskbars.Values)
            {
                if (!IsWindow(tb.Hwnd)) continue;

                if (pct >= 100)
                {
                    tb.CurrentAlpha = 255.0;
                    tb.StartAlpha = 255.0;
                    tb.TargetAlpha = 255.0;
                    RestoreTaskbarNativeAppearance(tb.Hwnd);
                    tb.IsLayeredApplied = false;
                }
                else if (!tb.IsHovering)
                {
                    tb.StartAlpha = tb.CurrentAlpha;
                    tb.TargetAlpha = hiddenAlpha;
                    tb.AnimStartTick = now;
                }
            }
        }
    }

    public void SetEnabled(bool enable, WindowsModsSettings settings)
    {
        _settings = settings;
        if (enable && !_isEnabled)
        {
            _isEnabled = true;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _loopTask = Task.Run(() => RunLoopAsync(token), token);
        }
        else if (!enable)
        {
            _isEnabled = false;
            try { _cts?.Cancel(); } catch { }
            try { _loopTask?.Wait(250); } catch { }
            try { _cts?.Dispose(); } catch { }
            _cts = null;
            _loopTask = null;
            RestoreAllTaskbars();
        }
    }

    private async Task RunLoopAsync(CancellationToken token)
    {
        long lastDiscoveryTick = 0;

        while (!token.IsCancellationRequested && _isEnabled)
        {
            try
            {
                long now = Environment.TickCount64;

                if (now - lastDiscoveryTick >= 2000 || _taskbars.Count == 0)
                {
                    DiscoverTaskbars(now);
                    lastDiscoveryTick = now;
                }

                GetCursorPos(out POINT cursor);
                int pct = Math.Clamp(_settings.TaskbarHiddenOpacity, 0, 100);
                double hiddenAlpha = pct >= 100 ? 255.0 : pct * 2.55;
                int hideDelay = Math.Max(0, _settings.TaskbarHideDelayMs);
                int fadeDuration = Math.Max(0, _settings.TaskbarFadeDurationMs);
                bool anyAnimating = false;

                lock (_taskbars)
                {
                    if (!_isEnabled) break;

                    var dead = new List<IntPtr>();

                    foreach (var kv in _taskbars)
                    {
                        var tb = kv.Value;
                        if (!IsWindow(tb.Hwnd))
                        {
                            dead.Add(kv.Key);
                            continue;
                        }

                        bool over = GetWindowRect(tb.Hwnd, out RECT r) &&
                                    cursor.X >= r.Left && cursor.X <= r.Right &&
                                    cursor.Y >= r.Top && cursor.Y <= r.Bottom;

                        if (over || pct >= 100)
                        {
                            tb.MouseLeaveTick = 0;
                            if (!tb.IsHovering || tb.TargetAlpha < 254.5)
                            {
                                tb.IsHovering = over;
                                tb.StartAlpha = tb.CurrentAlpha;
                                tb.TargetAlpha = 255.0;
                                tb.AnimStartTick = now;
                            }
                        }
                        else
                        {
                            if (tb.IsHovering)
                            {
                                if (tb.MouseLeaveTick == 0)
                                    tb.MouseLeaveTick = now;
                                else if (now - tb.MouseLeaveTick >= hideDelay)
                                {
                                    tb.IsHovering = false;
                                    tb.StartAlpha = tb.CurrentAlpha;
                                    tb.TargetAlpha = hiddenAlpha;
                                    tb.AnimStartTick = now;
                                }
                            }
                            else if (Math.Abs(tb.TargetAlpha - hiddenAlpha) > 0.5)
                            {
                                tb.StartAlpha = tb.CurrentAlpha;
                                tb.TargetAlpha = hiddenAlpha;
                                tb.AnimStartTick = now;
                            }
                        }

                        if (Math.Abs(tb.CurrentAlpha - tb.TargetAlpha) > 0.5)
                        {
                            anyAnimating = true;
                            if (fadeDuration <= 0)
                            {
                                tb.CurrentAlpha = tb.TargetAlpha;
                            }
                            else
                            {
                                double t = Math.Clamp((now - tb.AnimStartTick) / (double)fadeDuration, 0.0, 1.0);
                                double eased = 1.0 - Math.Pow(1.0 - t, 2.0);
                                tb.CurrentAlpha = tb.StartAlpha + (tb.TargetAlpha - tb.StartAlpha) * eased;
                            }

                            byte alphaByte = (byte)Math.Clamp(Math.Round(tb.CurrentAlpha), 0, 255);
                            if (alphaByte >= 255 && tb.TargetAlpha >= 254.5)
                            {
                                tb.CurrentAlpha = 255.0;
                                RestoreTaskbarNativeAppearance(tb.Hwnd);
                                tb.IsLayeredApplied = false;
                            }
                            else
                            {
                                ApplyTaskbarAlpha(tb.Hwnd, alphaByte);
                                tb.IsLayeredApplied = true;
                            }
                        }
                        else if (tb.TargetAlpha >= 254.5 && tb.IsLayeredApplied)
                        {
                            // Animation settled at 100% — strip WS_EX_LAYERED so native Win11 taskbar background returns
                            tb.CurrentAlpha = 255.0;
                            RestoreTaskbarNativeAppearance(tb.Hwnd);
                            tb.IsLayeredApplied = false;
                        }
                    }

                    foreach (var h in dead)
                        _taskbars.Remove(h);
                }

                await Task.Delay(anyAnimating ? 16 : 40, token);
            }
            catch (OperationCanceledException) { break; }
            catch
            {
                try { await Task.Delay(100, token); } catch { break; }
            }
        }
    }

    private static List<IntPtr> EnumerateTaskbarWindows()
    {
        var found = new List<IntPtr>();
        EnumWindows((hWnd, _) =>
        {
            var sb = new StringBuilder(64);
            if (GetClassNameW(hWnd, sb, sb.Capacity) > 0)
            {
                string cls = sb.ToString();
                if (string.Equals(cls, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(hWnd);
                }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private void DiscoverTaskbars(long now)
    {
        var found = EnumerateTaskbarWindows();
        int pct = Math.Clamp(_settings.TaskbarHiddenOpacity, 0, 100);
        double hiddenAlpha = pct >= 100 ? 255.0 : pct * 2.55;
        GetCursorPos(out POINT cursor);

        lock (_taskbars)
        {
            if (!_isEnabled) return;

            foreach (var hWnd in found)
            {
                if (_taskbars.ContainsKey(hWnd)) continue;

                bool over = GetWindowRect(hWnd, out RECT r) &&
                            cursor.X >= r.Left && cursor.X <= r.Right &&
                            cursor.Y >= r.Top && cursor.Y <= r.Bottom;

                double initialAlpha = (over || pct >= 100) ? 255.0 : hiddenAlpha;
                var tb = new TaskbarState
                {
                    Hwnd = hWnd,
                    IsHovering = over,
                    CurrentAlpha = initialAlpha,
                    StartAlpha = initialAlpha,
                    TargetAlpha = initialAlpha,
                    AnimStartTick = now
                };

                if (initialAlpha >= 254.5)
                {
                    RestoreTaskbarNativeAppearance(hWnd);
                    tb.IsLayeredApplied = false;
                }
                else
                {
                    ApplyTaskbarAlpha(hWnd, (byte)Math.Clamp(Math.Round(initialAlpha), 0, 255));
                    tb.IsLayeredApplied = true;
                }

                _taskbars[hWnd] = tb;
            }
        }
    }

    private void RestoreAllTaskbars()
    {
        var allTaskbars = new HashSet<IntPtr>(EnumerateTaskbarWindows());
        lock (_taskbars)
        {
            foreach (var h in _taskbars.Keys)
                allTaskbars.Add(h);
            _taskbars.Clear();
        }

        foreach (var hWnd in allTaskbars)
        {
            try
            {
                if (IsWindow(hWnd))
                    RestoreTaskbarNativeAppearance(hWnd);
            }
            catch { }
        }
    }

    private static void ApplyTaskbarAlpha(IntPtr hwnd, byte alpha)
    {
        try
        {
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            if ((exStyle & WS_EX_LAYERED) == 0)
                SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_LAYERED);
            SetLayeredWindowAttributes(hwnd, 0, alpha, LWA_ALPHA);
        }
        catch { }
    }

    private static void RestoreTaskbarNativeAppearance(IntPtr hwnd)
    {
        try
        {
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            if ((exStyle & WS_EX_LAYERED) != 0)
            {
                SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);
                SetWindowLong(hwnd, GWL_EXSTYLE, exStyle & ~WS_EX_LAYERED);
                RedrawWindow(hwnd, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE | RDW_UPDATENOW | RDW_FRAME | RDW_ALLCHILDREN);
            }
        }
        catch { }
    }

    public void Dispose()
    {
        SetEnabled(false, _settings);
    }

    #region Native Win32 Interop

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

    #endregion
}
