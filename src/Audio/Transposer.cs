using System.Numerics;
namespace Raden.Audio;

/// <summary>
/// Plays a song some half tones higher or lower, faster or slower; neither changes the other. The sound is stretched in time by a phase vocoder and then read faster or slower.
/// Because any place of the song can be read at any time, every step looks at two spectra exactly one step apart, so the phases need no guessing;
/// neighbours of a peak keep their relation to it, both channels turn together, and at a drum hit the new parts start afresh, which keeps the hit sharp.
/// Low and high parts are treated apart: long windows for clean basses and chords, short ones for crisp cymbals and consonants.
/// </summary>
public sealed class Transposer {
    public const int Most = 12; public const double Slowest = .5, Fastest = 2; const int Fade = 2400; Voice _cur, _old; int _semi, _fade; double _speed = 1, _oldSpeed = 1, _oldAt, _next = -1; float[] _tmp = Array.Empty<float>(); readonly Stack<Voice> _spare = new();
    /// <summary>
    /// The sound from the place `at` of the song on. A frame of the result stands for `speed` frames of the song. Another pitch or speed is faded in.
    /// </summary>
    public void Read(ISound s, double at, Span<float> dst, int semi, double speed) {
        semi = Math.Clamp(semi, -Most, Most); speed = Math.Clamp(speed, Slowest, Fastest); int n = dst.Length / 2;
        if (Math.Abs(at - _next) > .5) { Drop(ref _old); _fade = 0; Drop(ref _cur); _cur = Take(at, semi, speed); }
        else if (semi != _semi || speed != _speed) { Drop(ref _old); _old = _cur; _oldSpeed = _speed; _oldAt = at; _cur = Take(at, semi, speed); _fade = Fade; }
        _semi = semi; _speed = speed; Do(s, at, dst, _cur);
        if (_fade > 0) { if (_tmp.Length < dst.Length) _tmp = new float[dst.Length]; var o = _tmp.AsSpan(0, dst.Length); Do(s, _oldAt, o, _old); _oldAt += n * _oldSpeed; for (int i = 0; i < n && _fade > 0; i++, _fade--) { float k = _fade / (float)Fade; k = k * k * (3 - 2 * k); dst[i * 2] += (o[i * 2] - dst[i * 2]) * k; dst[i * 2 + 1] += (o[i * 2 + 1] - dst[i * 2 + 1]) * k; } if (_fade == 0) Drop(ref _old); }
        _next = at + n * speed;
    }
    static void Do(ISound s, double at, Span<float> d, Voice v) { if (v == null) Take(s, (long)Math.Round(at), d); else v.Read(s, d); }
    void Drop(ref Voice v) { if (v != null) _spare.Push(v); v = null; } Voice Take(double at, int semi, double speed) { if (semi == 0 && speed == 1) return null; var v = _spare.Count > 0 ? _spare.Pop() : new Voice(); v.Start(at, semi, speed); return v; }
    /// <summary>Reads beyond both ends as silence.</summary>
    static void Take(ISound s, long at, Span<float> d) { int n = d.Length / 2, a = (int)Math.Clamp(-at, 0, n), b = (int)Math.Clamp(s.Frames - at, a, n); d[..(a * 2)].Clear(); d[(b * 2)..].Clear(); if (b > a) s.Read(at + a, d[(a * 2)..(b * 2)]); }

    sealed class Voice {
        const int Ring = 1 << 15, Taps = 24, Phases = 512; static readonly float[] Sinc = Kernel(); readonly float[] _l = new float[Ring], _r = new float[Ring]; long _clean; double _u, _rate, _stretch, _t0; readonly Band[] _bands = { new(4096, true), new(1024, false) };
        static float[] Kernel() { var k = new float[(Phases + 1) * Taps]; for (int p = 0; p <= Phases; p++) { double f = p / (double)Phases, sum = 0; for (int i = 0; i < Taps; i++) { double x = i - (Taps / 2 - 1) - f, y = Math.Abs(x) < 1e-9 ? 1 : Math.Sin(Math.PI * x * .96) / (Math.PI * x * .96), w = Math.Abs(x) < Taps / 2 ? .42 + .5 * Math.Cos(Math.PI * x / (Taps / 2)) + .08 * Math.Cos(2 * Math.PI * x / (Taps / 2)) : 0; k[p * Taps + i] = (float)(y * w); sum += y * w; } for (int i = 0; i < Taps; i++) k[p * Taps + i] /= (float)sum; } return k; }
        public void Start(double at, int semi, double speed) { _rate = Math.Pow(2, semi / 12.0); _stretch = _rate / speed; _t0 = at; _u = 0; Array.Clear(_l); Array.Clear(_r); _clean = -Taps; foreach (var b in _bands) b.Start(); }
        public void Read(ISound s, Span<float> d) {
            int n = d.Length / 2; for (int done = 0; done < n;) {
                int k = Math.Min(n - done, 1024); long need = (long)(_u + k * _rate) + Taps; foreach (var b in _bands) while (b.Ready < need) b.Next(s, _t0, _stretch, _rate, _l, _r, Ring - 1);
                for (int i = 0; i < k; i++) { long a = (long)Math.Floor(_u); float f = (float)(_u - a) * Phases; int p = (int)f; f -= p; int c0 = p * Taps, c1 = c0 + Taps; float l = 0, r = 0; for (int j = 0; j < Taps; j++) { float w = Sinc[c0 + j] + (Sinc[c1 + j] - Sinc[c0 + j]) * f; int q = (int)(a + j - (Taps / 2 - 1)) & (Ring - 1); l += _l[q] * w; r += _r[q] * w; } d[(done + i) * 2] = l; d[(done + i) * 2 + 1] = r; _u += _rate; }
                done += k; long keep = (long)_u - Taps; for (; _clean < keep; _clean++) { int q = (int)_clean & (Ring - 1); _l[q] = _r[q] = 0; }
            }
        }
    }

    /// <summary>One vocoder with its own length of window.</summary>
    sealed class Band {
        readonly int N, H, K; readonly bool _low; readonly float[] _w, _in, _gain; readonly Fft _a, _b, _y; readonly Complex32[] _xl, _xr, _pl, _pr, _yl, _yr; readonly float[] _mag; readonly int[] _peak; long _m; bool _new; double _gr; float _hush;
        readonly record struct Complex32(float R, float I) { public static Complex32 operator *(Complex32 a, Complex32 b) => new(a.R * b.R - a.I * b.I, a.R * b.I + a.I * b.R); public Complex32 Conj => new(R, -I); public float Sq => R * R + I * I; }
        public Band(int n, bool low) { N = n; H = n / 4; K = n / 2 + 1; _low = low; _w = new float[n]; for (int i = 0; i < n; i++) _w[i] = .5f - .5f * MathF.Cos(MathF.Tau * i / n); _in = new float[(n + H) * 2]; _gain = new float[K]; _a = new Fft(n); _b = new Fft(n); _y = new Fft(n); _xl = new Complex32[K]; _xr = new Complex32[K]; _pl = new Complex32[K]; _pr = new Complex32[K]; _yl = new Complex32[K]; _yr = new Complex32[K]; _mag = new float[K]; _peak = new int[K]; }
        public void Start() { _m = -3; _new = true; _gr = 0; _hush = 0; }
        /// <summary>Up to where the stretched sound is complete.</summary>
        public long Ready => _m * H - N / 2;
        public void Next(ISound s, double t0, double stretch, double rate, float[] outL, float[] outR, int mask) {
            if (_gr != rate) { _gr = rate; /* where the bands meet their phases differ, so it is their power that has to add up */ for (int k = 0; k < K; k++) { double hz = k * 48000.0 / N, x = Math.Clamp((hz - 1950) / 500, 0, 1), hi = x * x * (3 - 2 * x), g = _low ? Math.Pow(1 - hi, .6) : 1.07 * Math.Pow(hi, .6), top = 24000 / Math.Max(1, rate) * .985; _gain[k] = hz > top ? 0 : (float)g; } }
            long uc = _m * H, tc = (long)Math.Round(t0 + (uc <= 0 ? uc : uc / stretch)); // up to the first step nothing is stretched, so both bands start in phase
            Take(s, tc - N / 2 - H, _in); for (int i = 0; i < N; i++) { float w = _w[i]; _b.Re[i] = _in[i * 2] * w; _b.Im[i] = _in[i * 2 + 1] * w; int j = i + H; _a.Re[i] = _in[j * 2] * w; _a.Im[i] = _in[j * 2 + 1] * w; } _a.Run(); _b.Run(); Split(_a, _xl, _xr); Split(_b, _pl, _pr); for (int k = 0; k < K; k++) _mag[k] = _xl[k].Sq + _xr[k].Sq;
            if (_new || _m <= 0) { _new = false; for (int k = 0; k < K; k++) { _yl[k] = _xl[k]; _yr[k] = _xr[k]; } }
            else {
                bool hit = Hit(stretch); int np = 0; for (int k = 1; k < K - 1; k++) { float v = _mag[k]; if (v > _mag[k - 1] && v >= _mag[k + 1] && (k < 2 || v > _mag[k - 2]) && (k > K - 3 || v >= _mag[k + 2])) _peak[np++] = k; } if (np == 0) _peak[np++] = 1;
                int from = 0; for (int i = 0; i < np; i++) { int p = _peak[i], to = K; if (i + 1 < np) { int q = _peak[i + 1]; float lo = float.MaxValue; to = p + 1; for (int k = p + 1; k <= q; k++) if (_mag[k] < lo) { lo = _mag[k]; to = k; } }
                    bool left = _xl[p].Sq >= _xr[p].Sq; var x = left ? _xl[p] : _xr[p]; var was = left ? _pl[p] : _pr[p]; var y = left ? _yl[p] : _yr[p]; Complex32 turn = new(1, 0);
                    if (!(hit && x.Sq > 2.2f * was.Sq)) { var z = y * x * was.Conj; z *= x.Conj; float len = MathF.Sqrt(z.Sq); if (len > 1e-20f) turn = new(z.R / len, z.I / len); }
                    for (int k = from; k < to; k++) { _yl[k] = _xl[k] * turn; _yr[k] = _xr[k] * turn; } from = to; }
            }
            // back into sound: both channels share one transform, left as the real and right as the imaginary part
            for (int k = 0; k < K; k++) { float g = _gain[k]; var l = _yl[k]; var r = _yr[k]; float re = (l.R - r.I) * g, im = (l.I + r.R) * g; _y.Re[k] = re; _y.Im[k] = -im; if (k > 0 && k < N / 2) { _y.Re[N - k] = (l.R + r.I) * g; _y.Im[N - k] = -(-l.I + r.R) * g; } } _y.Im[0] = -_yr[0].R * _gain[0]; _y.Re[0] = _yl[0].R * _gain[0]; _y.Run();
            float sc = 1 / (1.5f * N); long u0 = uc - N / 2; for (int i = 0; i < N; i++) { long u = u0 + i; if (u < -Skirt) continue; int q = (int)u & mask; float w = _w[i] * sc; outL[q] += _y.Re[i] * w; outR[q] -= _y.Im[i] * w; } _m++;
        }
        const int Skirt = 12;
        void Split(Fft z, Complex32[] l, Complex32[] r) { for (int k = 0; k < K; k++) { int j = (N - k) & (N - 1); float a = z.Re[k], b = z.Im[k], c = z.Re[j], d = z.Im[j]; l[k] = new((a + c) * .5f, (b - d) * .5f); r[k] = new((b + d) * .5f, (c - a) * .5f); } }
        /// <summary>Does a sudden sound begin in the part of the song that this step stands for?</summary>
        bool Hit(double rate) {
            int B = N / 32, c = N / 2 + H, half = Math.Max(B, (int)(H / rate / 2)), a = Math.Max(1, (c - half) / B), e = Math.Min((N + H) / B - 1, (c + half) / B); float En(int b) { float v = 0; for (int i = Math.Max(1, b * B); i < (b + 1) * B; i++) { float x = _in[i * 2] + _in[i * 2 + 1] - _in[i * 2 - 2] - _in[i * 2 - 1]; v += x * x; } return v; }
            float past = 0; int n = 0; for (int b = Math.Max(0, a - 8); b < a; b++) { past += En(b); n++; } past /= Math.Max(1, n); bool hit = false; for (int b = a; b <= e; b++) { float v = En(b); if (v > 5 * past + 1e-5f * B && v > _hush * .5f) hit = true; past += (v - past) * .3f; _hush = Math.Max(v, _hush * .985f); } return hit;
        }
    }
}
