using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using KillClipper.Core;

namespace KillClipper;

/// <summary>
/// Durchsichtiges, nicht anklickbares Fenster über dem Spiel (wie ein Fadenkreuz-Overlay).
/// Kein Eingriff in Fortnite – Windows legt es nur obendrauf; sichtbar im Fenster-Vollbild-Modus.
/// </summary>
public sealed class Overlay : Window
{
    readonly Engine e;
    readonly TextBlock kills = new() { FontSize = 30, FontWeight = FontWeights.Bold };
    readonly TextBlock rec = new() { FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Brush("#98989D"), VerticalAlignment = VerticalAlignment.Center };
    readonly Ellipse recDot = new() { Width = 7, Height = 7, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly Border streak = new() { CornerRadius = new CornerRadius(6), Background = Brush("#FF453A"), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock streakText = new() { FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
    readonly TextBlock[] mats = { new(), new(), new() };
    readonly StackPanel matsRow = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
    readonly Border toast = new() { CornerRadius = new CornerRadius(8), Background = Brush("#E630D158"), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 8, 0, 0), Opacity = 0, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBlock toastText = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
    DateTime previewUntil;

    public Overlay(Engine e)
    {
        this.e = e;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
        FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");

        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
        top.Children.Add(recDot); top.Children.Add(rec);
        var killRow = new StackPanel { Orientation = Orientation.Horizontal };
        killRow.Children.Add(kills);
        killRow.Children.Add(new TextBlock { Text = "KILLS", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brush("#98989D"), Margin = new Thickness(6, 0, 0, 5), VerticalAlignment = VerticalAlignment.Bottom });
        streak.Child = streakText;
        killRow.Children.Add(streak);
        string[] col = { "#C8A27A", "#B5B5BA", "#8FB3D9" };   // Holz, Stein, Metall
        for (int i = 0; i < 3; i++)
        {
            matsRow.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2.5), Background = Brush(col[i]), Margin = new Thickness(i == 0 ? 0 : 12, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            mats[i].FontSize = 13; mats[i].FontWeight = FontWeights.SemiBold;
            matsRow.Children.Add(mats[i]);
        }
        toast.Child = toastText;

        var stack = new StackPanel();
        stack.Children.Add(top); stack.Children.Add(killRow); stack.Children.Add(matsRow);
        var card = new Border
        {
            Background = Brush("#B81C1C1E"), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 10, 16, 12),
            BorderBrush = Brush("#26FFFFFF"), BorderThickness = new Thickness(1), Child = stack,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.35 }
        };
        var root = new StackPanel { Margin = new Thickness(12) };
        root.Children.Add(card); root.Children.Add(toast);
        Content = root;
        foreach (var t in new[] { kills }.Concat(mats)) t.Foreground = Brushes.White;

        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            // klick-durchlässig, nie im Fokus, nicht in Alt-Tab
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80000 | 0x80 | 0x8000000);
        };
        e.Changed += Refresh;
        e.Message += (m, ok) => { if (ok) Toast("✓ " + m); };
        Refresh();
    }

    public void Preview(double seconds = 5) { previewUntil = DateTime.Now.AddSeconds(seconds); UpdateVisibility(); }

    public void Refresh()
    {
        kills.Text = e.Tracker.SessionKills.ToString();
        bool on = e.Recording;
        rec.Text = on ? "REC" : "AUS";
        recDot.Fill = Brush(on ? "#FF453A" : "#636366");
        streak.Visibility = e.Tracker.Streak >= 2 ? Visibility.Visible : Visibility.Collapsed;
        streakText.Text = ClipInfo.Title(e.Tracker.Streak).ToUpperInvariant();
        matsRow.Visibility = e.S.OverlayMats ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < 3; i++) mats[i].Text = e.Mats?[i].ToString() ?? "–";
    }

    void Toast(string text)
    {
        toastText.Text = text;
        var a = new DoubleAnimationUsingKeyFrames();
        a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.2))));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.2))));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.6))));
        toast.BeginAnimation(OpacityProperty, a);
    }

    /// <summary>Alle 200 ms: nur zeigen, wenn eingeschaltet und Fortnite vorne ist (oder Vorschau läuft).</summary>
    public void UpdateVisibility()
    {
        bool show = e.S.Overlay && (DateTime.Now < previewUntil || KillDetector.FortniteInFront());
        if (show && !IsVisible) Show();
        else if (!show && IsVisible) Hide();
        if (!show) return;
        double w = SystemParameters.PrimaryScreenWidth, h = SystemParameters.PrimaryScreenHeight;
        (Left, Top) = e.S.OverlayPos switch
        {
            0 => (8, 8.0),
            2 => (w - ActualWidth - 8, h * 0.38),
            3 => ((w - ActualWidth) / 2, h - ActualHeight - h * 0.16),
            _ => (8, h * 0.38),
        };
    }

    public static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex);

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
}
