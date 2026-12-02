using System.Text.RegularExpressions;

namespace AnlikAltyazi;

/// <summary>
/// Sözlük: "İngilizce = Türkçe" satırları, çeviriden önce uygulanır.
/// Genel sözlük tüm oyunlarda, oyun sözlüğü yalnızca o oyunda geçerlidir (aynı kelimede oyun sözlüğü kazanır).
/// </summary>
public sealed class Glossary
{
    const string DefaultGeneral =
        "# GENEL SÖZLÜK (tüm oyunlarda geçerli)\n" +
        "# Her satıra: İngilizce = Türkçe\n" +
        "# Bu kelimeler çeviriden önce değiştirilir. '#' ile başlayan satırlar dikkate alınmaz.\n" +
        "#\n" +
        "# Örnekler (kullanmak için baştaki # işaretini silin):\n" +
        "# Health Potion = Can İksiri\n" +
        "# Stamina = Dayanıklılık\n";

    static string DefaultGame(string game) =>
        $"# {game.ToUpperInvariant()} SÖZLÜĞÜ (yalnızca bu oyunda geçerli)\n" +
        "# Her satıra: İngilizce = Türkçe\n" +
        "# İsimlerin çevrilmemesi için iki tarafa aynısını yazın.\n" +
        "#\n" +
        "# Örnekler:\n" +
        "# Stranger = Yabancı\n" +
        "# Don = Don\n";

    List<(Regex Rx, string To)> rules = new();
    Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);

    public string GeneralText { get; private set; } = DefaultGeneral;
    public string GameText { get; private set; } = "";
    public string Game { get; private set; } = "";
    public int Count => rules.Count;

    static string GeneralPath => Path.Combine(Settings.FolderPath, "sozluk.txt");

    static string GamePath(string game)
    {
        var safe = string.Concat(game.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        return Path.Combine(Settings.FolderPath, "sozlukler", safe + ".txt");
    }

    public static Glossary Load(string game)
    {
        var g = new Glossary();
        try { if (File.Exists(GeneralPath)) g.GeneralText = File.ReadAllText(GeneralPath); } catch { }
        g.LoadGame(game);
        return g;
    }

    /// <summary>Oyun değişti: o oyunun sözlüğünü yükle.</summary>
    public void LoadGame(string game)
    {
        Game = game.Trim();
        GameText = "";
        if (Game.Length > 0)
        {
            GameText = DefaultGame(Game);
            try { if (File.Exists(GamePath(Game))) GameText = File.ReadAllText(GamePath(Game)); } catch { }
        }
        Rebuild();
    }

    public void SaveGeneral(string raw)
    {
        GeneralText = raw;
        Write(GeneralPath, raw);
        Rebuild();
    }

    public void SaveGame(string raw)
    {
        if (Game.Length == 0) return;
        GameText = raw;
        Write(GamePath(Game), raw);
        Rebuild();
    }

    public static void DeleteGameFile(string game)
    {
        try { if (File.Exists(GamePath(game))) File.Delete(GamePath(game)); } catch { }
    }

    static void Write(string path, string raw)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, raw);
        }
        catch { }
    }

    static IEnumerable<(string From, string To)> Parse(string raw)
    {
        foreach (var line in raw.Split('\n'))
        {
            var t = line.Trim();
            if (t.Length == 0 || t.StartsWith('#')) continue;
            int eq = t.IndexOf('=');
            if (eq <= 0) continue;
            var from = t[..eq].Trim();
            var to = t[(eq + 1)..].Trim();
            if (from.Length > 0) yield return (from, to);
        }
    }

    void Rebuild()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (f, t) in Parse(GeneralText)) map[f] = t;
        foreach (var (f, t) in Parse(GameText)) map[f] = t;   // oyun sözlüğü genel sözlüğü ezer
        names = map;
        rules = map
            .OrderByDescending(x => x.Key.Length)
            .Select(x => (new Regex(@"(?<![\p{L}\p{N}])" + Regex.Escape(x.Key) + @"(?![\p{L}\p{N}])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), x.Value))
            .ToList();
    }

    public string Apply(string text)
    {
        foreach (var (rx, to) in rules) text = rx.Replace(text, to);
        return text;
    }

    public string MapName(string name) => names.TryGetValue(name.Trim(), out var v) ? v : name;

    public bool TryMapName(string name, out string mapped) => names.TryGetValue(name.Trim(), out mapped!);
}
