using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnlikAltyazi;

public sealed class RectDef
{
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    /// <summary>true: Başlat'a basınca sürekli izlenir, yazı çıkınca kendiliğinden çevrilir.</summary>
    public bool Auto { get; set; } = true;
    [JsonIgnore] public Rectangle Rect => new(X, Y, W, H);
    [JsonIgnore] public bool IsSet => W >= 10 && H >= 10;
    public static RectDef From(Rectangle r, bool auto = true) => new() { X = r.X, Y = r.Y, W = r.Width, H = r.Height, Auto = auto };
}

public sealed class HotkeyDef
{
    public int Mods { get; set; }   // Alt=1, Ctrl=2, Shift=4, Win=8
    public int Key { get; set; }    // Keys / sanal tuş kodu
    [JsonIgnore] public bool IsSet => Key != 0;

    public static HotkeyDef Of(int mods, Keys key) => new() { Mods = mods, Key = (int)key };

    public static string ModsText(int mods)
    {
        var parts = new List<string>();
        if ((mods & 2) != 0) parts.Add("Ctrl");
        if ((mods & 1) != 0) parts.Add("Alt");
        if ((mods & 4) != 0) parts.Add("Shift");
        if ((mods & 8) != 0) parts.Add("Win");
        return string.Join(" + ", parts);
    }

    public override string ToString()
    {
        if (!IsSet) return "Yok";
        var m = ModsText(Mods);
        return (m.Length > 0 ? m + " + " : "") + KeyName((Keys)Key);
    }

    static string KeyName(Keys k)
    {
        if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (k - Keys.D0))).ToString();
        if (k >= Keys.NumPad0 && k <= Keys.NumPad9) return "Num " + (k - Keys.NumPad0);
        return k switch
        {
            Keys.Multiply => "Num *",
            Keys.Add => "Num +",
            Keys.Subtract => "Num -",
            Keys.Divide => "Num /",
            Keys.Decimal => "Num ,",
            Keys.Space => "Boşluk",
            _ => k.ToString(),
        };
    }
}

/// <summary>Bir oyuna özel alanlar.</summary>
public sealed class GameProfile
{
    public RectDef Region { get; set; } = new();
    public List<RectDef> ExtraAreas { get; set; } = new();
}

/// <summary>Kullanıcı ayarları. %LOCALAPPDATA%\AnlikAltyazi\ayarlar.json dosyasında saklanır.</summary>
public sealed class Settings
{
    // Altyazı alanı
    public int RegionX { get; set; }
    public int RegionY { get; set; }
    public int RegionW { get; set; }
    public int RegionH { get; set; }

    // Görünüm
    public string FontFamily { get; set; } = "Segoe UI";
    public int FontSize { get; set; } = 26;
    public bool FontBold { get; set; } = true;
    public int TextColor { get; set; } = Color.White.ToArgb();
    public int OutlineWidth { get; set; } = 2;
    public int BgColor { get; set; } = Color.FromArgb(12, 12, 14).ToArgb();
    public int BgOpacity { get; set; } = 70;
    public int MaxWidthPercent { get; set; } = 70;
    public string PositionMode { get; set; } = "cover";   // cover | above | custom
    public int CustomX { get; set; }
    public int CustomY { get; set; }
    public string Theme { get; set; } = "dark";

    // Okuma ve çeviri
    public int IntervalMs { get; set; } = 500;
    public string TargetLang { get; set; } = "tr";
    public bool SeparateSpeakers { get; set; } = true;
    public string SpeakerMode { get; set; } = "translate";   // translate | keep | hide
    public bool DetectNameLines { get; set; } = true;          // ayrı satırdaki adları tanı
    public bool Enhance { get; set; }
    public bool UseGlossary { get; set; } = true;
    public string Engine { get; set; } = "google";        // google | gemini
    public string GeminiKeyEnc { get; set; } = "";        // Windows'un şifrelemesiyle (DPAPI) saklanır
    public string GeminiModel { get; set; } = "";
    public bool UseContext { get; set; } = true;
    public bool AutoUpdate { get; set; } = true;          // açılışta ve 6 saatte bir yeni sürüm denetle
    public string GeminiTier { get; set; } = "flash";    // lite | flash | pro
    public string GameName { get; set; } = "";

    [JsonIgnore]
    public string GeminiKey
    {
        get => Secret.Unprotect(GeminiKeyEnc);
        set => GeminiKeyEnc = Secret.Protect(value);
    }

    // Ek alanlar
    public List<RectDef> ExtraAreas { get; set; } = new();
    public int AreaSeconds { get; set; } = 8;

    // Kısayollar
    public Dictionary<string, HotkeyDef> Hotkeys { get; set; } = new();

    // Oyun profilleri
    public string CurrentGame { get; set; } = "";
    public Dictionary<string, GameProfile> Games { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    static RectDef Copy(RectDef r) => new() { X = r.X, Y = r.Y, W = r.W, H = r.H, Auto = r.Auto };

    /// <summary>Şu anki alanları seçili oyunun profiline yazar.</summary>
    void StoreCurrentGame()
    {
        if (CurrentGame.Length == 0) return;
        Games[CurrentGame] = new GameProfile
        {
            Region = RectDef.From(Region),
            ExtraAreas = ExtraAreas.Select(Copy).ToList(),
        };
    }

    /// <summary>Başka oyuna geçer: o oyunun alanlarını yükler. Yeni oyunsa mevcut alanlarla başlar.</summary>
    public void SwitchGame(string name)
    {
        name = name.Trim();
        StoreCurrentGame();
        CurrentGame = name;
        GameName = name;
        if (name.Length > 0 && Games.TryGetValue(name, out var p))
        {
            Region = p.Region.Rect;
            ExtraAreas = p.ExtraAreas.Select(Copy).ToList();
            while (ExtraAreas.Count < 3) ExtraAreas.Add(new RectDef());
        }
        StoreCurrentGame();
    }

    public void DeleteGame(string name)
    {
        Games.Remove(name);
        if (string.Equals(CurrentGame, name, StringComparison.OrdinalIgnoreCase))
        {
            CurrentGame = "";
            GameName = "";
        }
    }

    [JsonIgnore]
    public Rectangle Region
    {
        get => new(RegionX, RegionY, RegionW, RegionH);
        set { RegionX = value.X; RegionY = value.Y; RegionW = value.Width; RegionH = value.Height; }
    }

    [JsonIgnore] public bool HasRegion => RegionW >= 10 && RegionH >= 10;

    public static readonly (string Id, string Name)[] Actions =
    {
        ("toggle", "Altyazıyı başlat / durdur"),
        ("area1", "Ek alan 1'i çevir"),
        ("area2", "Ek alan 2'yi çevir"),
        ("area3", "Ek alan 3'ü çevir"),
        ("free", "Serbest alan çiz ve çevir"),
    };

    static Dictionary<string, HotkeyDef> DefaultHotkeys() => new()
    {
        ["toggle"] = HotkeyDef.Of(2 | 4, Keys.D9),
        ["area1"] = HotkeyDef.Of(2 | 4, Keys.D1),
        ["area2"] = HotkeyDef.Of(2 | 4, Keys.D2),
        ["area3"] = HotkeyDef.Of(2 | 4, Keys.D3),
        ["free"] = HotkeyDef.Of(2 | 4, Keys.D5),
    };

    public HotkeyDef Hotkey(string id) => Hotkeys.TryGetValue(id, out var h) ? h : new HotkeyDef();

    public void ResetHotkeys() => Hotkeys = DefaultHotkeys();

    void Fix()
    {
        ExtraAreas ??= new();
        while (ExtraAreas.Count < 3) ExtraAreas.Add(new RectDef());
        Hotkeys ??= new();
        foreach (var (id, def) in DefaultHotkeys())
            if (!Hotkeys.ContainsKey(id)) Hotkeys[id] = def;
        if (Engine is not ("google" or "gemini")) Engine = "google";
        if (GeminiTier is not ("lite" or "flash" or "pro")) GeminiTier = "flash";
        Games = Games == null
            ? new Dictionary<string, GameProfile>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, GameProfile>(Games, StringComparer.OrdinalIgnoreCase);
        foreach (var g in Games.Values)
        {
            g.Region ??= new RectDef();
            g.ExtraAreas ??= new();
            while (g.ExtraAreas.Count < 3) g.ExtraAreas.Add(new RectDef());
        }
        CurrentGame ??= "";
        if (CurrentGame.Length > 0 && !Games.ContainsKey(CurrentGame)) CurrentGame = "";
        GameName = CurrentGame;
        if (SpeakerMode is not ("translate" or "keep" or "hide")) SpeakerMode = "translate";
        if (PositionMode is not ("cover" or "above" or "custom")) PositionMode = "cover";
        FontSize = Math.Clamp(FontSize, 12, 80);
        BgOpacity = Math.Clamp(BgOpacity, 0, 100);
        MaxWidthPercent = Math.Clamp(MaxWidthPercent, 30, 100);
        OutlineWidth = Math.Clamp(OutlineWidth, 0, 6);
    }

    public static string FolderPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnlikAltyazi");
    static string FilePath => Path.Combine(FolderPath, "ayarlar.json");

    public static Settings Load()
    {
        Settings s;
        try
        {
            s = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings()
                : new Settings();
        }
        catch { s = new Settings(); }
        s.Fix();
        return s;
    }

    public void Save()
    {
        StoreCurrentGame();
        try
        {
            Directory.CreateDirectory(FolderPath);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

static class Secret
{
    public static string Protect(string plain)
    {
        if (string.IsNullOrWhiteSpace(plain)) return "";
        try
        {
            var bytes = System.Security.Cryptography.ProtectedData.Protect(
                System.Text.Encoding.UTF8.GetBytes(plain.Trim()), null,
                System.Security.Cryptography.DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(bytes);
        }
        catch { return ""; }
    }

    public static string Unprotect(string enc)
    {
        if (string.IsNullOrEmpty(enc)) return "";
        try
        {
            var bytes = System.Security.Cryptography.ProtectedData.Unprotect(
                Convert.FromBase64String(enc), null,
                System.Security.Cryptography.DataProtectionScope.CurrentUser);
            return System.Text.Encoding.UTF8.GetString(bytes);
        }
        catch { return ""; }
    }
}
