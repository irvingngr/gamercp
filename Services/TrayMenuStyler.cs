using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GamerCP.Services;

public enum TrayIconKind
{
    Telemetry,
    OpenApp,
    QuickJump,
    Monitor,
    Blocker,
    Hosts,
    Startup,
    Firewall,
    Mods,
    Preferences,
    Overlay,
    Layout,
    LayoutH,
    LayoutV,
    LayoutBox,
    LayoutBar,
    Lock,
    Media,
    WindowGlass,
    Taskbar,
    Dock,
    Update,
    Kofi,
    Exit
}

/// <summary>
/// Styles the Windows System Tray ContextMenuStrip with a native Windows 11 dark rounded-corner flyout
/// (DWMWA_WINDOW_CORNER_PREFERENCE + dark renderer, clean checkmarks, accent hover pills, and crisp
/// anti-aliased colored vector icons for every menu &amp; submenu item).
/// </summary>
public static class TrayMenuStyler
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref uint attrValue, int attrSize);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const uint DWMWCP_ROUND = 2;

    private static readonly Dictionary<TrayIconKind, Bitmap> IconCache = new();
    private static readonly DarkTrayMenuRenderer SharedRenderer = new();

    public static void SetAccentColor(System.Windows.Media.Color wpfAccent)
    {
        SharedRenderer.AccentColor = Color.FromArgb(wpfAccent.R, wpfAccent.G, wpfAccent.B);
    }

    public static void ApplyDarkModernStyle(ContextMenuStrip menu)
    {
        StyleDropDown(menu);
        AttachRecursive(menu.Items);
    }

    private static void AttachRecursive(ToolStripItemCollection items)
    {
        foreach (ToolStripItem item in items)
        {
            if (item is ToolStripMenuItem mi)
            {
                mi.ForeColor = mi.Enabled ? Color.FromArgb(241, 245, 249) : Color.FromArgb(148, 163, 184);
                mi.Padding = new Padding(4, 4, 8, 4);
                if (mi.HasDropDownItems)
                {
                    StyleDropDown(mi.DropDown);
                    AttachRecursive(mi.DropDownItems);
                }
            }
        }
    }

    private static void StyleDropDown(ToolStripDropDown dropDown)
    {
        dropDown.Renderer = SharedRenderer;
        dropDown.BackColor = Color.FromArgb(22, 29, 46);
        dropDown.ForeColor = Color.FromArgb(241, 245, 249);
        dropDown.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
        dropDown.Padding = new Padding(4, 5, 4, 5);
        dropDown.DropShadowEnabled = true;

        if (dropDown is ToolStripDropDownMenu ddm)
        {
            ddm.ShowImageMargin = true;
            ddm.ShowCheckMargin = true;
            ddm.ImageScalingSize = new Size(16, 16);
        }

        void ApplyDwm(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                uint dark = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(uint));
                uint round = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(uint));
                // Subtle slate border (BGR: #334155 -> 0x00554133)
                uint borderBgr = 0x00554133;
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderBgr, sizeof(uint));
            }
            catch { }
        }

        dropDown.HandleCreated += (_, _) => ApplyDwm(dropDown.Handle);
        dropDown.Opening += (_, _) =>
        {
            if (dropDown.IsHandleCreated) ApplyDwm(dropDown.Handle);
        };
    }

    public static Image? CreateLogoMenuIcon(Icon? appIcon)
    {
        if (appIcon == null) return null;
        try
        {
            using var raw = appIcon.ToBitmap();
            var bmp = new Bitmap(16, 16);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawImage(raw, 0, 0, 16, 16);
            return bmp;
        }
        catch { return null; }
    }

    public static Bitmap GetIcon(TrayIconKind kind)
    {
        if (IconCache.TryGetValue(kind, out var cached))
            return cached;

        var bmp = new Bitmap(16, 16);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            Color cyan = Color.FromArgb(56, 189, 248);
            Color green = Color.FromArgb(52, 211, 153);
            Color purple = Color.FromArgb(192, 132, 252);
            Color amber = Color.FromArgb(251, 191, 36);
            Color coral = Color.FromArgb(248, 113, 113);
            Color indigo = Color.FromArgb(129, 140, 248);
            Color light = Color.FromArgb(226, 232, 240);

            switch (kind)
            {
                case TrayIconKind.Telemetry:
                case TrayIconKind.Monitor:
                {
                    using var p = new Pen(cyan, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                    g.DrawLines(p, new[] { new PointF(1.5f, 11f), new PointF(5f, 11f), new PointF(7f, 4f), new PointF(9.5f, 12.5f), new PointF(11.5f, 7.5f), new PointF(14.5f, 7.5f) });
                    break;
                }
                case TrayIconKind.OpenApp:
                {
                    using var p = new Pen(cyan, 1.5f);
                    DrawRoundedRect(g, p, new RectangleF(1.8f, 2.5f, 12.4f, 11f), 2.5f);
                    using var b = new SolidBrush(Color.FromArgb(90, cyan));
                    g.FillRectangle(b, 2.5f, 3.2f, 11f, 3f);
                    g.DrawLine(p, 2.2f, 6.2f, 13.8f, 6.2f);
                    break;
                }
                case TrayIconKind.QuickJump:
                {
                    using var p = new Pen(cyan, 1.5f);
                    g.DrawEllipse(p, 2f, 2f, 12f, 12f);
                    using var b = new SolidBrush(cyan);
                    g.FillPolygon(b, new[] { new PointF(10.8f, 5.2f), new PointF(8.6f, 9.2f), new PointF(5.2f, 10.8f), new PointF(7.4f, 6.8f) });
                    break;
                }
                case TrayIconKind.Blocker:
                {
                    using var p = new Pen(green, 1.5f) { LineJoin = LineJoin.Round };
                    using var b = new SolidBrush(Color.FromArgb(45, green));
                    var pts = new[] { new PointF(8f, 1.5f), new PointF(13.5f, 3.8f), new PointF(13f, 9.2f), new PointF(8f, 14.2f), new PointF(3f, 9.2f), new PointF(2.5f, 3.8f) };
                    g.FillPolygon(b, pts);
                    g.DrawPolygon(p, pts);
                    break;
                }
                case TrayIconKind.Hosts:
                {
                    using var p = new Pen(cyan, 1.4f);
                    g.DrawEllipse(p, 2f, 2f, 12f, 12f);
                    g.DrawEllipse(p, 5.2f, 2f, 5.6f, 12f);
                    g.DrawLine(p, 2.2f, 8f, 13.8f, 8f);
                    break;
                }
                case TrayIconKind.Startup:
                {
                    using var p = new Pen(amber, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    using var b = new SolidBrush(amber);
                    g.FillPolygon(b, new[] { new PointF(9.5f, 1.8f), new PointF(4.2f, 9f), new PointF(8f, 9f), new PointF(6.5f, 14.2f), new PointF(11.8f, 7f), new PointF(8f, 7f) });
                    break;
                }
                case TrayIconKind.Firewall:
                {
                    using var p = new Pen(coral, 1.5f) { LineJoin = LineJoin.Round };
                    using var b = new SolidBrush(Color.FromArgb(70, coral));
                    using var path = new GraphicsPath();
                    path.AddBezier(new PointF(8f, 1.5f), new PointF(13f, 6f), new PointF(13.5f, 11.5f), new PointF(8f, 14.2f));
                    path.AddBezier(new PointF(8f, 14.2f), new PointF(2.5f, 11.5f), new PointF(3f, 6f), new PointF(8f, 1.5f));
                    g.FillPath(b, path);
                    g.DrawPath(p, path);
                    break;
                }
                case TrayIconKind.Mods:
                {
                    using var b = new SolidBrush(purple);
                    DrawSparkle(g, b, 7f, 7.5f, 5.2f);
                    using var b2 = new SolidBrush(cyan);
                    DrawSparkle(g, b2, 12.5f, 3.8f, 2.5f);
                    break;
                }
                case TrayIconKind.Preferences:
                {
                    using var p = new Pen(light, 1.6f);
                    g.DrawEllipse(p, 5.2f, 5.2f, 5.6f, 5.6f);
                    for (int i = 0; i < 8; i++)
                    {
                        double rad = i * Math.PI / 4.0;
                        g.DrawLine(p,
                            (float)(8 + Math.Cos(rad) * 3.8),
                            (float)(8 + Math.Sin(rad) * 3.8),
                            (float)(8 + Math.Cos(rad) * 6.3),
                            (float)(8 + Math.Sin(rad) * 6.3));
                    }
                    break;
                }
                case TrayIconKind.Overlay:
                {
                    using var p = new Pen(green, 1.5f);
                    DrawRoundedRect(g, p, new RectangleF(1.5f, 3.5f, 13f, 9f), 2.2f);
                    using var b = new SolidBrush(green);
                    g.FillRectangle(b, 3.5f, 6.2f, 3f, 3.6f);
                    g.FillRectangle(b, 7.5f, 6.2f, 5f, 1.4f);
                    g.FillRectangle(b, 7.5f, 8.6f, 3.5f, 1.2f);
                    break;
                }
                case TrayIconKind.Layout:
                case TrayIconKind.LayoutBox:
                {
                    using var p = new Pen(purple, 1.4f);
                    DrawRoundedRect(g, p, new RectangleF(2f, 2f, 5f, 5f), 1.2f);
                    DrawRoundedRect(g, p, new RectangleF(9f, 2f, 5f, 5f), 1.2f);
                    DrawRoundedRect(g, p, new RectangleF(2f, 9f, 5f, 5f), 1.2f);
                    DrawRoundedRect(g, p, new RectangleF(9f, 9f, 5f, 5f), 1.2f);
                    break;
                }
                case TrayIconKind.LayoutH:
                case TrayIconKind.LayoutBar:
                {
                    using var p = new Pen(cyan, 1.5f);
                    DrawRoundedRect(g, p, new RectangleF(1.5f, 5.2f, 13f, 5.6f), 2.5f);
                    break;
                }
                case TrayIconKind.LayoutV:
                {
                    using var p = new Pen(purple, 1.5f);
                    DrawRoundedRect(g, p, new RectangleF(4.8f, 1.6f, 6.4f, 12.8f), 2.2f);
                    break;
                }
                case TrayIconKind.Lock:
                {
                    using var p = new Pen(amber, 1.5f);
                    using var b = new SolidBrush(Color.FromArgb(45, amber));
                    g.DrawArc(p, 4.8f, 2f, 6.4f, 6.5f, 180, 180);
                    DrawRoundedRect(g, p, new RectangleF(3f, 6.8f, 10f, 7.2f), 2f, b);
                    break;
                }
                case TrayIconKind.Media:
                {
                    using var p = new Pen(cyan, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    using var b = new SolidBrush(cyan);
                    g.DrawLine(p, 6f, 11.5f, 6f, 3.8f);
                    g.DrawLine(p, 12.5f, 10f, 12.5f, 2.5f);
                    g.DrawLine(p, 6f, 3.8f, 12.5f, 2.5f);
                    g.FillEllipse(b, 3.2f, 10f, 3.8f, 3.2f);
                    g.FillEllipse(b, 9.7f, 8.6f, 3.8f, 3.2f);
                    break;
                }
                case TrayIconKind.WindowGlass:
                {
                    using var p = new Pen(cyan, 1.4f);
                    using var b = new SolidBrush(Color.FromArgb(45, purple));
                    DrawRoundedRect(g, p, new RectangleF(2f, 2.5f, 9f, 8.5f), 2f, b);
                    DrawRoundedRect(g, p, new RectangleF(5f, 5.2f, 9f, 8.3f), 2f);
                    break;
                }
                case TrayIconKind.Taskbar:
                {
                    using var p = new Pen(cyan, 1.4f);
                    DrawRoundedRect(g, p, new RectangleF(1.8f, 2.5f, 12.4f, 11f), 2f);
                    using var b = new SolidBrush(cyan);
                    g.FillRectangle(b, 2.5f, 10.2f, 11f, 2.6f);
                    break;
                }
                case TrayIconKind.Dock:
                {
                    using var p = new Pen(purple, 1.4f);
                    DrawRoundedRect(g, p, new RectangleF(1.5f, 8.2f, 13f, 5.2f), 2.5f);
                    using var b = new SolidBrush(cyan);
                    g.FillEllipse(b, 3.4f, 9.6f, 2.4f, 2.4f);
                    g.FillEllipse(b, 6.8f, 9.2f, 2.8f, 2.8f);
                    g.FillEllipse(b, 10.4f, 9.6f, 2.4f, 2.4f);
                    break;
                }
                case TrayIconKind.Update:
                {
                    using var p = new Pen(cyan, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    g.DrawArc(p, 2.4f, 2.4f, 11.2f, 11.2f, -60, 290);
                    g.DrawLines(p, new[] { new PointF(10.8f, 2.2f), new PointF(13.2f, 4.6f), new PointF(9.8f, 5.6f) });
                    break;
                }
                case TrayIconKind.Kofi:
                {
                    using var p = new Pen(indigo, 1.5f);
                    using var b = new SolidBrush(Color.FromArgb(60, indigo));
                    DrawRoundedRect(g, p, new RectangleF(2.2f, 4.5f, 9f, 8.2f), 2.2f, b);
                    g.DrawArc(p, 9.6f, 5.8f, 4.2f, 4.8f, -90, 180);
                    using var heart = new SolidBrush(coral);
                    g.FillEllipse(heart, 5.4f, 7.2f, 2.6f, 2.6f);
                    break;
                }
                case TrayIconKind.Exit:
                {
                    using var p = new Pen(coral, 1.9f) { StartCap = LineCap.Round };
                    g.DrawLine(p, 3.5f, 3.5f, 12.5f, 12.5f);
                    g.DrawLine(p, 12.5f, 3.5f, 3.5f, 12.5f);
                    break;
                }
            }
        }

        IconCache[kind] = bmp;
        return bmp;
    }

    private static void DrawSparkle(Graphics g, Brush brush, float cx, float cy, float r)
    {
        float inner = r * 0.32f;
        var pts = new[]
        {
            new PointF(cx, cy - r),
            new PointF(cx + inner, cy - inner),
            new PointF(cx + r, cy),
            new PointF(cx + inner, cy + inner),
            new PointF(cx, cy + r),
            new PointF(cx - inner, cy + inner),
            new PointF(cx - r, cy),
            new PointF(cx - inner, cy - inner)
        };
        g.FillPolygon(brush, pts);
    }

    private static void DrawRoundedRect(Graphics g, Pen pen, RectangleF rect, float radius, Brush? fill = null)
    {
        using var path = CreateRoundedRectPath(rect, radius);
        if (fill != null) g.FillPath(fill, path);
        g.DrawPath(pen, path);
    }

    internal static GraphicsPath CreateRoundedRectPath(RectangleF r, float radius)
    {
        float d = radius * 2f;
        var path = new GraphicsPath();
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class DarkTrayColorTable : ProfessionalColorTable
    {
        private static readonly Color Bg = Color.FromArgb(22, 29, 46);
        public override Color ToolStripDropDownBackground => Bg;
        public override Color ImageMarginGradientBegin => Bg;
        public override Color ImageMarginGradientMiddle => Bg;
        public override Color ImageMarginGradientEnd => Bg;
        public override Color MenuBorder => Color.FromArgb(51, 65, 85);
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => Color.FromArgb(44, 58, 86);
        public override Color SeparatorDark => Color.FromArgb(46, 58, 82);
        public override Color SeparatorLight => Color.Transparent;
    }

    private sealed class DarkTrayMenuRenderer : ToolStripProfessionalRenderer
    {
        public Color AccentColor { get; set; } = Color.FromArgb(56, 189, 248);

        public DarkTrayMenuRenderer() : base(new DarkTrayColorTable())
        {
            RoundedEdges = true;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var bg = new SolidBrush(Color.FromArgb(22, 29, 46));
            e.Graphics.FillRectangle(bg, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(Color.FromArgb(56, 72, 100), 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled) return;
            if (!e.Item.Selected && !e.Item.Pressed) return;

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(4, 1, e.Item.Width - 8, e.Item.Height - 2);
            bool isDanger = string.Equals(e.Item.Tag as string, "danger", StringComparison.OrdinalIgnoreCase);

            Color fill = isDanger
                ? Color.FromArgb(58, 239, 68, 68)
                : Color.FromArgb(52, AccentColor.R, AccentColor.G, AccentColor.B);
            Color border = isDanger
                ? Color.FromArgb(145, 248, 113, 113)
                : Color.FromArgb(120, AccentColor.R, AccentColor.G, AccentColor.B);

            using var path = CreateRoundedRectPath(rect, 6f);
            using var brush = new SolidBrush(fill);
            using var pen = new Pen(border, 1f);
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var pen = new Pen(Color.FromArgb(46, 58, 82), 1f);
            e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ImageRectangle;
            float cx = r.Left + r.Width / 2f;
            float cy = r.Top + r.Height / 2f;

            // Sleek modern checkmark (no ugly WinXP blue box!)
            using var pen = new Pen(Color.FromArgb(52, 211, 153), 2.1f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            g.DrawLines(pen, new[]
            {
                new PointF(cx - 4.2f, cy + 0.2f),
                new PointF(cx - 1.2f, cy + 3.2f),
                new PointF(cx + 4.5f, cy - 3.0f)
            });
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item?.Selected == true
                ? Color.White
                : Color.FromArgb(148, 163, 184);
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item is ToolStripMenuItem mi)
            {
                if (!mi.Enabled)
                    e.TextColor = Color.FromArgb(148, 163, 184);
                else if (string.Equals(mi.Tag as string, "danger", StringComparison.OrdinalIgnoreCase) && mi.Selected)
                    e.TextColor = Color.FromArgb(254, 202, 202);
                else
                    e.TextColor = Color.FromArgb(241, 245, 249);
            }
            base.OnRenderItemText(e);
        }
    }
}
