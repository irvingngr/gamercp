using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using GamerCP.Models;
using GamerCP.Services;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using Path = System.Windows.Shapes.Path;

namespace GamerCP.Windows;

internal static class TrayBatteryRowHelper
{
    private static readonly Geometry LaptopGeo = Geometry.Parse("M2.5,3.5 H13.5 V10.5 H2.5 Z M1,12.2 H15");
    private static readonly Geometry ControllerGeo = Geometry.Parse("M3.2,4.5 H12.8 C14.2,4.5 15,5.6 15,7.2 V9.2 C15,10.8 14.2,11.8 12.8,11.8 H3.2 C1.8,11.8 1,10.8 1,9.2 V7.2 C1,5.6 1.8,4.5 3.2,4.5 Z M3.6,8.2 H6.2 M4.9,6.9 V9.5");
    private static readonly Geometry HeadsetGeo = Geometry.Parse("M3,9 V7.5 A5,5 0 0 1 13,7.5 V9 M2,8.5 H4.4 V13 H2 Z M11.6,8.5 H14 V13 H11.6 Z");
    private static readonly Geometry MouseGeo = Geometry.Parse("M4.2,2.2 C4.2,1.5 5.6,1 8,1 C10.4,1 11.8,1.5 11.8,2.2 V10.6 C11.8,13.2 10.2,14.8 8,14.8 C5.8,14.8 4.2,13.2 4.2,10.6 Z M8,3.6 V6.6");
    private static readonly Geometry KeyboardGeo = Geometry.Parse("M1.5,3.8 H14.5 V12.2 H1.5 Z M3.5,6.4 H4.8 M6.6,6.4 H7.9 M9.7,6.4 H11 M4.5,9.6 H11.5");
    private static readonly Geometry BatteryGeo = Geometry.Parse("M1.5,4.2 H12.8 V11.8 H1.5 Z M13.4,6.4 H14.8 V9.6 H13.4 Z M3.4,6.2 H8.8 V9.8 H3.4 Z");
    private static readonly Geometry RamGeo = Geometry.Parse("M2,5 H14 V11 H2 Z M4,7 V9 M7,7 V9 M10,7 V9 M12,7 V9 M4,11 V13 M8,11 V13 M12,11 V13");
    private static readonly Geometry BoltGeo = Geometry.Parse("M5.8,0.5 L1.4,6.6 H4.7 L3.6,11.5 L8.6,5.2 H5.2 Z");

    public static void PopulateBatteryRows(
        StackPanel container,
        IReadOnlyList<ConnectedBatteryInfo>? batteries,
        HardwareSnapshot? hw,
        bool isSpanish,
        bool includeLeftCheckIndent)
    {
        container.Children.Clear();

        if (batteries != null && batteries.Count > 0)
        {
            int count = Math.Min(batteries.Count, 6);
            for (int i = 0; i < count; i++)
            {
                var b = batteries[i];
                string label = b.Type == "system"
                    ? (isSpanish ? "Portátil" : "Laptop")
                    : (string.IsNullOrWhiteSpace(b.Name) ? (isSpanish ? "Dispositivo inalámbrico" : "Wireless Device") : b.Name);

                var iconColor = ColorForDeviceType(b.Type);
                var barColor = BatteryColorForLevel(b.Percentage, b.IsCharging);
                container.Children.Add(BuildRow(
                    b.Type,
                    iconColor,
                    label,
                    b.Percentage,
                    barColor,
                    b.IsCharging,
                    b.IsAcOnline,
                    includeLeftCheckIndent));
            }
            return;
        }

        // Desktop PC with zero battery devices connected -> show live RAM bar fallback
        int ramPct = hw != null ? Math.Clamp((int)Math.Round(hw.RamPercent), 0, 100) : 0;
        string ramLabel = (!includeLeftCheckIndent && hw != null && hw.RamTotalGb > 0)
            ? $"RAM ({hw.RamUsedGb:F1} / {hw.RamTotalGb:F0} GB)"
            : "RAM";
        var ramBarColor = ramPct < 70
            ? Color.FromRgb(34, 197, 94)
            : ramPct < 88 ? Color.FromRgb(245, 158, 11)
            : Color.FromRgb(244, 63, 94);

        container.Children.Add(BuildRow(
            "ram",
            Color.FromRgb(56, 189, 248),
            ramLabel,
            ramPct,
            ramBarColor,
            isCharging: false,
            isAcOnline: false,
            includeLeftCheckIndent));
    }

    private static UIElement BuildRow(
        string deviceType,
        Color iconColor,
        string label,
        int pct,
        Color barColor,
        bool isCharging,
        bool isAcOnline,
        bool includeLeftCheckIndent)
    {
        var grid = new Grid
        {
            Margin = includeLeftCheckIndent
                ? new Thickness(10, 3.5, 10, 3.5)
                : new Thickness(0, 3, 0, 3)
        };

        int col = 0;
        if (includeLeftCheckIndent)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            col = 1;
        }

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) }); // icon
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // label
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // progress pill
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // pct + bolt/AC

        // Device vector icon
        var iconElement = CreateDeviceIcon(deviceType, iconColor);
        Grid.SetColumn(iconElement, col);
        grid.Children.Add(iconElement);

        // Device label
        var lbl = new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        Grid.SetColumn(lbl, col + 1);
        grid.Children.Add(lbl);

        // Mini rounded progress pill
        double barW = includeLeftCheckIndent ? 38.0 : 44.0;
        double barH = 6.5;
        int clamped = Math.Clamp(pct, 0, 100);
        double fillW = pct > 0 ? Math.Max(barH, barW * clamped / 100.0) : 0;

        var track = new Border
        {
            Width = barW,
            Height = barH,
            Background = new SolidColorBrush(Color.FromRgb(27, 38, 56)),
            CornerRadius = new CornerRadius(barH / 2.0),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            ClipToBounds = true
        };
        if (fillW > 0)
        {
            track.Child = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = fillW,
                Height = barH,
                Background = new SolidColorBrush(barColor),
                CornerRadius = new CornerRadius(barH / 2.0)
            };
        }
        Grid.SetColumn(track, col + 2);
        grid.Children.Add(track);

        // Right cluster: Percentage + optional Charging Lightning Bolt or AC Pill
        var rightStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 44
        };

        var pctText = new TextBlock
        {
            Text = pct >= 0 ? $"{clamped}%" : "—",
            Foreground = new SolidColorBrush(pct >= 0 ? Color.FromRgb(248, 250, 252) : Color.FromRgb(148, 163, 184)),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Right,
            MinWidth = 34
        };
        rightStack.Children.Add(pctText);

        if (isCharging)
        {
            var bolt = new Path
            {
                Data = BoltGeo,
                Fill = new SolidColorBrush(Color.FromRgb(250, 204, 21)),
                Width = 8.5,
                Height = 11.5,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            rightStack.Children.Add(bolt);
        }
        else if (isAcOnline && deviceType == "system")
        {
            var acPill = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x28, 56, 189, 248)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 56, 189, 248)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(3.5, 0.5, 3.5, 0.5),
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "AC",
                    Foreground = new SolidColorBrush(Color.FromRgb(125, 211, 252)),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 8.5,
                    FontWeight = FontWeights.Bold
                }
            };
            rightStack.Children.Add(acPill);
        }

        Grid.SetColumn(rightStack, col + 3);
        grid.Children.Add(rightStack);

        return grid;
    }

    private static UIElement CreateDeviceIcon(string deviceType, Color color)
    {
        var strokeBrush = new SolidColorBrush(color);
        var softFill = new SolidColorBrush(Color.FromArgb(44, color.R, color.G, color.B));

        if (deviceType == "controller")
        {
            // Gamepad outline + D-pad + two face buttons (matches Alien Cockpit purple controller icon)
            var canvas = new Grid
            {
                Width = 16,
                Height = 16,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            canvas.Children.Add(new Path
            {
                Data = ControllerGeo,
                Stroke = strokeBrush,
                Fill = softFill,
                StrokeThickness = 1.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 15,
                Height = 15,
                Stretch = Stretch.Uniform
            });
            canvas.Children.Add(new Ellipse
            {
                Width = 2.1,
                Height = 2.1,
                Fill = strokeBrush,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(9.6, 6.2, 0, 0)
            });
            canvas.Children.Add(new Ellipse
            {
                Width = 2.1,
                Height = 2.1,
                Fill = strokeBrush,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(11.6, 8.0, 0, 0)
            });
            return canvas;
        }

        Geometry geo = deviceType switch
        {
            "system" => LaptopGeo,
            "headset" => HeadsetGeo,
            "mouse" => MouseGeo,
            "keyboard" => KeyboardGeo,
            "ram" => RamGeo,
            _ => BatteryGeo
        };

        return new Path
        {
            Data = geo,
            Stroke = strokeBrush,
            Fill = deviceType is "system" or "mouse" or "keyboard" or "peripheral" ? softFill : null,
            StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 15,
            Height = 15,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static Color ColorForDeviceType(string type) => type switch
    {
        "system" => Color.FromRgb(56, 189, 248),     // Cyan
        "controller" => Color.FromRgb(168, 85, 247), // Violet
        "headset" => Color.FromRgb(96, 165, 250),    // Sky blue
        "mouse" => Color.FromRgb(52, 211, 153),      // Emerald
        "keyboard" => Color.FromRgb(251, 191, 36),   // Amber
        _ => Color.FromRgb(45, 212, 191)             // Teal
    };

    private static Color BatteryColorForLevel(int pct, bool charging)
    {
        if (charging) return Color.FromRgb(56, 189, 248);  // Bright cyan
        if (pct < 0) return Color.FromRgb(100, 116, 139);  // Slate
        if (pct <= 20) return Color.FromRgb(244, 63, 94);  // Rose red
        if (pct <= 50) return Color.FromRgb(245, 158, 11); // Amber
        return Color.FromRgb(34, 197, 94);                 // Emerald
    }
}
