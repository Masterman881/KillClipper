using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using KillClipper.Core;

namespace KillClipper;

/// <summary>Standbild des Bildschirms; mit der Maus einen Rahmen ziehen. Ergebnis in % des Bildschirms.</summary>
public sealed class RegionPicker : Window
{
    double[] result;
    readonly Rectangle sel = new() { Stroke = Overlay.Brush("#0A84FF"), StrokeThickness = 2, Fill = Overlay.Brush("#330A84FF"), RadiusX = 4, RadiusY = 4 };
    readonly Canvas canvas = new() { Background = Brushes.Transparent, Cursor = Cursors.Cross };
    Point start;

    RegionPicker(BitmapSource shot, double[] current, string hint)
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false;
        Left = 0; Top = 0; Width = SystemParameters.PrimaryScreenWidth; Height = SystemParameters.PrimaryScreenHeight;
        var g = new Grid();
        g.Children.Add(new Image { Source = shot, Stretch = Stretch.Fill });
        g.Children.Add(new Border { Background = Overlay.Brush("#66000000") });
        canvas.Children.Add(sel);
        g.Children.Add(canvas);
        var pill = new Border
        {
            Background = Overlay.Brush("#E61C1C1E"), CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 10, 18, 10),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 30, 0, 0), IsHitTestVisible = false,
            Child = new TextBlock { Text = hint + "   ·   Esc = abbrechen", FontSize = 14, Foreground = Brushes.White, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI") }
        };
        g.Children.Add(pill);
        Content = g;
        Place(current[0] / 100 * Width, current[1] / 100 * Height, current[2] / 100 * Width, current[3] / 100 * Height);

        KeyDown += (_, k) => { if (k.Key == Key.Escape) Close(); };
        canvas.MouseLeftButtonDown += (_, m) => { start = m.GetPosition(canvas); canvas.CaptureMouse(); };
        canvas.MouseMove += (_, m) =>
        {
            if (!canvas.IsMouseCaptured) return;
            var p = m.GetPosition(canvas);
            Place(Math.Min(p.X, start.X), Math.Min(p.Y, start.Y), Math.Abs(p.X - start.X), Math.Abs(p.Y - start.Y));
        };
        canvas.MouseLeftButtonUp += (_, _) =>
        {
            canvas.ReleaseMouseCapture();
            if (sel.Width < 12 || sel.Height < 12) return;
            result = new[] { Canvas.GetLeft(sel) / Width * 100, Canvas.GetTop(sel) / Height * 100, sel.Width / Width * 100, sel.Height / Height * 100 }
                .Select(v => Math.Round(v, 1)).ToArray();
            Close();
        };
    }

    void Place(double x, double y, double w, double h) { Canvas.SetLeft(sel, x); Canvas.SetTop(sel, y); sel.Width = w; sel.Height = h; }

    /// <summary>Fenster weg, 3 s warten (Zeit, ins Spiel zu wechseln), Standbild aufnehmen, Rahmen ziehen lassen, Ausschnitt lesen.</summary>
    public static async Task<(double[] region, string text)> Pick(System.Windows.Forms.Form owner, double[] current, string hint)
    {
        owner.WindowState = System.Windows.Forms.FormWindowState.Minimized;
        await Task.Delay(3000);
        using var bmp = KillDetector.Capture(System.Windows.Forms.Screen.PrimaryScreen.Bounds);
        var ms = new MemoryStream();
        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Bmp);
        ms.Position = 0;
        var img = new BitmapImage();
        img.BeginInit(); img.StreamSource = ms; img.CacheOption = BitmapCacheOption.OnLoad; img.EndInit();
        var p = new RegionPicker(img, current, hint);
        p.ShowDialog();
        owner.WindowState = System.Windows.Forms.FormWindowState.Normal;
        owner.Activate();
        if (p.result == null) return (null, null);
        var px = KillDetector.ToPixels(p.result);
        using var crop = bmp.Clone(new System.Drawing.Rectangle(px.X - System.Windows.Forms.Screen.PrimaryScreen.Bounds.X, px.Y - System.Windows.Forms.Screen.PrimaryScreen.Bounds.Y,
            Math.Min(px.Width, bmp.Width - px.X), Math.Min(px.Height, bmp.Height - px.Y)), bmp.PixelFormat);
        string text;
        try { text = (await KillDetector.ReadTextAsync(crop)).Trim(); } catch (Exception ex) { text = ex.Message; }
        return (p.result, text);
    }
}
