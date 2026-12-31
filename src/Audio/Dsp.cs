using System.Runtime.CompilerServices;
namespace Raden.Audio;

/// <summary>In-place radix-2 complex FFT with cached twiddles.</summary>
public sealed class Fft {
    public readonly int N; readonly int _log; readonly float[] _c, _s; readonly int[] _rev;
    public readonly float[] Re, Im;
    public Fft(int n) {
        N = n; _log = (int)Math.Round(Math.Log2(n)); Re = new float[n]; Im = new float[n];
        _c = new float[n / 2]; _s = new float[n / 2]; _rev = new int[n];
        for (int i = 0; i < n / 2; i++) { _c[i] = (float)Math.Cos(2 * Math.PI * i / n); _s[i] = -(float)Math.Sin(2 * Math.PI * i / n); }
        for (int i = 0; i < n; i++) { int r = 0; for (int b = 0; b < _log; b++) if ((i & (1 << b)) != 0) r |= 1 << (_log - 1 - b); _rev[i] = r; }
    }
    public void Run() {
        var re = Re; var im = Im;
        for (int i = 0; i < N; i++) { int j = _rev[i]; if (j > i) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); } }
        for (int len = 2; len <= N; len <<= 1) {
            int h = len >> 1, st = N / len;
            for (int i = 0; i < N; i += len)
                for (int k = 0, t = 0; k < h; k++, t += st) {
                    int a = i + k, b = a + h; float c = _c[t], s = _s[t];
                    float xr = re[b] * c - im[b] * s, xi = re[b] * s + im[b] * c;
                    re[b] = re[a] - xr; im[b] = im[a] - xi; re[a] += xr; im[a] += xi;
                }
        }
    }
}

/// <summary>RBJ biquad.</summary>
public struct Biquad {
    float b0, b1, b2, a1, a2, z1, z2;
    public static Biquad LowPass(float f, float q, float sr) { var w = MathF.Tau * f / sr; float c = MathF.Cos(w), a = MathF.Sin(w) / (2 * q), n = 1 / (1 + a); return new Biquad { b0 = (1 - c) / 2 * n, b1 = (1 - c) * n, b2 = (1 - c) / 2 * n, a1 = -2 * c * n, a2 = (1 - a) * n }; }
    public static Biquad HighPass(float f, float q, float sr) { var w = MathF.Tau * f / sr; float c = MathF.Cos(w), a = MathF.Sin(w) / (2 * q), n = 1 / (1 + a); return new Biquad { b0 = (1 + c) / 2 * n, b1 = -(1 + c) * n, b2 = (1 + c) / 2 * n, a1 = -2 * c * n, a2 = (1 - a) * n }; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Run(float x) { float y = b0 * x + z1; z1 = b1 * x - a1 * y + z2; z2 = b2 * x - a2 * y; return y; }
}

/// <summary>Polyphase windowed-sinc resampler from 48 kHz: 147/320 gives 22.05 kHz, 147/160 gives 44.1 kHz.</summary>
public sealed class Down22 {
    const int L = 147, Taps = 48; readonly int M;
    readonly float[] _h = new float[L * Taps]; readonly float[] _buf = new float[8192]; int _n; int _phase;
    public Down22(int m = 320) {
        M = m; double fc = 0.94 * L / M / 2;
        for (int p = 0; p < L; p++) {
            double sum = 0;
            for (int k = 0; k < Taps; k++) {
                double x = k - (Taps / 2 - 1) - (double)p / L, w = 0.5 + 0.5 * Math.Cos(Math.PI * Math.Clamp(x / (Taps / 2), -1, 1));
                double s = Math.Abs(x) < 1e-9 ? 2 * fc : Math.Sin(2 * Math.PI * fc * x) / (Math.PI * x);
                _h[p * Taps + k] = (float)(s * w); sum += s * w;
            }
            for (int k = 0; k < Taps; k++) _h[p * Taps + k] /= (float)sum;
        }
        _n = Taps / 2 - 1; // zero prefix keeps output aligned with input time
    }
    public void Run(ReadOnlySpan<float> x, List<float> dst) {
        int off = 0;
        while (off < x.Length) {
            int take = Math.Min(x.Length - off, _buf.Length - _n); x.Slice(off, take).CopyTo(_buf.AsSpan(_n)); _n += take; off += take;
            int pos = 0;
            while (pos + Taps <= _n) {
                float a = 0; int b = _phase * Taps; for (int k = 0; k < Taps; k++) a += _buf[pos + k] * _h[b + k];
                dst.Add(a); _phase += M; pos += _phase / L; _phase %= L;
            }
            Array.Copy(_buf, pos, _buf, 0, _n - pos); _n -= pos;
        }
    }
}

/// <summary>Single-producer single-consumer stereo ring.</summary>
public sealed class StereoRing {
    readonly float[] _d; readonly int _cap; long _w, _r;
    public StereoRing(int frames) { _cap = frames; _d = new float[frames * 2]; }
    public int Available => (int)(Volatile.Read(ref _w) - Volatile.Read(ref _r));
    public void Write(float l, float r) { long w = _w; if (w - Volatile.Read(ref _r) >= _cap) return; int i = (int)(w % _cap) * 2; _d[i] = l; _d[i + 1] = r; Volatile.Write(ref _w, w + 1); }
    public int Read(Span<float> dst, int frames, bool add) {
        int n = Math.Min(frames, Available); long r = _r;
        for (int k = 0; k < n; k++) { int i = (int)((r + k) % _cap) * 2; if (add) { dst[2 * k] += _d[i]; dst[2 * k + 1] += _d[i + 1]; } else { dst[2 * k] = _d[i]; dst[2 * k + 1] = _d[i + 1]; } }
        Volatile.Write(ref _r, r + n); return n;
    }
    public void Skip(int n) => Volatile.Write(ref _r, _r + Math.Min(n, Available));
}
