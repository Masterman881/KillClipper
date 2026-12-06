using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KillClipper.UI;

/// <summary>
/// Start-Animation „Kamera-Sucher“ mit echtem Per-Pixel-Alpha (nur die Elemente schweben, kein Fenster-Rahmen).
///   0,00 s  Aufnahme-Ring zeichnet sich, roter Kern federt auf
///   0,30 s  vier Sucher-Ecken fliegen ein und rasten bei 0,85 s ein (Blitz, kurzes Zucken)
///   0,95 s  Schriftzug zieht sich zusammen, „● REC“ blinkt, Timecode läuft auf 00:25
///   2,15 s  Abgang: alles schrumpft leicht und blendet aus
/// </summary>
public sealed class SplashScreen : IDisposable
{
    const int W = 540, H = 420;
    const double Duration = 2.45, Lock = 0.85;
    static readonly string[] Steps = { "Lade Einstellungen …", "Starte Aufnahme-Puffer …", "Starte Kill-Erkennung …", "Bereit" };

    readonly LayeredForm window = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
    readonly Stopwatch clock = new();
    readonly Bitmap canvas = new(W, H, PixelFormat.Format32bppArgb);
    readonly Point pos;
    bool done;

    public SplashScreen()
    {
        var wa = Screen.PrimaryScreen.WorkingArea;
        pos = new Point(wa.X + (wa.Width - W) / 2, wa.Y + (wa.Height - H) / 2);
        timer.Tick += (_, _) => Frame();
        window.Show();
        clock.Start();
        timer.Start();
        Frame();
    }

    /// <summary>Spielt die Animation ab (eigene kleine Nachrichtenschleife) und kehrt danach zurück.</summary>
    public void RunBlocking()
    {
        while (!done) { Application.DoEvents(); Thread.Sleep(4); }
        window.Hide();
    }

    void Frame()
    {
        double t = clock.Elapsed.TotalSeconds;
        if (t >= Duration) { timer.Stop(); done = true; return; }
        RenderInto(canvas, t);
        window.SetBitmap(canvas, pos.X, pos.Y);
    }

    public static Bitmap RenderFrame(double t)
    {
        var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        RenderInto(bmp, t);
        return bmp;
    }

    static float Seg(double t, double a, double b) => (float)Math.Clamp((t - a) / (b - a), 0, 1);

    static void RenderInto(Bitmap bmp, double t)
    {
        float exit = Ui.EaseOut(Seg(t, 2.15, Duration));
        float a = Ui.EaseOut(Seg(t, 0, 0.15)) * (1 - exit);
        float scale = 1 - 0.06f * exit;
        using var g = Graphics.FromImage(bmp);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.Clear(Color.Transparent);
        g.CompositingMode = CompositingMode.SourceOver;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.TranslateTransform(W / 2f, H / 2f); g.ScaleTransform(scale, scale); g.TranslateTransform(-W / 2f, -H / 2f);
        Draw(g, t, a);
    }

    static void Draw(Graphics g, double t, float a)
    {
        int A(float v) => (int)Math.Clamp(v * a * 255, 0, 255);
        var acc = Theme.Accent;
        var c = new PointF(W / 2f, 160);
        float bump = 1 + 0.04f * MathF.Sin(MathF.PI * Seg(t, Lock, Lock + 0.18));

        // ---------- Sucher-Fläche (dunkle, weiche Scheibe als Bühne) ----------
        float open = Ui.Spring(Seg(t, 0, 0.45));
        float R = 118 * open * bump;
        if (R < 1) return;
        for (int i = 8; i >= 1; i--)
            using (var sb = new SolidBrush(Color.FromArgb(A(0.045f), 0, 0, 0))) g.FillEllipse(sb, c.X - R - i * 2.5f, c.Y - R - i * 2.5f + 5, (R + i * 2.5f) * 2, (R + i * 2.5f) * 2);
        using (var disc = new GraphicsPath())
        {
            disc.AddEllipse(c.X - R, c.Y - R, R * 2, R * 2);
            using var pb = new PathGradientBrush(disc) { CenterColor = Color.FromArgb(A(1), Theme.Card), SurroundColors = new[] { Color.FromArgb(A(1), Theme.Background) } };
            g.FillPath(pb, disc);
        }

        // ---------- Aufnahme-Ring zeichnet sich ----------
        float ring = Ui.EaseOut(Seg(t, 0.05, 0.75));
        float rr = 54 * bump;
        using (var track = new Pen(Color.FromArgb(A(0.10f), Color.White), 3f)) g.DrawEllipse(track, c.X - rr, c.Y - rr, rr * 2, rr * 2);
        if (ring > 0.01f)
            using (var rp = new Pen(Color.FromArgb(A(1), acc), 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(rp, c.X - rr, c.Y - rr, rr * 2, rr * 2, -90, 360 * ring);

        // ---------- roter Kern federt auf, pulsiert nach dem Lock ----------
        float core = Ui.Spring(Seg(t, 0.25, 0.80));
        float pulse = t > Lock ? 1 + 0.06f * MathF.Sin((float)(t - Lock) * 9f) * MathF.Exp(-(float)(t - Lock) * 2.5f) : 1;
        float cr = 34 * core * pulse;
        if (cr > 0.5f)
        {
            using var glow = new GraphicsPath();
            glow.AddEllipse(c.X - cr * 1.9f, c.Y - cr * 1.9f, cr * 3.8f, cr * 3.8f);
            using (var gb = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(A(0.35f), acc), SurroundColors = new[] { Color.Transparent } }) g.FillPath(gb, glow);
            var cRect = new RectangleF(c.X - cr, c.Y - cr, cr * 2, cr * 2);
            using var cb = new LinearGradientBrush(cRect, Color.FromArgb(A(1), Theme.AccentLight), Color.FromArgb(A(1), Theme.AccentDark), 60f);
            g.FillEllipse(cb, cRect);
        }

        // ---------- Sucher-Ecken fliegen ein und rasten ein ----------
        float[] delay = { 0f, 0.03f, 0.05f, 0.07f };
        bool locked = t >= Lock;
        for (int i = 0; i < 4; i++)
        {
            float p = Seg(t, 0.30 + delay[i], Lock);
            if (p <= 0) continue;
            float e = Ui.Back(p);
            float d = (150 - 64 * e) * bump;
            float sx = i is 0 or 3 ? -1 : 1, sy = i < 2 ? -1 : 1;
            float x = c.X + sx * d * 0.78f, y = c.Y + sy * d * 0.62f, L = 18;
            using var bp = new Pen(Color.FromArgb(A(Math.Min(1, p * 2)), locked ? acc : Theme.Text), 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(bp, new[] { new PointF(x, y - sy * L), new PointF(x, y), new PointF(x - sx * L, y) });
        }

        // ---------- Lock-Blitz ----------
        float flash = Seg(t, Lock, Lock + 0.25);
        if (flash > 0 && flash < 1)
        {
            float fr = 40 + 80 * Ui.EaseOut(flash);
            using var fp = new Pen(Color.FromArgb(A(0.55f * (1 - flash)), acc), 2f);
            g.DrawEllipse(fp, c.X - fr, c.Y - fr, fr * 2, fr * 2);
        }

        // ---------- REC + Timecode oben im Sucher ----------
        float rec = Seg(t, 0.95, 1.2);
        if (rec > 0)
        {
            bool blink = ((int)((t - 0.95) * 2.6)) % 2 == 0;
            using var f = new Font("Segoe UI Semibold", 10f, GraphicsUnit.Pixel);
            using (var db = new SolidBrush(Color.FromArgb(A(rec * (blink ? 1 : 0.25f)), acc))) g.FillEllipse(db, c.X - 92, c.Y - 82, 8, 8);
            using (var tb = new SolidBrush(Color.FromArgb(A(rec * 0.9f), Theme.Text))) g.DrawString("REC", f, tb, c.X - 80, c.Y - 85.5f);
            int secs = (int)(25 * Ui.EaseOut(Seg(t, 0.95, 2.0)));
            using (var tc = new SolidBrush(Color.FromArgb(A(rec * 0.7f), Theme.Muted)))
            using (var fmt = new StringFormat { Alignment = StringAlignment.Far })
                g.DrawString($"00:00:{secs:00}", f, tc, c.X + 96, c.Y - 85.5f, fmt);
        }

        // ---------- Schriftzug zieht sich zusammen ----------
        const string word = "KILLCLIPPER";
        float wv = Ui.EaseOut(Seg(t, 1.0, 1.5));
        if (wv > 0)
        {
            using var wf = new Font("Segoe UI", 30f, FontStyle.Bold, GraphicsUnit.Pixel);
            float track = 3 + 20 * (1 - wv);
            var widths = word.Select(ch => g.MeasureString(ch.ToString(), wf, PointF.Empty, StringFormat.GenericTypographic).Width).ToArray();
            float x = W / 2f - (widths.Sum() + track * (word.Length - 1)) / 2, y = 304 + 10 * (1 - wv);
            for (int i = 0; i < word.Length; i++)
            {
                using var b = new SolidBrush(Color.FromArgb(A(wv), i < 4 ? acc : Theme.Text));
                g.DrawString(word[i].ToString(), wf, b, x, y, StringFormat.GenericTypographic);
                x += widths[i] + track;
            }
        }

        // ---------- Fortschritt + Schritt ----------
        float prog = Ui.EaseOut(Seg(t, 0.2, 2.1));
        var bar = new RectangleF(W / 2f - 90, 356, 180, 3);
        using (var tb = new SolidBrush(Color.FromArgb(A(0.10f), Color.White))) g.FillRectangle(tb, bar);
        using (var pb = new SolidBrush(Color.FromArgb(A(0.95f), acc))) g.FillRectangle(pb, bar.X, bar.Y, bar.Width * prog, bar.Height);
        float sub = Seg(t, 1.2, 1.5);
        string step = Steps[Math.Min(Steps.Length - 1, (int)(prog * Steps.Length))];
        using (var sf = new Font("Segoe UI", 11f, GraphicsUnit.Pixel))
        using (var sb = new SolidBrush(Color.FromArgb(A(sub * 0.85f), Theme.Muted)))
        using (var fmt = new StringFormat { Alignment = StringAlignment.Center })
            g.DrawString($"{step}   ·   v{Core.Updater.Current.ToString(3)}", sf, sb, W / 2f, 370, fmt);
    }

    public void Dispose() { timer.Dispose(); window.Close(); window.Dispose(); canvas.Dispose(); }

    /// <summary>Rahmenloses, klick-durchlässiges Fenster mit Per-Pixel-Alpha (UpdateLayeredWindow).</summary>
    sealed class LayeredForm : Form
    {
        public LayeredForm() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; Size = new Size(1, 1); }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000; return cp; } }

        public void SetBitmap(Bitmap bmp, int x, int y)
        {
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hb = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mem, hb);
            try
            {
                var size = new SIZE { cx = bmp.Width, cy = bmp.Height };
                var src = new POINT(); var dst = new POINT { x = x, y = y };
                var blend = new BLEND { Op = 0, Constant = 255, Format = 1 };
                UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);
            }
            finally { SelectObject(mem, old); DeleteObject(hb); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen); }
        }

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Constant, Format; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pd, ref SIZE ps, IntPtr src, ref POINT pp, int key, ref BLEND b, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    }
}
