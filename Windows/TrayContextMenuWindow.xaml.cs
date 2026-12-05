using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using GamerCP.Models;
using GamerCP.Services;
using Forms = System.Windows.Forms;
using Color = System.Windows.Media.Color;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using FontFamily = System.Windows.Media.FontFamily;
using Rectangle = System.Windows.Shapes.Rectangle;
using Path = System.Windows.Shapes.Path;

namespace GamerCP.Windows;

public sealed class TrayMenuSnapshot
{
    public HardwareSnapshot? Hardware { get; init; }
    public bool IsSpanish { get; init; }
    public string VersionText { get; init; } = "v1.1.17";
    public string? AvailableUpdateTag { get; init; }

    public bool BlockerRunning { get; init; }
    public bool OverlayEnabled { get; init; }
    public bool OverlayLocked { get; init; }
    public string OverlayLayoutMode { get; init; } = "Horizontal";

    public bool ModTranslucent { get; init; }
    public bool ModTaskbarHover { get; init; }
    public bool ModMediaControls { get; init; }
    public bool ModMediaLocked { get; init; }
    public bool ModGamerDock { get; init; }
}

public partial class TrayContextMenuWindow : Window
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static readonly Geometry LaptopIconGeo = Geometry.Parse("M2.5,3.5 H13.5 V10.5 H2.5 Z M1,12 H15");
    private static readonly Geometry RamIconGeo = Geometry.Parse("M2,5 H14 V11 H2 Z M4,7 V9 M7,7 V9 M10,7 V9 M12,7 V9 M4,11 V13 M8,11 V13 M12,11 V13");
    private static readonly Geometry CheckGeo = Geometry.Parse("M2,6.5 L5.2,9.8 L11.5,3");

    private TrayMenuSnapshot _snap = new();
    private Color _accent = Color.FromRgb(56, 189, 248);
    private string _activeSubmenuKey = string.Empty;

    public event Action? OpenAppRequested;
    public event Action<string>? QuickJumpRequested;
    public event Action? ToggleBlockerRequested;
    public event Action? ToggleOverlayRequested;
    public event Action<string>? SetOverlayLayoutRequested;
    public event Action? ToggleOverlayLockRequested;
    public event Action<string>? ToggleModRequested;
    public event Action? CheckUpdatesRequested;
    public event Action? OpenKofiRequested;
    public event Action? ExitAppRequested;

    public TrayContextMenuWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            AcrylicWindowHelper.SetOverlayWindowStyles(this, clickThrough: false, noActivate: false);
        };
    }

    public void SetAccentColor(Color accent)
    {
        _accent = accent;
        Resources["TrayRowHoverBrush"] = new SolidColorBrush(Color.FromArgb(0x2E, accent.R, accent.G, accent.B));
        var borderBrush = new SolidColorBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B));
        MenuCardBorder.BorderBrush = borderBrush;
        SubmenuBorder.BorderBrush = borderBrush;
    }

    public void ShowAtCursor(System.Drawing.Point cursorScreenPx, TrayMenuSnapshot snap)
    {
        _snap = snap;
        _activeSubmenuKey = string.Empty;
        SubmenuPopup.IsOpen = false;

        ApplySnapshotToUi(snap);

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

        if (!IsVisible)
        {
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

        double w = ActualWidth > 10 ? ActualWidth : 298;
        double h = ActualHeight > 10 ? ActualHeight : 420;

        double waLeft = wa.Left / dpiX;
        double waTop = wa.Top / dpiY;
        double waRight = wa.Right / dpiX;
        double waBottom = wa.Bottom / dpiY;

        double cx = cursorScreenPx.X / dpiX;
        double cy = cursorScreenPx.Y / dpiY;

        double targetLeft = Math.Clamp(cx - w + 28, waLeft + 6, waRight - w - 6);
        double targetTop = (cy - h - 6 >= waTop + 6)
            ? Math.Clamp(cy - h - 6, waTop + 6, waBottom - h - 4)
            : Math.Clamp(cy + 6, waTop + 6, waBottom - h - 4);

        Left = targetLeft;
        Top = targetTop;

        // Place submenus on the left if near right screen edge, else on the right
        SubmenuPopup.Placement = (targetLeft - 245 >= waLeft) ? PlacementMode.Left : PlacementMode.Right;
        SubmenuPopup.HorizontalOffset = SubmenuPopup.Placement == PlacementMode.Left ? -2 : 2;

        Opacity = 1;
        Activate();
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            SetForegroundWindow(hwnd);
        AcrylicWindowHelper.EnsureAboveTaskbar(this);
    }

    public void UpdateLiveTelemetry(HardwareSnapshot? m)
    {
        if (!IsVisible) return;
        if (m != null)
        {
            double? temp = m.CpuTempC ?? m.GpuTempC;
            string tail = temp.HasValue ? $" · {temp.Value:F0}°C" : (m.Fps >= 1 ? $" · {m.Fps:F0} FPS" : "");
            MenuTelemetryText.Text = $"CPU {m.CpuLoadPercent:F0}% · GPU {m.GpuLoadPercent:F0}% · RAM {m.RamPercent:F0}%{tail}";
        }
    }

    public void Dismiss()
    {
        _activeSubmenuKey = string.Empty;
        SubmenuPopup.IsOpen = false;
        if (IsVisible) Hide();
    }

    private void ApplySnapshotToUi(TrayMenuSnapshot s)
    {
        bool es = s.IsSpanish;

        // Telemetry top line
        if (s.Hardware != null)
        {
            var m = s.Hardware;
            double? temp = m.CpuTempC ?? m.GpuTempC;
            string tail = temp.HasValue ? $" · {temp.Value:F0}°C" : (m.Fps >= 1 ? $" · {m.Fps:F0} FPS" : "");
            MenuTelemetryText.Text = $"CPU {m.CpuLoadPercent:F0}% · GPU {m.GpuLoadPercent:F0}% · RAM {m.RamPercent:F0}%{tail}";
        }
        else
        {
            MenuTelemetryText.Text = "CPU 0% · GPU 0% · RAM 0%";
        }

        TxtOpenApp.Text = es ? "Abrir Gamer CP" : "Open Gamer CP";
        TxtVersionBadge.Text = s.VersionText;
        TxtQuickJump.Text = es ? "Ir a Sección..." : "Quick Jump...";

        // System status row (Battery on laptop, RAM on desktop)
        var power = Forms.SystemInformation.PowerStatus;
        bool hasBattery = (power.BatteryChargeStatus & Forms.BatteryChargeStatus.NoSystemBattery) == 0
                          && power.BatteryLifePercent >= 0f && power.BatteryLifePercent <= 1f;

        if (hasBattery)
        {
            int pct = Math.Clamp((int)Math.Round(power.BatteryLifePercent * 100), 0, 100);
            MenuStatusIcon.Data = LaptopIconGeo;
            MenuStatusIcon.Stroke = new SolidColorBrush(_accent);
            MenuStatusLabel.Text = es ? "Portátil" : "Laptop";
            MenuStatusValue.Text = $"{pct}%";
            MenuStatusBarFill.Width = Math.Max(4, 44.0 * pct / 100.0);
            MenuStatusBarFill.Background = new SolidColorBrush(
                pct >= 65 ? Color.FromRgb(52, 211, 153)
                : pct >= 25 ? Color.FromRgb(245, 158, 11)
                : Color.FromRgb(248, 113, 113));
        }
        else
        {
            int ramPct = s.Hardware != null ? Math.Clamp((int)Math.Round(s.Hardware.RamPercent), 0, 100) : 0;
            MenuStatusIcon.Data = RamIconGeo;
            MenuStatusIcon.Stroke = new SolidColorBrush(_accent);
            MenuStatusLabel.Text = "RAM";
            MenuStatusValue.Text = $"{ramPct}%";
            MenuStatusBarFill.Width = Math.Max(4, 44.0 * ramPct / 100.0);
            MenuStatusBarFill.Background = new SolidColorBrush(
                ramPct < 70 ? Color.FromRgb(52, 211, 153)
                : ramPct < 88 ? Color.FromRgb(245, 158, 11)
                : Color.FromRgb(248, 113, 113));
        }

        // Blocker row
        TxtBlocker.Text = es ? "Motor de Bloqueo" : "Process Blocker";
        CheckBlocker.Visibility = s.BlockerRunning ? Visibility.Visible : Visibility.Hidden;
        BadgeBlocker.Text = s.BlockerRunning ? "ON" : "OFF";
        BadgeBlocker.Foreground = new SolidColorBrush(s.BlockerRunning
            ? Color.FromRgb(74, 222, 128)
            : Color.FromRgb(251, 191, 36));

        // FPS Overlay row
        TxtOverlay.Text = es ? "Overlay FPS" : "FPS Overlay";
        CheckOverlay.Visibility = s.OverlayEnabled ? Visibility.Visible : Visibility.Hidden;
        BadgeOverlayLayout.Text = s.OverlayLayoutMode switch
        {
            "Vertical" => "Vertical",
            "Compact" => "Box",
            "CompactHorizontal" => "Bar",
            _ => "Horizontal"
        };

        // Windows Mods row
        int activeMods = (s.ModTranslucent ? 1 : 0) + (s.ModTaskbarHover ? 1 : 0) + (s.ModMediaControls ? 1 : 0) + (s.ModGamerDock ? 1 : 0);
        TxtMods.Text = es ? "Mods de Windows" : "Windows Mods";
        CheckMods.Visibility = activeMods > 0 ? Visibility.Visible : Visibility.Hidden;
        BadgeModsCount.Text = es ? $"{activeMods} activos" : $"{activeMods} active";

        // Footer rows
        if (!string.IsNullOrWhiteSpace(s.AvailableUpdateTag))
        {
            TxtUpdates.Text = es ? "Actualizar ahora" : "Update Available";
            BadgeUpdateTag.Text = s.AvailableUpdateTag;
        }
        else
        {
            TxtUpdates.Text = es ? "Buscar Actualizaciones..." : "Check for Updates...";
            BadgeUpdateTag.Text = string.Empty;
        }

        TxtKofi.Text = es ? "Apóyame en Ko-fi" : "Support me on Ko-fi";
        TxtExit.Text = es ? "Salir de Gamer CP" : "Exit Gamer CP";
    }

    private void CloseSubmenuOnEnter(object sender, MouseEventArgs e)
    {
        if (SubmenuPopup.IsOpen)
        {
            _activeSubmenuKey = string.Empty;
            SubmenuPopup.IsOpen = false;
        }
    }

    private void BtnQuickJump_MouseEnter(object sender, RoutedEventArgs e)
    {
        if (_activeSubmenuKey == "quick" && SubmenuPopup.IsOpen) return;
        _activeSubmenuKey = "quick";
        bool es = _snap.IsSpanish;

        SubmenuItemsPanel.Children.Clear();
        AddSubmenuButton(es ? "Monitor de Hardware" : "Hardware Monitor", false, "#38BDF8", "M1.5,11 H5 L7,4 L9.5,12.5 L11.5,7.5 H14.5", () => { Dismiss(); QuickJumpRequested?.Invoke("Monitor"); });
        AddSubmenuButton(es ? "Tareas Bloqueadas" : "Blocked Tasks", false, "#34D399", "M8,1.5 L13.5,3.8 L13,9.2 L8,14.2 L3,9.2 L2.5,3.8 Z", () => { Dismiss(); QuickJumpRequested?.Invoke("Blocked"); });
        AddSubmenuButton(es ? "Archivo Hosts" : "Hosts Manager", false, "#38BDF8", "M8,2 A6,6 0 1 0 8,14 A6,6 0 1 0 8,2 M2,8 H14", () => { Dismiss(); QuickJumpRequested?.Invoke("Hosts"); });
        AddSubmenuButton(es ? "Inicio de Windows" : "Windows Startup", false, "#FBBF24", "M9.5,1.8 L4.2,9 H8 L6.5,14.2 L11.8,7 H8 Z", () => { Dismiss(); QuickJumpRequested?.Invoke("Startup"); });
        AddSubmenuButton("Firewall Blocker", false, "#F87171", "M8,1.5 C12.5,5.5 13,11 8,14.2 C3,11 3.5,5.5 8,1.5 Z", () => { Dismiss(); QuickJumpRequested?.Invoke("Firewall"); });
        AddSubmenuButton(es ? "Mods de Windows" : "Windows Mods", false, "#C084FC", "M7,2 L8.6,5.8 L12.5,7.2 L8.6,8.6 L7,12.5 L5.4,8.6 L1.5,7.2 L5.4,5.8 Z", () => { Dismiss(); QuickJumpRequested?.Invoke("Mods"); });
        AddSubmenuButton(es ? "Preferencias" : "Preferences", false, "#CBD5E1", "M8,5 A3,3 0 1 0 8,11 A3,3 0 1 0 8,5 M8,1.5 V3.5 M8,12.5 V14.5 M1.5,8 H3.5 M12.5,8 H14.5", () => { Dismiss(); QuickJumpRequested?.Invoke("Preferences"); });

        SubmenuPopup.PlacementTarget = BtnQuickJump;
        SubmenuPopup.IsOpen = true;
    }

    private void BtnOverlay_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_activeSubmenuKey == "overlay" && SubmenuPopup.IsOpen) return;
        _activeSubmenuKey = "overlay";
        bool es = _snap.IsSpanish;

        SubmenuItemsPanel.Children.Clear();
        AddSubmenuButton("Horizontal (Full)", _snap.OverlayLayoutMode == "Horizontal", "#38BDF8", "M1.5,5 H14.5 V11 H1.5 Z", () => { Dismiss(); SetOverlayLayoutRequested?.Invoke("Horizontal"); });
        AddSubmenuButton("Vertical (Full)", _snap.OverlayLayoutMode == "Vertical", "#C084FC", "M5,1.5 H11 V14.5 H5 Z", () => { Dismiss(); SetOverlayLayoutRequested?.Invoke("Vertical"); });
        AddSubmenuButton("Compact Box (%)", _snap.OverlayLayoutMode == "Compact", "#34D399", "M3,3 H13 V13 H3 Z", () => { Dismiss(); SetOverlayLayoutRequested?.Invoke("Compact"); });
        AddSubmenuButton("Compact Bar (%)", _snap.OverlayLayoutMode == "CompactHorizontal", "#38BDF8", "M1.5,6 H14.5 V10 H1.5 Z", () => { Dismiss(); SetOverlayLayoutRequested?.Invoke("CompactHorizontal"); });
        SubmenuItemsPanel.Children.Add(new Rectangle { Height = 1, Fill = new SolidColorBrush(Color.FromRgb(30, 43, 69)), Margin = new Thickness(6, 5, 6, 5) });
        AddSubmenuButton(es ? "Bloquear Overlay (Click-Through)" : "Lock Overlay (Click-Through)", _snap.OverlayLocked, "#FBBF24", "M4.5,7 V5 A3.5,3.5 0 0 1 11.5,5 V7 M3,7 H13 V14 H3 Z", () => { Dismiss(); ToggleOverlayLockRequested?.Invoke(); });

        SubmenuPopup.PlacementTarget = BtnOverlay;
        SubmenuPopup.IsOpen = true;
    }

    private void BtnMods_MouseEnter(object sender, RoutedEventArgs e)
    {
        if (_activeSubmenuKey == "mods" && SubmenuPopup.IsOpen) return;
        _activeSubmenuKey = "mods";
        bool es = _snap.IsSpanish;

        SubmenuItemsPanel.Children.Clear();
        AddSubmenuButton("Translucent Windows", _snap.ModTranslucent, "#38BDF8", "M2,2.5 H10.5 V10.5 H2 Z M5.5,5.5 H14 V13.5 H5.5 Z", () => { Dismiss(); ToggleModRequested?.Invoke("Translucent"); });
        AddSubmenuButton("Taskbar Auto-Hide", _snap.ModTaskbarHover, "#38BDF8", "M2,3 H14 V13 H2 Z M2.5,10 H13.5", () => { Dismiss(); ToggleModRequested?.Invoke("TaskbarHover"); });
        AddSubmenuButton("Media Controls", _snap.ModMediaControls, "#34D399", "M6,11.5 V3.8 L12.5,2.5 V10", () => { Dismiss(); ToggleModRequested?.Invoke("Media"); });
        AddSubmenuButton(es ? "Bloquear Media Controls" : "Lock Media Controls", _snap.ModMediaLocked, "#FBBF24", "M4.5,7 V5 A3.5,3.5 0 0 1 11.5,5 V7 M3,7 H13 V14 H3 Z", () => { Dismiss(); ToggleModRequested?.Invoke("MediaLock"); });
        AddSubmenuButton("Gamer Dock", _snap.ModGamerDock, "#C084FC", "M1.5,8.5 H14.5 V13.5 H1.5 Z", () => { Dismiss(); ToggleModRequested?.Invoke("Dock"); });

        SubmenuPopup.PlacementTarget = BtnMods;
        SubmenuPopup.IsOpen = true;
    }

    private void AddSubmenuButton(string label, bool isChecked, string strokeHex, string pathData, Action onClick)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        if (isChecked)
        {
            var chk = new Path
            {
                Data = CheckGeo,
                Stroke = new SolidColorBrush(Color.FromRgb(52, 211, 153)),
                StrokeThickness = 1.75,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 11,
                Height = 11,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(chk, 0);
            grid.Children.Add(chk);
        }

        var iconColor = System.Windows.Media.ColorConverter.ConvertFromString(strokeHex) is Color parsed ? parsed : Colors.White;
        var ico = new Path
        {
            Data = Geometry.Parse(pathData),
            Stroke = new SolidColorBrush(iconColor),
            StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(ico, 1);
        grid.Children.Add(ico);

        var txt = new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(txt, 2);
        grid.Children.Add(txt);

        var btn = new Button
        {
            Style = (Style)Resources["TrayMenuItemStyle"],
            Content = grid,
            Padding = new Thickness(7, 6, 10, 6)
        };
        btn.Click += (_, _) => onClick();
        SubmenuItemsPanel.Children.Add(btn);
    }

    private void BtnOpenApp_Click(object sender, RoutedEventArgs e) { Dismiss(); OpenAppRequested?.Invoke(); }
    private void BtnBlocker_Click(object sender, RoutedEventArgs e) { Dismiss(); ToggleBlockerRequested?.Invoke(); }
    private void BtnOverlay_Click(object sender, RoutedEventArgs e) { Dismiss(); ToggleOverlayRequested?.Invoke(); }
    private void BtnUpdates_Click(object sender, RoutedEventArgs e) { Dismiss(); CheckUpdatesRequested?.Invoke(); }
    private void BtnKofi_Click(object sender, RoutedEventArgs e) { Dismiss(); OpenKofiRequested?.Invoke(); }
    private void BtnExit_Click(object sender, RoutedEventArgs e) { Dismiss(); ExitAppRequested?.Invoke(); }

    private void Window_Deactivated(object? sender, EventArgs e) => Dismiss();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Dismiss();
    }
}
