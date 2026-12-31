using NAudio.CoreAudioApi;
using NAudio.Wave;
namespace Raden.Audio;

/// <summary>
/// Finds out how much later the microphone hears something than Raden's tap on the sound of the computer. It plays six short sounds, listens on both ways, and compares the times.
/// With the sound of the computer nothing has to be known about the way: a television holds sound and picture back alike. Through a microphone the sound arrives after all of that, and the picture is still to be held back, so the beat has to be shown earlier by exactly this time.
/// </summary>
public static class Echo {
    const int Rate = Capture.Rate; static readonly double[] When = { 0, .37, .81, 1.18, 1.71, 2.06 }; const double Len = .07; const float F0 = 900, F1 = 6000;
    /// <summary>Six soft chirps at uneven distances, so that they can only fit in one place.</summary>
    public static float[] Signal() { var s = new float[(int)((When[^1] + Len) * Rate)]; int n = (int)(Len * Rate); foreach (double w in When) { int at = (int)(w * Rate); for (int i = 0; i < n; i++) { double t = i / (double)Rate; s[at + i] = .34f * (.5f - .5f * MathF.Cos(MathF.Tau * i / n)) * (float)Math.Sin(2 * Math.PI * (F0 * t + (F1 - F0) * t * t / (2 * Len))); } } return s; }

    /// <summary>The place of the signal in a recording, in frames, and how clearly it stands out: 1 is nothing at all, a clean recording gives about 5.</summary>
    public static (double at, float sure) Find(float[] x, float[] sig) {
        int n = 1; while (n < x.Length + sig.Length) n <<= 1; var m = new Fft(n); var s = new Fft(n); Array.Copy(x, m.Re, x.Length); Array.Copy(sig, s.Re, sig.Length); m.Run(); s.Run(); int h = n / 2, a = (int)(F0 * .9 * n / Rate), b = (int)(F1 * 1.02 * n / Rate), w = Math.Max(4, (int)(120L * n / Rate)); var sum = new double[h + 1]; for (int i = 0; i < h; i++) sum[i + 1] = sum[i] + Math.Sqrt((double)m.Re[i] * m.Re[i] + (double)m.Im[i] * m.Im[i]);
        // music in the room is louder at some pitches than at others; every pitch gets the same say
        var c = new Fft(n); for (int i = a; i < b && i < h; i++) { int lo = Math.Max(0, i - w), hi = Math.Min(h, i + w); double g = (sum[hi] - sum[lo]) / (hi - lo) + 1e-12; float re = (float)((m.Re[i] * s.Re[i] + m.Im[i] * s.Im[i]) / g), im = (float)((m.Im[i] * s.Re[i] - m.Re[i] * s.Im[i]) / g); c.Re[i] = re; c.Im[i] = -im; /* the turn back is the same turn with the sign changed */ }
        c.Run(); int top = Math.Max(1, x.Length - sig.Length / 2); var e = new float[top]; int best = 0; for (int i = 0; i < top; i++) { e[i] = c.Re[i] * c.Re[i] + c.Im[i] * c.Im[i]; if (e[i] > e[best]) best = i; } float mx = e[best], next = 0; int near = Rate * 40 / 1000; for (int i = 0; i < top; i++) if (Math.Abs(i - best) > near) next = Math.Max(next, e[i]);
        // the straight way comes first, a wall may answer louder
        for (int i = Math.Max(1, best - Rate * 25 / 1000); i < best; i++) if (e[i] > mx * .35f && e[i] >= e[i - 1] && e[i] >= e[i + 1]) { best = i; break; } return (best, MathF.Sqrt(mx / Math.Max(next, 1e-20f)));
    }
    /// <summary>Plays the sounds and returns the difference in milliseconds, or null when the microphone does not hear them clearly.</summary>
    public static double? Measure() {
        try {
            var sig = Signal(); int lead = Rate / 2, tail = Rate; var st = new float[(lead + sig.Length + tail) * 2]; for (int i = 0; i < sig.Length; i++) st[2 * (lead + i)] = st[2 * (lead + i) + 1] = sig[i]; var by = new byte[st.Length * 4]; Buffer.BlockCopy(st, 0, by, 0, by.Length);
            using var o = new WasapiOut(AudioClientShareMode.Shared, true, 60); o.Init(new RawSourceWaveStream(new MemoryStream(by), WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2))); using var mic = new Capture.Ear(false); o.Play(); using var pc = new Capture.Ear(true); long end = Environment.TickCount64 + 6000; while (o.PlaybackState == PlaybackState.Playing && Environment.TickCount64 < end) Thread.Sleep(20);
            var (x, xo) = pc.Take(); var (y, yo) = mic.Take(); if (x.Length < sig.Length || y.Length < sig.Length) { Log.Write("echo: a device gave no sound"); return null; } var p = Find(x, sig); var q = Find(y, sig); double ms = (yo + q.at / Rate - xo - p.at / Rate) * 1000; Log.Write($"echo {ms:0} ms, clear {p.sure:0.0} / {q.sure:0.0}"); return p.sure > 2 && q.sure > 1.6f && ms is > 2 and < 900 ? ms : null;
        } catch (Exception e) { Log.Write("echo: " + e.Message); return null; }
    }
    /// <summary>Checks the search with a made-up room: the sounds are late, faint, come back from the walls, and music plays over them.</summary>
    public static int Test(string pcm) {
        Log.Echo = true; var raw = File.ReadAllBytes(pcm); int bad = 0; var o = new object(); Parallel.ForEach(new[] { 0, -24, -36, -44, -52, -99 }, new ParallelOptions { MaxDegreeOfParallelism = 4 }, db => { var rn = new Random(4); var sig = Signal(); var l = new List<string>(); foreach (int late in new[] { 37, 143, 210, 388 }) {
            var x = new float[(int)(3.6 * Rate)]; int from = rn.Next(raw.Length / 4 - x.Length), d = (int)((.5 + late / 1000.0) * Rate); double em = 0, es = 0; for (int i = 0; i < x.Length; i++) { x[i] = (BitConverter.ToInt16(raw, (from + i) * 4) + BitConverter.ToInt16(raw, (from + i) * 4 + 2)) / 65536f; em += x[i] * x[i]; } var y = new float[x.Length]; if (db > -99) { void Way(int more, float g) { for (int i = 0; i < sig.Length && d + more + i < y.Length; i++) y[d + more + i] += sig[i] * g; } Way(0, 1); for (int k = 1; k < 90; k++) Way(rn.Next(100, 9000), ((float)rn.NextDouble() - .5f) * .9f * MathF.Exp(-k / 30f)); } foreach (float v in y) es += v * v; float gm = (float)Math.Sqrt(sig.Sum(v => (double)v * v) / Math.Max(em, 1e-9)) * MathF.Pow(10, -(db == -99 ? -24 : db) / 20f); for (int i = 0; i < x.Length; i++) y[i] += x[i] * gm + ((float)rn.NextDouble() - .5f) * .002f;
            var (at, sure) = Find(y, sig); double err = (at - d) / Rate * 1000; bool said = sure > 1.6f, fail = db == -99 ? said : said && Math.Abs(err) > 6; if (fail) Interlocked.Increment(ref bad); l.Add($"{(said ? $"off {err:0.0} ms" : "not sure")} ({sure:0.0})"); } lock (o) Log.Write($"{(db == -99 ? "only music" : $"{db} dB against the music")}: {string.Join(", ", l)}"); }); Log.Write(bad == 0 ? "echo test passed" : $"echo test: {bad} wrong"); return bad == 0 ? 0 : 1;
    }
}
