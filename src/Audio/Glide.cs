namespace Raden.Audio;

/// <summary>Listens how the tones of a guitar move after the stroke: bent, slid, trembling. It follows each written note through the spectrum with all its overtones at once. It also hears how much the amplifier distorts.</summary>
public sealed class Glider {
    const int Rate = 22050, N = 4096, Win = 2048, Hop = 441, Bins = 960, Side = 38, D = 2 * Side + 1, Most = 9; const double Hz = Rate / (double)N;
    readonly Resampler _rs = new(Rate, 44100); readonly List<float> _x = new(); long _x0 = -Win / 2, _f; readonly Fft _fft = new(N); readonly List<float[]> _w = new(); long _w0; readonly List<byte> _rough = new(); readonly List<float> _tune = new(); float _off; float _r; readonly double[] _sum = new double[Bins + 1];
    static readonly float[] Hann = Enumerable.Range(0, Win).Select(i => .5f - .5f * MathF.Cos(MathF.Tau * i / Win)).ToArray();
    public Glider() { for (int i = 0; i < Win / 2; i++) _x.Add(0); }
    /// <summary>One channel at 44.1 kHz; it has to be here before the notes that lie in it.</summary>
    public void Feed(ReadOnlySpan<float> x) { _rs.Run(x, _x); Frames(); } public void End() { _rs.End(_x); for (int i = 0; i < Win; i++) _x.Add(0); Frames(); }
    void Frames() {
        int a = 0; for (; a + Win <= _x.Count; a += Hop, _f++) {
            float pk = 0; for (int i = 0; i < Win; i++) { float v = _x[a + i]; pk = Math.Max(pk, Math.Abs(v)); _fft.Re[i] = v * Hann[i]; _fft.Im[i] = 0; } Array.Clear(_fft.Re, Win, N - Win); Array.Clear(_fft.Im, Win, N - Win); var w = new float[Bins]; if (pk > .002f) {
                _fft.Run(); _sum[0] = 0; for (int k = 0; k < Bins; k++) { float p = MathF.Sqrt(_fft.Re[k] * _fft.Re[k] + _fft.Im[k] * _fft.Im[k]); w[k] = p; _sum[k + 1] = _sum[k] + p; } Rough(w, pk);
                // what stands out from its surroundings counts, not how loud it is
                for (int k = 0; k < Bins; k++) { int l = Math.Max(0, k - 28), h = Math.Min(Bins, k + 29); float m = (float)((_sum[h] - _sum[l]) / (h - l)) + 1e-6f; w[k] = Math.Min(3, Math.Max(0, w[k] / m - .8f)); }
            } else Rough(null, pk); _w.Add(w); }
        _x.RemoveRange(0, a); _x0 += a; if (_w.Count > 3500) { int n = _w.Count - 3000; _w.RemoveRange(0, n); _w0 += n; }
    }
    /// <summary>A clean string has a few clear overtones with silence between them; a distorted one fills the gaps up to the top.</summary>
    void Rough(float[] w, float pk) {
        float g = 0; if (w != null) { double low = 0, lg = 0, sm = 0; int n = 0; for (int k = (int)(90 / Hz); k < (int)(900 / Hz); k++) low = Math.Max(low, w[k]); for (int k = (int)(900 / Hz); k < Bins; k++) { lg += Math.Log(w[k] + 1e-7); sm += w[k]; n++; } double mean = sm / n, flat = Math.Exp(lg / n) / (mean + 1e-9), high = 20 * Math.Log10((mean + 1e-9) / (low + 1e-9)); Flat = flat; High = high; g = 1 / (1 + MathF.Exp(-(float)(A0 + A1 * flat + A2 * high))); }
        if (w != null) _r += (g - _r) * .06f; /* an amplifier is set for a while, and silence says nothing about it */ if ((_f & 1) == 0) _rough.Add((byte)Math.Clamp(_r * 255, 0, 255)); Trace?.Invoke(_f * .02, Flat, High, g);
    }
    internal Action<double, double, double, float> Trace; double Flat, High; /* fitted to clean guitars, and the same ones through amplifiers of different strength */ const double A0 = 6.21, A1 = 1.38, A2 = .199;
    /// <summary>The distortion that has been heard since the last time, a value every 40 ms.</summary>
    public byte[] Take() { var r = _rough.ToArray(); _rough.Clear(); return r; }

    readonly List<PNote> _near = new(); /// <summary>The notes that sound around the ones that are followed next; they come in the order in which they begin.</summary>
    public void Know(IEnumerable<PNote> n) { _near.AddRange(n); if (_near.Count > 400) _near.RemoveRange(0, _near.Count - 300); }
    /// <summary>The spectrum without the overtones of everything else that is sounding: what is left belongs to this note alone.</summary>
    float[][] Alone(PNote q, long a, int n) {
        var v = new float[n][]; for (int t = 0; t < n; t++) v[t] = _w[(int)(a - _w0) + t]; var own = new bool[n]; foreach (var o in _near) { if (o.Pitch == q.Pitch && Math.Abs(o.On - q.On) < .08 || o.On > q.Off || o.Off + .15 < q.On) continue; /* the tone before or after on the same string is this one on its way */ bool kin = Math.Abs(o.Pitch - q.Pitch) <= 5; if (kin && (Math.Abs(o.Off - q.On) < .05 || Math.Abs(o.On - q.Off) < .05)) continue; int t0 = (int)Math.Max(0, (long)((o.On - .03) / .02) - a), t1 = (int)Math.Min(n - 1, (long)((o.Off + .15) / .02) - a); double f = 440 * Math.Pow(2, (o.Pitch - 69) / 12.0) / Hz; for (int t = t0; t <= t1; t++) { if (!own[t]) { v[t] = (float[])v[t].Clone(); own[t] = true; } var w = v[t]; for (int h = 1; h < 40; h++) { double x = h * f, r = Math.Max(3.2, x * .03); if (x - r >= Bins) break; for (int k = Math.Max(0, (int)Math.Ceiling(x - r)); k <= x + r && k < Bins; k++) w[k] = 0; } } } return v;
    }
    /// <summary>How a note moves, or null when it stays where it is.</summary>
    public sbyte[] Follow(PNote q) {
        long a = (long)Math.Ceiling((q.On + (q.Tied ? .005 : .035)) / .02), b = (long)Math.Floor((q.Off - .015) / .02); a = Math.Max(a, _w0); b = Math.Min(b, _w0 + _w.Count - 1); int n = (int)(b - a + 1); if (n < 5) return null; n = Math.Min(n, 500);
        double f0 = 440 * Math.Pow(2, (q.Pitch - 69) / 12.0) / Hz; int H = Math.Clamp((int)(Bins * .78 / f0), 1, 12); var wn = Alone(q, a, n); var s = new float[n, D]; for (int d = 0; d < D; d++) { double f = f0 * Math.Pow(2, (d - Side) / 144.0); for (int h = 1; h <= H; h++) { double x = f * h; int i = (int)x; if (i + 1 >= Bins) break; float u = (float)(x - i), g = 1 / MathF.Sqrt(h + 1); for (int t = 0; t < n; t++) { var w = wn[t]; s[t, d] += g * (w[i] * (1 - u) + w[i + 1] * u); } } }
        // the best way through: it may move, but not for nothing
        var c = new float[D]; var c2 = new float[D]; var from = new sbyte[n, D]; for (int d = 0; d < D; d++) c[d] = s[0, d] - .02f * Math.Abs(d - Side); for (int t = 1; t < n; t++) { for (int d = 0; d < D; d++) { float best = -1e9f; int bi = 0; for (int j = Math.Max(-Most, -d); j <= Most && d + j < D; j++) { float v = c[d + j] - .055f * Math.Abs(j); if (v > best) { best = v; bi = j; } } c2[d] = best + s[t, d] - .004f * Math.Abs(d - Side); from[t, d] = (sbyte)bi; } (c, c2) = (c2, c); }
        int e = 0; for (int d = 1; d < D; d++) if (c[d] > c[e]) e = d; var way = new int[n]; for (int t = n - 1; t >= 0; t--) { way[t] = e - Side; if (t > 0) e += from[t, e]; }
        // against standing still
        float moved = 0, still = -1e9f; int at = 0; for (int t = 0; t < n; t++) moved += s[t, way[t] + Side]; for (int d = Side - 7; d <= Side + 7; d++) { float v = 0; for (int t = 0; t < n; t++) v += s[t, d]; if (v > still) { still = v; at = d - Side; } } if (_tune.Count < 400) { _tune.Add(at); if (_tune.Count % 8 == 0) _off = _tune.OrderBy(v => v).ElementAt(_tune.Count / 2); }
        int lo = way.Min(), hi = way.Max(); Gain = (moved - still) / n; All = moved / n; Span = hi - lo; if (Span < 6 || Gain < Least + .8f / n || Gain < All * .05f || All < Enough) return null; /* a hand that moves far does not do it to and fro */ int all = 0; for (int t = 1; t < n; t++) all += Math.Abs(way[t] - way[t - 1]); bool both = lo < -6 && hi > 6, arch = (lo > -4 || hi < 4) && Math.Abs(way[0]) < 8 && Math.Abs(way[n - 1]) < 8; /* and only a string that is pushed and let go comes back from so far */ if (Span > 14 && all > (both || Span > 30 && !arch ? 1.45f : Span > 30 ? 2.3f : 2.6f) * Span) return null;
        int z = (int)Math.Ceiling((q.Off - q.On) / .02) + 1, k0 = (int)(a - (long)Math.Floor(q.On / .02)); var o = new sbyte[Math.Max(2, z)]; for (int i = 0; i < o.Length; i++) { int t = Math.Clamp(i - k0, 0, n - 1); float v = (way[Math.Max(0, t - 1)] + 2 * way[t] + way[Math.Min(n - 1, t + 1)]) / 4f - _off; o[i] = (sbyte)Math.Clamp(MathF.Round(v), -60, 60); } return o;
    }
    const float Least = .22f, Enough = 2; internal float Gain, All; internal int Span;
}
