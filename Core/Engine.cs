using System.Windows.Forms;

namespace KillClipper.Core;

/// <summary>Hält Aufnahme, Erkennung, Hotkey und Zähler zusammen. Fenster und Overlay hören nur auf Changed/Message.</summary>
public sealed class Engine : IDisposable
{
    public readonly Settings S = Settings.Load();
    public readonly KillTracker Tracker = new();
    public int Clips { get; private set; }
    public int[] Mats { get; internal set; }
    public string LastBannerText { get; private set; } = "";
    public bool Recording => rec?.Running == true;
    public event Action Changed;
    public event Action<string, bool> Message;   // Text, true = Clip gespeichert
    public event Action<string> ClipSaved;

    Recorder rec;
    CancellationTokenSource scan;
    readonly HotkeyWindow hotkey;
    readonly SynchronizationContext ui = new WindowsFormsSynchronizationContext();   // Ereignisse immer auf dem UI-Thread

    public Engine() => hotkey = new HotkeyWindow(() => _ = ClipNow());

    public void Start()
    {
        try
        {
            rec = new Recorder(S);
            rec.Start();
            if (!hotkey.Register(S.Hotkey)) Say($"Taste {S.Hotkey} ist schon von einem anderen Programm belegt.");
            scan = new();
            var ct = scan.Token;
            Task.Run(() => ScanLoop(ct));
        }
        catch (Exception e) { rec?.Dispose(); rec = null; Say(e.Message); }
        Fire(() => Changed?.Invoke());
    }

    public void Stop()
    {
        scan?.Cancel(); scan = null;
        hotkey.Unregister();
        rec?.Dispose(); rec = null;
        Fire(() => Changed?.Invoke());
    }

    public void Restart() { Stop(); Start(); }

    async Task ScanLoop(CancellationToken ct)
    {
        for (int i = 0; !ct.IsCancellationRequested; i++)
        {
            try { await Task.Delay(250, ct); } catch { break; }
            if (S.OnlyWhenFortnite && !KillDetector.FortniteInFront()) continue;
            try
            {
                if (S.AutoDetect)
                {
                    using var bmp = KillDetector.Capture(S.BannerRegion);
                    string text = await KillDetector.ReadTextAsync(bmp);
                    if (KillDetector.IsKill(text, S.Keywords))
                        ui.Post(_ => { LastBannerText = text; if (Tracker.Register(DateTime.UtcNow)) Fire(() => Changed?.Invoke()); }, null);
                }
                if (S.Overlay && S.OverlayMats && i % 4 == 0)   // Mats 1× pro Sekunde reicht
                {
                    using var bmp = KillDetector.Capture(S.MatsRegion);
                    var m = KillDetector.ParseMats(await KillDetector.ReadTextAsync(bmp));
                    if (m != null) ui.Post(_ => { Mats = m; Fire(() => Changed?.Invoke()); }, null);
                }
            }
            catch { }   // z. B. Bildschirm gesperrt – nächster Versuch gleich
        }
    }

    /// <summary>Vom UI-Timer aufgerufen: beendete Serien als Clip speichern, abgestürzte Aufnahme melden.</summary>
    public void Tick()
    {
        if (rec != null && !rec.Running) { Say("Aufnahme abgebrochen: " + rec.LastError); Stop(); }
        if (Tracker.Poll(DateTime.UtcNow, S) is { } c) _ = Save(c.from, c.to, c.kills);
    }

    public async Task ClipNow()
    {
        var to = DateTime.UtcNow;
        await Task.Delay(1300);   // laufende Sekunde fertig aufnehmen lassen, damit der Moment des Tastendrucks drin ist
        await Save(to.AddSeconds(-S.PreSeconds), to, 0);
    }

    async Task Save(DateTime from, DateTime to, int kills)
    {
        if (rec == null) { Say("Aufnahme läuft nicht."); return; }
        string file = Path.Combine(S.ClipDir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{ClipInfo.Tag(kills)}.mp4");
        try
        {
            await rec.SaveClipAsync(from, to, file);
            Clips++;
            Fire(() => Message?.Invoke(ClipInfo.Title(kills) + " gespeichert", true));
            Fire(() => ClipSaved?.Invoke(file));
        }
        catch (Exception e) { Say("Clip fehlgeschlagen: " + e.Message); }
        Fire(() => Changed?.Invoke());
    }

    void Say(string m) => Fire(() => Message?.Invoke(m, false));
    void Fire(Action a) => ui.Post(_ => a(), null);

    public void Dispose() { Stop(); hotkey.DestroyHandle(); }

    sealed class HotkeyWindow : NativeWindow
    {
        readonly Action onPress;
        bool on;
        public HotkeyWindow(Action onPress) { this.onPress = onPress; CreateHandle(new CreateParams()); }
        public bool Register(Keys k) { Unregister(); return on = RegisterHotKey(Handle, 1, 0x4000 /*MOD_NOREPEAT*/, (uint)k); }
        public void Unregister() { if (on) UnregisterHotKey(Handle, 1); on = false; }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 /*WM_HOTKEY*/) onPress();
            base.WndProc(ref m);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }
}

/// <summary>Dateiname ↔ Anzeige-Titel eines Clips.</summary>
public static class ClipInfo
{
    public static string Tag(int kills) => kills switch { 0 => "Manuell", 1 => "Kill", _ => $"{kills}er-Serie" };

    public static string Title(int kills) => kills switch { 0 => "Clip", 1 => "Kill", 2 => "Doppel-Kill", 3 => "Triple-Kill", _ => $"{kills}er-Serie" };

    public static string TitleFromFile(string path)
    {
        string tag = Path.GetFileNameWithoutExtension(path).Split('_').Last();
        return tag == "Manuell" ? "Manueller Clip" : tag == "Kill" ? "Kill"
             : int.TryParse(tag.Split('e')[0], out int n) ? Title(n) : tag;
    }
}

