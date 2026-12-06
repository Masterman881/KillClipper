using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace KillClipper.Core;

/// <summary>
/// Liest Eliminierungs-Banner und Materialanzeige per Windows-Texterkennung aus Bildschirmausschnitten.
/// Nur Pixel vom Bildschirm – kein Zugriff auf den Fortnite-Prozess (Easy Anti-Cheat bleibt unberührt).
/// </summary>
public static class KillDetector
{
    static readonly OcrEngine Engine = OcrEngine.TryCreateFromUserProfileLanguages();

    public static Rectangle ToPixels(double[] r)
    {
        var b = Screen.PrimaryScreen.Bounds;
        return new Rectangle(b.X + (int)(b.Width * r[0] / 100), b.Y + (int)(b.Height * r[1] / 100),
                             Math.Max(16, (int)(b.Width * r[2] / 100)), Math.Max(16, (int)(b.Height * r[3] / 100)));
    }

    public static Bitmap Capture(double[] region) => Capture(ToPixels(region));

    public static Bitmap Capture(Rectangle r)
    {
        var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(r.Location, Point.Empty, r.Size);
        return bmp;
    }

    public static async Task<string> ReadTextAsync(Bitmap bmp)
    {
        if (Engine == null) throw new InvalidOperationException("Windows-Texterkennung nicht verfügbar (Sprachpaket fehlt).");
        // kleine Ziffern (Mats) liest die Texterkennung vergrößert deutlich zuverlässiger
        using var big = bmp.Height < 160 ? Scale(bmp, 2) : null;
        using var ms = new MemoryStream();
        (big ?? bmp).Save(ms, ImageFormat.Bmp);
        ms.Position = 0;
        var dec = await BitmapDecoder.CreateAsync(ms.AsRandomAccessStream());
        using var sb = await dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        return (await Engine.RecognizeAsync(sb)).Text;
    }

    static Bitmap Scale(Bitmap src, int f)
    {
        var b = new Bitmap(src.Width * f, src.Height * f);
        using var g = Graphics.FromImage(b);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(src, 0, 0, b.Width, b.Height);
        return b;
    }

    public static bool IsKill(string text, string keywords)
    {
        string t = Norm(text);
        return keywords.Split(',').Select(Norm).Any(k => k.Length > 0 && t.Contains(k));
    }

    /// <summary>Holz, Stein, Metall – in der Reihenfolge, wie Fortnite sie anzeigt. null, wenn keine drei Zahlen lesbar sind.</summary>
    public static int[] ParseMats(string text)
    {
        // O neben Ziffern ist eine verlesene 0 („1O5“); in Wörtern bleibt es ein O
        var n = Regex.Matches(Regex.Replace(text, @"(?<=\d)[Oo]|[Oo](?=\d)", "0"), @"\d{1,4}").Select(m => int.Parse(m.Value)).Where(v => v <= 9999).ToArray();
        return n.Length >= 3 ? n[..3] : null;
    }

    // Texterkennung verwechselt gern I/L/1 und O/0 – beides gleich behandeln
    static string Norm(string s) => new(s.ToUpperInvariant().Where(char.IsLetterOrDigit)
        .Select(c => c is 'L' or '1' ? 'I' : c == '0' ? 'O' : c).ToArray());

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    public static bool FortniteInFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName.StartsWith("FortniteClient", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }
}
