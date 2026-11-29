using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using GamerCP.Models;

namespace GamerCP.Services.Mods;

/// <summary>
/// Pure native, zero-injection implementation of IrvingNgr's "Taskbar auto-hide (show on hover)" fork.
/// Uses Win32 WS_EX_LAYERED + SetLayeredWindowAttributes on Shell_TrayWnd and all Shell_SecondaryTrayWnd
/// windows to smoothly fade taskbar opacity to HiddenOpacity (e.g. 15%) when idle and back to 100% on hover,
/// with configurable HideDelay (ms) and FadeDuration (ms). Restores 100% opacity cleanly on disable/exit.
/// </summary>
public sealed class TaskbarHoverFadeMod : IDisposable
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x00080000;
    private const uint LWA_ALPHA = 0x00000002;

    private sealed class TaskbarState
    {
        public IntPtr Hwnd;
        public bool IsHovering;
        public long MouseLeaveTick;
        public double CurrentAlpha = 255.0;
        public double StartAlpha = 255.0;
        public double TargetAlpha = 255.0;
        public long AnimStartTick;
    }

    private readonly Dictionary<IntPtr, TaskbarState> _taskbars = new();
    private CancellationTokenSource? _cts;
    private WindowsModsSettings _settings = new();
    private volatile bool _isEnabled;

    public bool IsEnabled => _isEnabled;

    public void Configure(WindowsModsSettings settings)
    {
        _settings = settings;
        if (_isEnabled)
        {
            double hiddenAlpha = Math.Clamp(_settings.TaskbarHiddenOpacity, 0, 100) * 2.55;
            long now = Environment.TickCount64;
            lock (_taskbars)
            {
                foreach (var tb in _taskbars.Values)
                {
                    if (!tb.IsHovering)
                    {
                        tb.StartAlpha = tb.CurrentAlpha;
                        tb.TargetAlpha = hiddenAlpha;
                        tb.AnimStartTick = now;
                    }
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
            _ = Task.Run(() => RunLoopAsync(token), token);
        }
        else if (!enable && _isEnabled)
        {
            _isEnabled = false;
            try { _cts?.Cancel(); _cts?.Dispose(); _cts = null; } catch { }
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

                // Re-discover primary & secondary taskbars every 2 seconds (handles Explorer restarts / monitor changes)
                if (now - lastDiscoveryTick >= 2000 || _taskbars.Count == 0)
                {
                    DiscoverTaskbars(now);
                    lastDiscoveryTick = now;
                }

                GetCursorPos(out POINT cursor);
                double hiddenAlpha = Math.Clamp(_settings.TaskbarHiddenOpacity, 0, 100) * 2.55;
                int hideDelay = Math.Max(0, _settings.TaskbarHideDelayMs);
                int fadeDuration = Math.Max(0, _settings.TaskbarFadeDurationMs);
                bool anyAnimating = false;

                lock (_taskbars)
                {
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

                        if (over)
                        {
                            tb.MouseLeaveTick = 0;
                            if (!tb.IsHovering)
                            {
                                tb.IsHovering = true;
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
                                // Smooth ease-out curve
                                double eased = 1.0 - Math.Pow(1.0 - t, 2.0);
                                tb.CurrentAlpha = tb.StartAlpha + (tb.TargetAlpha - tb.StartAlpha) * eased;
                            }

                            ApplyTaskbarAlpha(tb.Hwnd, (byte)Math.Clamp(Math.Round(tb.CurrentAlpha), 0, 255));
                        }
                    }

                    foreach (var h in dead)
                        _taskbars.Remove(h);
                }

                // 16ms (~60fps) while animating, 40ms low-CPU idle polling when static
                await Task.Delay(anyAnimating ? 16 : 40, token);
            }
            catch (OperationCanceledException) { break; }
            catch
            {
                try { await Task.Delay(100, token); } catch { break; }
            }
        }
    }

    private void DiscoverTaskbars(long now)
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

        double hiddenAlpha = Math.Clamp(_settings.TaskbarHiddenOpacity, 0, 100) * 2.55;
        GetCursorPos(out POINT cursor);

        lock (_taskbars)
        {
            foreach (var hWnd in found)
            {
                if (_taskbars.ContainsKey(hWnd)) continue;

                EnsureLayeredStyle(hWnd);
                bool over = GetWindowRect(hWnd, out RECT r) &&
                            cursor.X >= r.Left && cursor.X <= r.Right &&
                            cursor.Y >= r.Top && cursor.Y <= r.Bottom;

                var tb = new TaskbarState
                {
                    Hwnd = hWnd,
                    IsHovering = over,
                    CurrentAlpha = over ? 255.0 : hiddenAlpha,
                    StartAlpha = over ? 255.0 : hiddenAlpha,
                    TargetAlpha = over ? 255.0 : hiddenAlpha,
                    AnimStartTick = now
                };
                ApplyTaskbarAlpha(hWnd, (byte)Math.Clamp(Math.Round(tb.CurrentAlpha), 0, 255));
                _taskbars[hWnd] = tb;
            }
        }
    }

    private void RestoreAllTaskbars()
    {
        lock (_taskbars)
        {
            foreach (var tb in _taskbars.Values)
            {
                try
                {
                    if (IsWindow(tb.Hwnd))
                        ApplyTaskbarAlpha(tb.Hwnd, 255);
                }
                catch { }
            }
            _taskbars.Clear();
        }
    }

    private static void EnsureLayeredStyle(IntPtr hwnd)
    {
        try
        {
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            if ((exStyle & WS_EX_LAYERED) == 0)
                SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_LAYERED);
        }
        catch { }
    }

    private static void ApplyTaskbarAlpha(IntPtr hwnd, byte alpha)
    {
        try
        {
            EnsureLayeredStyle(hwnd);
            SetLayeredWindowAttributes(hwnd, 0, alpha, LWA_ALPHA);
        }
        catch { }
    }

    public void Dispose()
    {
        if (_isEnabled)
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

    #endregion
}
