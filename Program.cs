using System.Windows.Forms;

namespace KillClipper;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);   // sonst stimmen Bildschirmkoordinaten (Erkennung, Overlay) bei Skalierung nicht
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        int i = Array.IndexOf(args, "--selftest");
        if (i >= 0) return Core.SelfTest.Run(i + 1 < args.Length ? args[i + 1] : "selftest.txt");

        Core.Updater.Cleanup();
        using var single = new Mutex(true, "KillClipper.SingleInstance", out bool first);
        if (!first)
        {
            // nach einem Update startet die neue Version, während die alte noch beendet → kurz warten
            bool got;
            try { got = args.Contains("--updated") && single.WaitOne(10000); } catch (AbandonedMutexException) { got = true; }
            if (!got) { MessageBox.Show("KillClipper läuft schon.", "KillClipper"); return 0; }
        }

        if (Core.Recorder.Ffmpeg == null && OfferFfmpeg()) return 0;

        using (var splash = new UI.SplashScreen()) splash.RunBlocking();
        var engine = new Core.Engine();
        Application.Run(new MainForm(engine));
        return 0;
    }

    /// <summary>ffmpeg fehlt: anbieten, es über winget zu installieren. true = KillClipper danach beenden.</summary>
    static bool OfferFfmpeg()
    {
        if (MessageBox.Show("KillClipper braucht ffmpeg für die Aufnahme. Jetzt über winget installieren?\n\n(Danach KillClipper neu starten.)",
                "KillClipper", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return false;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("winget", "install --id Gyan.FFmpeg -e") { UseShellExecute = true });
        return true;
    }
}
