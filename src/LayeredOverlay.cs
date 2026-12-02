using System.Drawing.Imaging;

namespace AnlikAltyazi;

/// <summary>
/// Saydam (piksel bazında alfa), her zaman üstte, tıklamaları geçiren pencere.
/// Ekran görüntüsünden hariç tutulur; böylece kendi çevirimizi tekrar okumayız.
/// </summary>
public class LayeredOverlay : Form
{
    bool interactive;

    public bool CaptureExcluded { get; }
    public bool Interactive => interactive;

    public LayeredOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        CreateHandle();
        try { CaptureExcluded = Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE); } catch { }
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            if (!interactive) cp.ExStyle |= Native.WS_EX_TRANSPARENT;
            return cp;
        }
    }

    /// <summary>true: fareyle sürüklenebilir. false: tıklamalar arkadaki oyuna geçer.</summary>
    public void SetInteractive(bool on)
    {
        interactive = on;
        long ex = Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE).ToInt64();
        ex = on ? ex & ~(long)Native.WS_EX_TRANSPARENT : ex | Native.WS_EX_TRANSPARENT;
        Native.SetWindowLongPtr(Handle, Native.GWL_EXSTYLE, new IntPtr(ex));
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        const int WM_NCHITTEST = 0x84, HTCAPTION = 2;
        if (interactive && m.Msg == WM_NCHITTEST) m.Result = new IntPtr(HTCAPTION);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        e.Cancel = true; // Boyutu kendimiz çiziyoruz
        base.OnDpiChanged(e);
    }

    protected void Present(Bitmap bmp, Point pos)
    {
        if (!Visible) Show();
        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        IntPtr memDc = Native.CreateCompatibleDC(screenDc);
        IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hBmp = bmp.GetHbitmap(Color.FromArgb(0));
            old = Native.SelectObject(memDc, hBmp);
            var size = new Native.SIZE { CX = bmp.Width, CY = bmp.Height };
            var src = new Native.POINT();
            var dst = new Native.POINT { X = pos.X, Y = pos.Y };
            var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
        }
        finally
        {
            if (old != IntPtr.Zero) Native.SelectObject(memDc, old);
            if (hBmp != IntPtr.Zero) Native.DeleteObject(hBmp);
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }
        // Oyun pencereleri öne geçebildiği için her seferinde en üste al
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }

    public virtual void HideOverlay()
    {
        if (Visible) Hide();
    }

    protected static Bitmap NewCanvas(int w, int h) => new(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppArgb);
}
