using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KillClipper.Core;

/// <summary>
/// Selbst-Update über GitHub-Releases (wie PennerX): neuestes Release abfragen, KillClipper.exe + .sha256 laden,
/// Prüfsumme vergleichen, laufende exe umbenennen (Windows erlaubt das), neue an ihren Platz, neu starten.
/// Ohne passende Prüfsumme wird nichts ersetzt.
/// </summary>
public static class Updater
{
    public const string Repo = "Masterman881/KillClipper";
    public const string Asset = "KillClipper.exe";
    public sealed record Info(Version Latest, string Title, string Notes, string ExeUrl, string ShaUrl, long Size, string Page);

    static readonly string[] AllowedHosts = { "github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com", "github-releases.githubusercontent.com" };

    public static Version Current
    {
        get
        {
            string v = System.Windows.Forms.Application.ProductVersion.Split('+')[0];
            return Version.TryParse(v, out var ver) ? ver : new Version(1, 0, 0);
        }
    }

    static HttpClient Client(TimeSpan timeout)
    {
        var h = new HttpClient { Timeout = timeout };
        h.DefaultRequestHeaders.UserAgent.ParseAdd($"KillClipper-Updater/{Current}");
        return h;
    }

    /// <returns>Infos zum neueren Release oder null, wenn aktuell / nicht erreichbar.</returns>
    public static async Task<Info> CheckAsync()
    {
        try
        {
            using var http = Client(TimeSpan.FromSeconds(10));
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            return Parse(doc.RootElement);
        }
        catch { return null; }
    }

    public static Info Parse(JsonElement root)
    {
        string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        var vm = Regex.Match(tag, @"\d+(\.\d+){1,3}");
        if (!vm.Success || !Version.TryParse(vm.Value, out var latest) || Norm(latest) <= Norm(Current)) return null;
        string exe = null, sha = null; long size = 0;
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            string n = a.GetProperty("name").GetString() ?? "", u = a.GetProperty("browser_download_url").GetString() ?? "";
            if (n.Equals(Asset, StringComparison.OrdinalIgnoreCase)) { exe = u; size = a.TryGetProperty("size", out var s) ? s.GetInt64() : 0; }
            else if (n.Equals(Asset + ".sha256", StringComparison.OrdinalIgnoreCase)) sha = u;
        }
        string notes = root.TryGetProperty("body", out var b) ? Regex.Replace(b.GetString() ?? "", @"[#*`]", "").Trim() : "";
        return new Info(latest, root.TryGetProperty("name", out var nm) ? nm.GetString() : tag, notes, exe, sha, size, $"https://github.com/{Repo}/releases/latest");
    }

    static bool Allowed(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && AllowedHosts.Any(h => u.Host.Equals(h, StringComparison.OrdinalIgnoreCase));

    /// <summary>Lädt die neue exe, prüft SHA-256, tauscht sie gegen die laufende und startet sie.</summary>
    public static async Task DownloadAndRestartAsync(Info info, IProgress<int> percent, Action shutdown)
    {
        if (info.ExeUrl == null || info.ShaUrl == null) throw new InvalidOperationException("Das Release enthält keine KillClipper.exe mit Prüfsumme.");
        if (!Allowed(info.ExeUrl) || !Allowed(info.ShaUrl)) throw new InvalidOperationException("Unerwartete Download-Adresse – Update abgebrochen.");
        using var http = Client(TimeSpan.FromMinutes(15));
        var hm = Regex.Match(await http.GetStringAsync(info.ShaUrl), @"\b[0-9a-fA-F]{64}\b");
        if (!hm.Success) throw new InvalidDataException("Prüfsummen-Datei ist ungültig.");

        string self = Environment.ProcessPath, dir = Path.GetDirectoryName(self), part = Path.Combine(dir, "KillClipper.exe.new");
        using (var resp = await http.GetAsync(info.ExeUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? info.Size;
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(part);
            using var sha = SHA256.Create();
            var buf = new byte[1 << 16];
            long done = 0; int read;
            while ((read = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, read));
                sha.TransformBlock(buf, 0, read, null, 0);
                done += read;
                if (total > 0) percent?.Report((int)(done * 100 / total));
            }
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            if (!Convert.ToHexString(sha.Hash).Equals(hm.Value, StringComparison.OrdinalIgnoreCase))
            {
                dst.Close(); File.Delete(part);
                throw new InvalidDataException("Prüfsumme stimmt nicht – Datei verworfen, nichts ersetzt.");
            }
        }
        string old = self + ".old";
        if (File.Exists(old)) File.Delete(old);
        File.Move(self, old);          // laufende exe darf umbenannt werden
        File.Move(part, self);
        shutdown();                    // Aufnahme (ffmpeg) sauber beenden, bevor die neue Version startet
        Process.Start(new ProcessStartInfo(self, "--updated") { UseShellExecute = false });
        Environment.Exit(0);
    }

    /// <summary>Beim Start: Reste eines Updates entfernen.</summary>
    public static void Cleanup()
    {
        try { var old = Environment.ProcessPath + ".old"; if (File.Exists(old)) File.Delete(old); } catch { }
    }

    static Version Norm(Version v) => new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build), Math.Max(0, v.Revision));
}
