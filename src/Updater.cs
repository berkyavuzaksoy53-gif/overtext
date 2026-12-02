using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace AnlikAltyazi;

/// <summary>
/// GitHub "Releases" sayfasından yeni sürümü bulur, kurulum dosyasını indirir ve sessizce kurar.
/// Sürüm etiketi "v1.4.0" biçiminde, kurulum dosyası "Overtext-Kurulum-*.exe" adında olmalıdır.
/// </summary>
public sealed class Updater
{
    /// <summary>Sürümlerin yayınlandığı GitHub deposu (herkese açık olmalı).</summary>
    public const string Repo = "berkyavuzaksoy53-gif/overtext";

    public static Version Current { get; } =
        typeof(Updater).Assembly.GetName().Version ?? new Version(1, 0, 0);

    public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Math.Max(0, Current.Build)}";

    // Sürüm numarasından SONRA oluşturulmalı (User-Agent onu kullanıyor)
    static readonly HttpClient Http = CreateClient();

    public string? LatestVersion { get; private set; }
    public string LatestNotes { get; private set; } = "";
    public bool Available { get; private set; }
    public bool Checking { get; private set; }
    public string Status { get; private set; } = "";
    public bool StatusError { get; private set; }
    public int? Progress { get; private set; }
    public DateTime? LastCheck { get; private set; }

    string? assetUrl;
    long assetSize;

    /// <summary>Durum değişti (arayüzü güncellemek için).</summary>
    public event Action? Changed;

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Overtext/" + CurrentText);
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    static Version? ParseVersion(string tag)
    {
        tag = tag.Trim().TrimStart('v', 'V');
        int dash = tag.IndexOfAny(new[] { '-', '+', ' ' });
        if (dash > 0) tag = tag[..dash];
        return Version.TryParse(tag.Count(c => c == '.') == 0 ? tag + ".0" : tag, out var v) ? v : null;
    }

    static int Compare(Version a, Version b) =>
        new Version(a.Major, a.Minor, Math.Max(0, a.Build)).CompareTo(new Version(b.Major, b.Minor, Math.Max(0, b.Build)));

    public async Task CheckAsync(bool manual)
    {
        if (Checking || Progress != null) return;
        Checking = true;
        Status = "Güncellemeler denetleniyor…";
        StatusError = false;
        Changed?.Invoke();
        try
        {
            using var resp = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                Available = false;
                Status = "Henüz yayınlanmış bir sürüm bulunamadı (ya da depo herkese açık değil).";
                StatusError = manual;
                return;
            }
            resp.EnsureSuccessStatusCode();
            ApplyRelease(await resp.Content.ReadAsStringAsync());
            LastCheck = DateTime.Now;
        }
        catch (Exception ex)
        {
            Status = "Güncelleme denetlenemedi: " + ex.Message;
            StatusError = manual;
        }
        finally
        {
            Checking = false;
            Changed?.Invoke();
        }
    }

    /// <summary>GitHub "latest release" yanıtını okur ve durumu günceller.</summary>
    public void ApplyRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        var latest = ParseVersion(tag) ?? throw new InvalidOperationException("Sürüm etiketi anlaşılamadı: " + tag);

        assetUrl = null;
        assetSize = 0;
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            if (name.StartsWith("Overtext-Kurulum", StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                assetUrl = a.GetProperty("browser_download_url").GetString();
                assetSize = a.GetProperty("size").GetInt64();
                break;
            }
        }

        LatestVersion = $"{latest.Major}.{latest.Minor}.{Math.Max(0, latest.Build)}";
        LatestNotes = root.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
        bool newer = Compare(latest, Current) > 0;
        Available = newer && assetUrl != null;
        Status = Available ? $"Yeni sürüm hazır: {LatestVersion}"
               : newer ? $"Sürüm {LatestVersion} yayınlanmış ama kurulum dosyası eklenmemiş."
               : "Overtext güncel.";
        StatusError = false;
    }

    /// <summary>Kurulum dosyasını indirir, sessizce kurar. Başarılıysa true döner (uygulama kapanmalı).</summary>
    public async Task<bool> DownloadAndInstallAsync()
    {
        if (!Available || assetUrl == null || Progress != null) return false;
        var path = Path.Combine(Path.GetTempPath(), $"Overtext-Kurulum-{LatestVersion}.exe");
        try
        {
            Progress = 0;
            Status = "İndiriliyor…";
            StatusError = false;
            Changed?.Invoke();

            using (var resp = await Http.GetAsync(assetUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? assetSize;
                await using var src = await resp.Content.ReadAsStreamAsync();
                await using var dst = File.Create(path);
                var buf = new byte[81920];
                long done = 0;
                int lastPct = -1;
                int n;
                while ((n = await src.ReadAsync(buf)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n));
                    done += n;
                    int pct = total > 0 ? (int)(done * 100 / total) : 0;
                    if (pct != lastPct) { lastPct = pct; Progress = pct; Changed?.Invoke(); }
                }
                if (assetSize > 0 && done != assetSize)
                    throw new InvalidOperationException("İndirilen dosya eksik.");
            }

            Status = "Kuruluyor… Overtext birazdan yeniden açılacak.";
            Progress = 100;
            Changed?.Invoke();

            var args = "/S";
            var dir = InstallDir();
            if (dir != null) args += " /D=" + dir;   // NSIS: /D en sonda ve tırnaksız olmalı
            Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            Progress = null;
            Status = "Güncelleme yapılamadı: " + ex.Message;
            StatusError = true;
            Changed?.Invoke();
            try { if (File.Exists(path)) File.Delete(path); } catch { }
            return false;
        }
    }

    /// <summary>Kurulumun yaptığı klasör (kayıt defterinden); yoksa programın çalıştığı klasör.</summary>
    static string? InstallDir()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Overtext");
            if (key?.GetValue("InstallDir") is string s && Directory.Exists(s)) return s;
        }
        catch { }
        return null;
    }

    /// <summary>Program kurulum klasöründen değil de elle bir yerden mi çalışıyor?</summary>
    public static bool RunningOutsideInstall()
    {
        var dir = InstallDir();
        var exeDir = Path.GetDirectoryName(Environment.ProcessPath ?? "");
        return dir == null || !string.Equals(Path.GetFullPath(dir).TrimEnd('\\'),
            Path.GetFullPath(exeDir ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }
}
