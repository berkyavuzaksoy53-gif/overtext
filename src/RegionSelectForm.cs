namespace AnlikAltyazi;

/// <summary>Tüm ekranı karartır; kullanıcı fareyle altyazı alanını çizer.</summary>
public sealed class RegionSelectForm : Form
{
    Point start;
    Rectangle selection;
    bool dragging;

    /// <summary>Seçilen alan (ekran koordinatları).</summary>
    public Rectangle Selected { get; private set; }

    readonly string prompt;

    public RegionSelectForm(string prompt)
    {
        this.prompt = prompt;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = SystemInformation.VirtualScreen;
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = Color.Black;
        Opacity = 0.45;
        Cursor = Cursors.Cross;
        DoubleBuffered = true;
        KeyPreview = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        base.OnKeyDown(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { start = e.Location; dragging = true; selection = Rectangle.Empty; }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging)
        {
            selection = Rectangle.FromLTRB(Math.Min(start.X, e.X), Math.Min(start.Y, e.Y),
                                           Math.Max(start.X, e.X), Math.Max(start.Y, e.Y));
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging && e.Button == MouseButtons.Left)
        {
            dragging = false;
            if (selection.Width >= 10 && selection.Height >= 10)
            {
                var r = selection;
                r.Offset(Bounds.Location);
                Selected = r;
                DialogResult = DialogResult.OK;
                Close();
            }
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var primary = Screen.PrimaryScreen?.Bounds ?? Bounds;
        primary.Offset(-Bounds.X, -Bounds.Y);

        using var font = new Font("Segoe UI", 20, FontStyle.Bold);
        string msg = prompt + "   (Vazgeçmek için Esc)";
        var size = g.MeasureString(msg, font);
        g.DrawString(msg, font, Brushes.White,
            primary.X + (primary.Width - size.Width) / 2, primary.Y + primary.Height * 0.12f);

        if (selection.Width > 0 && selection.Height > 0)
        {
            using var fill = new SolidBrush(Color.FromArgb(90, 90, 90));
            g.FillRectangle(fill, selection);
            using var pen = new Pen(Color.Gold, 3);
            g.DrawRectangle(pen, selection);
        }
    }
}
