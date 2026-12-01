using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GamerCP.Models;
using GamerCP.Services;

namespace GamerCP.Windows;

public partial class FpsOverlayWindow : Window
{
    private OverlaySettings _settings = new();
    private HardwareSnapshot? _lastSnapshot;
    private readonly DispatcherTimer _topmostTimer;
    private bool _hasPositioned;

    public event Action<double, double>? PositionChanged;
    public event Action? HiddenByDoubleClick;

    public FpsOverlayWindow()
    {
        InitializeComponent();
        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _topmostTimer.Tick += (_, _) => AcrylicWindowHelper.EnsureAboveTaskbar(this);

        SourceInitialized += (_, _) => ApplyWindowStyles();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                AcrylicWindowHelper.EnsureAboveTaskbar(this);
                _topmostTimer.Start();
            }
            else
            {
                _topmostTimer.Stop();
            }
        };
        Closed += (_, _) => _topmostTimer.Stop();
    }

    public void ApplySettings(OverlaySettings settings)
    {
        _settings = settings;

        // Percentage transparency (10% .. 100%)
        double opacity = Math.Clamp(settings.OpacityPercent, 10, 100) / 100.0;
        Opacity = opacity;

        // Background style
        switch (settings.BackgroundStyle)
        {
            case "Transparent":
                OverlayRootBorder.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 10, 16, 30));
                OverlayRootBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(55, 255, 255, 255));
                break;
            case "Solid":
                OverlayRootBorder.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(245, 10, 14, 24));
                OverlayRootBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(140, 56, 189, 248));
                break;
            default: // Glass
                OverlayRootBorder.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(195, 11, 19, 36));
                OverlayRootBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(110, 56, 189, 248));
                break;
        }

        bool isVerticalLayout =
            string.Equals(settings.LayoutMode, "Vertical", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(settings.LayoutMode, "Compact", StringComparison.OrdinalIgnoreCase);
        bool isCompactMode =
            string.Equals(settings.LayoutMode, "Compact", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(settings.LayoutMode, "CompactHorizontal", StringComparison.OrdinalIgnoreCase);

        OverlayRootBorder.Padding = isCompactMode ? new Thickness(8, 5, 8, 5) : new Thickness(12, 7, 12, 7);
        OverlayRootBorder.CornerRadius = isCompactMode ? new CornerRadius(9) : new CornerRadius(12);

        MetricsPanel.Orientation = isVerticalLayout
            ? System.Windows.Controls.Orientation.Vertical
            : System.Windows.Controls.Orientation.Horizontal;

        ApplyWindowStyles();
        if (!_hasPositioned)
            RestorePosition();

        if (_lastSnapshot != null)
            RenderMetrics(_lastSnapshot);
    }

    public void RestorePosition()
    {
        double w = ActualWidth > 20 ? ActualWidth : 240;
        double h = ActualHeight > 20 ? ActualHeight : 44;
        double vLeft = SystemParameters.VirtualScreenLeft;
        double vTop = SystemParameters.VirtualScreenTop;
        double vRight = vLeft + SystemParameters.VirtualScreenWidth;
        double vBottom = vTop + SystemParameters.VirtualScreenHeight;

        bool isUnset = Math.Abs(_settings.PosX + 1.0) < 0.01 && Math.Abs(_settings.PosY + 1.0) < 0.01;
        if (!isUnset)
        {
            // Allow flush-to-edge placement (including drop-shadow overhang) without pushing away from edges
            Left = Math.Clamp(_settings.PosX, vLeft - 12, Math.Max(vLeft - 12, vRight - w + 12));
            Top = Math.Clamp(_settings.PosY, vTop - 12, Math.Max(vTop - 12, vBottom - h + 12));
        }
        else
        {
            var work = SystemParameters.WorkArea;
            Left = work.Left + 18;
            Top = work.Top + 18;
        }
        _hasPositioned = true;
    }

    public void ResetPosition()
    {
        _settings.PosX = 18;
        _settings.PosY = 18;
        Left = 18;
        Top = 18;
        _hasPositioned = true;
        PositionChanged?.Invoke(Left, Top);
    }

    private void ApplyWindowStyles()
    {
        AcrylicWindowHelper.SetOverlayWindowStyles(this, clickThrough: _settings.ClickThrough, noActivate: true);
    }

    public void UpdateMetrics(HardwareSnapshot m)
    {
        _lastSnapshot = m;
        if (!IsVisible) return;
        RenderMetrics(m);
    }

    private void RenderMetrics(HardwareSnapshot m)
    {
        MetricsPanel.Children.Clear();
        bool isCompactBox = string.Equals(_settings.LayoutMode, "Compact", StringComparison.OrdinalIgnoreCase);
        bool isCompactBar = string.Equals(_settings.LayoutMode, "CompactHorizontal", StringComparison.OrdinalIgnoreCase);
        bool isCompact = isCompactBox || isCompactBar;
        bool isVertical = MetricsPanel.Orientation == System.Windows.Controls.Orientation.Vertical;
        double fs = Math.Clamp(_settings.FontSize, 10, 18);
        double effectiveFs = isCompact ? Math.Max(9.5, fs - 1.0) : fs;

        void AddMetric(string label, string value, System.Windows.Media.Color accentColor, string? secondary = null)
        {
            if (MetricsPanel.Children.Count > 0 && !isVertical)
            {
                MetricsPanel.Children.Add(new Border
                {
                    Width = 1,
                    Height = effectiveFs + 3,
                    Margin = new Thickness(isCompact ? 5 : 9, 0, isCompact ? 5 : 9, 0),
                    Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(48, 255, 255, 255)),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            if (isCompactBox)
            {
                // Neat 2-column mini-box row (label left, compact percentage/number right-aligned)
                var grid = new Grid { Margin = new Thickness(0, 1, 0, 1), MinWidth = 76 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var lbl = new TextBlock
                {
                    Text = label,
                    Foreground = new SolidColorBrush(accentColor),
                    FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                    FontSize = Math.Max(9.0, effectiveFs - 1.0),
                    FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                var val = new TextBlock
                {
                    Text = value,
                    Foreground = System.Windows.Media.Brushes.White,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas, Segoe UI"),
                    FontSize = effectiveFs,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(lbl, 0);
                Grid.SetColumn(val, 1);
                grid.Children.Add(lbl);
                grid.Children.Add(val);
                MetricsPanel.Children.Add(grid);
                return;
            }

            var row = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                Margin = isVertical ? new Thickness(0, 2, 0, 2) : new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };

            row.Children.Add(new TextBlock
            {
                Text = label,
                Foreground = new SolidColorBrush(accentColor),
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = Math.Max(9.5, effectiveFs - 1.5),
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0),
                MinWidth = isVertical ? 42 : 0
            });

            row.Children.Add(new TextBlock
            {
                Text = value,
                Foreground = System.Windows.Media.Brushes.White,
                FontFamily = new System.Windows.Media.FontFamily("Consolas, Segoe UI"),
                FontSize = effectiveFs,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });

            if (!isCompact && !string.IsNullOrWhiteSpace(secondary))
            {
                row.Children.Add(new TextBlock
                {
                    Text = secondary,
                    Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(203, 213, 225)),
                    FontFamily = new System.Windows.Media.FontFamily("Consolas, Segoe UI"),
                    FontSize = Math.Max(9.5, effectiveFs - 1.5),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(5, 0, 0, 0)
                });
            }

            MetricsPanel.Children.Add(row);
        }

        if (_settings.ShowFps)
        {
            string fpsVal = m.Fps >= 1 ? $"{m.Fps:F0}" : "—";
            string? ft = (!isCompact && _settings.ShowFrameTime && m.FrameTimeMs > 0.1) ? $"{m.FrameTimeMs:F1}ms" : null;
            var fpsColor = m.Fps >= 60 ? System.Windows.Media.Color.FromRgb(34, 197, 94)
                         : m.Fps >= 30 ? System.Windows.Media.Color.FromRgb(250, 204, 21)
                         : System.Windows.Media.Color.FromRgb(56, 189, 248);
            AddMetric("FPS", fpsVal, fpsColor, ft);
        }

        if (_settings.ShowCpu)
        {
            string? temp = (!isCompact && _settings.ShowCpuTemp && m.CpuTempC.HasValue) ? $"{m.CpuTempC:F0}°C" : null;
            AddMetric("CPU", $"{m.CpuLoadPercent:F0}%", System.Windows.Media.Color.FromRgb(56, 189, 248), temp);
        }

        if (_settings.ShowGpu)
        {
            string? extra = null;
            if (!isCompact)
            {
                if (_settings.ShowGpuTemp && m.GpuTempC.HasValue)
                    extra = $"{m.GpuTempC:F0}°C";
                if (_settings.ShowVram && m.GpuVramTotalGb > 0)
                    extra = (extra == null ? "" : extra + " ") + $"{m.GpuVramUsedGb:F1}/{m.GpuVramTotalGb:F0}G";
            }
            AddMetric("GPU", $"{m.GpuLoadPercent:F0}%", System.Windows.Media.Color.FromRgb(168, 85, 247), extra);
        }

        if (_settings.ShowRam)
        {
            string? ramExtra = isCompact ? null : $"{m.RamUsedGb:F1}G";
            AddMetric("RAM", $"{m.RamPercent:F0}%", System.Windows.Media.Color.FromRgb(52, 211, 153), ramExtra);
        }

        if (_settings.ShowDisk)
        {
            if (isCompact)
                AddMetric("DSK", $"{m.DiskReadMbPerSec + m.DiskWriteMbPerSec:F0}M", System.Windows.Media.Color.FromRgb(251, 191, 36));
            else
                AddMetric("DISK", $"R:{m.DiskReadMbPerSec:F0} W:{m.DiskWriteMbPerSec:F0}", System.Windows.Media.Color.FromRgb(251, 191, 36), "MB/s");
        }

        if (_settings.ShowClock)
        {
            AddMetric(isCompact ? "CLK" : "TIME", DateTime.Now.ToString("HH:mm"), System.Windows.Media.Color.FromRgb(148, 163, 184));
        }

        if (MetricsPanel.Children.Count == 0)
        {
            AddMetric("GCP", "HUD", System.Windows.Media.Color.FromRgb(56, 189, 248));
        }
    }

    private void Overlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settings.ClickThrough) return;
        try { DragMove(); } catch { }
        // DragMove() swallows WM_LBUTTONUP, so persist the exact final position immediately after it returns
        _hasPositioned = true;
        _settings.PosX = Left;
        _settings.PosY = Top;
        PositionChanged?.Invoke(Left, Top);
    }

    private void Overlay_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_settings.ClickThrough) return;
        _hasPositioned = true;
        _settings.PosX = Left;
        _settings.PosY = Top;
        PositionChanged?.Invoke(Left, Top);
    }

    private void Overlay_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_settings.ClickThrough) return;
        Hide();
        HiddenByDoubleClick?.Invoke();
    }
}
