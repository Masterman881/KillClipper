using System.Diagnostics;
using System.Globalization;
using System.Windows.Forms;
using NAudio.Wave;

namespace KillClipper.Core;

/// <summary>
/// Replay-Buffer: ffmpeg nimmt den Bildschirm (Desktop Duplication, kein Eingriff ins Spiel) laufend in
/// 1-s-Stücke auf, NAudio hält den Systemsound im Speicher. SaveClipAsync setzt einen Zeitraum daraus zu MP4 zusammen.
/// </summary>
public sealed class Recorder : IDisposable
{
    public static string Ffmpeg = FindFfmpeg();
    readonly Settings s;
    readonly string dir = Path.Combine(Path.GetTempPath(), "KillClipper", "buffer");
    readonly List<(DateTime t, byte[] d)> chunks = new();
    Process ff;
    WasapiLoopbackCapture cap;
    WaveFormat fmt;
    string lastErr = "";

    public string TestVideoInput;          // Selbsttest: Testbild statt Bildschirm
    public bool Running => ff is { HasExited: false };
    public string LastError => lastErr;
    double KeepSeconds => s.PreSeconds + s.PostSeconds + KillTracker.MaxSpan + 15;

    public Recorder(Settings s) => this.s = s;

    public void Start()
    {
        if (Ffmpeg == null) throw new InvalidOperationException("ffmpeg nicht gefunden. Installieren: winget install Gyan.FFmpeg");
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir)) File.Delete(f);

        ff = Launch(s.Encoder);
        if (ff.WaitForExit(2000) && s.Encoder != "libx264")
            ff = Launch("libx264");   // keine NVIDIA-Karte / NVENC belegt → CPU-Encoder
        if (ff.HasExited) throw new InvalidOperationException("Aufnahme startet nicht: " + lastErr);

        if (s.Audio)
        {
            try
            {
                cap = new WasapiLoopbackCapture();
                fmt = cap.WaveFormat;
                cap.DataAvailable += OnAudio;
                cap.StartRecording();
            }
            catch (Exception e) { cap = null; lastErr = "Ton aus: " + e.Message; }
        }
    }

    Process Launch(string enc)
    {
        string input;
        int fps = TestVideoInput != null ? s.Fps : s.EffectiveFps;
        if (TestVideoInput != null) input = TestVideoInput;
        else
        {
            // GPU-Frames gehen direkt an NVENC; nur bei Skalierung oder CPU-Encoder in den Arbeitsspeicher kopieren
            bool scale = s.Height > 0 && Screen.PrimaryScreen.Bounds.Height > s.Height;
            string f = $"ddagrab=output_idx=0:framerate={fps}:draw_mouse=0";
            if (enc != "h264_nvenc" || scale)
                f += ",hwdownload,format=bgra" + (scale ? $",scale=-2:{s.Height}:flags=lanczos" : "") + ",format=yuv420p";
            input = $"-filter_complex \"{f}\"";
        }
        int wrap = (int)KeepSeconds + 10;
        // Qualitätsgesteuert (konstante Bildqualität statt fester Bitrate); Obergrenze schützt Platte und Puffer
        var (cq, max) = s.Quality switch { 0 => (23, 30), 2 => (16, 90), _ => (19, 60) };
        string encArgs = enc == "h264_nvenc"
            ? $"-preset p6 -tune hq -rc vbr -cq {cq} -b:v 0 -maxrate {max}M -bufsize {max * 2}M -spatial-aq 1 -temporal-aq 1 -bf 3 -profile:v high"
            : $"-preset veryfast -crf {cq} -maxrate {max}M -bufsize {max * 2}M";
        string args = $"-hide_banner -loglevel error -y {input} -c:v {enc} {encArgs} -g {fps * 2} -force_key_frames \"expr:gte(t,n_forced)\" " +   // Schnittpunkt jede Sekunde, auch wenn das Spiel weniger Bilder liefert
                      $"-f segment -segment_time 1 -segment_wrap {wrap} -segment_list \"{dir}\\list.csv\" -segment_list_type csv " +
                      $"-segment_list_size {wrap - 5} -reset_timestamps 1 \"{dir}\\seg%03d.ts\"";
        var p = new Process { StartInfo = new(Ffmpeg, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true } };
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) lastErr = e.Data; };
        p.Start();
        p.BeginErrorReadLine();
        return p;
    }

    void OnAudio(object sender, WaveInEventArgs e)
    {
        var now = DateTime.UtcNow;
        var d = e.Buffer[..e.BytesRecorded];
        lock (chunks)
        {
            chunks.Add((now - TimeSpan.FromSeconds((double)d.Length / fmt.AverageBytesPerSecond), d));
            while (chunks.Count > 0 && (now - chunks[0].t).TotalSeconds > KeepSeconds) chunks.RemoveAt(0);
        }
    }

    /// <summary>Speichert den Zeitraum [from, to] (UTC, Wanduhr) als MP4. Gibt die Länge in Sekunden zurück.</summary>
    public async Task<double> SaveClipAsync(DateTime from, DateTime to, string outPath)
    {
        // list.csv: "segNNN.ts,start,ende" in Stream-Zeit; die Änderungszeit des letzten (geschlossenen) Stücks verankert die Wanduhr
        var segs = ReadList();
        if (segs.Count == 0) throw new InvalidOperationException("Noch nichts im Puffer.");
        var last = segs[^1];
        DateTime zero = File.GetLastWriteTimeUtc(last.file) - TimeSpan.FromSeconds(last.end);
        double f = (from - zero).TotalSeconds, t = (to - zero).TotalSeconds;
        var sel = segs.Where(x => x.end > f && x.start < t).ToList();
        if (sel.Count == 0) sel = segs.TakeLast(1).ToList();

        string work = Path.Combine(Path.GetTempPath(), "KillClipper", "clip_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);
        try
        {
            string list = Path.Combine(work, "list.txt");
            File.WriteAllLines(list, sel.Select(x => $"file '{x.file.Replace("'", "'\\''")}'"));
            double len = sel[^1].end - sel[0].start;
            string audio = "";
            if (cap != null)
            {
                string wav = Path.Combine(work, "a.wav");
                WriteAudio(wav, zero + TimeSpan.FromSeconds(sel[0].start), len);
                audio = $"-i \"{wav}\" -map 0:v -map 1:a -c:a aac -b:a 192k -shortest";
            }
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            await RunFfmpeg($"-hide_banner -loglevel error -y -f concat -safe 0 -i \"{list}\" {audio} -c:v copy -movflags +faststart \"{outPath}\"");
            return len;
        }
        finally { try { Directory.Delete(work, true); } catch { } }
    }

    List<(string file, double start, double end)> ReadList()
    {
        string csv = Path.Combine(dir, "list.csv");
        for (int i = 0; ; i++)
        {
            try
            {
                using var fs = new FileStream(csv, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return new StreamReader(fs).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(l => l.Split(','))
                    .Where(p => p.Length >= 3)
                    .Select(p => (Path.Combine(dir, p[0]), double.Parse(p[1], CultureInfo.InvariantCulture), double.Parse(p[2], CultureInfo.InvariantCulture)))
                    .ToList();
            }
            catch (FileNotFoundException) { return new(); }
            catch (IOException) when (i < 10) { Thread.Sleep(30); }   // ffmpeg schreibt die Liste gerade neu
        }
    }

    void WriteAudio(string path, DateTime from, double seconds)
    {
        int ba = fmt.BlockAlign;
        var buf = new byte[(long)(seconds * fmt.SampleRate) * ba];   // Stille, wo Windows keinen Ton geliefert hat
        lock (chunks)
            foreach (var (t, d) in chunks)
            {
                long off = (long)Math.Round((t - from).TotalSeconds * fmt.SampleRate) * ba;
                long a = Math.Max(0, -off), b = Math.Min(d.Length, buf.Length - off);
                if (b > a) Array.Copy(d, a, buf, off + a, b - a);
            }
        using var w = new WaveFileWriter(path, fmt);
        w.Write(buf, 0, buf.Length);
    }

    public static async Task RunFfmpeg(string args)
    {
        using var p = Process.Start(new ProcessStartInfo(Ffmpeg, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true });
        string err = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg: " + err.Trim());
    }

    static string FindFfmpeg()
    {
        string local = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        if (File.Exists(local)) return local;
        foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            try { var f = Path.Combine(d.Trim(), "ffmpeg.exe"); if (File.Exists(f)) return f; } catch { }
        return null;
    }

    public void Dispose()
    {
        try { cap?.StopRecording(); cap?.Dispose(); } catch { }
        cap = null;
        if (ff is { HasExited: false })
        {
            try { ff.StandardInput.Write('q'); ff.StandardInput.Flush(); } catch { }
            if (!ff.WaitForExit(3000)) try { ff.Kill(); } catch { }
        }
        ff = null;
    }
}

