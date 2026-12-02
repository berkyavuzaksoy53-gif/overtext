using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace AnlikAltyazi;

/// <summary>
/// Çeviri: seçime göre Gemini (yapay zekâ) ya da Google Translate. Gemini çalışmazsa kendiliğinden
/// Google'a, Google çalışmazsa MyMemory'ye geçer. Çeviriler diske kaydedilir; tekrar eden cümleler anında gelir.
/// </summary>
public sealed class TranslationService
{
    static readonly HttpClient Http = CreateClient();
    readonly ConcurrentDictionary<string, string> cache = new();
    readonly Settings settings;
    public GeminiClient Gemini { get; } = new();
    DateTime geminiPausedUntil = DateTime.MinValue;
    bool cacheDirty;

    /// <summary>Kullanıcıya gösterilecek bilgi (ör. Gemini sınırı doldu).</summary>
    public event Action<string, bool>? Notice;

    public TranslationService(Settings settings)
    {
        this.settings = settings;
        ApplySettings();
        LoadCache();
    }

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        return c;
    }

    public void ApplySettings()
    {
        Gemini.Configure(settings.GeminiKey, settings.GeminiModel, settings.GeminiTier);
        Gemini.GameName = settings.GameName;
        geminiPausedUntil = DateTime.MinValue;
    }

    /// <summary>Şu an Gemini mi kullanılıyor?</summary>
    /// <summary>Son çeviriyi yapan motor ("Gemini" / "Google").</summary>
    public string LastEngine { get; private set; } = "";

    /// <summary>Gemini seçili ama kullanılamıyorsa nedeni; kullanılıyorsa boş.</summary>
    public string GeminiProblem =>
        settings.Engine != "gemini" ? "" :
        !Gemini.HasKey ? "Gemini anahtarı kayıtlı değil." :
        DateTime.UtcNow < geminiPausedUntil ? $"Gemini {(int)(geminiPausedUntil - DateTime.UtcNow).TotalSeconds + 1} sn sonra tekrar denenecek." : "";

    public bool UsesGemini => settings.Engine == "gemini" && Gemini.HasKey && DateTime.UtcNow >= geminiPausedUntil;

    public void ClearCache()
    {
        cache.Clear();
        cacheDirty = true;
    }

    public Task<string> TranslateAsync(string text, string target, CancellationToken ct) =>
        TranslateAsync(text, target, ct, null, false);

    public async Task<string> TranslateAsync(string text, string target, CancellationToken ct, IReadOnlyList<string>? context, bool keepLines)
    {
        text = text.Trim();
        if (text.Length == 0) return "";

        bool gemini = UsesGemini;
        string gKey = "gm|" + settings.GeminiTier + "|" + settings.GameName.Trim() + "|" + target + "|" + text;
        string tKey = "gt|" + target + "|" + text;
        if (gemini && cache.TryGetValue(gKey, out var hitG)) { LastEngine = "Gemini"; return hitG; }
        if (!gemini && cache.TryGetValue(tKey, out var hitT)) { LastEngine = "Google"; return hitT; }

        if (gemini)
        {
            try
            {
                var r = await Gemini.TranslateAsync(text, target, settings.UseContext ? context : null, keepLines, ct);
                if (Gemini.Model != settings.GeminiModel) { settings.GeminiModel = Gemini.Model; settings.Save(); }
                Put(gKey, r);
                LastEngine = "Gemini";
                return r;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (GeminiException ex)
            {
                geminiPausedUntil = DateTime.UtcNow.AddSeconds(ex.RateLimited ? 60 : ex.BadKey ? 600 : 15);
                Notice?.Invoke(ex.Message + " Geçici olarak Google Çeviri kullanılıyor.", true);
            }
            catch
            {
                geminiPausedUntil = DateTime.UtcNow.AddSeconds(15);
                Notice?.Invoke("Gemini'ye ulaşılamadı. Geçici olarak Google Çeviri kullanılıyor.", true);
            }
            if (cache.TryGetValue(tKey, out var hit2)) { LastEngine = "Google"; return hit2; }
        }

        string result;
        try
        {
            result = await GoogleAsync(text, target, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch
        {
            result = await MyMemoryAsync(text, target, ct);
        }
        Put(tKey, result);
        LastEngine = "Google";
        return result;
    }

    /// <summary>Aynı metni iki motorla da çevirir (önbelleği kullanmadan) — karşılaştırma için.</summary>
    public async Task<(string Google, string Gemini)> CompareAsync(string text, CancellationToken ct)
    {
        var target = settings.TargetLang;
        var googleTask = Task.Run(async () =>
        {
            try { return await GoogleAsync(text, target, ct); }
            catch (Exception ex) { return "(Google hatası: " + ex.Message + ")"; }
        });
        string gem;
        if (!Gemini.HasKey) gem = "(Gemini anahtarı kayıtlı değil)";
        else
        {
            try { gem = await Gemini.TranslateAsync(text, target, null, false, ct); }
            catch (Exception ex) { gem = "(Gemini hatası: " + ex.Message + ")"; }
        }
        return (await googleTask, gem);
    }

    void Put(string key, string value)
    {
        if (cache.Count > 20000) cache.Clear();
        cache[key] = value;
        cacheDirty = true;
    }

    /// <summary>Birden çok satırı tek istekte çevirir (menüler için). Satır sayısı tutmazsa tek tek çevirir.</summary>
    public async Task<List<string>> TranslateLinesAsync(IReadOnlyList<string> lines, string target, CancellationToken ct)
    {
        if (lines.Count == 0) return new List<string>();
        if (lines.Count > 1)
        {
            try
            {
                var joined = await TranslateAsync(string.Join("\n", lines), target, ct, null, true);
                var parts = joined.Split('\n').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
                if (parts.Count == lines.Count) return parts;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { }
        }
        var tasks = lines.Select(l => TranslateAsync(l, target, ct));
        return (await Task.WhenAll(tasks)).ToList();
    }

    /// <summary>Anahtarı denemek için: modeli bulur ve örnek bir cümle çevirir.</summary>
    public async Task<string> TestGeminiAsync(string key, CancellationToken ct)
    {
        var g = new GeminiClient();
        g.Configure(key, "", settings.GeminiTier);
        g.GameName = settings.GameName;
        await g.DiscoverModelAsync(ct);
        var r = await g.TranslateAsync("Hey, stay close to me. Those guards won't wait forever.", settings.TargetLang, null, false, ct);
        settings.GeminiModel = g.Model;
        return $"Çalışıyor ✓  Model: {g.Model}\nÖrnek: {r}";
    }

    // ---------------- Disk önbelleği ----------------

    static string CachePath => Path.Combine(Settings.FolderPath, "ceviri-onbellek.json");

    void LoadCache()
    {
        try
        {
            if (!File.Exists(CachePath)) return;
            var d = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(CachePath));
            if (d == null || d.Count > 20000) return;
            foreach (var (k, v) in d) cache[k] = v;
        }
        catch { }
    }

    public void SaveCache()
    {
        if (!cacheDirty) return;
        try
        {
            Directory.CreateDirectory(Settings.FolderPath);
            File.WriteAllText(CachePath, JsonSerializer.Serialize(new Dictionary<string, string>(cache)));
            cacheDirty = false;
        }
        catch { }
    }

    // ---------------- Ücretsiz servisler ----------------

    static async Task<string> GoogleAsync(string text, string target, CancellationToken ct)
    {
        var url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=" + target +
                  "&dt=t&q=" + Uri.EscapeDataString(text);
        var json = await Http.GetStringAsync(url, ct);
        using var doc = JsonDocument.Parse(json);
        var sb = new StringBuilder();
        foreach (var seg in doc.RootElement[0].EnumerateArray())
        {
            if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 &&
                seg[0].ValueKind == JsonValueKind.String)
                sb.Append(seg[0].GetString());
        }
        var s = sb.ToString().Trim();
        if (s.Length == 0) throw new InvalidOperationException("Boş çeviri");
        return s;
    }

    static async Task<string> MyMemoryAsync(string text, string target, CancellationToken ct)
    {
        var url = "https://api.mymemory.translated.net/get?q=" + Uri.EscapeDataString(text) +
                  "&langpair=en|" + target;
        var json = await Http.GetStringAsync(url, ct);
        using var doc = JsonDocument.Parse(json);
        var s = doc.RootElement.GetProperty("responseData").GetProperty("translatedText").GetString() ?? "";
        s = WebUtility.HtmlDecode(s).Trim();
        if (s.Length == 0) throw new InvalidOperationException("Boş çeviri");
        return s;
    }
}
