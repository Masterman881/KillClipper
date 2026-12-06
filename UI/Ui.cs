using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using Guna.UI2.WinForms;

namespace KillClipper.UI;

/// <summary>Farben, Schriften und Guna2-Bausteine (Stil wie PennerX: kühles Grau, ein Akzent).</summary>
public static class Theme
{
    public static readonly Color Background = ColorTranslator.FromHtml("#1C1F24");
    public static readonly Color Sidebar = ColorTranslator.FromHtml("#181B1F");
    public static readonly Color Card = ColorTranslator.FromHtml("#252A31");
    public static readonly Color Input = ColorTranslator.FromHtml("#2F353D");
    public static readonly Color Hover = ColorTranslator.FromHtml("#353C45");
    public static readonly Color Border = ColorTranslator.FromHtml("#2F353D");
    public static readonly Color Text = ColorTranslator.FromHtml("#E3E7EC");
    public static readonly Color Muted = ColorTranslator.FromHtml("#97A1AE");
    public static readonly Color Accent = ColorTranslator.FromHtml("#FF4D5E");
    public static readonly Color AccentLight = ColorTranslator.FromHtml("#FF6B79");
    public static readonly Color AccentDark = ColorTranslator.FromHtml("#E03A4B");
    public static readonly Color Green = ColorTranslator.FromHtml("#34C759");

    static readonly bool HasVariable = new InstalledFontCollection().Families.Any(f => f.Name == "Segoe UI Variable Text");
    static readonly string FontName = HasVariable ? "Segoe UI Variable Text" : "Segoe UI";
    static readonly string SemiName = HasVariable ? "Segoe UI Variable Text Semibold" : "Segoe UI Semibold";
    static readonly string DisplayName = HasVariable ? "Segoe UI Variable Display Semib" : "Segoe UI Semibold";
    static readonly Dictionary<(string, float), Font> Cache = new();
    static Font F(string n, float s) => Cache.TryGetValue((n, s), out var f) ? f : Cache[(n, s)] = new Font(n, s);

    public static Font Regular(float s = 9.75f) => F(FontName, s);
    public static Font Semibold(float s = 9.75f) => F(SemiName, s);
    public static Font Display(float s = 22f) => F(DisplayName, s);
    public static Font Icon(float s = 11f) => F("Segoe MDL2 Assets", s);

    // Segoe-MDL2-Glyphen
    public static readonly string IcoClips = char.ConvertFromUtf32(0xE8B2), IcoRecord = char.ConvertFromUtf32(0xE7C8),
        IcoSearch = char.ConvertFromUtf32(0xE721), IcoDisplay = char.ConvertFromUtf32(0xE7F4), IcoInfo = char.ConvertFromUtf32(0xE946),
        IcoFolder = char.ConvertFromUtf32(0xE838), IcoPlay = char.ConvertFromUtf32(0xE768), IcoCamera = char.ConvertFromUtf32(0xE714),
        IcoDownload = char.ConvertFromUtf32(0xE896), IcoPause = char.ConvertFromUtf32(0xE769);
}

public static class Ui
{
    public static Label Label(string text, float size = 9.75f, bool semibold = false, Color? color = null) => new()
    {
        Text = text, AutoSize = true, BackColor = Color.Transparent,
        Font = semibold ? Theme.Semibold(size) : Theme.Regular(size), ForeColor = color ?? Theme.Text
    };

    public static Guna2Button Button(string text, bool primary = false, string icon = null)
    {
        var b = new Guna2Button
        {
            Text = text, Font = Theme.Semibold(9.5f), BorderRadius = 8, Height = 36, Animated = true, Cursor = Cursors.Hand,
            FillColor = primary ? Theme.Accent : Theme.Input, ForeColor = primary ? Color.White : Theme.Text, BackColor = Color.Transparent
        };
        b.HoverState.FillColor = primary ? Theme.AccentLight : Theme.Hover;
        b.PressedColor = primary ? Theme.AccentDark : Theme.Border;
        if (icon != null)
        {
            b.Image = Glyph(icon, primary ? Color.White : Theme.Text, 14);
            b.ImageSize = new Size(14, 14);
            b.ImageOffset = new Point(-2, 0);
        }
        b.Width = TextRenderer.MeasureText(text, b.Font).Width + (icon != null ? 54 : 34);
        return b;
    }

    public static Guna2ToggleSwitch Toggle(bool value, Action<bool> set)
    {
        var t = new Guna2ToggleSwitch { Checked = value, Size = new Size(42, 22), Animated = true, Cursor = Cursors.Hand, BackColor = Color.Transparent };
        t.CheckedState.FillColor = Theme.Accent; t.CheckedState.BorderColor = Theme.Accent; t.CheckedState.InnerColor = Color.White;
        t.UncheckedState.FillColor = Theme.Hover; t.UncheckedState.BorderColor = Theme.Hover; t.UncheckedState.InnerColor = Theme.Text;
        t.CheckedChanged += (_, _) => set(t.Checked);
        return t;
    }

    /// <summary>Segmentierte Auswahl aus Guna2-Radio-Buttons.</summary>
    public static Control Segmented(string[] labels, int[] values, int current, Action<int> set)
    {
        var host = new Guna2Panel { FillColor = Theme.Input, BorderRadius = 9, Padding = new Padding(3), BackColor = Color.Transparent, Height = 34 };
        int x = 3;
        for (int i = 0; i < labels.Length; i++)
        {
            int v = values[i];
            var b = new Guna2Button
            {
                Text = labels[i], ButtonMode = Guna.UI2.WinForms.Enums.ButtonMode.RadioButton, Checked = v == current,
                Font = Theme.Regular(9f), ForeColor = Theme.Muted, FillColor = Theme.Input, BorderRadius = 7, Animated = true,
                Height = 28, Location = new Point(x, 3), Cursor = Cursors.Hand, BackColor = Color.Transparent
            };
            b.Width = TextRenderer.MeasureText(labels[i], b.Font).Width + 24;
            b.CheckedState.FillColor = Theme.Hover; b.CheckedState.ForeColor = Theme.Text;
            b.HoverState.ForeColor = Theme.Text;
            b.CheckedChanged += (_, _) => { if (b.Checked) set(v); };
            host.Controls.Add(b);
            x += b.Width + 2;
        }
        host.Width = x + 1;
        return host;
    }

    public static Control Slider(int min, int max, int value, string unit, Action<int> set)
    {
        var p = new Panel { Size = new Size(260, 30), BackColor = Color.Transparent };
        var val = Label($"{value} {unit}", 9.5f, false, Theme.Muted);
        val.AutoSize = false; val.Size = new Size(48, 30); val.Dock = DockStyle.Right; val.TextAlign = ContentAlignment.MiddleRight;
        var tb = new Guna2TrackBar { Minimum = min, Maximum = max, Value = value, Dock = DockStyle.Fill, FillColor = Theme.Hover, ThumbColor = Theme.Accent, BackColor = Color.Transparent, Cursor = Cursors.Hand };
        tb.ValueChanged += (_, _) => { val.Text = $"{tb.Value} {unit}"; set(tb.Value); };
        p.Controls.Add(tb); p.Controls.Add(val);
        return p;
    }

    public static Guna2TextBox TextBox(string text, Action<string> set, int width = 260)
    {
        var t = new Guna2TextBox
        {
            Text = text, Font = Theme.Regular(9.5f), FillColor = Theme.Input, ForeColor = Theme.Text, BorderColor = Theme.Border,
            BorderRadius = 8, Size = new Size(width, 34), BackColor = Color.Transparent
        };
        t.FocusedState.BorderColor = Theme.Accent; t.HoverState.BorderColor = Theme.Hover;
        t.Leave += (_, _) => set(t.Text.Trim());
        return t;
    }

    /// <summary>Gruppe wie in den iOS-Einstellungen: Überschrift, runde Karte mit Zeilen, Fußnote.</summary>
    public static Control Section(string title, string footer, params Control[] rows)
    {
        var outer = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 22) };
        if (title != null) { var l = Label(title, 9.5f, true, Theme.Muted); l.Margin = new Padding(14, 0, 0, 7); outer.Controls.Add(l); }
        var card = new Guna2Panel { FillColor = Theme.Card, BorderRadius = 14, BackColor = Color.Transparent, Width = 760, Margin = new Padding(0) };
        int y = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0) { card.Controls.Add(new Panel { BackColor = Theme.Border, Bounds = new Rectangle(18, y, 742, 1) }); y += 1; }
            rows[i].Location = new Point(0, y);
            rows[i].Width = 760;
            card.Controls.Add(rows[i]);
            y += rows[i].Height;
        }
        card.Height = y;
        outer.Controls.Add(card);
        if (footer != null)
        {
            var f = Label(footer, 9f, false, Theme.Muted);
            f.MaximumSize = new Size(730, 0); f.Margin = new Padding(14, 7, 0, 0);
            outer.Controls.Add(f);
        }
        return outer;
    }

    /// <summary>Zeile: Beschriftung links (optional mit Unterzeile), Steuerelement rechts.</summary>
    public static Control Row(string label, Control control, string sub = null)
    {
        int h = sub == null ? 54 : 62;
        var row = new Panel { Height = h, BackColor = Color.Transparent };
        var l = Label(label, 10f);
        l.Location = new Point(18, sub == null ? (h - l.PreferredHeight) / 2 : 12);
        row.Controls.Add(l);
        if (sub != null) { var s = Label(sub, 8.75f, false, Theme.Muted); s.Location = new Point(18, 34); row.Controls.Add(s); }
        row.Controls.Add(control);
        void Place() => control.Location = new Point(row.Width - control.Width - 18, (h - control.Height) / 2);
        row.Resize += (_, _) => Place();
        control.SizeChanged += (_, _) => Place();
        Place();
        return row;
    }

    public static Bitmap Glyph(string glyph, Color color, int size)
    {
        var bmp = new Bitmap(size + 4, size + 4);
        using var g = Graphics.FromImage(bmp);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var b = new SolidBrush(color);
        using var f = new Font("Segoe MDL2 Assets", size * 0.75f, GraphicsUnit.Point);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(glyph, f, b, new RectangleF(0, 0, bmp.Width, bmp.Height), sf);
        return bmp;
    }

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static float EaseOut(float t) => 1 - MathF.Pow(1 - Math.Clamp(t, 0, 1), 3);
    public static float Spring(float t) => t >= 1 ? 1 : 1 - (1 + 7f * t) * MathF.Exp(-7f * t);
    public static float Back(float t) { t = Math.Clamp(t, 0, 1); const float c1 = 1.70158f, c3 = c1 + 1; return 1 + c3 * MathF.Pow(t - 1, 3) + c1 * MathF.Pow(t - 1, 2); }
}
