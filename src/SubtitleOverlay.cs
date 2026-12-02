using System.Drawing.Drawing2D;

namespace AnlikAltyazi;

/// <summary>Sürekli altyazı penceresi.</summary>
public sealed class SubtitleOverlay : LayeredOverlay
{
    IReadOnlyList<string>? lastLines;
    Rectangle lastRegion;

    public void ShowLines(IReadOnlyList<string> lines, Rectangle region, Settings s)
    {
        lastLines = lines;
        lastRegion = region;
        Render(s);
    }

    /// <summary>Ayar değişince ekrandaki altyazıyı yeniden çizer.</summary>
    public void Rerender(Settings s)
    {
        if (Visible && lastLines != null) Render(s);
    }

    void Render(Settings s)
    {
        if (lastLines == null) return;
        var text = string.Join("\n", lastLines.Where(l => !string.IsNullOrWhiteSpace(l)));
        if (text.Length == 0) { HideOverlay(); return; }

        var region = lastRegion;
        var screen = s.PositionMode == "custom" && s.CustomY > 0
            ? Screen.FromPoint(new Point(s.CustomX, s.CustomY)).WorkingArea
            : Screen.FromRectangle(region).WorkingArea;

        float px = s.FontSize * DeviceDpi / 72f;
        int pad = (int)(px * 0.45f) + 4;
        float outline = s.OutlineWidth;
        float maxW = Math.Max(200, screen.Width * s.MaxWidthPercent / 100f - 2 * pad);

        var fam = Theme.SafeFamily(s.FontFamily);
        var style = Theme.StyleFor(fam, s.FontBold);

        using var path = new GraphicsPath();
        using (var sf = new StringFormat { Alignment = StringAlignment.Center })
            path.AddString(text, fam, (int)style, px, new RectangleF(0, 0, maxW, 100000), sf);
        var b = path.GetBounds();
        if (b.Width <= 0 || b.Height <= 0) { HideOverlay(); return; }

        int w = (int)Math.Ceiling(b.Width + 2 * pad + 2 * outline);
        int h = (int)Math.Ceiling(b.Height + 2 * pad + 2 * outline);
        using (var m = new Matrix())
        {
            m.Translate(-b.X + pad + outline, -b.Y + pad + outline);
            path.Transform(m);
        }

        using var bmp = NewCanvas(w, h);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            if (s.BgOpacity > 0)
            {
                using var rr = Theme.RoundedRect(new RectangleF(0, 0, w - 1, h - 1), Math.Min(h / 2f, px * 0.4f));
                using var bg = new SolidBrush(Color.FromArgb(s.BgOpacity * 255 / 100, Color.FromArgb(s.BgColor)));
                g.FillPath(bg, rr);
            }
            if (Interactive)
            {
                using var rr = Theme.RoundedRect(new RectangleF(1, 1, w - 3, h - 3), Math.Min(h / 2f, px * 0.4f));
                using var dash = new Pen(Color.Gold, 2) { DashStyle = DashStyle.Dash };
                g.DrawPath(dash, rr);
            }
            if (outline > 0)
            {
                using var pen = new Pen(Color.FromArgb(235, 0, 0, 0), outline * 2) { LineJoin = LineJoin.Round };
                g.DrawPath(pen, path);
            }
            using var fg = new SolidBrush(Color.FromArgb(s.TextColor));
            g.FillPath(fg, path);
        }

        int x, y;
        if (Interactive && Visible)
        {
            x = Left + Width / 2 - w / 2;     // Sürüklenirken yerinde kalsın
            y = Bottom - h;
        }
        else if (s.PositionMode == "custom" && s.CustomY > 0)
        {
            x = s.CustomX - w / 2;
            y = s.CustomY - h;
        }
        else if (s.PositionMode == "cover" && CaptureExcluded)
        {
            x = region.X + region.Width / 2 - w / 2;
            y = region.Y + region.Height / 2 - h / 2;
        }
        else
        {
            x = region.X + region.Width / 2 - w / 2;
            y = region.Y - h - 8;
            if (y < screen.Top) y = region.Bottom + 8;
        }
        x = Math.Clamp(x, screen.Left, Math.Max(screen.Left, screen.Right - w));
        y = Math.Clamp(y, screen.Top, Math.Max(screen.Top, screen.Bottom - h));

        Present(bmp, new Point(x, y));
    }
}
