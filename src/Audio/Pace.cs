namespace Raden.Audio;

/// <summary>How long a split will take, learned from the splits before. Every newer one counts for more, so a Raden that splits faster or slower shows it after a song or two.</summary>
public sealed class Pace {
    /// <summary>The newest last: length of the song and time it took, both in seconds, and the version of Raden.</summary>
    public List<Run> Runs { get; set; } = new(); public sealed record Run(double Song, double Took, string By);
    const double Fade = .6, Other = .5; const int Keep = 16;
    public void Add(double song, double took) { if (song < 5 || took <= 0 || double.IsNaN(took)) return; Runs.Add(new(Math.Round(song, 1), Math.Round(took, 1), Net.Updater.Mine.ToString())); if (Runs.Count > Keep) Runs.RemoveRange(0, Runs.Count - Keep); }
    /// <summary>A start that is the same for every song and a share that grows with its length, fitted to what was measured. start and rate are what is believed before the first split; the start is believed more, because songs of one length say nothing about it.</summary>
    public double Guess(double song, double start, double rate) {
        double a = 4 / (start * start + 1), b = 0, c = .12 / (rate * rate), u = a * start, v = c * rate, w = 1; string mine = Net.Updater.Mine.ToString();
        for (int i = Runs.Count - 1; i >= 0; i--, w *= Fade) { var r = Runs[i]; double k = w * (r.By == mine ? 1 : Other) / (r.Took * r.Took); a += k; b += k * r.Song; c += k * r.Song * r.Song; u += k * r.Took; v += k * r.Took * r.Song; }
        double d = a * c - b * b; if (d <= 1e-12) return start + rate * song; double s = (u * c - v * b) / d, q = (a * v - b * u) / d; if (s < 0) { s = 0; q = v / c; } if (q < 0) { q = 0; s = u / a; } return Math.Max(2, s + q * song);
    }
}
