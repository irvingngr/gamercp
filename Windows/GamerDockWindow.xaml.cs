using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GamerCP.Models;
using GamerCP.Services;

namespace GamerCP.Windows;

/// <summary>
/// Safe, zero-injection LiquidGlass2-inspired Floating App Dock implementing smooth 60fps interpolated
/// Cosine, Linear, and Exponential hover magnification curves over live windowed apps and pinned shortcuts.
/// Supports Small/Medium/Large size presets, free drag-to-reposition with a collapsible grip handle,
/// and filters out DWM-cloaked UWP/shell windows such as "Windows Input Experience" (TextInputHost.exe).
/// </summary>
public partial class GamerDockWindow : Window
{
    private static readonly HashSet<string> ExcludedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "TextInputHost.exe",
        "ShellExperienceHost.exe",
        "StartMenuExperienceHost.exe",
        "SearchHost.exe",
        "SearchApp.exe",
        "LockApp.exe",
        "Widgets.exe",
        "WidgetService.exe",
        "CrossDeviceResume.exe",
        "PhoneExperienceHost.exe",
        "NVIDIA Overlay.exe",
        "GameBar.exe"
    };

    private static readonly HashSet<string> ExcludedWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow",
        "DummyDWMListenerWindow",
        "EdgeUiInputTopWndClass",
        "MultitaskingViewFrame",
        "ForegroundStaging"
    };

    private static readonly HashSet<string> ExcludedWindowTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows Input Experience",
        "Program Manager",
        "Default IME",
        "MSCTFIME UI",
        "Microsoft Text Input Application"
    };

    private sealed class DockEntry
    {
        public IntPtr Hwnd { get; set; }
        public string Title { get; set; } = string.Empty;
        public string ExePath { get; set; } = string.Empty;
        public string ProcessName { get; set; } = string.Empty;
        public bool IsRunning { get; set; }
        public bool IsForeground { get; set; }
        public ImageSource? Icon { get; set; }
        public Border? VisualItem { get; set; }
        public Border? HoverBg { get; set; }
        public ScaleTransform? Scale { get; set; }
        public TranslateTransform? Translate { get; set; }

        // Smooth 60fps spring-lerp animation state
        public double CurrentScale { get; set; } = 1.0;
        public double TargetScale { get; set; } = 1.0;
        public double CurrentLiftY { get; set; } = 0.0;
        public double TargetLiftY { get; set; } = 0.0;
        public double CurrentHoverAlpha { get; set; } = 0.0;
        public double TargetHoverAlpha { get; set; } = 0.0;
    }

    private readonly record struct DockMetrics(
        double IconSize,
        double CornerRadius,
        double TopSheenHeight,
        double PadLeft,
        double PadTop,
        double PadRight,
        double PadBottom,
        double ItemPadH,
        double ItemPadV,
        double ItemMarginH,
        double DotFgWidth,
        double DotBgWidth,
        double DotHeight,
        double LiftMaxY,
        double GripHeight);

    private WindowsModsSettings _settings = new();
    private readonly List<DockEntry> _entries = new();
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _topmostTimer;
    private string _lastSignature = string.Empty;
    private string _appliedSizePreset = string.Empty;
    private bool _isRenderingHooked;
    private bool _hasPositioned;

    public event Action<double, double>? PositionChanged;

    public GamerDockWindow()
    {
        InitializeComponent();
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _refreshTimer.Tick += (_, _) => RefreshRunningApps();

        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _topmostTimer.Tick += (_, _) => AcrylicWindowHelper.EnsureAboveTaskbar(this);

        SourceInitialized += (_, _) =>
        {
            AcrylicWindowHelper.SetOverlayWindowStyles(this, clickThrough: false, noActivate: true);
            Reposition();
        };

        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                AcrylicWindowHelper.EnsureAboveTaskbar(this);
                _topmostTimer.Start();
                AttachRenderingLoop();
            }
            else
            {
                _topmostTimer.Stop();
                DetachRenderingLoop();
            }
        };

        Closed += (_, _) =>
        {
            _refreshTimer.Stop();
            _topmostTimer.Stop();
            DetachRenderingLoop();
        };
    }

    private DockMetrics GetMetrics()
    {
        return (_settings.DockSizePreset ?? "Large").ToLowerInvariant() switch
        {
            "small" => new DockMetrics(
                IconSize: 24, CornerRadius: 19, TopSheenHeight: 16,
                PadLeft: 8, PadTop: 4, PadRight: 9, PadBottom: 4,
                ItemPadH: 4, ItemPadV: 3, ItemMarginH: 2,
                DotFgWidth: 7, DotBgWidth: 4, DotHeight: 2.8, LiftMaxY: 7.5, GripHeight: 22),
            "medium" => new DockMetrics(
                IconSize: 32, CornerRadius: 23, TopSheenHeight: 22,
                PadLeft: 10, PadTop: 5.5, PadRight: 11, PadBottom: 5.5,
                ItemPadH: 5, ItemPadV: 4, ItemMarginH: 2.5,
                DotFgWidth: 8.5, DotBgWidth: 4.5, DotHeight: 3.2, LiftMaxY: 9.5, GripHeight: 26),
            _ => new DockMetrics(
                IconSize: 40, CornerRadius: 28, TopSheenHeight: 28,
                PadLeft: 12, PadTop: 7, PadRight: 14, PadBottom: 7,
                ItemPadH: 6, ItemPadV: 5, ItemMarginH: 3,
                DotFgWidth: 10, DotBgWidth: 5, DotHeight: 3.8, LiftMaxY: 11.0, GripHeight: 30)
        };
    }

    private void AttachRenderingLoop()
    {
        if (_isRenderingHooked) return;
        CompositionTarget.Rendering += OnCompositionTargetRendering;
        _isRenderingHooked = true;
    }

    private void DetachRenderingLoop()
    {
        if (!_isRenderingHooked) return;
        CompositionTarget.Rendering -= OnCompositionTargetRendering;
        _isRenderingHooked = false;
    }

    private void OnCompositionTargetRendering(object? sender, EventArgs e)
    {
        const double lerp = 0.22;
        foreach (var entry in _entries)
        {
            if (entry.Scale == null || entry.Translate == null) continue;

            if (Math.Abs(entry.TargetScale - entry.CurrentScale) > 0.001)
            {
                entry.CurrentScale += (entry.TargetScale - entry.CurrentScale) * lerp;
                entry.Scale.ScaleX = entry.CurrentScale;
                entry.Scale.ScaleY = entry.CurrentScale;
            }
            else if (entry.CurrentScale != entry.TargetScale)
            {
                entry.CurrentScale = entry.TargetScale;
                entry.Scale.ScaleX = entry.CurrentScale;
                entry.Scale.ScaleY = entry.CurrentScale;
            }

            if (Math.Abs(entry.TargetLiftY - entry.CurrentLiftY) > 0.05)
            {
                entry.CurrentLiftY += (entry.TargetLiftY - entry.CurrentLiftY) * lerp;
                entry.Translate.Y = entry.CurrentLiftY;
            }
            else if (entry.CurrentLiftY != entry.TargetLiftY)
            {
                entry.CurrentLiftY = entry.TargetLiftY;
                entry.Translate.Y = entry.CurrentLiftY;
            }

            if (entry.HoverBg != null)
            {
                if (Math.Abs(entry.TargetHoverAlpha - entry.CurrentHoverAlpha) > 0.01)
                {
                    entry.CurrentHoverAlpha += (entry.TargetHoverAlpha - entry.CurrentHoverAlpha) * lerp;
                    entry.HoverBg.Opacity = entry.CurrentHoverAlpha;
                }
                else if (entry.CurrentHoverAlpha != entry.TargetHoverAlpha)
                {
                    entry.CurrentHoverAlpha = entry.TargetHoverAlpha;
                    entry.HoverBg.Opacity = entry.CurrentHoverAlpha;
                }
            }
        }
    }

    public void StartMod(WindowsModsSettings settings)
    {
        _settings = settings;
        ApplySettings(settings);
        RefreshRunningApps(forceRebuild: true);
        _refreshTimer.Start();
        Show();
        Reposition();
    }

    public void StopMod()
    {
        _refreshTimer.Stop();
        _topmostTimer.Stop();
        DetachRenderingLoop();
        Hide();
    }

    public void ApplySettings(WindowsModsSettings settings)
    {
        _settings = settings;
        Opacity = Math.Clamp(settings.DockOpacity, 25, 100) / 100.0;

        // Show or hide the dot grip handle depending on Lock Position
        DockDragHandleContainer.Visibility = settings.DockLockPosition ? Visibility.Collapsed : Visibility.Visible;

        var m = GetMetrics();
        DockRootBorder.CornerRadius = new CornerRadius(m.CornerRadius);
        DockTopSheen.CornerRadius = new CornerRadius(Math.Max(10, m.CornerRadius - 1), Math.Max(10, m.CornerRadius - 1), 14, 14);
        DockTopSheen.Height = m.TopSheenHeight;
        DockBottomSheen.CornerRadius = new CornerRadius(0, 0, Math.Max(10, m.CornerRadius - 1), Math.Max(10, m.CornerRadius - 1));
        DockDragHandle.Height = m.GripHeight;

        double leftPad = settings.DockLockPosition ? m.PadRight : m.PadLeft;
        DockInnerStrip.Margin = new Thickness(leftPad, m.PadTop, m.PadRight, m.PadBottom);

        string sizeKey = settings.DockSizePreset ?? "Large";
        bool sizeChanged = !string.Equals(_appliedSizePreset, sizeKey, StringComparison.OrdinalIgnoreCase);
        _appliedSizePreset = sizeKey;

        if (sizeChanged && _entries.Count > 0)
            RebuildVisuals();
        else if (!_hasPositioned || IsPositionUnset())
            Reposition();
    }

    private bool IsPositionUnset() =>
        Math.Abs(_settings.DockPosX + 1.0) < 0.01 && Math.Abs(_settings.DockPosY + 1.0) < 0.01;

    private void RefreshRunningApps(bool forceRebuild = false)
    {
        var discovered = EnumerateTaskbarWindows();

        // Add pinned apps that aren't currently running
        foreach (var pinned in _settings.DockPinnedApps)
        {
            if (string.IsNullOrWhiteSpace(pinned) || !File.Exists(pinned)) continue;
            if (!discovered.Any(d => string.Equals(d.ExePath, pinned, StringComparison.OrdinalIgnoreCase)))
            {
                string name = Path.GetFileName(pinned);
                discovered.Add(new DockEntry
                {
                    ExePath = pinned,
                    ProcessName = name,
                    Title = Path.GetFileNameWithoutExtension(pinned),
                    IsRunning = false,
                    Icon = IconExtractorService.GetIconForProcess(name, pinned)
                });
            }
        }

        string sig = string.Join("|", discovered.Select(d => $"{d.Hwnd}:{d.ExePath}:{(d.IsForeground ? 1 : 0)}"));
        if (!forceRebuild && sig == _lastSignature) return;
        _lastSignature = sig;

        _entries.Clear();
        _entries.AddRange(discovered.Take(16));
        RebuildVisuals();
    }

    private void RebuildVisuals()
    {
        DockIconsPanel.Children.Clear();
        var tooltipStyle = TryFindResource("LiquidGlassToolTipStyle") as Style;
        var m = GetMetrics();
        double hoverCorner = Math.Max(9, m.CornerRadius * 0.48);

        foreach (var entry in _entries)
        {
            var scale = new ScaleTransform(1.0, 1.0);
            var translate = new TranslateTransform(0, 0);
            var tg = new TransformGroup();
            tg.Children.Add(scale);
            tg.Children.Add(translate);

            var img = new System.Windows.Controls.Image
            {
                Source = entry.Icon ?? IconExtractorService.GetFastBadgeOrCachedIcon(entry.ProcessName, entry.ExePath),
                Width = m.IconSize,
                Height = m.IconSize,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

            // LiquidGlass2 minimalist glowing pill indicator beneath running apps
            var dot = new Border
            {
                Width = entry.IsForeground ? m.DotFgWidth : m.DotBgWidth,
                Height = m.DotHeight,
                CornerRadius = new CornerRadius(m.DotHeight / 2.0),
                Margin = new Thickness(0, 3.5, 0, 0),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Background = entry.IsRunning
                    ? new SolidColorBrush(entry.IsForeground
                        ? System.Windows.Media.Color.FromArgb(245, 255, 255, 255)
                        : System.Windows.Media.Color.FromArgb(145, 226, 232, 240))
                    : System.Windows.Media.Brushes.Transparent
            };

            // Soft LiquidGlass hover halo behind icon
            var hoverBg = new Border
            {
                CornerRadius = new CornerRadius(hoverCorner),
                BorderThickness = new Thickness(1),
                Opacity = 0.0,
                IsHitTestVisible = false,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(42, 255, 255, 255)),
                BorderBrush = new LinearGradientBrush(
                    System.Windows.Media.Color.FromArgb(130, 255, 255, 255),
                    System.Windows.Media.Color.FromArgb(30, 255, 255, 255),
                    90)
            };

            var sp = new StackPanel
            {
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(m.ItemPadH, m.ItemPadV, m.ItemPadH, 2.5)
            };
            sp.Children.Add(img);
            sp.Children.Add(dot);

            var container = new Grid();
            container.Children.Add(hoverBg);
            container.Children.Add(sp);

            var tooltip = new System.Windows.Controls.ToolTip
            {
                Content = entry.Title
            };
            if (tooltipStyle != null)
                tooltip.Style = tooltipStyle;

            var btn = new Border
            {
                Child = container,
                Margin = new Thickness(m.ItemMarginH, 0, m.ItemMarginH, 0),
                CornerRadius = new CornerRadius(hoverCorner),
                Background = System.Windows.Media.Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = tooltip,
                RenderTransformOrigin = new System.Windows.Point(0.5, 1.0),
                RenderTransform = tg
            };

            var captured = entry;
            btn.MouseLeftButtonUp += (_, _) => ActivateOrLaunch(captured);

            entry.VisualItem = btn;
            entry.HoverBg = hoverBg;
            entry.Scale = scale;
            entry.Translate = translate;
            DockIconsPanel.Children.Add(btn);
        }

        if (_entries.Count == 0)
        {
            DockIconsPanel.Children.Add(new TextBlock
            {
                Text = "Gamer CP Liquid Dock",
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromArgb(220, 241, 245, 249)),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(10, 6, 10, 6)
            });
        }

        Reposition();
    }

    private void DockDragHandle_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_settings.DockLockPosition)
            DockDragHandle.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(44, 255, 255, 255));
    }

    private void DockDragHandle_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        DockDragHandle.Background = System.Windows.Media.Brushes.Transparent;
    }

    private void DockDragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settings.DockLockPosition) return;
        e.Handled = true;
        try { DragMove(); } catch { }
        _hasPositioned = true;
        _settings.DockPosX = Left;
        _settings.DockPosY = Top;
        PositionChanged?.Invoke(Left, Top);
    }

    private void Dock_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var mousePos = e.GetPosition(DockIconsPanel);
        double maxScale = Math.Clamp(_settings.DockMaxScalePercent, 110, 180) / 100.0;
        double radius = Math.Clamp(_settings.DockEffectRadiusPx, 60, 250);
        double liftMax = GetMetrics().LiftMaxY;

        foreach (var entry in _entries)
        {
            if (entry.VisualItem == null) continue;
            var center = entry.VisualItem.TranslatePoint(
                new System.Windows.Point(entry.VisualItem.ActualWidth / 2.0, entry.VisualItem.ActualHeight / 2.0),
                DockIconsPanel);

            double dist = Math.Abs(mousePos.X - center.X);
            double factor = 0.0;
            if (dist < radius)
            {
                double norm = dist / radius;
                factor = _settings.DockAnimationCurve switch
                {
                    "Linear" => 1.0 - norm,
                    "Exponential" => Math.Pow(1.0 - norm, 2.2),
                    _ => 0.5 * (1.0 + Math.Cos(Math.PI * norm)) // Cosine (Smooth)
                };
            }

            entry.TargetScale = 1.0 + (maxScale - 1.0) * factor;
            entry.TargetLiftY = -liftMax * factor;
            entry.TargetHoverAlpha = dist < (entry.VisualItem.ActualWidth * 0.55) ? 1.0 : 0.0;
        }
    }

    private void Dock_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        foreach (var entry in _entries)
        {
            entry.TargetScale = 1.0;
            entry.TargetLiftY = 0.0;
            entry.TargetHoverAlpha = 0.0;
        }
    }

    private static void ActivateOrLaunch(DockEntry entry)
    {
        try
        {
            if (entry.Hwnd != IntPtr.Zero && IsWindow(entry.Hwnd))
            {
                if (IsIconic(entry.Hwnd))
                    ShowWindow(entry.Hwnd, 9); // SW_RESTORE
                SetForegroundWindow(entry.Hwnd);
                return;
            }

            if (!string.IsNullOrWhiteSpace(entry.ExePath) && File.Exists(entry.ExePath))
            {
                Process.Start(new ProcessStartInfo { FileName = entry.ExePath, UseShellExecute = true });
            }
        }
        catch { }
    }

    public void Reposition()
    {
        UpdateLayout();
        double w = ActualWidth > 20 ? ActualWidth : 340;
        double h = ActualHeight > 20 ? ActualHeight : 96;

        if (!IsPositionUnset())
        {
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vRight = vLeft + SystemParameters.VirtualScreenWidth;
            double vBottom = vTop + SystemParameters.VirtualScreenHeight;

            Left = Math.Clamp(_settings.DockPosX, vLeft - 24, Math.Max(vLeft - 24, vRight - w + 24));
            Top = Math.Clamp(_settings.DockPosY, vTop - 32, Math.Max(vTop - 32, vBottom - h + 20));
            _hasPositioned = true;
            return;
        }

        var work = SystemParameters.WorkArea;
        Left = work.Left + (work.Width - w) / 2.0;
        Top = string.Equals(_settings.DockPosition, "Top", StringComparison.OrdinalIgnoreCase)
            ? work.Top - 16
            : work.Bottom - h + 4;
        _hasPositioned = true;
    }

    public void ResetPosition()
    {
        _settings.DockPosX = -1;
        _settings.DockPosY = -1;
        Reposition();
        PositionChanged?.Invoke(Left, Top);
    }

    private static List<DockEntry> EnumerateTaskbarWindows()
    {
        var list = new List<DockEntry>();
        var seenPids = new HashSet<uint>();
        int selfPid = Environment.ProcessId;
        IntPtr foregroundHwnd = GetForegroundWindow();

        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd)) return true;

            int ex = GetWindowLong(hWnd, -20);
            bool isToolWindow = (ex & 0x00000080) != 0;   // WS_EX_TOOLWINDOW
            bool isNoActivate = (ex & 0x08000000) != 0;   // WS_EX_NOACTIVATE
            bool isAppWindow = (ex & 0x00040000) != 0;    // WS_EX_APPWINDOW

            if (isToolWindow || isNoActivate) return true;
            if (!isAppWindow && GetWindow(hWnd, 4) != IntPtr.Zero) return true;

            // Skip DWM-cloaked UWP/shell windows (eliminates "Windows Input Experience", suspended UWP apps, etc.)
            if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;

            var classSb = new StringBuilder(128);
            if (GetClassNameW(hWnd, classSb, classSb.Capacity) > 0)
            {
                string cls = classSb.ToString();
                if (ExcludedWindowClasses.Contains(cls))
                    return true;
            }

            var titleSb = new StringBuilder(128);
            if (GetWindowTextW(hWnd, titleSb, titleSb.Capacity) <= 0) return true;
            string title = titleSb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(title) || ExcludedWindowTitles.Contains(title)) return true;

            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid <= 4 || pid == selfPid || !seenPids.Add(pid)) return true;

            string path = ProcessBlockerEngine.TryGetProcessPathFast((int)pid);
            if (string.IsNullOrWhiteSpace(path)) return true;
            string exeName = Path.GetFileName(path);

            if (ExcludedProcessNames.Contains(exeName)) return true;

            list.Add(new DockEntry
            {
                Hwnd = hWnd,
                Title = title,
                ExePath = path,
                ProcessName = exeName,
                IsRunning = true,
                IsForeground = hWnd == foregroundHwnd,
                Icon = IconExtractorService.GetIconForProcess(exeName, path)
            });

            return true;
        }, IntPtr.Zero);

        return list;
    }

    #region Native Win32 Interop

    private const int DWMWA_CLOAKED = 14;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    #endregion
}
