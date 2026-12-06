using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using D = System.Drawing;

namespace KillClipper.Core;

/// <summary>
/// Selbsttest ohne sichtbares Fenster: Texterkennung (Banner, Mats), Serienlogik, Replay-Buffer mit Testbild,
/// echte Bildschirmaufnahme, Oberfläche + Overlay offscreen als PNG.
/// </summary>
public static class SelfTest
{
    public static int Run(string reportPath)
    {
        var log = new List<string>();
        bool ok = true;
        void T(bool pass, string what) { log.Add((pass ? "OK     " : "FEHLER ") + what); ok &= pass; }

        try
        {
            // 1. Banner-Erkennung
            foreach (var (text, expect) in new[] { ("DU HAST GEGNER123 ELIMINIERT", true), ("ELIMINATED xXProGamerXx", true), ("SAMMLE MATERIAL", false) })
            {
                using var bmp = Render(text, 1000, 160, 40);
                string got = KillDetector.ReadTextAsync(bmp).GetAwaiter().GetResult();
                T(KillDetector.IsKill(got, new Settings().Keywords) == expect, $"Banner \"{text}\" gelesen als \"{got}\" → erwartet Kill={expect}");
            }

            // 2. Mats: kleine Ziffern wie in der Fortnite-Anzeige
            using (var bmp = Render("999   420   150", 260, 40, 15))
            {
                string got = KillDetector.ReadTextAsync(bmp).GetAwaiter().GetResult();
                var m = KillDetector.ParseMats(got);
                T(m != null && m.SequenceEqual(new[] { 999, 420, 150 }), $"Mats klein gelesen als \"{got}\" → {(m == null ? "nichts" : string.Join("/", m))}");
            }
            T(KillDetector.ParseMats("Holz 1O5 Stein 30") == null, "Weniger als drei Zahlen → keine Mats");

            // 3. Serien
            var s = new Settings { PreSeconds = 25, PostSeconds = 5, StreakWindow = 10, MinKills = 2 };
            var k = new KillTracker();
            var t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            T(k.Register(t0), "Kill 1 gezählt");
            T(!k.Register(t0.AddSeconds(1)), "Gleicher Banner 1 s später nicht doppelt gezählt");
            T(k.Register(t0.AddSeconds(4)) && k.Streak == 2, "Kill 2 gezählt, Serie = 2");
            T(k.Poll(t0.AddSeconds(10), s) == null, "Serie läuft noch (Fenster 10 s)");
            var r = k.Poll(t0.AddSeconds(15), s);
            T(r is { kills: 2 } && r.Value.from == t0.AddSeconds(-25) && r.Value.to == t0.AddSeconds(9), $"Doppel-Kill → ein Clip -25 s … +9 s ({r})");
            k.Register(t0.AddSeconds(40));
            T(k.Poll(t0.AddSeconds(60), s) == null, "Einzel-Kill bei Mindestzahl 2 → kein Clip");
            T(ClipInfo.TitleFromFile("x_2er-Serie.mp4") == "Doppel-Kill" && ClipInfo.TitleFromFile("x_Manuell.mp4") == "Manueller Clip", "Clip-Titel aus Dateiname");

            // 4. Replay-Buffer mit Testbild: 8 s aufnehmen, die letzten 5 s speichern
            var rs = new Settings { PreSeconds = 4, PostSeconds = 1, Fps = 30, Quality = 0, Audio = true };
            string outPath = Path.Combine(Path.GetTempPath(), "KillClipper", "selftest_clip.mp4");
            if (File.Exists(outPath)) File.Delete(outPath);
            using (var rec = new Recorder(rs) { TestVideoInput = "-re -f lavfi -i testsrc2=size=640x360:rate=30" })
            {
                rec.Start();
                Thread.Sleep(8000);
                T(rec.Running, "ffmpeg-Puffer läuft " + rec.LastError);
                var now = DateTime.UtcNow;
                double len = rec.SaveClipAsync(now.AddSeconds(-5), now, outPath).GetAwaiter().GetResult();
                string probe = Probe(outPath, "stream=codec_type:format=duration");
                double dur = double.Parse(probe.Split('\n').Last(l => l.Contains('.')).Trim(), System.Globalization.CultureInfo.InvariantCulture);
                T(dur is > 3.5 and < 7.5, $"Clip gespeichert, Länge {dur:0.00} s (Puffer {len:0.00} s)");
                T(probe.Contains("video") && probe.Contains("audio"), "Clip hat Bild- und Tonspur");
            }

            // 5. Echte Bildschirmaufnahme mit Standard-Einstellungen (Monitor-Hz, Original, „Sehr hoch“); Datei danach gelöscht
            string scr = Path.Combine(Path.GetTempPath(), "KillClipper", "selftest_screen.mp4");
            var ds = new Settings { PreSeconds = 3, PostSeconds = 0 };
            using (var rec = new Recorder(ds))
            {
                rec.Start();
                Thread.Sleep(6000);
                var now = DateTime.UtcNow;
                rec.SaveClipAsync(now.AddSeconds(-4), now, scr).GetAwaiter().GetResult();
                string probe = Probe(scr, "stream=codec_type,width,height,r_frame_rate,profile");
                T(probe.Contains("video") && probe.Contains("audio"), $"Bildschirmaufnahme → MP4 ({new FileInfo(scr).Length / 1024} KB, Ziel {ds.EffectiveFps} fps): {probe.Replace('\n', ' ').Trim()} {rec.LastError}");
                T(probe.Contains($"{ds.EffectiveFps}/1"), $"Bildrate = Monitor ({ds.EffectiveFps} Hz)");
                File.Delete(scr);
            }

            // 6. Update-Erkennung mit gespieltem GitHub-Release (kein Netz nötig)
            string json = "{\"tag_name\":\"v99.0.0\",\"name\":\"KillClipper 99\",\"body\":\"## Neu\",\"assets\":[{\"name\":\"KillClipper.exe\",\"browser_download_url\":\"https://github.com/x/y/releases/download/v99.0.0/KillClipper.exe\",\"size\":5},{\"name\":\"KillClipper.exe.sha256\",\"browser_download_url\":\"https://github.com/x/y/releases/download/v99.0.0/KillClipper.exe.sha256\"}]}";
            var up = Updater.Parse(System.Text.Json.JsonDocument.Parse(json).RootElement);
            T(up != null && up.Latest.Major == 99 && up.ExeUrl.EndsWith("KillClipper.exe") && up.ShaUrl.EndsWith(".sha256"), "Update-Release erkannt (exe + Prüfsumme)");
            T(Updater.Parse(System.Text.Json.JsonDocument.Parse(json.Replace("v99.0.0", "v0.0.1")).RootElement) == null, "Ältere Version → kein Update");

            // 7. Start-Animation: einzelne Bilder rendern
            string outDir = Path.GetDirectoryName(Path.GetFullPath(reportPath));
            foreach (double ts in new[] { 0.4, 0.95, 1.7 })
            {
                using var frame = KillClipper.UI.SplashScreen.RenderFrame(ts);
                string png = Path.Combine(outDir, $"splash_{ts:0.00}.png".Replace(',', '.'));
                using var bg = new D.Bitmap(frame.Width, frame.Height);
                using (var g = D.Graphics.FromImage(bg)) { g.Clear(D.Color.FromArgb(60, 70, 85)); g.DrawImage(frame, 0, 0); }
                bg.Save(png);
                T(File.Exists(png), "Start-Animation gerendert: " + png);
            }

            // 8. Oberfläche offscreen rendern (Fenster weit außerhalb des Bildschirms, keine Aufnahme)
            MainForm.Snapshot = true;
            var engine = new Engine();
            using (var w = new MainForm(engine) { StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new D.Point(-20000, -20000), ShowInTaskbar = false })
            {
                w.Show();
                foreach (var page in new[] { "Clips", "Aufnahme", "Erkennung", "Overlay", "Info" })
                {
                    w.Navigate(page);
                    var until = DateTime.Now.AddMilliseconds(page == "Clips" ? 2500 : 300);   // Clips: Vorschaubilder laden lassen
                    while (DateTime.Now < until) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(15); }
                    using var shot = new D.Bitmap(w.Width, w.Height);
                    w.DrawToBitmap(shot, new D.Rectangle(0, 0, w.Width, w.Height));
                    string png = Path.Combine(outDir, $"ui_{page}.png");
                    shot.Save(png);
                    T(File.Exists(png), "Seite gerendert: " + png);
                }
            }
            engine.Tracker.Register(DateTime.UtcNow);
            engine.Tracker.Register(DateTime.UtcNow.AddSeconds(3));
            engine.Mats = new[] { 999, 420, 150 };
            var ov = new Overlay(engine);
            ov.Refresh();
            string opng = Path.Combine(outDir, "ui_overlay_ingame.png");
            SavePng((FrameworkElement)ov.Content, opng, Overlay.Brush("#4A6B3A"));
            T(File.Exists(opng), "Overlay gerendert: " + opng);
        }
        catch (Exception e) { T(false, "Ausnahme: " + e); }

        log.Add(ok ? "ALLE TESTS BESTANDEN" : "TESTS FEHLGESCHLAGEN");
        File.WriteAllLines(reportPath, log);
        return ok ? 0 : 1;
    }

    static D.Bitmap Render(string text, int w, int h, float size)
    {
        var bmp = new D.Bitmap(w, h);
        using var g = D.Graphics.FromImage(bmp);
        g.Clear(D.Color.FromArgb(40, 60, 90));
        g.TextRenderingHint = D.Text.TextRenderingHint.AntiAliasGridFit;
        using var f = new D.Font("Arial", size, D.FontStyle.Bold);
        g.DrawString(text, f, D.Brushes.White, 8, (h - size * 1.5f) / 2);
        return bmp;
    }

    static void Pump(int ms)
    {
        var end = DateTime.Now.AddMilliseconds(ms);
        while (DateTime.Now < end)
        {
            var f = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => f.Continue = false);
            Dispatcher.PushFrame(f);
            Thread.Sleep(15);
        }
    }

    static void SavePng(FrameworkElement el, string path, Brush background)
    {
        if (el.ActualWidth == 0) { el.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); el.Arrange(new Rect(el.DesiredSize)); el.UpdateLayout(); }
        int w = (int)Math.Ceiling(el.ActualWidth), h = (int)Math.Ceiling(el.ActualHeight);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            if (background != null) dc.DrawRectangle(background, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(el), null, new Rect(0, 0, w, h));
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    static string Probe(string file, string entries)
    {
        string ffprobe = Path.Combine(Path.GetDirectoryName(Recorder.Ffmpeg), "ffprobe.exe");
        using var p = Process.Start(new ProcessStartInfo(ffprobe, $"-v error -show_entries {entries} -of csv=p=0 \"{file}\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
        string o = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return o;
    }
}
