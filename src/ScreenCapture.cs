using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace AnlikAltyazi;

static class ScreenCapture
{
    public static Bitmap Capture(Rectangle r)
    {
        var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(r.Location, Point.Empty, r.Size);
        return bmp;
    }

    /// <summary>Görüntü değişmediyse tekrar okumamak için hızlı özet.</summary>
    public static ulong Hash(Bitmap bmp)
    {
        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < bytes.Length; i += 8)
            {
                h ^= bytes[i];
                h *= 1099511628211UL;
            }
            return h;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }
}
