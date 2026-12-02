namespace AnlikAltyazi;

/// <summary>Ana döngü: yakala → oku → (yazı bitince) çevir → göster.</summary>
public sealed class SubtitleEngine
{
    readonly Settings settings;
    readonly OcrService ocr;
    readonly TranslationService translator;
    readonly Glossary glossary;
    readonly SubtitleOverlay overlay;
    CancellationTokenSource? cts;
    string shownNorm = "";
    readonly List<string> recent = new();   // bağlam için son altyazılar
    bool prefetching;

    public event Action<string, bool>? StatusChanged;
    public event Action<string, string>? Translated;
    public event Action? RunningChanged;

    public bool Running => cts != null;

    public SubtitleEngine(Settings settings, OcrService ocr, TranslationService translator, Glossary glossary, SubtitleOverlay overlay)
    {
        this.settings = settings;
        this.ocr = ocr;
        this.translator = translator;
        this.glossary = glossary;
        this.overlay = overlay;
    }

    public void Start()
    {
        if (cts != null) return;
        cts = new CancellationTokenSource();
        shownNorm = "";
        _ = RunAsync(cts.Token);
        StatusChanged?.Invoke("Çalışıyor… Altyazı bekleniyor.", false);
        RunningChanged?.Invoke();
    }

    public void Stop()
    {
        if (cts == null) return;
        cts.Cancel();
        cts = null;
        overlay.HideOverlay();
        StatusChanged?.Invoke("Durduruldu.", false);
        RunningChanged?.Invoke();
    }

    /// <summary>Sözlük değişince aynı altyazının yeniden çevrilmesi için.</summary>
    public void ResetShown() => shownNorm = "";

    async Task RunAsync(CancellationToken ct)
    {
        string candNorm = "";
        int stable = 0;
        int emptyMs = 0;
        ulong lastHash = 0;
        var lastLines = new List<string>();

        while (!ct.IsCancellationRequested)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int interval = settings.IntervalMs;
            int extraDelay = 0;
            try
            {
                List<string> lines;
                using (var bmp = ScreenCapture.Capture(settings.Region))
                {
                    ulong hash = ScreenCapture.Hash(bmp);
                    if (hash == lastHash)
                    {
                        lines = lastLines;
                    }
                    else
                    {
                        var result = await ocr.RecognizeLinesAsync(bmp, settings.Enhance);
                        lines = ReadingOrder(result).Select(l => TextUtil.CleanLine(l.Text)).Where(TextUtil.IsMeaningful).ToList();
                        lastHash = hash;
                        lastLines = lines;
                    }
                }
                if (ct.IsCancellationRequested) break;

                if (lines.Count == 0)
                {
                    candNorm = "";
                    stable = 0;
                    emptyMs += interval;
                    if (emptyMs >= 1200 && shownNorm.Length > 0 && !overlay.Interactive)
                    {
                        overlay.HideOverlay();
                        shownNorm = "";
                        StatusChanged?.Invoke("Çalışıyor… Altyazı bekleniyor.", false);
                    }
                }
                else
                {
                    emptyMs = 0;
                    var norm = TextUtil.Normalize(string.Join(" ", lines));
                    if (TextUtil.Similarity(norm, shownNorm) < 0.95)
                    {
                        stable = TextUtil.Similarity(norm, candNorm) >= 0.95 ? stable + 1 : 1;
                        candNorm = norm;

                        // Cümle bitmişse (. ! ? ile bitiyorsa) hemen, değilse iki okumada aynı kalınca çevir
                        bool complete = TextUtil.LooksComplete(lines[^1]);
                        if (stable == 1 && !complete && !prefetching && !translator.UsesGemini)
                            _ = PrefetchAsync(lines, ct);   // beklerken çeviriyi önceden hazırla
                        if (stable >= 2 || complete)
                        {
                            try
                            {
                                var shown = await TranslateSubtitleAsync(lines, ct);
                                if (ct.IsCancellationRequested) break;
                                overlay.ShowLines(shown, settings.Region, settings);
                                shownNorm = norm;
                                recent.Add(string.Join(" ", lines));
                                if (recent.Count > 3) recent.RemoveAt(0);
                                StatusChanged?.Invoke("Çalışıyor… Çeviri gösteriliyor.", false);
                                Translated?.Invoke(string.Join(" ", lines), string.Join("  ", shown));
                            }
                            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                            catch
                            {
                                StatusChanged?.Invoke("Çeviri yapılamadı. İnternet bağlantınızı kontrol edin; tekrar deneniyor…", true);
                                extraDelay = 2000;
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                StatusChanged?.Invoke("Hata: " + ex.Message, true);
                extraDelay = 1000;
            }

            int wait = Math.Max(50, interval - (int)sw.ElapsedMilliseconds) + extraDelay;
            try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Satırları ekrandaki yerlerine göre sıralar: yukarıdan aşağıya, aynı hizadakiler soldan sağa.</summary>
    static List<OcrLine> ReadingOrder(List<OcrLine> lines)
    {
        var sorted = lines.OrderBy(l => l.Bounds.Y + l.Bounds.Height / 2).ToList();
        var rows = new List<List<OcrLine>>();
        foreach (var l in sorted)
        {
            var row = rows.LastOrDefault();
            if (row != null)
            {
                var r = row[0].Bounds;
                float dy = Math.Abs((l.Bounds.Y + l.Bounds.Height / 2) - (r.Y + r.Height / 2));
                if (dy < Math.Min(l.Bounds.Height, r.Height) * 0.5f) { row.Add(l); continue; }
            }
            rows.Add(new List<OcrLine> { l });
        }
        return rows.SelectMany(r => r.OrderBy(l => l.Bounds.X)).ToList();
    }

    async Task PrefetchAsync(List<string> lines, CancellationToken ct)
    {
        prefetching = true;
        try { await TranslateSubtitleAsync(lines, ct); }
        catch { }
        finally { prefetching = false; }
    }

    /// <summary>Konuşmacı adını ayara göre çevirir, olduğu gibi bırakır ya da gizler.</summary>
    async Task<string?> SpeakerAsync(string? speaker, CancellationToken ct)
    {
        if (speaker == null || settings.SpeakerMode == "hide") return null;
        if (settings.UseGlossary && glossary.TryMapName(speaker, out var mapped)) return mapped;
        if (settings.SpeakerMode == "keep") return speaker;

        bool allCaps = speaker.Any(char.IsLetter) && !speaker.Any(char.IsLower);
        // "STRANGER" → "Stranger" diye gönder; Google büyük harfli kelimeleri bazen kısaltma sanıyor
        var query = allCaps ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(speaker.ToLowerInvariant()) : speaker;
        try
        {
            var tr = (await translator.TranslateAsync(query, settings.TargetLang, ct)).Trim().TrimEnd('.', ':', ';');
            if (tr.Length == 0) return speaker;
            return allCaps ? tr.ToUpper(new System.Globalization.CultureInfo(settings.TargetLang == "tr" ? "tr-TR" : "en-US")) : tr;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return speaker; }
    }

    async Task<List<string>> TranslateSubtitleAsync(List<string> lines, CancellationToken ct)
    {
        var blocks = TextUtil.SplitSpeakers(lines, settings.SeparateSpeakers, settings.DetectNameLines);
        var context = recent.ToList();
        var tasks = blocks.Select(async b =>
        {
            var src = settings.UseGlossary ? glossary.Apply(b.Text) : b.Text;
            var textTask = translator.TranslateAsync(src, settings.TargetLang, ct, context, false);
            var nameTask = SpeakerAsync(b.Speaker, ct);
            var tr = await textTask;
            var name = await nameTask;
            if (name != null) return name + ": " + tr;
            return b.Dash ? "- " + tr : tr;
        });
        return (await Task.WhenAll(tasks)).ToList();
    }
}
