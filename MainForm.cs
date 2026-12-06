using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Guna.UI2.WinForms;
using Guna.UI2.WinForms.Enums;
using KillClipper.Core;
using KillClipper.UI;

namespace KillClipper;

public sealed class MainForm : Form
{
    public static bool Snapshot;   // Selbsttest: offscreen rendern, nichts starten
    readonly Engine e;
    readonly Settings s;
    readonly Overlay overlay;
    readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Theme.Background };
    readonly Dictionary<string, Control> pages = new();
    readonly Dictionary<string, Guna2Button> nav = new();
    readonly Label title = Ui.Label("", 19f), subtitle = Ui.Label("", 9f, false, Theme.Muted);
    readonly FlowLayoutPanel clipGrid = new() { AutoSize = true, MaximumSize = new Size(800, 0), BackColor = Theme.Background, Margin = new Padding(0) };
    readonly Label emptyText = Ui.Label("Noch keine Clips. Mach einen Kill – oder drück deine Clip-Taste.", 10.5f, false, Theme.Muted);
    readonly Label statusText = Ui.Label("", 9.75f, true), statusSub = Ui.Label("", 8.5f, false, Theme.Muted);
    readonly Guna2CircleButton statusDot = new() { Size = new Size(10, 10), Enabled = false, BackColor = Color.Transparent };
    readonly Label bannerRead = Ui.Label("–", 9.5f, false, Theme.Muted), matsRead = Ui.Label("–", 9.5f, false, Theme.Muted);
    readonly Guna2Panel toast = new() { FillColor = ColorTranslator.FromHtml("#30363F"), BorderRadius = 12, Height = 44, Visible = false, BackColor = Color.Transparent };
    readonly Label toastText = Ui.Label("", 10f, true);
    readonly Guna2Button updatePill = Ui.Button("Update", true, Theme.IcoDownload);
    readonly System.Windows.Forms.Timer tick = new() { Interval = 200 }, restart = new() { Interval = 900 }, toastTimer = new() { Interval = 3500 };
    Guna2Button recBtn, clipBtn, hotkeyBtn;
    Updater.Info update;
    string current;

    public MainForm(Engine e)
    {
        this.e = e; s = e.S;
        overlay = new Overlay(e);
        Text = "KillClipper";
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Theme.Background;
        ClientSize = new Size(1160, 760);
        MinimumSize = new Size(1100, 620);
        StartPosition = FormStartPosition.CenterScreen;
        Font = Theme.Regular();
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath); } catch { }
        DoubleBuffered = true;
        if (!Snapshot)
            _ = new Guna2BorderlessForm
            {
                ContainerControl = this, BorderRadius = 14, HasFormShadow = true, ShadowColor = Color.Black, ResizeForm = true,
                TransparentWhileDrag = true, DockIndicatorTransparencyValue = 0.6, AnimateWindow = true,
                AnimationType = Guna2BorderlessForm.AnimateWindowType.AW_BLEND, AnimationInterval = 220
            };

        // ---------- Seitenleiste ----------
        var side = new Panel { Dock = DockStyle.Left, Width = 236, BackColor = Theme.Sidebar, Padding = new Padding(12, 0, 12, 12) };
        var brand = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Theme.Sidebar };
        var logo = new LogoBadge { Location = new Point(8, 18), Size = new Size(36, 36) };
        var name = new Guna2HtmlLabel
        {
            Text = $"<span style=\"color:#FF4D5E\">KILL</span>CLIPPER", Font = Theme.Semibold(13f), ForeColor = Theme.Text,
            BackColor = Color.Transparent, Location = new Point(54, 25), AutoSize = true
        };
        brand.Controls.AddRange(new Control[] { logo, name });

        var navPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Sidebar };
        int y = 4;
        foreach (var (key, label, icon) in new[] { ("Clips", "Clips", Theme.IcoClips), ("Aufnahme", "Aufnahme", Theme.IcoRecord), ("Erkennung", "Erkennung", Theme.IcoSearch), ("Overlay", "Overlay", Theme.IcoDisplay), ("Info", "Info && Updates", Theme.IcoInfo) })
        {
            var b = new Guna2Button
            {
                Text = label, ButtonMode = ButtonMode.RadioButton, Font = Theme.Regular(10f), ForeColor = Theme.Muted, FillColor = Theme.Sidebar,
                TextAlign = HorizontalAlignment.Left, TextOffset = new Point(6, 0), Image = Ui.Glyph(icon, Theme.Muted, 16), ImageSize = new Size(16, 16),
                ImageAlign = HorizontalAlignment.Left, ImageOffset = new Point(6, 0), BorderRadius = 9, Size = new Size(212, 40), Location = new Point(0, y),
                Cursor = Cursors.Hand, Animated = true, BackColor = Theme.Sidebar
            };
            b.HoverState.FillColor = Theme.Card; b.HoverState.ForeColor = Theme.Text;
            b.CheckedState.FillColor = Theme.Input; b.CheckedState.ForeColor = Theme.Text; b.CheckedState.Image = Ui.Glyph(icon, Theme.Accent, 16);
            b.CheckedState.CustomBorderColor = Theme.Accent; b.CustomBorderThickness = new Padding(3, 0, 0, 0); b.CustomBorderColor = Theme.Sidebar;
            b.CheckedChanged += (_, _) => { if (b.Checked) Navigate(key); };
            nav[key] = b; navPanel.Controls.Add(b);
            y += 44;
        }

        var status = new Guna2Panel { Dock = DockStyle.Bottom, Height = 124, FillColor = Theme.Card, BorderRadius = 14, BackColor = Theme.Sidebar };
        statusDot.Location = new Point(16, 20);
        statusText.Location = new Point(32, 14);
        statusSub.Location = new Point(16, 40);
        recBtn = Ui.Button("Pausieren", false, Theme.IcoPause);
        recBtn.Bounds = new Rectangle(14, 72, 184, 36);
        recBtn.Click += (_, _) => { if (e.Recording) e.Stop(); else e.Start(); };
        status.Controls.AddRange(new Control[] { statusDot, statusText, statusSub, recBtn });

        side.Controls.Add(navPanel);
        side.Controls.Add(status);
        side.Controls.Add(brand);

        // ---------- Kopfzeile ----------
        var header = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = Theme.Background };
        title.Font = Theme.Display(19f);
        title.UseMnemonic = false;
        title.Location = new Point(40, 10);
        subtitle.Location = new Point(42, 46);
        Guna2ControlBox Box(ControlBoxType type, Color hover)
        {
            var b = new Guna2ControlBox { ControlBoxType = type, Anchor = AnchorStyles.Top | AnchorStyles.Right, FillColor = Color.Transparent, IconColor = Theme.Muted, Size = new Size(44, 32), BorderRadius = 8, BackColor = Color.Transparent, Animated = true };
            b.HoverState.FillColor = hover; b.HoverState.IconColor = Color.White;
            return b;
        }
        var close = Box(ControlBoxType.CloseBox, ColorTranslator.FromHtml("#D8847C"));
        var max = Box(ControlBoxType.MaximizeBox, Theme.Hover);
        var min = Box(ControlBoxType.MinimizeBox, Theme.Hover);
        updatePill.Height = 30; updatePill.BorderRadius = 15; updatePill.Visible = false; updatePill.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        updatePill.Click += (_, _) => Navigate("Info");
        header.Controls.AddRange(new Control[] { title, subtitle, close, max, min, updatePill });
        layoutHeader = () =>
        {
            int r = header.Width - 10;
            close.Location = new Point(r - 44, 12); max.Location = new Point(r - 92, 12); min.Location = new Point(r - 140, 12);
            updatePill.Location = new Point(r - 156 - updatePill.Width, 13);
        };
        header.Resize += (_, _) => layoutHeader();
        if (!Snapshot)
            foreach (Control c in new Control[] { header, title, subtitle, brand, name, logo })
                new Guna2DragControl { TargetControl = c, UseTransparentDrag = true, DockIndicatorTransparencyValue = 0.6 };

        // ---------- Seiten ----------
        pages["Clips"] = Page(ClipsHead(), emptyText, clipGrid);
        pages["Aufnahme"] = Page(RecordingSections());
        pages["Erkennung"] = Page(DetectionSections());
        pages["Overlay"] = Page(OverlaySections());
        pages["Info"] = Page(InfoSections());
        foreach (var p in pages.Values) content.Controls.Add(p);
        toast.Controls.Add(toastText);
        toastText.Location = new Point(18, 13);
        content.Controls.Add(toast);
        toast.BringToFront();

        Controls.Add(content);
        Controls.Add(header);
        Controls.Add(side);

        // ---------- Verhalten ----------
        e.Changed += UpdateStatus;
        e.Message += (m, ok) => Toast((ok ? "✓  " : "") + m);
        e.ClipSaved += _ => LoadClips();
        restart.Tick += (_, _) => { restart.Stop(); if (e.Recording) e.Restart(); };
        toastTimer.Tick += (_, _) => { toastTimer.Stop(); toast.Visible = false; };
        tick.Tick += (_, _) =>
        {
            e.Tick(); overlay.UpdateVisibility();
            bannerRead.Text = Quote(e.LastBannerText);
            matsRead.Text = e.Mats == null ? "–" : string.Join(" · ", e.Mats);
        };
        KeyPreview = true;
        KeyDown += CaptureHotkey;
        Shown += async (_, _) =>
        {
            LoadClips();
            if (Snapshot) return;
            e.Start(); tick.Start();
            update = await Updater.CheckAsync();
            ShowUpdate();
        };
        FormClosing += (_, _) => { tick.Stop(); overlay.Close(); e.Dispose(); };
        nav["Clips"].Checked = true;
        UpdateStatus();
    }

    // ---------- Navigation ----------

    public void Navigate(string key)
    {
        if (!nav[key].Checked) { nav[key].Checked = true; return; }
        if (current == key) return;
        current = key;
        title.Text = key == "Info" ? "Info & Updates" : key;
        subtitle.Text = key switch
        {
            "Clips" => $"{e.Tracker.SessionKills} Kills in dieser Sitzung · {clipGrid.Controls.Count} Clips",
            "Aufnahme" => "Qualität, Länge und Clip-Taste",
            "Erkennung" => "Wann KillClipper automatisch clippt",
            "Overlay" => "Kills und Mats direkt im Spiel",
            _ => $"Version {Updater.Current.ToString(3)}"
        };
        foreach (var (k, p) in pages) p.Visible = k == key;
        SlideIn(pages[key]);
    }

    /// <summary>Seitenwechsel: Inhalt gleitet 14 px hoch (160 ms, ease-out).</summary>
    void SlideIn(Control page)
    {
        if (Snapshot || page.Controls.Count == 0) return;
        var inner = page.Controls[0];
        var sw = Stopwatch.StartNew();
        var t = new System.Windows.Forms.Timer { Interval = 10 };
        t.Tick += (_, _) =>
        {
            float p = Ui.EaseOut(sw.ElapsedMilliseconds / 160f);
            inner.Top = (int)(14 * (1 - p));
            if (p >= 1) { t.Stop(); t.Dispose(); }
        };
        t.Start();
    }

    static Control Page(params Control[] blocks)
    {
        var page = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Background, Visible = false };
        page.HandleCreated += (_, _) => SetWindowTheme(page.Handle, "DarkMode_Explorer", null);   // dunkle Windows-Scrollleiste
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Location = new Point(40, 0), BackColor = Theme.Background, Padding = new Padding(0, 4, 0, 30) };
        flow.Controls.AddRange(blocks);
        page.Controls.Add(flow);
        return page;
    }

    // ---------- Seiten-Inhalte ----------

    Control ClipsHead()
    {
        var bar = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Background, Margin = new Padding(0, 0, 0, 20) };
        clipBtn = Ui.Button("Jetzt clippen", true, Theme.IcoCamera);
        clipBtn.Click += async (_, _) => await e.ClipNow();
        var folder = Ui.Button("Ordner öffnen", false, Theme.IcoFolder);
        folder.Click += (_, _) => { Directory.CreateDirectory(s.ClipDir); Process.Start("explorer.exe", s.ClipDir); };
        folder.Margin = new Padding(10, 0, 0, 0);
        bar.Controls.AddRange(new Control[] { clipBtn, folder });
        emptyText.Margin = new Padding(4, 40, 0, 0);
        return bar;
    }

    Control[] RecordingSections()
    {
        int hz = Settings.MonitorHz();
        return new[]
        {
            Ui.Section("QUALITÄT", $"„Monitor“ nimmt so flüssig auf, wie dein Bildschirm anzeigt ({hz} Hz). Aufgenommen wird auf der Grafikkarte (NVENC) – das kostet kaum FPS.",
                Ui.Row("Bildrate", Ui.Segmented(new[] { "30", "60", $"Monitor · {hz} Hz" }, new[] { 30, 60, 0 }, s.Fps, v => { s.Fps = v; Changed(true); })),
                Ui.Row("Auflösung", Ui.Segmented(new[] { "720p", "1080p", "1440p", "Original" }, new[] { 720, 1080, 1440, 0 }, s.Height, v => { s.Height = v; Changed(true); })),
                Ui.Row("Bildqualität", Ui.Segmented(new[] { "Hoch", "Sehr hoch", "Maximal" }, new[] { 0, 1, 2 }, s.Quality, v => { s.Quality = v; Changed(true); }), "„Maximal“ = fürs Auge verlustfrei, größere Dateien"),
                Ui.Row("Systemsound aufnehmen", Ui.Toggle(s.Audio, v => { s.Audio = v; Changed(true); }))),
            Ui.Section("CLIP-LÄNGE", null,
                Ui.Row("Vor dem Kill", Ui.Slider(5, 60, s.PreSeconds, "s", v => { s.PreSeconds = v; Changed(true); })),
                Ui.Row("Nach dem Kill", Ui.Slider(0, 15, s.PostSeconds, "s", v => { s.PostSeconds = v; Changed(true); }))),
            Ui.Section("CLIP PER TASTE", "Funktioniert auch mitten im Spiel und speichert sofort die letzten Sekunden.",
                Ui.Row("Taste", hotkeyBtn = HotkeyButton())),
            Ui.Section("SPEICHERORT", null, Ui.Row(Shorten(s.ClipDir), FolderButton()))
        };
    }

    Control[] DetectionSections() => new[]
    {
        Ui.Section(null, "KillClipper liest nur, was auf deinem Bildschirm zu sehen ist – wie eine Kamera. Kein Zugriff aufs Spiel, deshalb kein Problem mit Easy Anti-Cheat.",
            Ui.Row("Kills automatisch clippen", Ui.Toggle(s.AutoDetect, v => { s.AutoDetect = v; Changed(false); })),
            Ui.Row("Nur wenn Fortnite im Vordergrund ist", Ui.Toggle(s.OnlyWhenFortnite, v => { s.OnlyWhenFortnite = v; Changed(false); }))),
        Ui.Section("WAS WIRD GECLIPPT?", "Kills innerhalb des Serien-Fensters landen zusammen in einem Clip.",
            Ui.Row("Ab", Ui.Segmented(new[] { "Jedem Kill", "Doppel-Kill", "Triple-Kill", "4er-Serie" }, new[] { 1, 2, 3, 4 }, s.MinKills, v => { s.MinKills = v; Changed(false); })),
            Ui.Row("Serien-Fenster", Ui.Slider(3, 30, s.StreakWindow, "s", v => { s.StreakWindow = v; Changed(false); }))),
        Ui.Section("ELIMINIERUNGS-BANNER", "„Auswählen“ drücken und ins Spiel wechseln – nach 3 s erscheint ein Standbild, auf dem du den Bereich mit der Maus aufziehst.",
            Ui.Row("Bereich auf dem Bildschirm", PickButton(false)),
            Ui.Row("Erkennungs-Wörter", Ui.TextBox(s.Keywords, v => { s.Keywords = v; Changed(false); })),
            Ui.Row("Zuletzt erkannt", bannerRead))
    };

    Control[] OverlaySections()
    {
        var preview = Ui.Button("Vorschau zeigen", true, Theme.IcoPlay);
        preview.Click += (_, _) => overlay.Preview(6);
        return new[]
        {
            Ui.Section(null, "Spiel Fortnite im Modus „Fenster-Vollbild“ – über echtem Vollbild kann Windows nichts einblenden. Das Overlay ist ein durchsichtiges Fenster, durch das man durchklickt; es greift nicht ins Spiel ein.",
                Ui.Row("Overlay im Spiel anzeigen", Ui.Toggle(s.Overlay, v => { s.Overlay = v; Changed(false); })),
                Ui.Row("Mats anzeigen", Ui.Toggle(s.OverlayMats, v => { s.OverlayMats = v; Changed(false); })),
                Ui.Row("Position", Ui.Segmented(new[] { "Links oben", "Links", "Rechts", "Unten" }, new[] { 0, 1, 2, 3 }, s.OverlayPos, v => { s.OverlayPos = v; Changed(false); overlay.Preview(); }))),
            Ui.Section("MATS", "Die Mats liest KillClipper per Texterkennung von deiner Fortnite-Anzeige. Wähle den Bereich, in dem Holz, Stein und Metall stehen.",
                Ui.Row("Bereich der Mats-Anzeige", PickButton(true)),
                Ui.Row("Zuletzt gelesen", matsRead)),
            preview
        };
    }

    Control[] InfoSections()
    {
        var check = Ui.Button("Nach Updates suchen", false, Theme.IcoDownload);
        check.Click += async (_, _) =>
        {
            check.Text = "Suche …";
            update = await Updater.CheckAsync();
            check.Text = "Nach Updates suchen";
            ShowUpdate();
            if (update == null) Toast("✓  Du hast die neueste Version.");
        };
        var gh = Ui.Button("GitHub öffnen", false);
        gh.Click += (_, _) => Process.Start(new ProcessStartInfo($"https://github.com/{Updater.Repo}") { UseShellExecute = true });
        var install = Ui.Button("Jetzt aktualisieren", true, Theme.IcoDownload);
        install.Click += async (_, _) =>
        {
            if (update == null) return;
            install.Enabled = false;
            try { await Updater.DownloadAndRestartAsync(update, new Progress<int>(p => install.Text = $"Lädt … {p} %"), () => { overlay.Close(); e.Dispose(); }); }
            catch (Exception ex) { Toast("Update fehlgeschlagen: " + ex.Message); install.Text = "Jetzt aktualisieren"; install.Enabled = true; }
        };
        updateRow = Ui.Row("Neue Version verfügbar", install, "–");
        updateSection = Ui.Section("UPDATE", "Updates kommen geprüft (SHA-256) direkt von GitHub. KillClipper startet danach von selbst neu.", updateRow);
        updateSection.Visible = false;
        string ff = Recorder.Ffmpeg ?? "nicht gefunden – „winget install Gyan.FFmpeg“";
        return new[]
        {
            updateSection,
            Ui.Section("KILLCLIPPER", null,
                Ui.Row("Version", Ui.Label(Updater.Current.ToString(3), 10f, false, Theme.Muted)),
                Ui.Row("Updates", check),
                Ui.Row("Projektseite", gh),
                Ui.Row("Aufnahme-Programm (ffmpeg)", Ui.Label(Shorten(ff), 9f, false, Theme.Muted)))
        };
    }

    Control updateRow, updateSection;
    Action layoutHeader;

    void ShowUpdate()
    {
        updatePill.Visible = update != null;
        updateSection.Visible = update != null;
        if (update == null) return;
        updatePill.Text = $"Update {update.Latest.ToString(3)}";
        updatePill.Width = TextRenderer.MeasureText(updatePill.Text, updatePill.Font).Width + 54;
        layoutHeader();
        foreach (Control c in updateRow.Controls) if (c is Label l && l.ForeColor == Theme.Muted) l.Text = $"Version {update.Latest.ToString(3)} – {update.Title}";
        Toast($"Update {update.Latest.ToString(3)} verfügbar – unter „Info & Updates“");
    }


    // ---------- Bausteine ----------

    Guna2Button HotkeyButton()
    {
        var b = Ui.Button(s.Hotkey.ToString());
        b.Width = 150;
        b.Click += (_, _) => { b.Text = "Taste drücken …"; b.Tag = "wait"; };
        return b;
    }

    Guna2Button FolderButton()
    {
        var b = Ui.Button("Ändern …", false, Theme.IcoFolder);
        b.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = s.ClipDir };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            s.ClipDir = d.SelectedPath; Changed(false); LoadClips();
            Toast("Clips landen jetzt in " + s.ClipDir);
        };
        return b;
    }

    Guna2Button PickButton(bool mats)
    {
        var b = Ui.Button("Auswählen …");
        b.Click += async (_, _) =>
        {
            var (r, text) = await RegionPicker.Pick(this, mats ? s.MatsRegion : s.BannerRegion,
                mats ? "Ziehe einen Rahmen um Holz, Stein und Metall" : "Ziehe einen Rahmen um den Eliminierungs-Banner");
            if (r == null) return;
            if (mats) s.MatsRegion = r; else s.BannerRegion = r;
            Changed(false);
            if (mats) { var m = KillDetector.ParseMats(text ?? ""); Toast(m != null ? $"✓  Mats erkannt: {m[0]} · {m[1]} · {m[2]}" : "Keine drei Zahlen gefunden: " + Quote(text)); }
            else Toast((KillDetector.IsKill(text, s.Keywords) ? "✓  Banner erkannt: " : "Gelesen: ") + Quote(text));
        };
        return b;
    }

    // ---------- Verhalten ----------

    void Changed(bool needsRestart)
    {
        s.Save();
        if (needsRestart) { restart.Stop(); restart.Start(); }   // mehrere Änderungen hintereinander → ein Neustart
        overlay.Refresh();
        UpdateStatus();
    }

    void CaptureHotkey(object sender, KeyEventArgs k)
    {
        if (hotkeyBtn?.Tag as string != "wait") return;
        k.Handled = k.SuppressKeyPress = true;
        hotkeyBtn.Tag = null;
        if (k.KeyCode != Keys.Escape) { s.Hotkey = k.KeyCode; s.Save(); if (e.Recording) e.Restart(); }
        hotkeyBtn.Text = s.Hotkey.ToString();
        UpdateStatus();
    }

    void UpdateStatus()
    {
        bool on = e.Recording;
        statusDot.FillColor = statusDot.DisabledState.FillColor = on ? Theme.Accent : Theme.Hover;
        statusDot.DisabledState.BorderColor = Color.Transparent;
        statusText.Text = on ? "Aufnahme läuft" : "Aufnahme pausiert";
        statusSub.Text = on ? $"Letzte {s.PreSeconds} s im Puffer\n{s.Hotkey} = Clip speichern" : "Es wird nichts aufgenommen";
        recBtn.Text = on ? "Pausieren" : "Aufnahme starten";
        recBtn.Image = Ui.Glyph(on ? Theme.IcoPause : Theme.IcoRecord, Theme.Text, 14);
        clipBtn.Text = $"Jetzt clippen  ·  {s.Hotkey}";
        clipBtn.Width = TextRenderer.MeasureText(clipBtn.Text, clipBtn.Font).Width + 54;
        if (current == "Clips") subtitle.Text = $"{e.Tracker.SessionKills} Kills in dieser Sitzung · {clipGrid.Controls.Count} Clips";
        overlay.Refresh();
    }

    void Toast(string text)
    {
        toastText.Text = text;
        toast.Width = toastText.PreferredWidth + 36;
        toast.Location = new Point((content.Width - toast.Width) / 2, content.Height - toast.Height - 24);
        toast.Visible = true;
        toast.BringToFront();
        toastTimer.Stop(); toastTimer.Start();
    }

    static string Quote(string t) => string.IsNullOrWhiteSpace(t) ? "–" : $"„{t.Trim().Replace('\n', ' ')}“";
    static string Shorten(string p) => p.Length > 52 ? "…" + p[^50..] : p;

    // ---------- Clips ----------

    void LoadClips()
    {
        clipGrid.SuspendLayout();
        foreach (Control c in clipGrid.Controls.Cast<Control>().ToList()) c.Dispose();
        if (Directory.Exists(s.ClipDir))
            foreach (var f in new DirectoryInfo(s.ClipDir).GetFiles("*.mp4").OrderByDescending(f => f.CreationTime).Take(120))
                clipGrid.Controls.Add(ClipCard(f));
        clipGrid.ResumeLayout();
        emptyText.Visible = clipGrid.Controls.Count == 0;
        UpdateStatus();
    }

    Control ClipCard(FileInfo f)
    {
        var card = new Guna2Panel { Size = new Size(252, 214), FillColor = Theme.Card, BorderRadius = 14, BackColor = Theme.Background, Margin = new Padding(0, 0, 16, 16), Cursor = Cursors.Hand };
        var pic = new Guna2PictureBox { Bounds = new Rectangle(8, 8, 236, 133), BorderRadius = 10, FillColor = Theme.Input, SizeMode = PictureBoxSizeMode.StretchImage, BackColor = Color.Transparent, Cursor = Cursors.Hand };
        var t = Ui.Label(ClipInfo.TitleFromFile(f.Name), 10.5f, true); t.Location = new Point(12, 152);
        var sub = Ui.Label($"{f.CreationTime:dd.MM.yyyy · HH:mm} · {f.Length / 1048576.0:0} MB", 8.75f, false, Theme.Muted); sub.Location = new Point(12, 178);
        card.Controls.AddRange(new Control[] { pic, t, sub });
        var menu = new ContextMenuStrip { BackColor = Theme.Card, ForeColor = Theme.Text, ShowImageMargin = false, Renderer = new ToolStripProfessionalRenderer(new DarkColors()) };
        menu.Items.Add("Abspielen", null, (_, _) => Open(f.FullName));
        menu.Items.Add("Im Ordner zeigen", null, (_, _) => Process.Start("explorer.exe", $"/select,\"{f.FullName}\""));
        menu.Items.Add("In den Papierkorb", null, (_, _) =>
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f.FullName, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            LoadClips();
        });
        foreach (Control c in new Control[] { card, pic, t, sub })
        {
            c.ContextMenuStrip = menu;
            c.Click += (_, a) => { if (((MouseEventArgs)a).Button == MouseButtons.Left) Open(f.FullName); };
            c.MouseEnter += (_, _) => card.FillColor = Theme.Hover;
            c.MouseLeave += (_, _) => { if (!card.ClientRectangle.Contains(card.PointToClient(Cursor.Position))) card.FillColor = Theme.Card; };
        }
        _ = LoadThumb(f.FullName, pic);
        return card;
    }

    static async Task LoadThumb(string clip, PictureBox target)
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KillClipper", "thumbs");
        string jpg = Path.Combine(dir, Path.GetFileNameWithoutExtension(clip) + "_169.jpg");
        try
        {
            if (!File.Exists(jpg) && Recorder.Ffmpeg != null)
            {
                Directory.CreateDirectory(dir);
                // Bild kurz vor Clip-Ende ≈ der Kill-Moment, auf 16:9 zugeschnitten
                await Recorder.RunFfmpeg($"-hide_banner -loglevel error -y -sseof -6 -i \"{clip}\" -frames:v 1 -vf \"scale=472:266:force_original_aspect_ratio=increase,crop=472:266\" -q:v 3 \"{jpg}\"");
            }
            using var fs = File.OpenRead(jpg);
            target.Image = Image.FromStream(fs);
        }
        catch { }   // kein Vorschaubild – Platzhalter bleibt
    }

    static void Open(string f) => Process.Start(new ProcessStartInfo(f) { UseShellExecute = true });

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

    sealed class DarkColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected => Theme.Hover;
        public override Color MenuItemBorder => Theme.Hover;
        public override Color MenuBorder => Theme.Border;
        public override Color ToolStripDropDownBackground => Theme.Card;
    }
}

/// <summary>App-Logo: roter Rahmen mit Sucher-Ecken und REC-Punkt (gleiches Motiv wie Start-Animation und Icon).</summary>
public sealed class LogoBadge : Control
{
    public LogoBadge() { SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true); BackColor = Color.Transparent; }

    protected override void OnPaint(PaintEventArgs pe) => Draw(pe.Graphics, new RectangleF(0, 0, Width, Height), 1f);

    public static void Draw(Graphics g, RectangleF r, float alpha)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int A(float v) => (int)Math.Clamp(v * alpha * 255, 0, 255);
        using (var path = Ui.Round(r, r.Width * 0.26f))
        using (var b = new LinearGradientBrush(r, Color.FromArgb(A(1), Theme.AccentLight), Color.FromArgb(A(1), Theme.AccentDark), 45f))
            g.FillPath(b, path);
        float w = r.Width, m = w * 0.22f, L = w * 0.16f;
        using var p = new Pen(Color.FromArgb(A(0.95f), Color.White), Math.Max(1.5f, w * 0.06f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
        {
            float cx = r.X + w / 2 + sx * (w / 2 - m), cy = r.Y + w / 2 + sy * (w / 2 - m);
            g.DrawLines(p, new[] { new PointF(cx, cy - sy * L), new PointF(cx, cy), new PointF(cx - sx * L, cy) });
        }
        float d = w * 0.2f;
        using var dot = new SolidBrush(Color.FromArgb(A(1), Color.White));
        g.FillEllipse(dot, r.X + (w - d) / 2, r.Y + (w - d) / 2, d, d);
    }
}
