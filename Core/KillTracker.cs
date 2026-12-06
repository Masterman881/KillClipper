namespace KillClipper.Core;

/// <summary>Fasst erkannte Kills zu Serien zusammen und sagt, wann welcher Clip gespeichert wird.</summary>
public sealed class KillTracker
{
    public const double Cooldown = 2.0;     // derselbe Banner bleibt ~2 s stehen
    public const double MaxSpan = 45;       // längste Serie in einem Clip; der Puffer ist dafür ausgelegt
    readonly List<DateTime> streak = new();
    public int SessionKills { get; private set; }
    public int Streak => streak.Count;

    /// <returns>true, wenn es ein neuer Kill war (nicht derselbe Banner).</returns>
    public bool Register(DateTime t)
    {
        if (streak.Count > 0 && (t - streak[^1]).TotalSeconds < Cooldown) return false;
        streak.Add(t);
        SessionKills++;
        return true;
    }

    /// <summary>Serie vorbei (Fenster abgelaufen und Nachlauf aufgenommen)? Dann Clip-Zeitraum zurückgeben.</summary>
    public (DateTime from, DateTime to, int kills)? Poll(DateTime now, Settings s)
    {
        if (streak.Count == 0) return null;
        double quiet = (now - streak[^1]).TotalSeconds;
        bool ended = quiet > Math.Max(s.StreakWindow, s.PostSeconds + 2) || (now - streak[0]).TotalSeconds > MaxSpan;
        if (!ended) return null;
        var r = (streak[0].AddSeconds(-s.PreSeconds), streak[^1].AddSeconds(s.PostSeconds), streak.Count);
        streak.Clear();
        return r.Count >= s.MinKills ? r : null;
    }
}
