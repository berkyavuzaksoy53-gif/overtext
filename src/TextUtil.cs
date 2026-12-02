using System.Text.RegularExpressions;

namespace AnlikAltyazi;

public sealed class SubtitleBlock
{
    public string? Speaker;
    public bool Dash;
    public string Text = "";
}

public static class TextUtil
{
    static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    // "JOHN: ...", "Dr. Smith: ...", "Scared civilian: ...", "[Anna] ...", OCR'nin ':' yerine okuduğu ';'
    static readonly Regex SpeakerRx = new(
        @"^(?:\[(?<n>[^\]]{1,30})\]\s*[:;]?|(?<n>\p{Lu}[\p{L}\p{N}'’.\-]*(?:\s[\p{L}\p{N}'’.\-]+){0,2})\s*[:：;](?=\s))\s*(?<t>.+)$",
        RegexOptions.Compiled);

    // "STRANGER Hey, you!"  (büyük harfli ad + iki nokta yok)
    static readonly Regex CapsSpeakerRx = new(
        @"^(?<n>\p{Lu}{3,}(?:\s(?:\p{Lu}{2,}|\d+)){0,2})\s+(?<t>(?=[\p{Lu}""'“‘¿¡(\[])(?=.*\p{Ll}).+)$",
        RegexOptions.Compiled);

    // Tek başına ad satırı: "Stranger", "Scared Civilian", "CIVILIAN 2", "Stranger:"
    static readonly Regex NameLineRx = new(
        @"^(?:\[(?<n>[^\]]{1,30})\]|(?<n>\p{Lu}[\p{L}'’.\-]*(?:\s(?:\p{Lu}[\p{L}'’.\-]*|\d+)){0,2}))\s*[:：;]?$",
        RegexOptions.Compiled);

    // Ad olamayacak yaygın İngilizce kelimeler (satırda biri varsa ad sayılmaz)
    static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "OK", "OKAY", "YES", "YEAH", "YEP", "NO", "NOPE", "HEY", "HI", "HELLO", "BYE", "GOODBYE", "WHAT", "WHY", "HOW", "WHO",
        "WHERE", "WHEN", "WHICH", "STOP", "WAIT", "HELP", "RUN", "GO", "GONE", "NOW", "THEN", "HERE", "THERE", "THE", "A", "AN",
        "AND", "BUT", "OR", "SO", "IF", "OF", "TO", "IN", "ON", "AT", "FOR", "WITH", "FROM", "UP", "DOWN", "OUT", "OFF", "OVER",
        "YOU", "YOUR", "YOU'RE", "I", "I'M", "I'LL", "I'VE", "I'D", "ME", "MY", "WE", "WE'RE", "US", "OUR", "HE", "SHE", "HIM",
        "HER", "HIS", "IT", "IT'S", "ITS", "THEY", "THEM", "THEIR", "THIS", "THAT", "THAT'S", "THESE", "THOSE", "IS", "ARE",
        "WAS", "WERE", "BE", "BEEN", "AM", "DO", "DOES", "DID", "DON'T", "DIDN'T", "CAN", "CAN'T", "WILL", "WON'T", "WOULD",
        "SHOULD", "COULD", "HAVE", "HAS", "HAD", "GET", "GOT", "LET", "LET'S", "COME", "LOOK", "LISTEN", "THANK", "THANKS",
        "PLEASE", "SORRY", "OH", "AH", "UH", "UM", "HUH", "WOW", "WELL", "RIGHT", "SURE", "FINE", "GOOD", "GREAT", "NICE",
        "DAMN", "SHIT", "FUCK", "HELL", "GOD", "JESUS", "JUST", "ALL", "NOT", "NEVER", "ALWAYS", "AGAIN", "STILL", "MORE",
        "MUCH", "VERY", "REALLY", "MAYBE", "ALRIGHT", "ENOUGH", "KEEP", "MOVE", "TAKE", "GIVE", "TELL", "SAY", "SAID", "KNOW",
        "THINK", "WANT", "NEED", "MAKE", "SEE", "HOLD", "DROP", "FOLLOW", "TRUST", "KILL", "SHOOT", "FIRE", "BACK", "AWAY",
        "QUICK", "QUICKLY", "CAREFUL", "QUIET", "SILENCE", "MISSION", "OBJECTIVE", "CHAPTER", "PRESS", "HOLD", "LOADING",
    };

    /// <summary>Tek bir OCR satırını temizler.</summary>
    public static string CleanLine(string s)
    {
        s = Spaces.Replace(s ?? "", " ").Trim();
        s = s.TrimStart('|', '_', '~', '•', '*', '=', '>', '<', '«', '»').Trim();
        s = s.TrimEnd('|', '_', '~', '•', '*', '=', '<', '>').Trim();
        return s;
    }

    /// <summary>Satır gerçekten yazı mı, yoksa görüntüdeki gürültü mü?</summary>
    public static bool IsMeaningful(string s)
    {
        int letters = 0, other = 0;
        foreach (var c in s)
        {
            if (char.IsWhiteSpace(c)) continue;
            if (char.IsLetter(c)) letters++; else other++;
        }
        return letters >= 2 && letters >= (letters + other) * 0.5;
    }

    /// <summary>Satırları konuşmacılara göre bloklara ayırır.</summary>
    public static List<SubtitleBlock> SplitSpeakers(IReadOnlyList<string> lines, bool separate, bool detectNameLines = true)
    {
        var blocks = new List<SubtitleBlock>();
        if (!separate)
        {
            blocks.Add(new SubtitleBlock { Text = string.Join(" ", lines) });
            return blocks;
        }

        // Ad cümlenin sonunda: ayrı son satır ("...news:" / "Stranger") ya da aynı satırın sonu ("...news: Stranger")
        string? trailingName = null;
        if (detectNameLines && lines.Count > 0)
        {
            var copy = lines.ToList();
            if (copy.Count >= 2 && EndsSentence(copy[^2]) && IsNameLine(copy[^1], out var tn))
            {
                trailingName = tn;
                copy.RemoveAt(copy.Count - 1);
            }
            else if (TryTrailingInlineName(copy[^1], out var rest, out var tn2))
            {
                trailingName = tn2;
                copy[^1] = rest;
            }
            if (trailingName != null) lines = copy;
        }

        SubtitleBlock? cur = null;
        string? pendingName = null;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            bool hasNext = i + 1 < lines.Count;

            // Ad kendi satırında, cümle alt satırda (alt satır yeni bir cümle gibi başlamalı)
            if (detectNameLines && hasNext && StartsNewSentence(lines[i + 1]) && IsNameLine(line, out var onlyName))
            {
                pendingName = onlyName;
                cur = null;
                continue;
            }

            if (TryInlineSpeaker(line, out var name, out var text))
            {
                cur = new SubtitleBlock { Speaker = name, Text = text };
                blocks.Add(cur);
            }
            else if (line.Length > 1 && (line[0] == '-' || line[0] == '–') && (char.IsWhiteSpace(line[1]) || char.IsLetter(line[1])))
            {
                cur = new SubtitleBlock { Speaker = pendingName, Dash = pendingName == null, Text = line[1..].Trim() };
                blocks.Add(cur);
            }
            else if (pendingName != null)
            {
                cur = new SubtitleBlock { Speaker = pendingName, Text = line };
                blocks.Add(cur);
            }
            else if (cur != null)
            {
                cur.Text += " " + line;
            }
            else
            {
                cur = new SubtitleBlock { Text = line };
                blocks.Add(cur);
            }
            pendingName = null;
        }

        if (trailingName != null)
        {
            if (blocks.Count > 0 && blocks.All(b => b.Speaker == null && !b.Dash))
                blocks = new List<SubtitleBlock> { new() { Speaker = trailingName, Text = string.Join(" ", blocks.Select(b => b.Text)) } };
            else if (blocks.FirstOrDefault(b => b.Speaker == null) is { } free)
                free.Speaker = trailingName;
        }
        return blocks;
    }

    // "...the great news: Stranger"  →  cümle + ad
    static readonly Regex TrailingNameRx = new(
        @"^(?<t>.*[.!?…:""”])\s+(?<n>\p{Lu}[\p{L}'’\-]*(?:\s\p{Lu}[\p{L}'’\-]*){0,2}|\p{Lu}{2,}(?:\s(?:\p{Lu}{2,}|\d+)){0,2})\s*:?$",
        RegexOptions.Compiled);

    static bool TryTrailingInlineName(string line, out string rest, out string name)
    {
        rest = name = "";
        var m = TrailingNameRx.Match(line);
        if (!m.Success) return false;
        var n = m.Groups["n"].Value.Trim();
        var t = m.Groups["t"].Value.Trim();
        if (n.Length < 2 || HasCommonWord(n) || t.Count(char.IsLetter) < 3) return false;
        rest = t;
        name = n;
        return true;
    }

    static bool EndsSentence(string s)
    {
        s = s.TrimEnd();
        return s.Length > 0 && ".!?…:\"”".Contains(s[^1]);
    }

    static bool TryInlineSpeaker(string line, out string name, out string text)
    {
        var m = SpeakerRx.Match(line);
        if (m.Success && m.Groups["t"].Value.Trim().Length > 0 && !HasCommonWord(m.Groups["n"].Value.Trim()))
        {
            name = m.Groups["n"].Value.Trim();
            text = m.Groups["t"].Value.Trim();
            return true;
        }
        m = CapsSpeakerRx.Match(line);
        if (m.Success)
        {
            var n = m.Groups["n"].Value.Trim();
            if (!HasCommonWord(n))
            {
                name = n;
                text = m.Groups["t"].Value.Trim();
                return true;
            }
        }
        name = text = "";
        return false;
    }

    static bool IsNameLine(string line, out string name)
    {
        name = "";
        if (line.Length > 32) return false;
        var m = NameLineRx.Match(line);
        if (!m.Success) return false;
        var n = m.Groups["n"].Value.Trim();
        bool explicitName = line.TrimEnd().EndsWith(':') || line.TrimStart().StartsWith('[') || IsAllCaps(n);
        // "Hey Enzo", "Come On", "Thank You" gibi satırlar ad değildir
        if (n.Length < 2 || HasCommonWord(n)) return false;
        // İki noktası olmayan, büyük harfle yazılmamış uzun satırlarda daha temkinli ol
        if (!explicitName && n.Split(' ').Length > 2) return false;
        name = n;
        return true;
    }

    static bool HasCommonWord(string s) =>
        s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(w => NotNames.Contains(w.Trim('.', ',', '\'', '’')));

    static bool IsAllCaps(string s) => s.Any(char.IsLetter) && !s.Any(char.IsLower);

    /// <summary>Satır yeni bir cümle gibi mi başlıyor? (büyük harf, tire, tırnak) — küçük harfle başlıyorsa önceki satırın devamıdır.</summary>
    static bool StartsNewSentence(string s)
    {
        s = s.TrimStart();
        if (s.Length == 0) return false;
        char c = s[0];
        return char.IsUpper(c) || char.IsDigit(c) || c is '-' or '–' or '"' or '“' or '\'' or '‘' or '¿' or '¡' or '(' or '[' or '.';
    }

    /// <summary>Cümle bitmiş gibi mi? (nokta, ünlem, soru işareti, tırnak...)</summary>
    public static bool LooksComplete(string s)
    {
        s = s.TrimEnd();
        return s.Length > 0 && ".!?…\"”’)]".Contains(s[^1]);
    }

    /// <summary>Karşılaştırma için: küçük harf, yalnız harf ve rakam.</summary>
    public static string Normalize(string s) =>
        new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// <summary>0..1 arası benzerlik (Levenshtein).</summary>
    public static double Similarity(string a, string b)
    {
        if (a == b) return 1;
        if (a.Length == 0 || b.Length == 0) return 0;
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, cur) = (cur, prev);
        }
        return 1.0 - (double)prev[b.Length] / Math.Max(a.Length, b.Length);
    }
}
