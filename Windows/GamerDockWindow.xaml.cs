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
/// Safe, zero-injection macOS-style Floating App Dock implementing Cosine, Linear, and Exponential
/// hover magnification curves (MaxScale + EffectRadius) over live running windowed apps and pinned shortcuts.
/// </summary>
public partial class GamerDockWindow : Window
{
    private sealed class DockEntry
    {
        public IntPtr Hwnd { get; set; }
        public string Title { get; set; } = string.Empty;
        public string ExePath { get; set; } = string.Empty;
        public string ProcessName { get; set; } = string.Empty;
        public bool IsRunning { get; set; }
        public ImageSource? Icon { get; set; }
        public FrameworkElement? VisualItem { get; set; }
        public ScaleTransform? Scale { get; set; }
        public TranslateTransform? Translate { get; set; }
    }

    private WindowsModsSettings _settings = new();
    private readonly List<DockEntry> _entries = new();
    private readonly DispatcherTimer _refreshTimer;
    private string _lastSignature = string.Empty;

    public GamerDockWindow()
    {
        InitializeComponent();
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _refreshTimer.Tick += (_, _) => RefreshRunningApps();

        SourceInitialized += (_, _) =>
        {
            AcrylicWindowHelper.SetOverlayWindowStyles(this, clickThrough: false, noActivate: true);
            Reposition();
        };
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
        Hide();
    }

    public void ApplySettings(WindowsModsSettings settings)
    {
        _settings = settings;
        Opacity = Math.Clamp(settings.DockOpacity, 25, 100) / 100.0;
        Reposition();
    }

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

        string sig = string.Join("|", discovered.Select(d => $"{d.Hwnd}:{d.ExePath}"));
        if (!forceRebuild && sig == _lastSignature) return;
        _lastSignature = sig;

        _entries.Clear();
        _entries.AddRange(discovered.Take(16));
        RebuildVisuals();
    }

    private void RebuildVisuals()
    {
        DockIconsPanel.Children.Clear();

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
                Width = 34,
                Height = 34,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

            var dot = new Border
            {
                Width = 5,
                Height = 5,
                CornerRadius = new CornerRadius(2.5),
                Margin = new Thickness(0, 3, 0, 0),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Background = entry.IsRunning
                    ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248))
                    : System.Windows.Media.Brushes.Transparent
            };

            var sp = new StackPanel
            {
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            sp.Children.Add(img);
            sp.Children.Add(dot);

            var btn = new Border
            {
                Child = sp,
                Padding = new Thickness(5, 3, 5, 2),
                Margin = new Thickness(3, 0, 3, 0),
                CornerRadius = new CornerRadius(10),
                Background = System.Windows.Media.Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = entry.Title,
                RenderTransformOrigin = new System.Windows.Point(0.5, 1.0),
                RenderTransform = tg
            };

            var captured = entry;
            btn.MouseLeftButtonUp += (_, _) => ActivateOrLaunch(captured);

            entry.VisualItem = btn;
            entry.Scale = scale;
            entry.Translate = translate;
            DockIconsPanel.Children.Add(btn);
        }

        if (_entries.Count == 0)
        {
            DockIconsPanel.Children.Add(new TextBlock
            {
                Text = "Gamer CP Dock",
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 11.5,
                Margin = new Thickness(8, 4, 8, 4)
            });
        }

        Reposition();
    }

    private void Dock_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var mousePos = e.GetPosition(DockIconsPanel);
        double maxScale = Math.Clamp(_settings.DockMaxScalePercent, 110, 180) / 100.0;
        double radius = Math.Clamp(_settings.DockEffectRadiusPx, 50, 250);

        foreach (var entry in _entries)
        {
            if (entry.VisualItem == null || entry.Scale == null || entry.Translate == null) continue;
            var center = entry.VisualItem.TranslatePoint(
                new System.Windows.Point(entry.VisualItem.ActualWidth / 2.0, entry.VisualItem.ActualHeight / 2.0),
                DockIconsPanel);

            double dist = Math.Abs(mousePos.X - center.X);
            double factor = 0.0;
            if (dist < radius)
            {
                double norm = dist / radius; // 0 at center, 1 at edge
                factor = _settings.DockAnimationCurve switch
                {
                    "Linear" => 1.0 - norm,
                    "Exponential" => Math.Pow(1.0 - norm, 2.2),
                    _ => 0.5 * (1.0 + Math.Cos(Math.PI * norm)) // Cosine (Smooth)
                };
            }

            double targetScale = 1.0 + (maxScale - 1.0) * factor;
            entry.Scale.ScaleX = targetScale;
            entry.Scale.ScaleY = targetScale;
            entry.Translate.Y = -12.0 * factor;
        }
    }

    private void Dock_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        foreach (var entry in _entries)
        {
            if (entry.Scale != null)
            {
                entry.Scale.ScaleX = 1.0;
                entry.Scale.ScaleY = 1.0;
            }
            if (entry.Translate != null)
                entry.Translate.Y = 0;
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
        var work = SystemParameters.WorkArea;
        double w = ActualWidth > 20 ? ActualWidth : 300;
        double h = ActualHeight > 20 ? ActualHeight : 76;

        Left = work.Left + (work.Width - w) / 2.0;
        Top = string.Equals(_settings.DockPosition, "Top", StringComparison.OrdinalIgnoreCase)
            ? work.Top + 4
            : work.Bottom - h - 2;
    }

    private static List<DockEntry> EnumerateTaskbarWindows()
    {
        var list = new List<DockEntry>();
        var seenPids = new HashSet<uint>();
        int selfPid = Environment.ProcessId;

        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd)) return true;
            int ex = GetWindowLong(hWnd, -20);
            if ((ex & 0x00000080) != 0) return true; // skip WS_EX_TOOLWINDOW
            if (GetWindow(hWnd, 4) != IntPtr.Zero) return true; // skip owned windows

            var titleSb = new StringBuilder(128);
            if (GetWindowTextW(hWnd, titleSb, titleSb.Capacity) <= 0) return true;
            string title = titleSb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(title)) return true;

            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid <= 4 || pid == selfPid || !seenPids.Add(pid)) return true;

            string path = ProcessBlockerEngine.TryGetProcessPathFast((int)pid);
            if (string.IsNullOrWhiteSpace(path)) return true;
            string exeName = Path.GetFileName(path);

            list.Add(new DockEntry
            {
                Hwnd = hWnd,
                Title = title,
                ExePath = path,
                ProcessName = exeName,
                IsRunning = true,
                Icon = IconExtractorService.GetIconForProcess(exeName, path)
            });

            return true;
        }, IntPtr.Zero);

        return list;
    }

    #region Native Win32 Interop

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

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

    #endregion
}
