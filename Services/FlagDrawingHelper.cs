using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using ImageSource = System.Windows.Media.ImageSource;
using MediaColor = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;

namespace GamerCP.Services;

public sealed class LanguageOption : INotifyPropertyChanged
{
    private bool _isSelected;
    private ImageSource? _flag;

    public string Code { get; init; } = "en";
    public string ShortCode { get; init; } = "EN";
    public string NativeName { get; init; } = "English";
    public string EnglishName { get; init; } = "English";

    public ImageSource Flag => _flag ??= FlagDrawingHelper.GetFlag(Code);

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CheckVisibility));
        }
    }

    public Visibility CheckVisibility => IsSelected ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>
/// Renders crisp, frozen 24x16 WPF vector DrawingImage flags for all 32 supported languages.
/// Zero external assets or font/emoji glyph dependencies.
/// </summary>
public static class FlagDrawingHelper
{
    private static readonly ConcurrentDictionary<string, ImageSource> FlagCache = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<LanguageOption> AllLanguages { get; } =
    [
        new() { Code = "en", ShortCode = "EN", NativeName = "English", EnglishName = "English" },
        new() { Code = "es", ShortCode = "ES", NativeName = "Español", EnglishName = "Spanish" },
        new() { Code = "tr", ShortCode = "TR", NativeName = "Türkçe", EnglishName = "Turkish" },
        new() { Code = "de", ShortCode = "DE", NativeName = "Deutsch", EnglishName = "German" },
        new() { Code = "sv", ShortCode = "SV", NativeName = "Svenska", EnglishName = "Swedish" },
        new() { Code = "ja", ShortCode = "JA", NativeName = "日本語", EnglishName = "Japanese" },
        new() { Code = "vi", ShortCode = "VI", NativeName = "Tiếng Việt", EnglishName = "Vietnamese" },
        new() { Code = "fr", ShortCode = "FR", NativeName = "Français", EnglishName = "French" },
        new() { Code = "pt-BR", ShortCode = "BR", NativeName = "Português (Brasil)", EnglishName = "Portuguese (Brazilian)" },
        new() { Code = "pt-PT", ShortCode = "PT", NativeName = "Português (Portugal)", EnglishName = "Portuguese (Portugal)" },
        new() { Code = "hu", ShortCode = "HU", NativeName = "Magyar", EnglishName = "Hungarian" },
        new() { Code = "ru", ShortCode = "RU", NativeName = "Русский", EnglishName = "Russian" },
        new() { Code = "it", ShortCode = "IT", NativeName = "Italiano", EnglishName = "Italian" },
        new() { Code = "pl", ShortCode = "PL", NativeName = "Polski", EnglishName = "Polish" },
        new() { Code = "zh-CN", ShortCode = "ZH", NativeName = "简体中文", EnglishName = "Chinese Simplified" },
        new() { Code = "zh-TW", ShortCode = "TW", NativeName = "繁體中文", EnglishName = "Chinese Traditional" },
        new() { Code = "sl", ShortCode = "SL", NativeName = "Slovenščina", EnglishName = "Slovenian" },
        new() { Code = "et", ShortCode = "ET", NativeName = "Eesti", EnglishName = "Estonian" },
        new() { Code = "id", ShortCode = "ID", NativeName = "Bahasa Indonesia", EnglishName = "Indonesian" },
        new() { Code = "el", ShortCode = "EL", NativeName = "Ελληνικά", EnglishName = "Greek" },
        new() { Code = "ko", ShortCode = "KO", NativeName = "한국어", EnglishName = "Korean" },
        new() { Code = "nl", ShortCode = "NL", NativeName = "Nederlands", EnglishName = "Dutch" },
        new() { Code = "uk", ShortCode = "UK", NativeName = "Українська", EnglishName = "Ukrainian" },
        new() { Code = "fi", ShortCode = "FI", NativeName = "Suomi", EnglishName = "Finnish" },
        new() { Code = "th", ShortCode = "TH", NativeName = "ไทย", EnglishName = "Thai" },
        new() { Code = "ar", ShortCode = "AR", NativeName = "العربية", EnglishName = "Arabic" },
        new() { Code = "bg", ShortCode = "BG", NativeName = "Български", EnglishName = "Bulgarian" },
        new() { Code = "he", ShortCode = "HE", NativeName = "עברית", EnglishName = "Hebrew" },
        new() { Code = "az", ShortCode = "AZ", NativeName = "Azərbaycan", EnglishName = "Azerbaijani" },
        new() { Code = "ro", ShortCode = "RO", NativeName = "Română", EnglishName = "Romanian" },
        new() { Code = "ca", ShortCode = "CA", NativeName = "Català", EnglishName = "Catalan" },
        new() { Code = "lt", ShortCode = "LT", NativeName = "Lietuvių", EnglishName = "Lithuanian" }
    ];

    public static string NormalizeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "en";
        string trimmed = code.Trim();
        var match = AllLanguages.FirstOrDefault(l =>
            string.Equals(l.Code, trimmed, StringComparison.OrdinalIgnoreCase));
        if (match != null) return match.Code;

        // Fallback prefix matching (e.g. "pt" -> "pt-BR", "zh" -> "zh-CN")
        if (trimmed.StartsWith("pt", StringComparison.OrdinalIgnoreCase)) return "pt-BR";
        if (trimmed.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return "zh-CN";
        string two = trimmed.Length >= 2 ? trimmed[..2] : trimmed;
        var prefixMatch = AllLanguages.FirstOrDefault(l =>
            string.Equals(l.Code, two, StringComparison.OrdinalIgnoreCase));
        return prefixMatch?.Code ?? "en";
    }

    public static LanguageOption GetOption(string? code)
    {
        string normalized = NormalizeCode(code);
        return AllLanguages.First(l => string.Equals(l.Code, normalized, StringComparison.OrdinalIgnoreCase));
    }

    public static ImageSource GetFlag(string? code)
    {
        string norm = NormalizeCode(code);
        return FlagCache.GetOrAdd(norm, BuildFlagImage);
    }

    private static ImageSource BuildFlagImage(string code)
    {
        var group = new DrawingGroup();
        group.ClipGeometry = new RectangleGeometry(new Rect(0, 0, 24, 16));

        switch (code)
        {
            case "en": // USA
                AddStripesH(group, "#B22234", "#FFFFFF", "#B22234", "#FFFFFF", "#B22234", "#FFFFFF", "#B22234");
                AddRect(group, 0, 0, 10.5, 9.1, "#3C3B6E");
                AddCircle(group, 2.5, 2.2, 0.7, "#FFFFFF");
                AddCircle(group, 5.2, 2.2, 0.7, "#FFFFFF");
                AddCircle(group, 8.0, 2.2, 0.7, "#FFFFFF");
                AddCircle(group, 3.8, 4.5, 0.7, "#FFFFFF");
                AddCircle(group, 6.6, 4.5, 0.7, "#FFFFFF");
                AddCircle(group, 2.5, 6.8, 0.7, "#FFFFFF");
                AddCircle(group, 5.2, 6.8, 0.7, "#FFFFFF");
                AddCircle(group, 8.0, 6.8, 0.7, "#FFFFFF");
                break;

            case "es": // Spain
                AddRect(group, 0, 0, 24, 4, "#AA151B");
                AddRect(group, 0, 4, 24, 8, "#F1BF00");
                AddRect(group, 0, 12, 24, 4, "#AA151B");
                AddRect(group, 4.5, 5.6, 2.8, 4.6, "#AA151B");
                AddRect(group, 5.2, 6.4, 1.4, 2.6, "#F1BF00");
                break;

            case "tr": // Turkey
                AddRect(group, 0, 0, 24, 16, "#E30A17");
                AddCircle(group, 9.6, 8, 4.1, "#FFFFFF");
                AddCircle(group, 10.9, 8, 3.3, "#E30A17");
                AddStar(group, 15.2, 8, 1.9, "#FFFFFF");
                break;

            case "de": // Germany
                AddStripesH(group, "#111111", "#DD0000", "#FFCE00");
                break;

            case "sv": // Sweden
                AddRect(group, 0, 0, 24, 16, "#006AA7");
                AddRect(group, 7, 0, 3.2, 16, "#FECC02");
                AddRect(group, 0, 6.4, 24, 3.2, "#FECC02");
                break;

            case "ja": // Japan
                AddRect(group, 0, 0, 24, 16, "#FFFFFF");
                AddCircle(group, 12, 8, 4.6, "#BC002D");
                break;

            case "vi": // Vietnam
                AddRect(group, 0, 0, 24, 16, "#DA251D");
                AddStar(group, 12, 8, 4.5, "#FFFF00");
                break;

            case "fr": // France
                AddStripesV(group, "#002395", "#FFFFFF", "#ED2939");
                break;

            case "pt-BR": // Brazil
                AddRect(group, 0, 0, 24, 16, "#009C3B");
                AddPolygon(group, "#FFDF00", new Point(12, 2), new Point(21.5, 8), new Point(12, 14), new Point(2.5, 8));
                AddCircle(group, 12, 8, 3.4, "#002776");
                AddRect(group, 8.7, 7.5, 6.6, 1.0, "#FFFFFF");
                break;

            case "pt-PT": // Portugal
                AddRect(group, 0, 0, 9.6, 16, "#006600");
                AddRect(group, 9.6, 0, 14.4, 16, "#FF0000");
                AddCircle(group, 9.6, 8, 3.4, "#FFCC00");
                AddRect(group, 8.3, 6.4, 2.6, 3.2, "#FFFFFF");
                break;

            case "hu": // Hungary
                AddStripesH(group, "#CE2939", "#FFFFFF", "#477050");
                break;

            case "ru": // Russia
                AddStripesH(group, "#FFFFFF", "#0039A6", "#D52B1E");
                break;

            case "it": // Italy
                AddStripesV(group, "#009246", "#FFFFFF", "#CE2B37");
                break;

            case "pl": // Poland
                AddStripesH(group, "#FFFFFF", "#DC143C");
                break;

            case "zh-CN": // China
                AddRect(group, 0, 0, 24, 16, "#DE2910");
                AddStar(group, 5.2, 4.8, 2.5, "#FFDE00");
                AddCircle(group, 9.5, 2.2, 0.7, "#FFDE00");
                AddCircle(group, 10.8, 4.0, 0.7, "#FFDE00");
                AddCircle(group, 10.6, 6.2, 0.7, "#FFDE00");
                AddCircle(group, 9.1, 7.8, 0.7, "#FFDE00");
                break;

            case "zh-TW": // Taiwan
                AddRect(group, 0, 0, 24, 16, "#FE0000");
                AddRect(group, 0, 0, 12, 8, "#000095");
                AddCircle(group, 6, 4, 2.3, "#FFFFFF");
                AddCircle(group, 6, 4, 1.4, "#000095");
                AddCircle(group, 6, 4, 1.1, "#FFFFFF");
                break;

            case "sl": // Slovenia
                AddStripesH(group, "#FFFFFF", "#005DA4", "#ED1C24");
                AddRect(group, 4.2, 3.4, 3.2, 3.8, "#005DA4");
                AddPolygon(group, "#FFFFFF", new Point(4.6, 6.4), new Point(5.8, 4.3), new Point(7.0, 6.4));
                break;

            case "et": // Estonia
                AddStripesH(group, "#0072CE", "#111111", "#FFFFFF");
                break;

            case "id": // Indonesia
                AddStripesH(group, "#CE1126", "#FFFFFF");
                break;

            case "el": // Greece
                AddStripesH(group, "#0D5EAF", "#FFFFFF", "#0D5EAF", "#FFFFFF", "#0D5EAF", "#FFFFFF", "#0D5EAF", "#FFFFFF", "#0D5EAF");
                AddRect(group, 0, 0, 8.9, 8.9, "#0D5EAF");
                AddRect(group, 3.55, 0, 1.8, 8.9, "#FFFFFF");
                AddRect(group, 0, 3.55, 8.9, 1.8, "#FFFFFF");
                break;

            case "ko": // South Korea
                AddRect(group, 0, 0, 24, 16, "#FFFFFF");
                AddCircle(group, 12, 8, 3.6, "#CD2E3A");
                AddHalfBottomCircle(group, 12, 8, 3.6, "#0047A0");
                AddRect(group, 3.2, 3.2, 3.2, 1.2, "#111111");
                AddRect(group, 17.6, 3.2, 3.2, 1.2, "#111111");
                AddRect(group, 3.2, 11.6, 3.2, 1.2, "#111111");
                AddRect(group, 17.6, 11.6, 3.2, 1.2, "#111111");
                break;

            case "nl": // Netherlands
                AddStripesH(group, "#AE1C28", "#FFFFFF", "#21468B");
                break;

            case "uk": // Ukraine
                AddStripesH(group, "#0057B7", "#FFD700");
                break;

            case "fi": // Finland
                AddRect(group, 0, 0, 24, 16, "#FFFFFF");
                AddRect(group, 6.8, 0, 3.4, 16, "#002F6C");
                AddRect(group, 0, 6.3, 24, 3.4, "#002F6C");
                break;

            case "th": // Thailand
                AddRect(group, 0, 0, 24, 2.7, "#A51931");
                AddRect(group, 0, 2.7, 24, 2.6, "#F4F5F8");
                AddRect(group, 0, 5.3, 24, 5.4, "#2D2A4A");
                AddRect(group, 0, 10.7, 24, 2.6, "#F4F5F8");
                AddRect(group, 0, 13.3, 24, 2.7, "#A51931");
                break;

            case "ar": // Saudi / Pan-Arab clean badge (Saudi green with white emblem)
                AddRect(group, 0, 0, 24, 16, "#006C35");
                AddRect(group, 5.5, 5.5, 13, 1.8, "#FFFFFF");
                AddRect(group, 7.0, 9.6, 10, 1.1, "#FFFFFF");
                break;

            case "bg": // Bulgaria
                AddStripesH(group, "#FFFFFF", "#00966E", "#D62612");
                break;

            case "he": // Israel
                AddRect(group, 0, 0, 24, 16, "#FFFFFF");
                AddRect(group, 0, 2.1, 24, 2.2, "#0038B8");
                AddRect(group, 0, 11.7, 24, 2.2, "#0038B8");
                AddOutlineTriangle(group, "#0038B8", new Point(12, 4.9), new Point(14.7, 9.6), new Point(9.3, 9.6));
                AddOutlineTriangle(group, "#0038B8", new Point(12, 11.1), new Point(14.7, 6.4), new Point(9.3, 6.4));
                break;

            case "az": // Azerbaijan
                AddStripesH(group, "#00B5E2", "#EF3340", "#509E2F");
                AddCircle(group, 11.6, 8, 2.1, "#FFFFFF");
                AddCircle(group, 12.2, 8, 1.7, "#EF3340");
                AddStar(group, 14.3, 8, 1.0, "#FFFFFF");
                break;

            case "ro": // Romania
                AddStripesV(group, "#002B7F", "#FCD116", "#CE1126");
                break;

            case "ca": // Catalonia (Senyera)
                AddStripesH(group, "#FCDD09", "#DA121A", "#FCDD09", "#DA121A", "#FCDD09", "#DA121A", "#FCDD09", "#DA121A", "#FCDD09");
                break;

            case "lt": // Lithuania
                AddStripesH(group, "#FDB913", "#006A44", "#C1272D");
                break;

            default:
                AddRect(group, 0, 0, 24, 16, "#0284C7");
                break;
        }

        // Subtle inner border for visibility on dark/light backgrounds
        var border = new GeometryDrawing(
            null,
            new Pen(new SolidColorBrush(MediaColor.FromArgb(75, 255, 255, 255)), 0.6),
            new RectangleGeometry(new Rect(0.3, 0.3, 23.4, 15.4)));
        group.Children.Add(border);

        var img = new DrawingImage(group);
        img.Freeze();
        return img;
    }

    private static Brush BrushFromHex(string hex)
    {
        var color = (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    private static void AddRect(DrawingGroup g, double x, double y, double w, double h, string hex)
    {
        g.Children.Add(new GeometryDrawing(BrushFromHex(hex), null, new RectangleGeometry(new Rect(x, y, w, h))));
    }

    private static void AddStripesH(DrawingGroup g, params string[] colors)
    {
        double h = 16.0 / colors.Length;
        for (int i = 0; i < colors.Length; i++)
            AddRect(g, 0, i * h, 24, h + 0.15, colors[i]);
    }

    private static void AddStripesV(DrawingGroup g, params string[] colors)
    {
        double w = 24.0 / colors.Length;
        for (int i = 0; i < colors.Length; i++)
            AddRect(g, i * w, 0, w + 0.15, 16, colors[i]);
    }

    private static void AddCircle(DrawingGroup g, double cx, double cy, double r, string hex)
    {
        g.Children.Add(new GeometryDrawing(BrushFromHex(hex), null, new EllipseGeometry(new Point(cx, cy), r, r)));
    }

    private static void AddHalfBottomCircle(DrawingGroup g, double cx, double cy, double r, string hex)
    {
        var fig = new PathFigure { StartPoint = new Point(cx - r, cy), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new ArcSegment(new Point(cx + r, cy), new System.Windows.Size(r, r), 0, false, SweepDirection.Counterclockwise, true));
        var geo = new PathGeometry(new[] { fig });
        g.Children.Add(new GeometryDrawing(BrushFromHex(hex), null, geo));
    }

    private static void AddPolygon(DrawingGroup g, string hex, params Point[] pts)
    {
        if (pts.Length < 3) return;
        var fig = new PathFigure { StartPoint = pts[0], IsClosed = true, IsFilled = true };
        for (int i = 1; i < pts.Length; i++)
            fig.Segments.Add(new LineSegment(pts[i], true));
        g.Children.Add(new GeometryDrawing(BrushFromHex(hex), null, new PathGeometry(new[] { fig })));
    }

    private static void AddOutlineTriangle(DrawingGroup g, string hex, Point p1, Point p2, Point p3)
    {
        var fig = new PathFigure { StartPoint = p1, IsClosed = true, IsFilled = false };
        fig.Segments.Add(new LineSegment(p2, true));
        fig.Segments.Add(new LineSegment(p3, true));
        var pen = new Pen(BrushFromHex(hex), 0.9);
        pen.Freeze();
        g.Children.Add(new GeometryDrawing(null, pen, new PathGeometry(new[] { fig })));
    }

    private static void AddStar(DrawingGroup g, double cx, double cy, double outerR, string hex)
    {
        double innerR = outerR * 0.4;
        var pts = new Point[10];
        for (int i = 0; i < 10; i++)
        {
            double angle = -Math.PI / 2.0 + i * Math.PI / 5.0;
            double r = (i % 2 == 0) ? outerR : innerR;
            pts[i] = new Point(cx + r * Math.Cos(angle), cy + r * Math.Sin(angle));
        }
        AddPolygon(g, hex, pts);
    }
}
