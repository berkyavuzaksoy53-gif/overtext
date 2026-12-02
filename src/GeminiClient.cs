using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AnlikAltyazi;

public sealed class GeminiException : Exception
{
    public bool RateLimited { get; }
    public bool BadKey { get; }
    public GeminiException(string message, bool rateLimited = false, bool badKey = false) : base(message)
    {
        RateLimited = rateLimited;
        BadKey = badKey;
    }
}

/// <summary>Google Gemini ile yapay zekâ çevirisi (ücretsiz anahtarla).</summary>
public sealed class GeminiClient
{
    const string Base = "https://generativelanguage.googleapis.com/v1beta/";
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    string key = "";
    string tier = "flash";          // lite | flash | pro
    bool sendThinkingConfig = true; // desteklemeyen modelde kendiliğinden kapanır

    public string Model { get; private set; } = "";
    public string GameName { get; set; } = "";
    public bool HasKey => key.Length > 10;

    public void Configure(string apiKey, string model, string tier)
    {
        key = (apiKey ?? "").Trim();
        this.tier = tier is "lite" or "flash" or "pro" ? tier : "flash";
        Model = model ?? "";
        sendThinkingConfig = true;
    }

    static readonly Dictionary<string, string> LangNames = new()
    {
        ["tr"] = "Turkish", ["de"] = "German", ["es"] = "Spanish", ["fr"] = "French", ["ru"] = "Russian", ["ar"] = "Arabic",
    };

    HttpRequestMessage Request(HttpMethod method, string path, string? json = null)
    {
        var req = new HttpRequestMessage(method, Base + path);
        req.Headers.Add("x-goog-api-key", key);
        if (json != null) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return req;
    }

    static async Task ThrowForStatus(HttpResponseMessage resp, CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode) return;
        string body = "";
        try { body = await resp.Content.ReadAsStringAsync(ct); } catch { }
        string msg = "";
        try { msg = JsonDocument.Parse(body).RootElement.GetProperty("error").GetProperty("message").GetString() ?? ""; } catch { }
        switch (resp.StatusCode)
        {
            case HttpStatusCode.TooManyRequests:
                throw new GeminiException("Gemini ücretsiz kullanım sınırı doldu.", rateLimited: true);
            case HttpStatusCode.Unauthorized:
            case HttpStatusCode.Forbidden:
                throw new GeminiException("Gemini anahtarı geçersiz ya da yetkisiz.", badKey: true);
            case HttpStatusCode.BadRequest when msg.Contains("API key", StringComparison.OrdinalIgnoreCase):
                throw new GeminiException("Gemini anahtarı geçersiz.", badKey: true);
            default:
                throw new GeminiException($"Gemini hatası ({(int)resp.StatusCode}). {msg}".Trim());
        }
    }

    /// <summary>Seçilen kaliteye uygun, hesapta kullanılabilen en yeni modeli bulur.</summary>
    public async Task<string> DiscoverModelAsync(CancellationToken ct)
    {
        using var resp = await Http.SendAsync(Request(HttpMethod.Get, "models?pageSize=1000"), ct);
        await ThrowForStatus(resp, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var names = new List<string>();
        foreach (var m in doc.RootElement.GetProperty("models").EnumerateArray())
        {
            var name = m.GetProperty("name").GetString() ?? "";
            bool canGenerate = m.TryGetProperty("supportedGenerationMethods", out var methods) &&
                               methods.EnumerateArray().Any(x => x.GetString() == "generateContent");
            if (canGenerate && name.StartsWith("models/")) names.Add(name["models/".Length..]);
        }

        string alias = tier switch { "lite" => "gemini-flash-lite-latest", "pro" => "gemini-pro-latest", _ => "gemini-flash-latest" };
        if (names.Contains(alias)) return Model = alias;

        string[] bad = { "image", "tts", "audio", "live", "embedding", "thinking", "vision", "exp", "learnlm", "computer", "robotics", "nano" };
        bool Fits(string n) => tier switch
        {
            "lite" => n.Contains("flash-lite"),
            "pro" => n.Contains("-pro"),
            _ => n.Contains("flash") && !n.Contains("flash-lite"),
        };
        var candidates = names.Where(n => n.StartsWith("gemini-") && !bad.Any(n.Contains)).ToList();
        var best = candidates.Where(Fits).OrderByDescending(Score).FirstOrDefault()
                   ?? candidates.Where(n => n.Contains("flash")).OrderByDescending(Score).FirstOrDefault();
        if (best == null) throw new GeminiException("Bu anahtarla kullanılabilecek bir Gemini modeli bulunamadı.");
        return Model = best;

        static double Score(string n)
        {
            var v = Regex.Match(n, @"gemini-(\d+(?:\.\d+)?)");
            double ver = v.Success ? double.Parse(v.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
            return ver * 10 - (n.Contains("preview") ? 3 : 0);
        }
    }

    public async Task<string> TranslateAsync(string text, string target, IReadOnlyList<string>? context, bool keepLines, CancellationToken ct)
    {
        if (Model.Length == 0) await DiscoverModelAsync(ct);
        try
        {
            return await GenerateAsync(text, target, context, keepLines, ct);
        }
        catch (GeminiException ex) when (ex.Message.Contains("(404)"))
        {
            await DiscoverModelAsync(ct);   // model kaldırılmış: yenisini bul
            return await GenerateAsync(text, target, context, keepLines, ct);
        }
        catch (GeminiException ex) when (ex.Message.Contains("(400)") && sendThinkingConfig)
        {
            sendThinkingConfig = false;     // model "düşünme" ayarını desteklemiyor
            return await GenerateAsync(text, target, context, keepLines, ct);
        }
    }

    string SystemPrompt(string lang, bool keepLines)
    {
        var sb = new StringBuilder();
        sb.Append($"You are an experienced {lang} subtitle translator for video games, like the ones who write official {lang} localizations. ");
        if (GameName.Trim().Length > 0)
            sb.Append($"The game is \"{GameName.Trim()}\". Use your knowledge of this game: its characters, places, factions, items and official {lang} terminology if it exists. ");
        sb.Append($"Translate the English text into {lang} the way a skilled human would write it for a subtitle: ");
        sb.Append("natural, idiomatic, spoken language that a native speaker would actually say, never word-for-word. ");
        sb.Append("Rephrase freely to sound natural, but keep the exact meaning, intent, emotion and tone. ");
        sb.Append("Casual speech stays casual, slang stays slang, swearing stays swearing, formal speech stays formal. ");
        sb.Append("Translate English idioms into equivalent idioms, not literally. Keep it concise like a subtitle. ");
        if (lang == "Turkish")
            sb.Append("Use 'sen' between friends, family, enemies and in casual talk; use 'siz' only for clearly formal or respectful speech. " +
                      "Turkish word order and natural Turkish interjections (Hey, Lan, Hadi, Tamam, Vay) where they fit. ");
        sb.Append("Keep character names and proper nouns unchanged. ");
        sb.Append("The text was read from the screen with OCR and may contain small recognition errors; translate what was most plausibly meant. ");
        sb.Append("Output ONLY the translation: no quotes, no notes, no explanations, no original text.");
        if (keepLines)
            sb.Append(" The input has several separate lines (for example a game menu or item list); output exactly the same number of lines, in the same order, one translation per line. Menu items should be short.");
        return sb.ToString();
    }

    async Task<string> GenerateAsync(string text, string target, IReadOnlyList<string>? context, bool keepLines, CancellationToken ct)
    {
        var lang = LangNames.TryGetValue(target, out var l) ? l : target;

        var user = new StringBuilder();
        if (context is { Count: > 0 })
        {
            user.AppendLine("Earlier lines of this conversation, for context only (do NOT translate or repeat them):");
            foreach (var c in context) user.AppendLine("> " + c);
            user.AppendLine();
            user.AppendLine("Translate this line:");
        }
        user.Append(text);

        object generationConfig = sendThinkingConfig && !Model.Contains("pro")
            ? new { temperature = 0.3, maxOutputTokens = 1024, thinkingConfig = new { thinkingBudget = 0 } }
            : new { temperature = 0.3, maxOutputTokens = 2048 };

        var payload = JsonSerializer.Serialize(new
        {
            systemInstruction = new { parts = new[] { new { text = SystemPrompt(lang, keepLines) } } },
            contents = new[] { new { role = "user", parts = new[] { new { text = user.ToString() } } } },
            generationConfig,
        });

        using var resp = await Http.SendAsync(Request(HttpMethod.Post, $"models/{Model}:generateContent", payload), ct);
        await ThrowForStatus(resp, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var sb = new StringBuilder();
        if (doc.RootElement.TryGetProperty("candidates", out var cands) && cands.GetArrayLength() > 0 &&
            cands[0].TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts))
        {
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("thought", out var th) && th.ValueKind == JsonValueKind.True) continue;
                if (part.TryGetProperty("text", out var t)) sb.Append(t.GetString());
            }
        }
        var result = sb.ToString().Trim();
        if (result.Length >= 2 && result[0] == '"' && result[^1] == '"' && !(text.StartsWith('"') && text.EndsWith('"')))
            result = result[1..^1].Trim();
        if (result.Length == 0) throw new GeminiException("Gemini boş yanıt verdi.");
        return result;
    }
}
