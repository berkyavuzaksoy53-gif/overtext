using System.Diagnostics;
using System.Drawing.Text;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AnlikAltyazi;

/// <summary>
/// Ana pencere. Arayüz ui/index.html içinde (WebView2 ile çizilir); bu sınıf arayüzle mesajlaşır
/// ve çeviri motorunu, alanları, kısayolları yönetir.
/// </summary>
public sealed class MainForm : Form
{
    static readonly string Version = Updater.CurrentText;
    const int WM_HOTKEY = 0x0312;

    static readonly (string Name, string Code)[] Languages =
        { ("Türkçe", "tr"), ("Deutsch", "de"), ("Español", "es"), ("Français", "fr"), ("Русский", "ru"), ("العربية", "ar") };

    static readonly Dictionary<string, string> ActionDescriptions = new()
    {
        ["toggle"] = "Altyazı alanını ve otomatik ek alanları açar, kapatır",
        ["area1"] = "Alanı çevirir; otomatik alanda çeviriyi gizler / gösterir",
        ["area2"] = "Alanı çevirir; otomatik alanda çeviriyi gizler / gösterir",
        ["area3"] = "Alanı çevirir; otomatik alanda çeviriyi gizler / gösterir",
        ["free"] = "Ekranda bir yer çizin, o alan bir kez çevrilir",
    };

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    readonly Settings settings = Settings.Load();
    readonly Glossary glossary;
    readonly TranslationService translator;
    readonly SubtitleOverlay subtitle = new();
    readonly AreaOverlay[] areaOverlays = { new(), new(), new(), new(), new() };   // 1..3 ek alanlar, 4 serbest alan
    readonly OcrService? ocr = OcrService.TryCreate();
    readonly SubtitleEngine? engine;
    readonly AreaWatcher? watcher;
    readonly List<object> historyItems = new();
    readonly System.Windows.Forms.Timer[] areaTimers = new System.Windows.Forms.Timer[5];
    readonly System.Windows.Forms.Timer previewTimer = new() { Interval = 4000 };
    readonly WebView2 web;
    readonly List<string> fonts;
    readonly Updater updater = new();
    readonly System.Windows.Forms.Timer updateTimer = new();

    bool dragMode, picking, areaBusy, webReady;
    string statusText = "Hazır.";
    bool statusError;
    string hotkeyProblems = "";
    string lastOriginal = "";

    bool IsRunning => engine?.Running == true || watcher?.Running == true;
    bool Dark => settings.Theme != "light";

    public MainForm()
    {
        Text = "Overtext";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1400, 900);
        MinimumSize = new Size(1024, 640);
        WindowState = FormWindowState.Maximized;
        BackColor = Dark ? Color.FromArgb(12, 13, 17) : Color.FromArgb(243, 244, 248);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        glossary = Glossary.Load(settings.CurrentGame);
        translator = new TranslationService(settings);
        translator.Notice += SetStatus;

        using (var fc = new InstalledFontCollection())
            fonts = fc.Families.Select(f => f.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();

        if (ocr != null)
        {
            engine = new SubtitleEngine(settings, ocr, translator, glossary, subtitle);
            engine.StatusChanged += SetStatus;
            engine.Translated += AddHistory;
            engine.RunningChanged += PushState;
            watcher = new AreaWatcher(settings, ocr, translator, glossary, slot => areaOverlays[slot]);
            watcher.StatusChanged += SetStatus;
            watcher.Translated += AddHistory;
            SetStatus(ocr.IsEnglish ? "Hazır." : "Hazır. (İngilizce metin tanıma yüklü değil, " + ocr.LanguageName +
                " kullanılıyor. Daha iyi sonuç için Windows'a English dil paketini ekleyin.)", false);
        }
        else
        {
            SetStatus("Windows metin tanıma bulunamadı. Ayarlar › Saat ve dil › Dil bölümünden " +
                      "\"English (United States)\" dilini ekleyip uygulamayı yeniden açın.", true);
        }

        for (int i = 1; i < areaTimers.Length; i++)
        {
            int slot = i;
            areaTimers[i] = new System.Windows.Forms.Timer();
            areaTimers[i].Tick += (_, _) => { areaTimers[slot].Stop(); areaOverlays[slot].HideOverlay(); };
        }
        previewTimer.Tick += (_, _) =>
        {
            previewTimer.Stop();
            if (engine?.Running != true && !dragMode) subtitle.HideOverlay();
        };

        updater.Changed += () => Post(new { type = "update", update = UpdateState() });
        updateTimer.Interval = 8000;   // ilk denetim açılıştan 8 sn sonra, sonra 6 saatte bir
        updateTimer.Tick += (_, _) =>
        {
            updateTimer.Interval = 6 * 60 * 60 * 1000;
            if (settings.AutoUpdate) _ = updater.CheckAsync(false);
        };
        updateTimer.Start();

        web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
        Controls.Add(web);
        Load += async (_, _) => await InitWebAsync();
    }

    // =====================================================================
    //  Arayüz (WebView2)
    // =====================================================================

    async Task InitWebAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Settings.FolderPath, "WebView2"));
            await web.EnsureCoreWebView2Async(env);
            var s = web.CoreWebView2.Settings;
            s.AreDevToolsEnabled = false;
            s.AreDefaultContextMenusEnabled = false;
            s.IsStatusBarEnabled = false;
            s.IsZoomControlEnabled = false;
            s.AreBrowserAcceleratorKeysEnabled = false;
            s.IsSwipeNavigationEnabled = false;
            web.CoreWebView2.WebMessageReceived += OnWebMessage;
            web.CoreWebView2.NewWindowRequested += (_, e) => { e.Handled = true; OpenUrl(e.Uri); };
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ui.index.html")!;
            using var reader = new StreamReader(stream);
            web.NavigateToString(await reader.ReadToEndAsync());
        }
        catch (Exception ex)
        {
            ShowWebViewMissing(ex);
        }
    }

    /// <summary>WebView2 yoksa: ne yapılacağını anlatan basit ekran.</summary>
    void ShowWebViewMissing(Exception ex)
    {
        Controls.Clear();
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            Padding = new Padding(60),
            BackColor = Color.FromArgb(21, 23, 30),
        };
        panel.Controls.Add(new Label
        {
            Text = "Arayüz için Microsoft Edge WebView2 gerekiyor",
            AutoSize = true,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 20f, FontStyle.Bold),
        });
        panel.Controls.Add(new Label
        {
            Text = "Windows 11'de ve güncel Windows 10'da zaten yüklüdür. Sizde bulunamadı.\n" +
                   "Aşağıdaki düğmeyle Microsoft'un sayfasından \"Evergreen Bootstrapper\"ı indirip kurun, sonra uygulamayı yeniden açın.\n\n" +
                   "Ayrıntı: " + ex.Message,
            AutoSize = true,
            MaximumSize = new Size(900, 0),
            ForeColor = Color.FromArgb(180, 185, 200),
            Font = new Font("Segoe UI", 11f),
            Margin = new Padding(0, 12, 0, 20),
        });
        var btn = new Button
        {
            Text = "WebView2'yi indir",
            AutoSize = true,
            Padding = new Padding(16, 8, 16, 8),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(124, 108, 255),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.Click += (_, _) => OpenUrl("https://developer.microsoft.com/microsoft-edge/webview2/");
        panel.Controls.Add(btn);
        Controls.Add(panel);
    }

    void Post(object message)
    {
        if (!webReady || web.CoreWebView2 == null) return;
        try { web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message, Json)); } catch { }
    }

    void PushState() => Post(new { type = "state", state = BuildState() });

    void Toast(string text) => Post(new { type = "toast", text });

    static string Hex(int argb)
    {
        var c = Color.FromArgb(argb);
        return $"#{c.R:x2}{c.G:x2}{c.B:x2}";
    }

    static int ParseHex(string hex, int fallback)
    {
        try
        {
            hex = hex.TrimStart('#');
            if (hex.Length != 6) return fallback;
            return Color.FromArgb(255, Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex[2..4], 16), Convert.ToInt32(hex[4..], 16)).ToArgb();
        }
        catch { return fallback; }
    }

    object BuildState() => new
    {
        version = Version,
        theme = settings.Theme,
        running = IsRunning,
        status = statusText,
        statusError,
        ocrOk = ocr != null,
        captureExcluded = subtitle.CaptureExcluded,
        currentGame = settings.CurrentGame,
        games = settings.Games.Keys.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList(),
        region = settings.HasRegion ? new { x = settings.RegionX, y = settings.RegionY, w = settings.RegionW, h = settings.RegionH } : null,
        areas = settings.ExtraAreas.Select(a => new { set = a.IsSet, auto = a.Auto, w = a.W, h = a.H }).ToList(),
        fontFamily = settings.FontFamily,
        fonts,
        fontSize = settings.FontSize,
        fontBold = settings.FontBold,
        textColor = Hex(settings.TextColor),
        outlineWidth = settings.OutlineWidth,
        bgColor = Hex(settings.BgColor),
        bgOpacity = settings.BgOpacity,
        maxWidthPercent = settings.MaxWidthPercent,
        positionMode = settings.PositionMode == "cover" && !subtitle.CaptureExcluded ? "above" : settings.PositionMode,
        dragMode,
        intervalMs = settings.IntervalMs,
        targetLang = settings.TargetLang,
        languages = Languages.Select(l => new { code = l.Code, name = l.Name }).ToList(),
        separateSpeakers = settings.SeparateSpeakers,
        detectNameLines = settings.DetectNameLines,
        speakerMode = settings.SpeakerMode,
        enhance = settings.Enhance,
        useGlossary = settings.UseGlossary,
        areaSeconds = settings.AreaSeconds,
        engine = settings.Engine,
        geminiKey = settings.GeminiKey,
        geminiModel = settings.GeminiModel,
        geminiTier = settings.GeminiTier,
        useContext = settings.UseContext,
        lastOriginal,
        gameGlossary = glossary.GameText,
        generalGlossary = glossary.GeneralText,
        hotkeys = Settings.Actions.ToDictionary(a => a.Id, a => new { text = settings.Hotkey(a.Id).ToString() }),
        actions = Settings.Actions.Select(a => new { id = a.Id, name = a.Name, desc = ActionDescriptions.GetValueOrDefault(a.Id, "") }).ToList(),
        hotkeyProblems,
        autoUpdate = settings.AutoUpdate,
        update = UpdateState(),
    };

    object UpdateState() => new
    {
        current = Updater.CurrentText,
        available = updater.Available,
        version = updater.LatestVersion,
        notes = updater.LatestNotes,
        checking = updater.Checking,
        status = updater.Status,
        statusError = updater.StatusError,
        progress = updater.Progress,
        outside = Updater.RunningOutsideInstall(),
        repo = Updater.Repo,
    };

    async void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var m = doc.RootElement;
            string cmd = m.GetProperty("cmd").GetString() ?? "";
            int id = m.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number ? idEl.GetInt32() : 0;
            string Str(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            int Int(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
            bool Bool(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

            switch (cmd)
            {
                case "ready":
                    webReady = true;
                    PushState();
                    Post(new { type = "historyAll", items = historyItems });
                    break;
                case "set":
                    ApplySetting(Str("key"), m.GetProperty("value"));
                    break;
                case "toggleRun":
                    ToggleRun();
                    break;
                case "preview":
                    Preview();
                    break;
                case "pickRegion":
                    PickMainRegion();
                    break;
                case "area":
                    AreaCommand(Str("action"), Int("index"), Bool("value"));
                    break;
                case "dragMode":
                    ToggleDragMode();
                    break;
                case "switchGame":
                    SwitchGame(Str("name"));
                    break;
                case "deleteGame":
                    DeleteCurrentGame();
                    break;
                case "saveGlossary":
                    if (settings.CurrentGame.Length > 0) glossary.SaveGame(Str("game").Replace("\r\n", "\n"));
                    glossary.SaveGeneral(Str("general").Replace("\r\n", "\n"));
                    translator.ClearCache();
                    engine?.ResetShown();
                    watcher?.ResetAll();
                    Post(new { type = "result", id, count = glossary.Count });
                    break;
                case "clearCache":
                    translator.ClearCache();
                    translator.SaveCache();
                    engine?.ResetShown();
                    watcher?.ResetAll();
                    Toast("Kayıtlı çeviriler silindi");
                    break;
                case "setHotkey":
                    settings.Hotkeys[Str("id")] = new HotkeyDef { Mods = Int("mods"), Key = Int("key") };
                    settings.Save();
                    PushState();
                    break;
                case "resetHotkeys":
                    settings.ResetHotkeys();
                    settings.Save();
                    RegisterHotkeys();
                    PushState();
                    Toast("Kısayollar varsayılana döndü");
                    break;
                case "hotkeyCapture":
                    if (Bool("active")) UnregisterHotkeys();
                    else { RegisterHotkeys(); PushState(); }
                    break;
                case "openKeyPage":
                    OpenUrl("https://aistudio.google.com/apikey");
                    break;
                case "testGemini":
                    await TestGeminiAsync(id, Str("key"));
                    break;
                case "compare":
                    await CompareAsync(id, Str("text"));
                    break;
                case "copy":
                    try { Clipboard.SetText(Str("text")); } catch { }
                    break;
                case "checkUpdate":
                    await updater.CheckAsync(true);
                    break;
                case "installUpdate":
                    if (IsRunning) ToggleRun();
                    if (await updater.DownloadAndInstallAsync())
                    {
                        settings.Save();
                        translator.SaveCache();
                        Close();   // kurulum programı Overtext'i yeniden açacak
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            SetStatus("Arayüz hatası: " + ex.Message, true);
        }
    }

    void ApplySetting(string key, JsonElement v)
    {
        string S() => v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString();
        int I() => v.ValueKind == JsonValueKind.Number ? v.GetInt32() : int.TryParse(S(), out var n) ? n : 0;
        bool B() => v.ValueKind == JsonValueKind.True;
        bool appearance = false, resetText = false;

        switch (key)
        {
            case "fontFamily": settings.FontFamily = S(); appearance = true; break;
            case "fontSize": settings.FontSize = Math.Clamp(I(), 12, 80); appearance = true; break;
            case "fontBold": settings.FontBold = B(); appearance = true; break;
            case "textColor": settings.TextColor = ParseHex(S(), settings.TextColor); appearance = true; break;
            case "outlineWidth": settings.OutlineWidth = Math.Clamp(I(), 0, 6); appearance = true; break;
            case "bgColor": settings.BgColor = ParseHex(S(), settings.BgColor); appearance = true; break;
            case "bgOpacity": settings.BgOpacity = Math.Clamp(I(), 0, 100); appearance = true; break;
            case "maxWidthPercent": settings.MaxWidthPercent = Math.Clamp(I(), 30, 100); appearance = true; break;
            case "positionMode": if (S() is "cover" or "above" or "custom") settings.PositionMode = S(); appearance = true; break;
            case "theme":
                settings.Theme = S() == "light" ? "light" : "dark";
                Native.SetDarkTitleBar(Handle, Dark);
                BackColor = Dark ? Color.FromArgb(12, 13, 17) : Color.FromArgb(243, 244, 248);
                web.DefaultBackgroundColor = BackColor;
                break;
            case "intervalMs": settings.IntervalMs = Math.Clamp(I(), 200, 2000); break;
            case "targetLang": settings.TargetLang = S(); resetText = true; break;
            case "separateSpeakers": settings.SeparateSpeakers = B(); resetText = true; break;
            case "detectNameLines": settings.DetectNameLines = B(); resetText = true; break;
            case "speakerMode": if (S() is "translate" or "keep" or "hide") settings.SpeakerMode = S(); resetText = true; break;
            case "enhance": settings.Enhance = B(); break;
            case "useGlossary": settings.UseGlossary = B(); translator.ClearCache(); resetText = true; break;
            case "areaSeconds": settings.AreaSeconds = Math.Clamp(I(), 0, 120); break;
            case "engine": settings.Engine = S() == "gemini" ? "gemini" : "google"; translator.ApplySettings(); resetText = true; break;
            case "geminiTier":
                if (S() is "lite" or "flash" or "pro") settings.GeminiTier = S();
                settings.GeminiModel = "";
                translator.ApplySettings();
                resetText = true;
                break;
            case "useContext": settings.UseContext = B(); break;
            case "autoUpdate": settings.AutoUpdate = B(); break;
            case "geminiKey":
                settings.GeminiKey = S();
                settings.GeminiModel = "";
                translator.ApplySettings();
                break;
            default: return;
        }
        settings.Save();
        if (appearance) subtitle.Rerender(settings);
        if (resetText) { engine?.ResetShown(); watcher?.ResetAll(); }
    }

    async Task TestGeminiAsync(int id, string key)
    {
        settings.GeminiKey = key;
        settings.GeminiModel = "";
        settings.Save();
        translator.ApplySettings();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var text = await translator.TestGeminiAsync(key, cts.Token);
            settings.Save();
            translator.ApplySettings();
            Post(new { type = "result", id, ok = true, text });
        }
        catch (Exception ex)
        {
            Post(new { type = "result", id, ok = false, text = "Olmadı: " + ex.Message });
        }
        PushState();
    }

    async Task CompareAsync(int id, string text)
    {
        text = text.Replace("\r\n", "\n").Trim();
        if (text.Length == 0) { Post(new { type = "result", id, google = "", gemini = "", model = "" }); return; }
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var src = settings.UseGlossary ? glossary.Apply(text) : text;
        var (g, m) = await translator.CompareAsync(src, cts.Token);
        Post(new { type = "result", id, google = g, gemini = m, model = translator.Gemini.Model });
    }

    static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    // =====================================================================
    //  Durum ve geçmiş
    // =====================================================================

    void SetStatus(string text, bool error)
    {
        statusText = text;
        statusError = error;
        Post(new { type = "status", text, error, running = IsRunning });
    }

    void AddHistory(string original, string translated)
    {
        lastOriginal = original.Replace(" / ", "\n");
        var used = translator.LastEngine;
        var item = new { engine = used, tr = translated, src = original };
        historyItems.Insert(0, item);
        if (historyItems.Count > 200) historyItems.RemoveAt(historyItems.Count - 1);
        Post(new { type = "history", item });

        if (IsRunning)
        {
            var problem = translator.GeminiProblem;
            SetStatus(problem.Length > 0
                ? "Çalışıyor… Google Çeviri kullanılıyor: " + problem
                : "Çalışıyor… Son çeviri: " + (used == "Gemini" ? "Gemini (" + translator.Gemini.Model + ")" : "Google Çeviri"),
                problem.Length > 0);
        }
    }

    // =====================================================================
    //  Oyunlar
    // =====================================================================

    void SwitchGame(string name)
    {
        settings.SwitchGame(name);
        settings.Save();
        glossary.LoadGame(settings.CurrentGame);
        AfterGameChanged();
    }

    void DeleteCurrentGame()
    {
        var name = settings.CurrentGame;
        if (name.Length == 0) return;
        settings.DeleteGame(name);
        Glossary.DeleteGameFile(name);
        glossary.LoadGame("");
        settings.Save();
        AfterGameChanged();
        Toast(name + " silindi");
    }

    void AfterGameChanged()
    {
        translator.ApplySettings();
        engine?.ResetShown();
        watcher?.ResetAll();
        for (int i = 1; i < areaOverlays.Length; i++) areaOverlays[i].HideOverlay();
        UpdateTitle();
        if (!statusError)
            SetStatus(IsRunning ? "Çalışıyor…" : "Hazır.", false);
        PushState();
    }

    void UpdateTitle() => Text = settings.CurrentGame.Length > 0 ? "Overtext — " + settings.CurrentGame : "Overtext";

    // =====================================================================
    //  Alanlar
    // =====================================================================

    void PickMainRegion()
    {
        if (engine?.Running == true)
        {
            Toast("Alanı değiştirmek için önce çeviriyi durdurun");
            return;
        }
        PickRegion("Altyazının çıktığı alanı fareyle çizin", r => { settings.Region = r; settings.Save(); }, true, PushState);
    }

    void AreaCommand(string action, int idx, bool value)
    {
        if (idx < 0 || idx > 2) return;
        switch (action)
        {
            case "pick":
                PickRegion($"Ek alan {idx + 1} için alanı çizin", rect =>
                {
                    settings.ExtraAreas[idx] = RectDef.From(rect, settings.ExtraAreas[idx].Auto);
                    settings.Save();
                    watcher?.ResetArea(idx);
                    areaOverlays[idx + 1].HideOverlay();
                    if (IsRunning && watcher != null && !watcher.Running && AreaWatcher.AnyAuto(settings)) watcher.Start();
                }, true, PushState);
                break;
            case "test":
                if (settings.ExtraAreas[idx].IsSet) _ = TranslateAreaAsync(idx + 1, settings.ExtraAreas[idx].Rect);
                break;
            case "clear":
                settings.ExtraAreas[idx] = new RectDef { Auto = settings.ExtraAreas[idx].Auto };
                settings.Save();
                areaOverlays[idx + 1].HideOverlay();
                PushState();
                break;
            case "auto":
                settings.ExtraAreas[idx].Auto = value;
                settings.Save();
                watcher?.ResetArea(idx);
                if (!value) areaOverlays[idx + 1].HideOverlay();
                if (value && IsRunning && watcher != null && !watcher.Running) watcher.Start();
                PushState();
                break;
        }
    }

    void PickRegion(string prompt, Action<Rectangle> onPicked, bool hideMain, Action? after = null)
    {
        if (picking) return;
        picking = true;
        bool hidden = false;
        try
        {
            if (hideMain && Visible && WindowState != FormWindowState.Minimized) { Hide(); hidden = true; }
            using var picker = new RegionSelectForm(prompt);
            if (picker.ShowDialog() == DialogResult.OK) onPicked(picker.Selected);
        }
        finally
        {
            picking = false;
            if (hidden) { Show(); Activate(); }
            after?.Invoke();
        }
    }

    Rectangle RegionOrDefault()
    {
        if (settings.HasRegion) return settings.Region;
        var s = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        return new Rectangle(s.X + s.Width / 5, s.Y + s.Height * 3 / 4, s.Width * 3 / 5, s.Height / 8);
    }

    void Preview()
    {
        subtitle.ShowLines(new[] { "MARCUS: Burada kalamayız, yakında hava kararacak.", "- Peki ya diğerleri?" },
            RegionOrDefault(), settings);
        previewTimer.Stop();
        previewTimer.Start();
    }

    void ToggleDragMode()
    {
        if (!dragMode)
        {
            dragMode = true;
            previewTimer.Stop();
            subtitle.SetInteractive(true);
            if (!subtitle.Visible)
                subtitle.ShowLines(new[] { "Bu altyazıyı fareyle sürükleyin" }, RegionOrDefault(), settings);
            else
                subtitle.Rerender(settings);
        }
        else
        {
            var b = subtitle.Bounds;
            settings.CustomX = b.Left + b.Width / 2;
            settings.CustomY = b.Bottom;
            settings.PositionMode = "custom";
            settings.Save();
            dragMode = false;
            subtitle.SetInteractive(false);
            if (engine?.Running == true) subtitle.Rerender(settings); else subtitle.HideOverlay();
            Toast("Konum kaydedildi");
        }
        PushState();
    }

    void ToggleRun()
    {
        if (engine == null || watcher == null) return;
        if (IsRunning)
        {
            watcher.Stop();
            if (engine.Running) engine.Stop(); else SetStatus("Durduruldu.", false);
            translator.SaveCache();
            PushState();
            return;
        }
        bool anyAuto = AreaWatcher.AnyAuto(settings) && subtitle.CaptureExcluded;
        if (!settings.HasRegion && !anyAuto)
        {
            SetStatus("Önce altyazı alanını seçin (Alan seç düğmesi) ya da Alanlar sayfasından otomatik bir ek alan ekleyin.", true);
            Toast("Önce altyazı alanını seçin");
            return;
        }
        if (anyAuto) watcher.Start();
        if (settings.HasRegion) engine.Start();
        else SetStatus("Çalışıyor… Ek alanlar izleniyor.", false);
        PushState();
    }

    async Task TranslateAreaAsync(int slot, Rectangle rect)
    {
        if (ocr == null || rect.Width < 10 || rect.Height < 10) return;
        var areaOverlay = areaOverlays[slot];
        if (areaOverlay.Visible)
        {
            areaTimers[slot].Stop();
            areaOverlay.HideOverlay();
            if (slot != 4) return;   // ek alan: aynı tuş çeviriyi kapatır. Serbest alan: yenisini çevir
        }
        if (areaBusy) return;
        areaBusy = true;
        try
        {
            areaTimers[slot].Stop();
            if (!areaOverlay.CaptureExcluded) await Task.Delay(80);

            List<OcrLine> lines;
            using (var bmp = ScreenCapture.Capture(rect))
                lines = (await ocr.RecognizeLinesAsync(bmp, settings.Enhance))
                    .Select(l => l with { Text = TextUtil.CleanLine(l.Text) })
                    .Where(l => TextUtil.IsMeaningful(l.Text))
                    .ToList();

            if (lines.Count == 0)
            {
                areaOverlay.ShowMessage(slot, rect, "Bu alanda okunabilir yazı bulunamadı.", settings);
                StartAreaTimer(slot, 2);
                return;
            }

            var sources = lines.Select(l => settings.UseGlossary ? glossary.Apply(l.Text) : l.Text).ToList();
            var translated = await translator.TranslateLinesAsync(sources, settings.TargetLang, CancellationToken.None);
            areaOverlay.ShowLines(slot, rect, lines.Select(l => l.Bounds).ToList(), translated, settings);
            AddHistory(string.Join(" / ", lines.Select(l => l.Text)), string.Join(" / ", translated));
            if (settings.AreaSeconds > 0) StartAreaTimer(slot, settings.AreaSeconds);
        }
        catch (Exception ex)
        {
            areaOverlay.ShowMessage(slot, rect, "Çevrilemedi: " + ex.Message, settings);
            StartAreaTimer(slot, 3);
        }
        finally
        {
            areaBusy = false;
        }
    }

    void StartAreaTimer(int slot, int seconds)
    {
        areaTimers[slot].Stop();
        areaTimers[slot].Interval = seconds * 1000;
        areaTimers[slot].Start();
    }

    void HandleAction(string id)
    {
        switch (id)
        {
            case "toggle":
                ToggleRun();
                break;
            case "area1" or "area2" or "area3":
                int idx = id[^1] - '1';
                var def = settings.ExtraAreas[idx];
                if (watcher != null && watcher.IsWatching(idx) && subtitle.CaptureExcluded)
                {
                    bool paused = watcher.TogglePause(idx);
                    SetStatus(paused ? $"Ek alan {idx + 1} gizlendi. Tekrar göstermek için {settings.Hotkey(id)}."
                                     : $"Ek alan {idx + 1} yeniden izleniyor.", false);
                }
                else if (def.IsSet) _ = TranslateAreaAsync(idx + 1, def.Rect);
                else SetStatus($"Ek alan {idx + 1} henüz seçilmedi (Alanlar sayfası).", true);
                break;
            case "free":
                PickRegion("Çevrilecek alanı fareyle çizin", r => _ = TranslateAreaAsync(4, r), false);
                break;
        }
    }

    // =====================================================================
    //  Kısayollar ve pencere olayları
    // =====================================================================

    void RegisterHotkeys()
    {
        UnregisterHotkeys();
        var failed = new List<string>();
        for (int i = 0; i < Settings.Actions.Length; i++)
        {
            var (id, name) = Settings.Actions[i];
            var h = settings.Hotkey(id);
            if (!h.IsSet) continue;
            if (!Native.RegisterHotKey(Handle, i + 1, (uint)h.Mods | 0x4000, (uint)h.Key))
                failed.Add($"{h} ({name})");
        }
        hotkeyProblems = failed.Count == 0 ? "" :
            "Şu kısayollar başka bir program tarafından kullanılıyor, değiştirin: " + string.Join(", ", failed);
    }

    void UnregisterHotkeys()
    {
        for (int i = 0; i < Settings.Actions.Length; i++) Native.UnregisterHotKey(Handle, i + 1);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.SetDarkTitleBar(Handle, Dark);
        UpdateTitle();
        RegisterHotkeys();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            int id = m.WParam.ToInt32() - 1;
            if (id >= 0 && id < Settings.Actions.Length) HandleAction(Settings.Actions[id].Id);
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        webReady = false;
        if (engine != null)
        {
            engine.StatusChanged -= SetStatus;
            engine.RunningChanged -= PushState;
            engine.Stop();
        }
        if (watcher != null)
        {
            watcher.StatusChanged -= SetStatus;
            watcher.Stop();
        }
        UnregisterHotkeys();
        settings.Save();
        translator.SaveCache();
        subtitle.Close();
        foreach (var o in areaOverlays) o.Close();
        base.OnFormClosing(e);
    }
}
