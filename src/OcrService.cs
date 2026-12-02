using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace AnlikAltyazi;

public sealed record OcrLine(string Text, RectangleF Bounds);

/// <summary>Windows'un yerleşik metin tanıma motoru (ücretsiz, internetsiz).</summary>
public sealed class OcrService
{
    readonly OcrEngine engine;
    readonly SemaphoreSlim gate = new(1, 1);
    public string LanguageName { get; }
    public bool IsEnglish { get; }

    OcrService(OcrEngine engine)
    {
        this.engine = engine;
        LanguageName = engine.RecognizerLanguage.DisplayName;
        IsEnglish = engine.RecognizerLanguage.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase);
    }

    public static OcrService? TryCreate()
    {
        try
        {
            OcrEngine? e = null;
            foreach (var lang in OcrEngine.AvailableRecognizerLanguages)
            {
                if (lang.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                {
                    e = OcrEngine.TryCreateFromLanguage(lang);
                    if (e != null) break;
                }
            }
            e ??= OcrEngine.TryCreateFromUserProfileLanguages();
            return e == null ? null : new OcrService(e);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Görüntüdeki satırları ve konumlarını (kaynak görüntü koordinatlarında) döner.</summary>
    public async Task<List<OcrLine>> RecognizeLinesAsync(Bitmap source, bool enhance)
    {
        await gate.WaitAsync();
        try
        {
            var (prepared, scale) = Prepare(source, enhance);
            using (prepared)
            {
                using var ms = new MemoryStream();
                prepared.Save(ms, ImageFormat.Bmp);
                var bytes = ms.ToArray();

                using var ras = new InMemoryRandomAccessStream();
                using (var writer = new DataWriter(ras))
                {
                    writer.WriteBytes(bytes);
                    await writer.StoreAsync();
                    await writer.FlushAsync();
                    writer.DetachStream();
                }
                ras.Seek(0);

                var decoder = await BitmapDecoder.CreateAsync(ras);
                using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
                var result = await engine.RecognizeAsync(softwareBitmap);

                var lines = new List<OcrLine>();
                foreach (var line in result.Lines)
                {
                    if (line.Words.Count == 0) continue;
                    double l = double.MaxValue, t = double.MaxValue, r = 0, b = 0;
                    foreach (var w in line.Words)
                    {
                        var br = w.BoundingRect;
                        l = Math.Min(l, br.X); t = Math.Min(t, br.Y);
                        r = Math.Max(r, br.X + br.Width); b = Math.Max(b, br.Y + br.Height);
                    }
                    var rect = new RectangleF((float)(l / scale), (float)(t / scale), (float)((r - l) / scale), (float)((b - t) / scale));
                    lines.Add(new OcrLine(line.Text, rect));
                }
                return lines;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Küçük yazılar daha iyi okunsun diye büyütür; istenirse gri ton + kontrast uygular.</summary>
    static (Bitmap, double) Prepare(Bitmap src, bool enhance)
    {
        double scale = src.Height < 100 ? 3.0 : src.Height < 250 ? 2.0 : 1.0;
        int max = (int)OcrEngine.MaxImageDimension;
        scale = Math.Min(scale, (double)max / Math.Max(src.Width, src.Height));
        int w = Math.Max(1, (int)(src.Width * scale));
        int h = Math.Max(1, (int)(src.Height * scale));
        var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(dst);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (enhance)
        {
            const float c = 1.6f;
            float t = 0.5f * (1 - c);
            var cm = new ColorMatrix(new[]
            {
                new[] { .299f * c, .299f * c, .299f * c, 0, 0 },
                new[] { .587f * c, .587f * c, .587f * c, 0, 0 },
                new[] { .114f * c, .114f * c, .114f * c, 0, 0 },
                new[] { 0f, 0, 0, 1, 0 },
                new[] { t, t, t, 0, 1 },
            });
            using var ia = new ImageAttributes();
            ia.SetColorMatrix(cm);
            g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
        }
        else
        {
            g.DrawImage(src, 0, 0, w, h);
        }
        return (dst, (double)w / src.Width);
    }
}
