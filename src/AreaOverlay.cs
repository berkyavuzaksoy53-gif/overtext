using System.Drawing.Drawing2D;

namespace AnlikAltyazi;

/// <summary>Ek alan çevirisi: her satırın çevirisini İngilizce satırın tam üstüne yazar.</summary>
public sealed class AreaOverlay : LayeredOverlay
{
    public int Slot { get; private set; } = -1;

    public void ShowLines(int slot, Rectangle area, IReadOnlyList<RectangleF> bounds, IReadOnlyList<string> texts, Settings s)
    {
        Slot = slot;
        var fam = Theme.SafeFamily(s.FontFamily);
        var style = Theme.StyleFor(fam, s.FontBold);

        using var bmp = NewCanvas(area.Width, area.Height);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bg = new SolidBrush(Color.FromArgb(235, Color.FromArgb(s.BgColor)));
            using var fg = new SolidBrush(Color.FromArgb(s.TextColor));

            for (int i = 0; i < Math.Min(bounds.Count, texts.Count); i++)
            {
                var b = bounds[i];
                var text = texts[i];
                if (string.IsNullOrWhiteSpace(text) || b.Height <= 0) continue;

                float allowed = Math.Min(area.Width - 10, Math.Max(b.Width * 1.3f, 80));
                float em = Math.Clamp(b.Height * 0.9f, 11f, 64f);
                var path = BuildPath(text, fam, style, em, null);
                while (path.GetBounds().Width > allowed && em > 11f)
                {
                    em = Math.Max(11f, em * 0.9f);
                    path.Dispose();
                    path = BuildPath(text, fam, style, em, null);
                }
                if (path.GetBounds().Width > allowed)
                {
                    path.Dispose();
                    path = BuildPath(text, fam, style, em, allowed);
                }

                using (path)
                {
                    var pb = path.GetBounds();
                    float boxW = Math.Max(pb.Width, b.Width) + 10;
                    float boxH = Math.Max(pb.Height, b.Height) + 6;
                    float x = Math.Clamp(b.X - 5, 0, Math.Max(0, area.Width - boxW));
                    float y = Math.Clamp(b.Y + b.Height / 2 - boxH / 2, 0, Math.Max(0, area.Height - boxH));
                    using (var rr = Theme.RoundedRect(new RectangleF(x, y, boxW, boxH), 5))
                        g.FillPath(bg, rr);
                    using var m = new Matrix();
                    m.Translate(x + 5 - pb.X, y + (boxH - pb.Height) / 2 - pb.Y);
                    path.Transform(m);
                    g.FillPath(fg, path);
                }
            }
        }
        Present(bmp, area.Location);
    }

    public void ShowMessage(int slot, Rectangle area, string message, Settings s)
    {
        Slot = slot;
        var fam = Theme.SafeFamily("Segoe UI");
        float em = 18f * DeviceDpi / 96f;
        using var path = BuildPath(message, fam, FontStyle.Bold, em, Math.Max(100, area.Width - 30));
        var pb = path.GetBounds();
        int w = (int)pb.Width + 24, h = (int)pb.Height + 16;
        using var bmp = NewCanvas(w, h);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using (var rr = Theme.RoundedRect(new RectangleF(0, 0, w - 1, h - 1), 8))
            using (var bg = new SolidBrush(Color.FromArgb(235, 30, 30, 34)))
                g.FillPath(bg, rr);
            using var m = new Matrix();
            m.Translate(12 - pb.X, 8 - pb.Y);
            path.Transform(m);
            g.FillPath(Brushes.White, path);
        }
        Present(bmp, new Point(area.X + area.Width / 2 - w / 2, area.Y + area.Height / 2 - h / 2));
    }

    public override void HideOverlay()
    {
        Slot = -1;
        base.HideOverlay();
    }

    static GraphicsPath BuildPath(string text, FontFamily fam, FontStyle style, float em, float? wrapWidth)
    {
        var p = new GraphicsPath();
        if (wrapWidth.HasValue)
            p.AddString(text, fam, (int)style, em, new RectangleF(0, 0, wrapWidth.Value, 100000), StringFormat.GenericDefault);
        else
            p.AddString(text, fam, (int)style, em, new PointF(0, 0), StringFormat.GenericDefault);
        return p;
    }
}
