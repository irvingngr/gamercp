using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace GamerCP.Services.Mods;

/// <summary>
/// Zero-injection native Win32 layered window overlay that draws an optical Liquid Glass
/// chromatic-specular bevel rim, inner caustic ring, top curved sheen, and bottom bounce line
/// around the currently active translucent window.
/// Always positioned strictly above the target window and strictly below topmost/popup windows.
/// </summary>
public sealed class LiquidGlassRimOverlay : IDisposable
{
    private const string StaticClassName = "STATIC";
    private const int WS_POPUP = unchecked((int)0x80000000);

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const uint GW_HWNDPREV = 3;
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;

    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int SW_HIDE = 0;

    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int DWMWA_CLOAKED = 14;

    private const byte AC_SRC_OVER = 0x00;
    private const byte AC_SRC_ALPHA = 0x01;
    private const uint ULW_ALPHA = 0x00000002;

    private static readonly bool IsWindows11OrLater = Environment.OSVersion.Version.Build >= 22000;

    private IntPtr _overlayHwnd;
    private IntPtr _targetHwnd;
    private int _intensityPct = 75;
    private int _lastWidth;
    private int _lastHeight;
    private int _lastCornerRadiusPx;
    private int _lastIntensityPct = -1;
    private bool _isVisible;
    private bool _disposed;

    public void TrackWindow(IntPtr targetHwnd, int intensityPct)
    {
        if (_disposed) return;
        RunOnUiThread(() =>
        {
            if (_disposed) return;
            _targetHwnd = targetHwnd;
            _intensityPct = Math.Clamp(intensityPct, 0, 100);
            UpdateOverlayOnUiThread();
        });
    }

    public void RefreshPosition()
    {
        if (_disposed) return;
        RunOnUiThread(() =>
        {
            if (_disposed || _targetHwnd == IntPtr.Zero) return;
            UpdateOverlayOnUiThread();
        });
    }

    public void Hide()
    {
        if (_disposed) return;
        RunOnUiThread(HideOnUiThread);
    }

    private static void RunOnUiThread(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
            return;

        if (dispatcher.CheckAccess())
            action();
        else
            dispatcher.BeginInvoke(action);
    }

    private void EnsureOverlayCreated()
    {
        if (_overlayHwnd != IntPtr.Zero) return;

        int exStyle = WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
        _overlayHwnd = CreateWindowExW(
            exStyle,
            StaticClassName,
            "GamerCP_LiquidGlassRim",
            WS_POPUP,
            0, 0, 0, 0,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero);
    }

    private void HideOnUiThread()
    {
        if (_overlayHwnd != IntPtr.Zero && _isVisible)
        {
            ShowWindow(_overlayHwnd, SW_HIDE);
            _isVisible = false;
        }
    }

    private void UpdateOverlayOnUiThread()
    {
        IntPtr target = _targetHwnd;
        if (target == IntPtr.Zero ||
            !IsWindow(target) ||
            !IsWindowVisible(target) ||
            IsIconic(target) ||
            IsZoomed(target) ||
            IsCloaked(target) ||
            IsWindowFullscreen(target))
        {
            HideOnUiThread();
            return;
        }

        if (!TryGetFrameBounds(target, out RECT rect))
        {
            HideOnUiThread();
            return;
        }

        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width < 120 || height < 80)
        {
            HideOnUiThread();
            return;
        }

        EnsureOverlayCreated();
        if (_overlayHwnd == IntPtr.Zero) return;

        double dpiScale = GetDpiScale(target);
        float cornerRadius = IsWindows11OrLater ? (float)(8.0 * dpiScale) : 2.0f;
        int cornerRadiusPx = (int)Math.Round(cornerRadius);

        bool needsRedraw = !_isVisible ||
                           width != _lastWidth ||
                           height != _lastHeight ||
                           cornerRadiusPx != _lastCornerRadiusPx ||
                           _intensityPct != _lastIntensityPct;

        if (needsRedraw)
        {
            RenderRimBitmap(width, height, dpiScale, cornerRadius, _intensityPct);
            _lastWidth = width;
            _lastHeight = height;
            _lastCornerRadiusPx = cornerRadiusPx;
            _lastIntensityPct = _intensityPct;
        }

        IntPtr insertAfter = FindSafeInsertAfter(target);
        SetWindowPos(
            _overlayHwnd,
            insertAfter,
            rect.Left,
            rect.Top,
            width,
            height,
            SWP_NOACTIVATE | SWP_SHOWWINDOW);
        _isVisible = true;
    }

    private IntPtr FindSafeInsertAfter(IntPtr targetHwnd)
    {
        IntPtr prev = GetWindow(targetHwnd, GW_HWNDPREV);
        int guard = 0;
        while (prev == _overlayHwnd && guard++ < 8)
            prev = GetWindow(prev, GW_HWNDPREV);

        if (prev == IntPtr.Zero)
            return HWND_TOP;

        int prevEx = GetWindowLong(prev, GWL_EXSTYLE);
        if ((prevEx & WS_EX_TOPMOST) != 0)
            return HWND_TOP;

        return prev;
    }

    private void RenderRimBitmap(int width, int height, double dpiScale, float cornerRadius, int intensityPct)
    {
        float scale = (float)dpiScale;
        float alphaScale = 0.55f + 0.45f * (Math.Clamp(intensityPct, 0, 100) / 100.0f);

        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingMode = CompositingMode.SourceOver;

            // 1. Outer Chromatic-Specular Rim (5-stop diagonal pearlescent -> cyan -> crystal -> violet -> white)
            float outerPenWidth = 1.6f * scale;
            float outerInset = outerPenWidth * 0.5f;
            var outerRect = new RectangleF(outerInset, outerInset, width - outerPenWidth, height - outerPenWidth);
            if (outerRect.Width > 2 && outerRect.Height > 2)
            {
                using var outerPath = CreateRoundedRectPath(outerRect, Math.Max(1f, cornerRadius - outerInset * 0.5f));
                using var outerBrush = new LinearGradientBrush(
                    new PointF(0, 0),
                    new PointF(width, height),
                    ScaleColor(220, 255, 255, 255, alphaScale),
                    ScaleColor(205, 255, 255, 255, alphaScale));
                outerBrush.InterpolationColors = new ColorBlend(5)
                {
                    Colors =
                    [
                        ScaleColor(220, 255, 255, 255, alphaScale),
                        ScaleColor(145, 145, 232, 255, alphaScale),
                        ScaleColor(48, 220, 238, 255, alphaScale),
                        ScaleColor(125, 196, 174, 255, alphaScale),
                        ScaleColor(205, 255, 255, 255, alphaScale)
                    ],
                    Positions = [0.0f, 0.22f, 0.50f, 0.78f, 1.0f]
                };
                using var outerPen = new Pen(outerBrush, outerPenWidth);
                g.DrawPath(outerPen, outerPath);
            }

            // 2. Dark Inner Refraction Crease (thick-glass bevel depth)
            float creaseInset = 1.8f * scale;
            float creasePenWidth = 1.0f * scale;
            var creaseRect = new RectangleF(creaseInset, creaseInset, width - creaseInset * 2f, height - creaseInset * 2f);
            if (creaseRect.Width > 2 && creaseRect.Height > 2)
            {
                using var creasePath = CreateRoundedRectPath(creaseRect, Math.Max(1f, cornerRadius - creaseInset * 0.7f));
                using var creasePen = new Pen(ScaleColor(52, 6, 12, 24, alphaScale), creasePenWidth);
                g.DrawPath(creasePen, creasePath);
            }

            // 3. Inner Specular Caustic Ring
            float innerInset = 2.8f * scale;
            float innerPenWidth = 1.15f * scale;
            var innerRect = new RectangleF(innerInset, innerInset, width - innerInset * 2f, height - innerInset * 2f);
            if (innerRect.Width > 2 && innerRect.Height > 2)
            {
                using var innerPath = CreateRoundedRectPath(innerRect, Math.Max(1f, cornerRadius - innerInset * 0.8f));
                using var innerBrush = new LinearGradientBrush(
                    new PointF(0, 0),
                    new PointF(width, height),
                    ScaleColor(130, 255, 255, 255, alphaScale),
                    ScaleColor(95, 232, 244, 255, alphaScale));
                innerBrush.InterpolationColors = new ColorBlend(5)
                {
                    Colors =
                    [
                        ScaleColor(130, 255, 255, 255, alphaScale),
                        ScaleColor(35, 165, 243, 252, alphaScale),
                        Color.FromArgb(0, 255, 255, 255),
                        ScaleColor(30, 196, 181, 253, alphaScale),
                        ScaleColor(95, 232, 244, 255, alphaScale)
                    ],
                    Positions = [0.0f, 0.24f, 0.50f, 0.76f, 1.0f]
                };
                using var innerPen = new Pen(innerBrush, innerPenWidth);
                g.DrawPath(innerPen, innerPath);

                // 4. Curved Top Liquid Specular Sheen
                var savedClip = g.Save();
                g.SetClip(innerPath, CombineMode.Intersect);
                float topHeight = Math.Min(22f * scale, height * 0.08f);
                if (topHeight > 1f)
                {
                    var topRect = new RectangleF(innerRect.Left, innerRect.Top, innerRect.Width, topHeight);
                    using var topBrush = new LinearGradientBrush(
                        new PointF(topRect.Left, topRect.Top),
                        new PointF(topRect.Left, topRect.Bottom),
                        ScaleColor(34, 255, 255, 255, alphaScale),
                        Color.FromArgb(0, 186, 230, 253));
                    topBrush.InterpolationColors = new ColorBlend(3)
                    {
                        Colors =
                        [
                            ScaleColor(34, 255, 255, 255, alphaScale),
                            ScaleColor(10, 186, 230, 253, alphaScale),
                            Color.FromArgb(0, 186, 230, 253)
                        ],
                        Positions = [0.0f, 0.55f, 1.0f]
                    };
                    g.FillRectangle(topBrush, topRect);
                }

                // 5. Subtle Bottom Caustic Bounce Line
                float botHeight = Math.Min(8f * scale, height * 0.04f);
                if (botHeight > 1f)
                {
                    var botRect = new RectangleF(innerRect.Left, innerRect.Bottom - botHeight, innerRect.Width, botHeight);
                    using var botBrush = new LinearGradientBrush(
                        new PointF(botRect.Left, botRect.Top),
                        new PointF(botRect.Left, botRect.Bottom),
                        Color.FromArgb(0, 240, 249, 255),
                        ScaleColor(26, 240, 249, 255, alphaScale));
                    g.FillRectangle(botBrush, botRect);
                }
                g.Restore(savedClip);
            }
        }

        CommitLayeredBitmap(bitmap, width, height);
    }

    private void CommitLayeredBitmap(Bitmap bitmap, int width, int height)
    {
        IntPtr screenDc = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;

        try
        {
            screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return;

            memDc = CreateCompatibleDC(screenDc);
            if (memDc == IntPtr.Zero) return;

            hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
            if (hBitmap == IntPtr.Zero) return;

            oldBitmap = SelectObject(memDc, hBitmap);

            var size = new SIZE { cx = width, cy = height };
            var srcPt = new POINT { x = 0, y = 0 };
            var blend = new BLENDFUNCTION
            {
                BlendOp = AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = AC_SRC_ALPHA
            };

            UpdateLayeredWindow(_overlayHwnd, screenDc, IntPtr.Zero, ref size, memDc, ref srcPt, 0, ref blend, ULW_ALPHA);
        }
        catch { }
        finally
        {
            if (oldBitmap != IntPtr.Zero && memDc != IntPtr.Zero)
                SelectObject(memDc, oldBitmap);
            if (hBitmap != IntPtr.Zero)
                DeleteObject(hBitmap);
            if (memDc != IntPtr.Zero)
                DeleteDC(memDc);
            if (screenDc != IntPtr.Zero)
                ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static Color ScaleColor(int a, int r, int g, int b, float scale) =>
        Color.FromArgb(Math.Clamp((int)Math.Round(a * scale), 0, 255), r, g, b);

    private static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float maxRadius = Math.Min(rect.Width, rect.Height) * 0.5f;
        float r = Math.Clamp(radius, 0.5f, Math.Max(0.5f, maxRadius));
        float d = r * 2f;

        path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static bool TryGetFrameBounds(IntPtr hwnd, out RECT rect)
    {
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<RECT>()) == 0)
            return true;
        return GetWindowRect(hwnd, out rect);
    }

    private static bool IsCloaked(IntPtr hwnd) =>
        DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out uint cloaked, sizeof(uint)) == 0 && cloaked != 0;

    private static double GetDpiScale(IntPtr hwnd)
    {
        try
        {
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi >= 72)
                return Math.Clamp(dpi / 96.0, 1.0, 3.0);
        }
        catch { }
        return 1.0;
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

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _targetHwnd = IntPtr.Zero;

        RunOnUiThread(() =>
        {
            if (_overlayHwnd != IntPtr.Zero)
            {
                try { DestroyWindow(_overlayHwnd); } catch { }
                _overlayHwnd = IntPtr.Zero;
                _isVisible = false;
            }
        });
    }

    #region Native Win32 Interop

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x, y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        int dwExStyle, string lpClassName, string lpWindowName, int dwStyle,
        int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(
        IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hGdiObj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out uint pvAttribute, int cbAttribute);

    #endregion
}
