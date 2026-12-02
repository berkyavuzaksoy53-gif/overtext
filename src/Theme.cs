using System.Drawing.Drawing2D;

namespace AnlikAltyazi;

public sealed record Palette(Color Bg, Color Nav, Color Surface, Color Text, Color Muted, Color Accent,
    Color Border, Color Input, Color Danger, Color Success);

public static class Theme
{
    public static readonly Palette Dark = new(
        Bg: Color.FromArgb(24, 24, 27), Nav: Color.FromArgb(18, 18, 20), Surface: Color.FromArgb(36, 36, 41),
        Text: Color.FromArgb(240, 240, 245), Muted: Color.FromArgb(161, 161, 170), Accent: Color.FromArgb(59, 130, 246),
        Border: Color.FromArgb(63, 63, 70), Input: Color.FromArgb(48, 48, 54), Danger: Color.FromArgb(239, 68, 68),
        Success: Color.FromArgb(34, 197, 94));

    public static readonly Palette Light = new(
        Bg: Color.FromArgb(246, 246, 248), Nav: Color.FromArgb(235, 235, 240), Surface: Color.White,
        Text: Color.FromArgb(17, 17, 20), Muted: Color.FromArgb(100, 100, 112), Accent: Color.FromArgb(37, 99, 235),
        Border: Color.FromArgb(214, 214, 222), Input: Color.White, Danger: Color.FromArgb(220, 38, 38),
        Success: Color.FromArgb(22, 163, 74));

    static readonly Dictionary<string, FontFamily> Families = new(StringComparer.OrdinalIgnoreCase);

    public static FontFamily SafeFamily(string name)
    {
        if (Families.TryGetValue(name, out var f)) return f;
        try { f = new FontFamily(name); }
        catch
        {
            try { f = new FontFamily("Segoe UI"); } catch { f = FontFamily.GenericSansSerif; }
        }
        Families[name] = f;
        return f;
    }

    public static FontStyle StyleFor(FontFamily fam, bool bold)
    {
        if (bold && fam.IsStyleAvailable(FontStyle.Bold)) return FontStyle.Bold;
        if (fam.IsStyleAvailable(FontStyle.Regular)) return FontStyle.Regular;
        return bold ? FontStyle.Bold : FontStyle.Regular;
    }

    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 1) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
