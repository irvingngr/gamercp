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
    private static readonly Geometry LaptopIconGeo = Geometry.Parse("M2.5,3.5 H13.5 V10.5 H2.5 Z M1,12 H15");
    private static readonly Geometry RamIconGeo = Geometry.Parse("M2,5 H14 V11 H2 Z M4,7 V9 M7,7 V9 M10,7 V9 M12,7 V9 M4,11 V13 M8,11 V13 M12,11 V13");

    private Color _accent = Color.FromRgb(56, 189, 248);

    public TrayHoverPopupWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            // Click-through, no-activate, toolwindow so hovering never steals focus or interferes with clicks
            AcrylicWindowHelper.SetOverlayWindowStyles(this, clickThrough: true, noActivate: true);
        };
    }

    public void SetAccentColor(Color accent)
    {
        _accent = accent;
        CardBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, accent.R, accent.G, accent.B));
    }

    public void UpdateData(HardwareSnapshot? m, bool blockerRunning, int blockedCount, bool overlayEnabled, int activeModsCount, bool isSpanish)
    {
        // Status pill (Blocker ON / OFF)
        if (blockerRunning)
        {
            StatusPillText.Text = isSpanish ? "BLOQUEO ON" : "BLOCKER ON";
            StatusPillText.Foreground = new SolidColorBrush(Color.FromRgb(74, 222, 128));
            StatusPillBorder.Background = new SolidColorBrush(Color.FromArgb(0x22, 34, 197, 94));
            StatusPillBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, 34, 197, 94));
        }
        else
        {
            StatusPillText.Text = isSpanish ? "BLOQUEO OFF" : "BLOCKER OFF";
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

        // Primary progress bar row: Laptop Battery if present, otherwise RAM usage
        var power = Forms.SystemInformation.PowerStatus;
        bool hasBattery = (power.BatteryChargeStatus & Forms.BatteryChargeStatus.NoSystemBattery) == 0
                          && power.BatteryLifePercent >= 0f && power.BatteryLifePercent <= 1f;

        if (hasBattery)
        {
            int pct = Math.Clamp((int)Math.Round(power.BatteryLifePercent * 100), 0, 100);
            bool plugged = power.PowerLineStatus == Forms.PowerLineStatus.Online;
            PrimaryRowIcon.Data = LaptopIconGeo;
            PrimaryRowIcon.Stroke = new SolidColorBrush(_accent);
            PrimaryRowLabel.Text = plugged
                ? (isSpanish ? "Portátil (AC)" : "Laptop (AC)")
                : (isSpanish ? "Portátil" : "Laptop");
            PrimaryRowValue.Text = $"{pct}%";
            PrimaryBarFill.Width = Math.Max(4, 46.0 * pct / 100.0);
            PrimaryBarFill.Background = new SolidColorBrush(
                pct >= 65 ? Color.FromRgb(52, 211, 153)
                : pct >= 25 ? Color.FromRgb(245, 158, 11)
                : Color.FromRgb(248, 113, 113));
        }
        else
        {
            int ramPct = m != null ? Math.Clamp((int)Math.Round(m.RamPercent), 0, 100) : 0;
            PrimaryRowIcon.Data = RamIconGeo;
            PrimaryRowIcon.Stroke = new SolidColorBrush(_accent);
            PrimaryRowLabel.Text = m != null && m.RamTotalGb > 0
                ? $"RAM ({m.RamUsedGb:F1} / {m.RamTotalGb:F0} GB)"
                : "RAM";
            PrimaryRowValue.Text = $"{ramPct}%";
            PrimaryBarFill.Width = Math.Max(4, 46.0 * ramPct / 100.0);
            PrimaryBarFill.Background = new SolidColorBrush(
                ramPct < 70 ? Color.FromRgb(52, 211, 153)
                : ramPct < 88 ? Color.FromRgb(245, 158, 11)
                : Color.FromRgb(248, 113, 113));
        }

        // Secondary info row
        string fpsText = m != null && m.Fps >= 1 ? $"{m.Fps:F0} FPS" : (overlayEnabled ? "HUD ON" : "HUD OFF");
        SecondaryRowLabel.Text = isSpanish
            ? $"Bloqueados: {blockedCount} · Mods: {activeModsCount}"
            : $"Blocked: {blockedCount} · Mods: {activeModsCount}";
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

        double w = ActualWidth > 10 ? ActualWidth : 332;
        double h = ActualHeight > 10 ? ActualHeight : 152;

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
