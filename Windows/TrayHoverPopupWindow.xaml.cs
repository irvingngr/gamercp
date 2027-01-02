using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using GamerCP.Models;
using GamerCP.Services;
using Forms = System.Windows.Forms;
using Color = System.Windows.Media.Color;

namespace GamerCP.Windows;

public partial class TrayHoverPopupWindow : Window
{
    public TrayHoverPopupWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            // Click-through, no-activate, toolwindow so hovering never steals focus or interferes with clicks
            AcrylicWindowHelper.SetOverlayWindowStyles(this, clickThrough: true, noActivate: true);
        };
    }

    public void SetAccentColor(Color accent, bool isLiquidGlass = false)
    {
        if (isLiquidGlass)
        {
            var rimBrush = new LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0), EndPoint = new System.Windows.Point(1, 1) };
            rimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xD8, 0xFF, 0xFF, 0xFF), 0.0));
            rimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x70, 0xA5, 0xF3, 0xFC), 0.25));
            rimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x34, 0xCB, 0xD5, 0xE1), 0.50));
            rimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x64, 0xC4, 0xB5, 0xFD), 0.78));
            rimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF), 1.0));

            var bgBrush = new LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0), EndPoint = new System.Windows.Point(1, 1) };
            bgBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xE2, 0x13, 0x1C, 0x2D), 0.0));
            bgBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xD8, 0x0D, 0x15, 0x23), 0.50));
            bgBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xE4, 0x16, 0x21, 0x35), 1.0));

            CardBorder.BorderBrush = rimBrush;
            CardBorder.Background = bgBrush;
        }
        else
        {
            CardBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, accent.R, accent.G, accent.B));
            CardBorder.Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0D, 0x13, 0x22));
        }
    }

    public void UpdateData(
        HardwareSnapshot? m,
        IReadOnlyList<ConnectedBatteryInfo>? batteries,
        bool blockerRunning,
        int blockedTasksCount,
        int firewallBlockedCount,
        bool overlayEnabled,
        int activeModsCount,
        bool isSpanish)
    {
        var loc = GamerCP.Services.LocalizationService.Instance;
        // Status pill (Blocker ON / OFF)
        if (blockerRunning)
        {
            StatusPillText.Text = loc.TrayBlockerOn;
            StatusPillText.Foreground = new SolidColorBrush(Color.FromRgb(74, 222, 128));
            StatusPillBorder.Background = new SolidColorBrush(Color.FromArgb(0x22, 34, 197, 94));
            StatusPillBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, 34, 197, 94));
        }
        else
        {
            StatusPillText.Text = loc.TrayBlockerOff;
            StatusPillText.Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36));
            StatusPillBorder.Background = new SolidColorBrush(Color.FromArgb(0x24, 245, 158, 11));
            StatusPillBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, 245, 158, 11));
        }

        // Telemetry line
        if (m != null)
        {
            double? temp = m.CpuTempC ?? m.GpuTempC;
            string tempPart = temp.HasValue ? $" · {temp.Value:F0}°C" : (m.Fps >= 1 ? $" · {m.Fps:F0} FPS" : "");
            TelemetryLineText.Text = $"CPU {m.CpuLoadPercent:F0}% · GPU {m.GpuLoadPercent:F0}% · RAM {m.RamPercent:F0}%{tempPart}";
        }
        else
        {
            TelemetryLineText.Text = "CPU 0% · GPU 0% · RAM 0%";
        }

        // Connected device batteries (Laptop, Gamepads, Headsets, Mice, Keyboards — or RAM fallback on desktop)
        TrayBatteryRowHelper.PopulateBatteryRows(BatteriesPanel, batteries, m, isSpanish, includeLeftCheckIndent: false);

        // Secondary info row (clearly separates Tasks Blocker vs Windows Firewall Blocker vs Active Mods)
        string fpsText = m != null && m.Fps >= 1 ? $"{m.Fps:F0} FPS" : (overlayEnabled ? "HUD ON" : "HUD OFF");
        SecondaryRowLabel.Text = isSpanish
            ? $"Tareas: {blockedTasksCount} · FW: {firewallBlockedCount} · Mods: {activeModsCount}"
            : $"Tasks: {blockedTasksCount} · FW: {firewallBlockedCount} · Mods: {activeModsCount}";
        SecondaryRowValue.Text = fpsText;
    }

    public void ShowNearCursor(System.Drawing.Point cursorScreenPx)
    {
        var screen = Forms.Screen.FromPoint(cursorScreenPx);
        var wa = screen.WorkingArea;

        double dpiX = 1.0, dpiY = 1.0;
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget != null)
        {
            dpiX = source.CompositionTarget.TransformToDevice.M11;
            dpiY = source.CompositionTarget.TransformToDevice.M22;
        }
        else
        {
            using var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero);
            dpiX = g.DpiX / 96.0;
            dpiY = g.DpiY / 96.0;
        }

        bool wasVisible = IsVisible;
        if (!wasVisible)
        {
            // Place off-screen briefly to realize exact ActualWidth/ActualHeight before animating in
            Opacity = 0;
            Left = -10000;
            Top = -10000;
            Show();
            UpdateLayout();
        }
        else
        {
            UpdateLayout();
        }

        double w = ActualWidth > 10 ? ActualWidth : 356;
        double h = ActualHeight > 10 ? ActualHeight : 168;

        double waLeft = wa.Left / dpiX;
        double waTop = wa.Top / dpiY;
        double waRight = wa.Right / dpiX;
        double waBottom = wa.Bottom / dpiY;

        double cx = cursorScreenPx.X / dpiX;
        double cy = cursorScreenPx.Y / dpiY;

        double targetLeft = Math.Clamp(cx - w / 2.0, waLeft + 6, waRight - w - 6);
        double targetTop;
        if (cy >= waBottom - 8)
            targetTop = waBottom - h - 4;
        else if (cy <= waTop + 8)
            targetTop = waTop + 4;
        else
            targetTop = (cy - h - 14 >= waTop + 6) ? (cy - h - 14) : (cy + 18);

        targetTop = Math.Clamp(targetTop, waTop + 6, waBottom - h - 4);

        Left = targetLeft;
        Top = targetTop;

        if (!wasVisible)
        {
            AcrylicWindowHelper.EnsureAboveTaskbar(this);
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)));
        }
    }

    public void HideSmooth()
    {
        if (!IsVisible) return;
        Hide();
    }
}
