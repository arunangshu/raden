using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
namespace Raden.Audio;

/// <summary>Spleeter's vocal network (Deezer): from the spectrum of both channels it estimates the part that is sung. 44.1 kHz, windows of 4096 samples every 1024.</summary>
public sealed class VoiceNet : IDisposable {
    public const int NFft = 4096, Hop = 1024, Bins = 1024; public const double Sr = 44100, FrameDt = Hop / Sr; public const float Hz = (float)(Sr / NFft); readonly InferenceSession _ort; static readonly float[] Win = Enumerable.Range(0, NFft).Select(i => .5f - .5f * MathF.Cos(MathF.Tau * i / NFft)).ToArray();
    public VoiceNet(string dir, int threads = 2) { var o = new SessionOptions { IntraOpNumThreads = threads, InterOpNumThreads = 1 }; o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0"); _ort = new InferenceSession(Path.Combine(dir, "vocals.onnx"), o); }
    /// <summary>Magnitudes of left and right from one transform.</summary>
    public static void Spectrum(Fft f, ReadOnlySpan<float> l, ReadOnlySpan<float> r, Span<float> ml, Span<float> mr) { for (int i = 0; i < NFft; i++) { f.Re[i] = l[i] * Win[i]; f.Im[i] = r[i] * Win[i]; } f.Run(); ml[0] = Math.Abs(f.Re[0]); mr[0] = Math.Abs(f.Im[0]); for (int k = 1; k < Bins; k++) { float a = f.Re[k], b = f.Im[k], c = f.Re[NFft - k], d = f.Im[NFft - k]; ml[k] = .5f * MathF.Sqrt((a + c) * (a + c) + (b - d) * (b - d)); mr[k] = .5f * MathF.Sqrt((b + d) * (b + d) + (c - a) * (c - a)); } }
    /// <summary>In and out: channel, frame, bin.</summary>
    public float[] Run(float[] x, int frames) { var t = new DenseTensor<float>(x.AsMemory(0, 2 * frames * Bins), new[] { 2, 1, frames, Bins }); using var r = _ort.Run(new[] { NamedOnnxValue.CreateFromTensor("x", t) }); return ((DenseTensor<float>)r.First().Value).Buffer.ToArray(); }
    public const int Lo = 14, Hi = 464; // 150 Hz to 5 kHz: where a voice is
    /// <summary>How the mouth is shaped: centres of the two lowest formants against typical ones for a i u e o.</summary>
    public static void Vowel(float f1, float f2, Span<float> v) { ReadOnlySpan<float> a = stackalloc float[] { 690, 370, 400, 520, 500 }, b = stackalloc float[] { 1450, 2250, 1250, 1950, 1120 }; float s = 0; for (int i = 0; i < 5; i++) { float x = (f1 - a[i]) / 110, y = (f2 - b[i]) / 330; v[i] = MathF.Exp(-.5f * (x * x + y * y)) + 1e-4f; s += v[i]; } for (int i = 0; i < 5; i++) v[i] /= s; }
    public void Dispose() => _ort.Dispose();
}

/// <summary>Decides from moment to moment whether somebody is singing: opens on clear evidence, closes when it has been gone for two readings.</summary>
public struct VoiceGate { int _yes, _no; public bool On; public bool Step(float q) { if (q > .19f) { _yes++; _no = 0; } else if (q < .12f) { _no++; _yes = 0; } else _no = 0; if (!On && (_yes >= 2 || q > .42f)) On = true; else if (On && _no >= 2) On = false; return On; } public void Reset() { On = false; _yes = _no = 0; } }

/// <summary>Finds the singing in live music about ten times a second. The rest of the analysis uses the mask to listen to the voice alone.</summary>
public sealed class VoiceTracker : IDisposable {
    const int T = 128, B = VoiceNet.Bins; readonly VoiceNet _net; readonly Down22 _dl = new(160), _dr = new(160); readonly List<float> _l = new(), _r = new(); readonly float[] _mag = new float[2 * T * B], _in = new float[2 * T * B]; long _n, _done; readonly Fft _fft = new(VoiceNet.NFft); readonly object _lk = new(); Thread _th; volatile bool _run, _busy; readonly AutoResetEvent _go = new(false); VoiceGate _gate; float _mean;
    /// <summary>Share of the voice in each bin of the newest frame.</summary>
    public float[] Mask = new float[B]; public volatile bool Singing; public volatile float Level; public double LastMs; public float Gain = 1; float _ms = 20;
    public VoiceTracker(string dir) => _net = new VoiceNet(dir);
    public void Start() { _run = true; _th = new Thread(() => { while (_run) { _go.WaitOne(500); if (!_busy) continue; try { RunOnce(); } catch (Exception e) { Log.Write("voice: " + e.Message); } _busy = false; } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "voice-nn" }; _th.Start(); }
    /// <summary>48 kHz interleaved stereo.</summary>
    public void Feed(ReadOnlySpan<float> st) {
        Span<float> l = stackalloc float[240], r = stackalloc float[240]; for (int o = 0; o < st.Length; o += 480) { int n = Math.Min(240, (st.Length - o) / 2); for (int i = 0; i < n; i++) { l[i] = st[o + 2 * i]; r[i] = st[o + 2 * i + 1]; } _dl.Run(l[..n], _l); _dr.Run(r[..n], _r); }
        while (_l.Count >= VoiceNet.NFft && _r.Count >= VoiceNet.NFft) { int s = (int)(_n % T); var a = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_l); var b = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_r); lock (_lk) { VoiceNet.Spectrum(_fft, a, b, _mag.AsSpan(s * B, B), _mag.AsSpan((T + s) * B, B)); _n++; } _l.RemoveRange(0, VoiceNet.Hop); _r.RemoveRange(0, VoiceNet.Hop); }
    }
    /// <summary>Runs every three frames, or less often when the processor needs longer.</summary>
    public void MaybeRun() { if (!_busy && _n - _done >= Math.Max(3, (int)(_ms * 2.2f / 23.2f))) { _busy = true; _go.Set(); } }
    public void Reset() { lock (_lk) { Array.Clear(_mag); _gate.Reset(); _mean = 0; Singing = false; Level = 0; } }
    public void RunOnce() {
        long n; float g = Gain; lock (_lk) { n = _n; if (n == _done) return; for (int c = 0; c < 2; c++) for (int i = 0; i < T; i++) { int s = (int)((n + i) % T); Array.Copy(_mag, (c * T + s) * B, _in, (c * T + i) * B, B); } } _done = n; for (int i = 0; i < _in.Length; i++) _in[i] *= g; var sw = System.Diagnostics.Stopwatch.StartNew(); var y = _net.Run(_in, T); LastMs = sw.Elapsed.TotalMilliseconds; _ms += ((float)LastMs - _ms) * .2f;
        var m = new float[B]; float v = 0, x = 0; for (int f = T - 2; f < T; f++) for (int c = 0; c < 2; c++) for (int k = 0; k < B; k++) { float a = _in[(c * T + f) * B + k], b = Math.Clamp(y[(c * T + f) * B + k], 0, a); m[k] += b / (a + 1e-6f) * .25f; if (k >= VoiceNet.Lo && k < VoiceNet.Hi) { v += b * b; x += a * a; } }
        v = MathF.Sqrt(v / 2); x = MathF.Sqrt(x / 2); float all = 0; int cnt = 0; for (int f = 0; f < T; f += 4) { float e = 0; for (int c = 0; c < 2; c++) for (int k = VoiceNet.Lo; k < VoiceNet.Hi; k++) { float a = _in[(c * T + f) * B + k]; e += a * a; } if (e > 1e-3f) { all += MathF.Sqrt(e); cnt++; } } _mean = cnt > 0 ? all / cnt : 0; float q = Math.Min(v / (x + 1e-6f), v / (_mean * 1.0f + 1e-6f)); Level = q; lock (_lk) { Mask = m; Singing = _gate.Step(q); }
    }
    public void Dispose() { _run = false; _go.Set(); _th?.Join(1000); _net.Dispose(); }
}
