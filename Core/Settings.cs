using System.Text.Json;
using System.Windows.Forms;

namespace KillClipper.Core;

public sealed class Settings
{
    public int PreSeconds { get; set; } = 25;
    public int PostSeconds { get; set; } = 5;
    public int Fps { get; set; } = 0;          // 0 = Bildwiederholrate des Monitors
    public int Height { get; set; } = 0;       // 0 = Originalauflösung
    public int Quality { get; set; } = 1;      // 0 Hoch, 1 Sehr hoch, 2 Maximal
    public bool Audio { get; set; } = true;
    public string Encoder { get; set; } = "h264_nvenc";

    public bool AutoDetect { get; set; } = true;
    public bool OnlyWhenFortnite { get; set; } = true;
    public int MinKills { get; set; } = 1;
    public int StreakWindow { get; set; } = 10;
    public string Keywords { get; set; } = "ELIMINIERT,ELIMINATED";
    // Bildschirmausschnitte in % des Hauptbildschirms: [x, y, Breite, Höhe]
    public double[] BannerRegion { get; set; } = { 30, 55, 40, 25 };
    public double[] MatsRegion { get; set; } = { 80, 72, 19, 18 };

    public bool Overlay { get; set; } = true;
    public bool OverlayMats { get; set; } = true;
    public int OverlayPos { get; set; } = 1;    // 0 links oben, 1 links Mitte, 2 rechts Mitte, 3 unten Mitte

    public Keys Hotkey { get; set; } = Keys.F8;
    public string ClipDir { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "KillClipper");

    public int EffectiveFps => Fps > 0 ? Fps : Math.Clamp(MonitorHz(), 30, 240);

    static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KillClipper", "settings.json");
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new();
            if (s.BannerRegion?.Length != 4) s.BannerRegion = new Settings().BannerRegion;
            if (s.MatsRegion?.Length != 4) s.MatsRegion = new Settings().MatsRegion;
            return s;
        }
        catch { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Opt));
    }

    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    public static int MonitorHz()
    {
        var dc = GetDC(IntPtr.Zero);
        try { int hz = GetDeviceCaps(dc, 116 /*VREFRESH*/); return hz > 1 ? hz : 60; }
        finally { ReleaseDC(IntPtr.Zero, dc); }
    }
}
