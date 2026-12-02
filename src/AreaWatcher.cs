namespace AnlikAltyazi;

/// <summary>
/// "Otomatik" işaretli ek alanları sürekli izler: yazı çıkınca çevirir, değişince günceller, kaybolunca gizler.
/// </summary>
public sealed class AreaWatcher
{
    sealed class State
    {
        public ulong Hash;
        public List<OcrLine> Lines = new();
        public string CandNorm = "";
        public int Stable;
        public string ShownNorm = "";
        public int EmptyMs;
        public bool Paused;
        public bool ErrorShown;
    }

    readonly Settings settings;
    readonly OcrService ocr;
    readonly TranslationService translator;
    readonly Glossary glossary;
    readonly Func<int, AreaOverlay> overlayFor;   // slot (1..3) → pencere
    readonly State[] states = { new(), new(), new() };
    CancellationTokenSource? cts;

    public event Action<string, string>? Translated;
    public event Action<string, bool>? StatusChanged;

    public bool Running => cts != null;

    public AreaWatcher(Settings settings, OcrService ocr, TranslationService translator, Glossary glossary, Func<int, AreaOverlay> overlayFor)
    {
        this.settings = settings;
        this.ocr = ocr;
        this.translator = translator;
        this.glossary = glossary;
        this.overlayFor = overlayFor;
    }

    public static bool AnyAuto(Settings s) => s.ExtraAreas.Any(a => a.IsSet && a.Auto);

    public bool IsWatching(int idx) => Running && settings.ExtraAreas[idx].IsSet && settings.ExtraAreas[idx].Auto;

    public bool IsPaused(int idx) => states[idx].Paused;

    public void Start()
    {
        if (cts != null) return;
        for (int i = 0; i < states.Length; i++) states[i] = new State();
        cts = new CancellationTokenSource();
        _ = RunAsync(cts.Token);
    }

    public void Stop()
    {
        if (cts == null) return;
        cts.Cancel();
        cts = null;
        for (int i = 0; i < states.Length; i++) overlayFor(i + 1).HideOverlay();
    }

    /// <summary>Kısayolla: o alanın çevirisini gizle / tekrar göster.</summary>
    public bool TogglePause(int idx)
    {
        var st = states[idx];
        st.Paused = !st.Paused;
        if (st.Paused) overlayFor(idx + 1).HideOverlay();
        ResetArea(idx);
        return st.Paused;
    }

    /// <summary>Alan değişti ya da sözlük değişti: baştan oku ve çevir.</summary>
    public void ResetArea(int idx)
    {
        var st = states[idx];
        st.Hash = 0;
        st.ShownNorm = "";
        st.CandNorm = "";
        st.Stable = 0;
    }

    public void ResetAll()
    {
        for (int i = 0; i < states.Length; i++) ResetArea(i);
    }

    async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int interval = Math.Max(settings.IntervalMs, 500);

            for (int i = 0; i < states.Length && !ct.IsCancellationRequested; i++)
            {
                var area = settings.ExtraAreas[i];
                var st = states[i];
                if (!area.IsSet || !area.Auto || st.Paused)
                {
                    if (st.ShownNorm.Length > 0) { overlayFor(i + 1).HideOverlay(); st.ShownNorm = ""; }
                    continue;
                }
                try
                {
                    await ProcessAsync(i, area.Rect, st, interval, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch (Exception ex)
                {
                    if (!st.ErrorShown) StatusChanged?.Invoke($"Ek alan {i + 1}: {ex.Message}", true);
                    st.ErrorShown = true;
                }
            }

            int wait = Math.Max(50, interval - (int)sw.ElapsedMilliseconds);
            try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { return; }
        }
    }

    async Task ProcessAsync(int idx, Rectangle rect, State st, int interval, CancellationToken ct)
    {
        List<OcrLine> lines;
        using (var bmp = ScreenCapture.Capture(rect))
        {
            ulong hash = ScreenCapture.Hash(bmp);
            if (hash == st.Hash)
            {
                lines = st.Lines;
            }
            else
            {
                lines = (await ocr.RecognizeLinesAsync(bmp, settings.Enhance))
                    .Select(l => l with { Text = TextUtil.CleanLine(l.Text) })
                    .Where(l => TextUtil.IsMeaningful(l.Text))
                    .ToList();
                st.Hash = hash;
                st.Lines = lines;
            }
        }
        if (ct.IsCancellationRequested || st.Paused) return;

        if (lines.Count == 0)
        {
            st.CandNorm = "";
            st.Stable = 0;
            st.EmptyMs += interval;
            if (st.EmptyMs >= 1200 && st.ShownNorm.Length > 0)
            {
                overlayFor(idx + 1).HideOverlay();
                st.ShownNorm = "";
            }
            return;
        }

        st.EmptyMs = 0;
        var norm = TextUtil.Normalize(string.Join(" ", lines.Select(l => l.Text)));
        if (TextUtil.Similarity(norm, st.ShownNorm) >= 0.95) return;   // zaten gösteriliyor

        st.Stable = TextUtil.Similarity(norm, st.CandNorm) >= 0.95 ? st.Stable + 1 : 1;
        st.CandNorm = norm;
        if (st.Stable < 2) return;   // yazı yerine oturana kadar bekle

        var sources = lines.Select(l => settings.UseGlossary ? glossary.Apply(l.Text) : l.Text).ToList();
        List<string> translated;
        try
        {
            translated = await translator.TranslateLinesAsync(sources, settings.TargetLang, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch
        {
            if (!st.ErrorShown) StatusChanged?.Invoke("Çeviri yapılamadı. İnternet bağlantınızı kontrol edin; tekrar deneniyor…", true);
            st.ErrorShown = true;
            return;
        }
        if (ct.IsCancellationRequested || st.Paused) return;

        st.ErrorShown = false;
        overlayFor(idx + 1).ShowLines(idx + 1, rect, lines.Select(l => l.Bounds).ToList(), translated, settings);
        st.ShownNorm = norm;
        Translated?.Invoke(string.Join(" / ", lines.Select(l => l.Text)), string.Join(" / ", translated));
    }
}
