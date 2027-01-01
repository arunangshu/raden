using System.Numerics;
using Microsoft.ML.OnnxRuntime;
namespace Raden.Audio;

/// <summary>A note that was written down: begin and end in seconds, MIDI pitch (drums: the drum), strength 0..1.
/// Way: how its tone moves while it sounds, for strings that are bent or slid along; null when it stays where it is.</summary>
public readonly record struct PNote(double On, double Off, int Pitch, float Vel, Way Way = null) {
    /// <summary>Reached by a glide from the note before, without a new stroke.</summary>
    public bool Tied => Way is { Tied: true }; /// <summary>How many half tones the tone is away from its pitch at a moment of the song.</summary>
    public float Bend(double t) => Way == null ? 0 : Way.At(t - On);
}
/// <summary>The movement of a tone: a step every 20 ms, twelve to the half tone.</summary>
public sealed class Way(sbyte[] c, bool tied) {
    public const double Step = .02; public const float Unit = 1 / 12f; public readonly sbyte[] C = c; public readonly bool Tied = tied;
    public float At(double t) { if (C.Length == 0) return 0; double x = Math.Clamp(t / Step, 0, C.Length - 1); int i = (int)x; float f = (float)(x - i); return (C[i] * (1 - f) + C[Math.Min(i + 1, C.Length - 1)] * f) * Unit; }
    public float Most => C.Length == 0 ? 0 : C.Max(v => Math.Abs((int)v)) * Unit;
}

/// <summary>Changes the sample rate by up/down with a long windowed sinc; output sample 0 lies exactly on input sample 0.</summary>
public sealed class Resampler {
    readonly int _l, _m, _h, _taps; readonly float[] _t; float[] _b = new float[16384]; int _n, _ph; long _in, _out;
    public Resampler(int up, int down, int zeros = 28) {
        int a = up, b = down; while (b != 0) (a, b) = (b, a % b); _l = up / a; _m = down / a; double lim = Math.Min(1, _l / (double)_m), fc = .5 * lim * .955; _h = (int)Math.Ceiling(zeros / lim); _taps = 2 * _h; _t = new float[_l * _taps]; double i0 = I0(8.2);
        for (int p = 0; p < _l; p++) { double s = 0; for (int k = 0; k < _taps; k++) { double x = k - (_h - 1) - (double)p / _l, u = x / _h, w = Math.Abs(u) >= 1 ? 0 : I0(8.2 * Math.Sqrt(1 - u * u)) / i0, v = w * (Math.Abs(x) < 1e-9 ? 2 * fc : Math.Sin(2 * Math.PI * fc * x) / (Math.PI * x)); _t[p * _taps + k] = (float)v; s += v; } for (int k = 0; k < _taps; k++) _t[p * _taps + k] /= (float)s; }
        _n = _h - 1;
    }
    static double I0(double x) { double s = 1, t = 1; for (int k = 1; k < 40; k++) { t *= x / (2 * k) * (x / (2 * k)); s += t; } return s; }
    public void Run(ReadOnlySpan<float> x, List<float> dst) { _in += x.Length; Push(x, dst, long.MaxValue); }
    /// <summary>The rest, so that the output is as long as the input.</summary>
    public void End(List<float> dst) { var z = new float[_taps]; Push(z, dst, _in * _l / _m); }
    void Push(ReadOnlySpan<float> x, List<float> dst, long most) {
        int off = 0; while (off < x.Length) {
            int take = Math.Min(x.Length - off, _b.Length - _n); x.Slice(off, take).CopyTo(_b.AsSpan(_n)); _n += take; off += take; int pos = 0, wide = Vector<float>.Count;
            while (pos + _taps <= _n) { if (_out < most) { var a = _b.AsSpan(pos, _taps); var h = _t.AsSpan(_ph * _taps, _taps); var sum = Vector<float>.Zero; int k = 0; for (; k + wide <= _taps; k += wide) sum += new Vector<float>(a[k..]) * new Vector<float>(h[k..]); float v = Vector.Sum(sum); for (; k < _taps; k++) v += a[k] * h[k]; dst.Add(v); _out++; } _ph += _m; pos += _ph / _l; _ph %= _l; }
            Array.Copy(_b, pos, _b, 0, _n - pos); _n -= pos; }
    }
}

/// <summary>Writes down the notes of one part while its sound comes in piece by piece.</summary>
public abstract class Scribe {
    public readonly List<PNote> Fresh = new(); /// <summary>Up to here every note is known.</summary>
    public double Until { get; protected set; }
    /// <summary>One channel at 44.1 kHz.</summary>
    public abstract void Feed(ReadOnlySpan<float> x); public abstract void End();
    protected static float Db(float v) => 10 * MathF.Log10(Math.Max(v, 1e-10f));
}

public static class Nets {
    /// <summary>A small network, on the graphics card when there is one that can do it, else on the processor.</summary>
    public static InferenceSession Open(string file, int device) {
        var o = new SessionOptions { LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR }; o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0"); if (device >= 0) { o.EnableMemoryPattern = false; o.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL; o.AddSessionConfigEntry("ep.dml.disable_graph_fusion", "1"); Lane.Use(o, device); } else o.IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 3, 2, 6); using (o) return new InferenceSession(file, o);
    }
}

/// <summary>The network for keys and strings in two halves: the listening half runs on the graphics card, the remembering half on the processor, which is much faster to set up that way. Made when it is first needed.</summary>
public sealed class KeyNet {
    static readonly Dictionary<string, KeyNet> All = new(); readonly string _dir, _name; readonly int _dev; InferenceSession _a, _b; readonly RunOptions _ro = new(); static readonly string[] Mid = { "h0", "h1", "h2", "h3" }, Out = { "on", "off", "frame", "vel" }; KeyNet(string dir, string name, int dev) { _dir = dir; _name = name; _dev = dev; }
    public static KeyNet Of(string dir, string name, int dev) { lock (All) return All.TryGetValue(name, out var k) ? k : All[name] = new(dir, name, dev); }
    /// <summary>Opens it and lets it run once on silence. Opened later, when the split already fills the card, it would hold up the picture.</summary>
    public void Warm(int frames, int bands) { lock (this) { if (_a != null) return; using var q = OrtValue.CreateTensorValueFromMemory(new float[frames * bands], new long[] { 1, frames, bands }); Run(q); } }
    readonly object _one = new(); /* the card takes one at a time */ public float[][] Run(OrtValue mel) { IDisposableReadOnlyCollection<OrtValue> h = null; lock (_one) { _a ??= Nets.Open(Path.Combine(_dir, $"write_{_name}_a.onnx"), _dev); _b ??= Nets.Open(Path.Combine(_dir, $"write_{_name}_b.onnx"), -1); if (_dev >= 0) h = _a.Run(_ro, new[] { "mel" }, new[] { mel }, Mid); } h ??= _a.Run(_ro, new[] { "mel" }, new[] { mel }, Mid); using var _h = h; using var r = _b.Run(_ro, Mid, h, Out); return r.Select(v => v.GetTensorDataAsSpan<float>().ToArray()).ToArray(); }
}

/// <summary>Piano, guitar and bass: a network that hears where notes begin, end and sound (Kong et al. 2021; weights by Riley et al.). 10 s at a time, a hundred steps a second.</summary>
public sealed class KeyScribe : Scribe {
    const int Rate = 16000, N = 2048, Hop = 160, Mel = 229, T = 1001, Step = 800, Edge = 100; readonly KeyNet _net; readonly int _shift, _lo, _hi; readonly float _gate; readonly Resampler _rs = new(Rate, 44100); readonly List<float> _x = new(); readonly List<float> _mel = new(), _pk = new(); long _x0, _frame, _mel0, _done; readonly Fft _fft = new(N);
    static readonly float[] Win = Enumerable.Range(0, N).Select(i => .5f - .5f * MathF.Cos(MathF.Tau * i / N)).ToArray(); static readonly (int from, float[] w)[] Bank = Slaney(); readonly float[][] _w = { new float[N / 2 + 1], new float[Mel] };
    // what is sounding: since when, how strong; the last frames of every curve for finding peaks
    readonly double[] _on = Enumerable.Repeat(-1.0, 88).ToArray(); readonly float[] _vel = new float[88]; readonly List<float[]> _o = new(), _f = new(), _t = new(), _v = new(); long _row0; const float ThOn = .3f, ThOff = .3f, ThFr = .1f;
    /// <summary>The guitar network tells by the strength whether a tone was struck or only slid, bent or hammered to: then it belongs to the one before.</summary>
    public bool Strokes; /// <summary>So sure the network has to be that a note begins.</summary>
    public float Sure = ThOn; /// <summary>Above zero: a tone that stays this clear is a note even when its beginning was hard to make out, as under much distortion, and it only ends when it really fades.</summary>
    public float Hold; /// <summary>How sure the beginning of such a tone has to be at least.</summary>
    public float Near = .1f; /// <summary>Above zero, for a bass: it mostly plays one tone at a time, so the strongest one counts fully even when the network is not sure of it, if it is at least this clear.</summary>
    public float Lone; readonly List<float[]> _raw = new(); const int Run = 8, Back = 14; readonly int[] _run = new int[88]; readonly long[] _shut = Enumerable.Repeat(-99L, 88).ToArray(); readonly List<PNote> _past = new(); static readonly Way Slur = new(Array.Empty<sbyte>(), true);
    public int Skipped, Ran; public void Warm() => _net.Warm(T, Mel);
    /// <summary>shift: corrects networks that write in another octave; low..high: the notes the instrument has; gate: quieter than this is not worth writing down.</summary>
    public KeyScribe(KeyNet net, int shift, int low, int high, float gate) { _net = net; _shift = shift; _lo = low; _hi = high; _gate = gate; for (int i = 0; i < N / 2; i++) _x.Add(0); _x0 = -N / 2; }
    static (int, float[])[] Slaney() {
        static double M(double f) => f < 1000 ? f * 3 / 200 : 15 + Math.Log(f / 1000) * 27 / Math.Log(6.4); static double H(double m) => m < 15 ? m * 200 / 3 : 1000 * Math.Exp(Math.Log(6.4) / 27 * (m - 15)); double a = M(30), b = M(8000); var p = Enumerable.Range(0, Mel + 2).Select(i => H(a + (b - a) * i / (Mel + 1))).ToArray();
        return Enumerable.Range(0, Mel).Select(m => { var w = new List<float>(); int from = -1; for (int k = 0; k <= N / 2; k++) { double f = k * (double)Rate / N, v = Math.Min((f - p[m]) / (p[m + 1] - p[m]), (p[m + 2] - f) / (p[m + 2] - p[m + 1])) * 2 / (p[m + 2] - p[m]); if (v > 0) { if (from < 0) from = k; w.Add((float)v); } else if (from >= 0) break; } return (Math.Max(0, from), w.ToArray()); }).ToArray();
    }
    public override void Feed(ReadOnlySpan<float> x) { _rs.Run(x, _x); Frames(); Work(false); }
    public override void End() { _rs.End(_x); for (int i = 0; i < N / 2 + Hop; i++) _x.Add(0); Frames(); Work(true); Flush(); }
    void Frames() {
        while (_frame * Hop + N / 2 <= _x0 + _x.Count) {
            int a = (int)(_frame * Hop - N / 2 - _x0); float pk = 0; for (int i = 0; i < N; i++) { float v = _x[a + i]; pk = Math.Max(pk, Math.Abs(v)); _fft.Re[i] = v * Win[i]; _fft.Im[i] = 0; } _pk.Add(pk); if (pk < 1e-5f) for (int m = 0; m < Mel; m++) _mel.Add(-100); else { _fft.Run(); var s = _w[0]; for (int k = 0; k <= N / 2; k++) s[k] = _fft.Re[k] * _fft.Re[k] + _fft.Im[k] * _fft.Im[k]; for (int m = 0; m < Mel; m++) { var (f, w) = Bank[m]; float v = 0; for (int k = 0; k < w.Length; k++) v += w[k] * s[f + k]; _mel.Add(Db(v)); } }
            _frame++; if (a > 1 << 16) { _x.RemoveRange(0, a); _x0 += a; } }
    }
    const int Lanes = 4; /// <summary>Windows that are complete go through the network side by side: its remembering half uses one core for each.</summary>
    void Work(bool end) {
        var jobs = new Queue<(long from, long a, long upto, Task<float[][]> net)>(); void Take() {
            var (from, a, upto, net) = jobs.Dequeue(); var r = net?.GetAwaiter().GetResult(); for (long f = from; f < upto; f++) { int i = (int)(f - a) * 88; float[] Row(int c) { var q = new float[88]; if (r != null) Array.Copy(r[c], i, q, 0, 88); return q; } _o.Add(Row(0)); _t.Add(Row(1)); (Lone > 0 ? _raw : _f).Add(Row(2)); _v.Add(Row(3)); } Scan(); }
        while (true) {
            long a = Math.Max(0, _done - Edge); if (_frame <= _done || !end && _frame < a + T) break; int have = (int)Math.Min(T, _frame - a); long upto = end && _frame <= a + T ? _frame : a + T - Edge; float pk = 0; int at = (int)(a - _mel0); for (int i = 0; i < have; i++) pk = Math.Max(pk, _pk[at + i]);
            Task<float[][]> net = null; if (pk > _gate) { var x = new float[T * Mel]; float g = 20 * MathF.Log10(Math.Min(.7f / pk, 12)); for (int i = 0; i < T; i++) for (int m = 0; m < Mel; m++) x[i * Mel + m] = i < have ? Math.Max(-100, _mel[(at + i) * Mel + m] + g) : -100; net = Task.Run(() => { using var v = OrtValue.CreateTensorValueFromMemory(x, new long[] { 1, T, Mel }); return _net.Run(v); }); Ran++; } else Skipped++;
            jobs.Enqueue((_done, a, upto, net)); _done = upto; long keep = Math.Max(0, _done - Edge); int cut = (int)(keep - _mel0); if (cut > 0) { _mel.RemoveRange(0, cut * Mel); _pk.RemoveRange(0, cut); _mel0 = keep; } if (jobs.Count >= Lanes) Take(); if (end && upto == _frame) break; }
        while (jobs.Count > 0) Take();
    }
    int _scan; // next row to look at, counted from _row0
    void Scan() {
        if (Lone > 0) for (int n = _f.Count; n + 4 < _raw.Count; n++) { var s = new float[88]; int a = Math.Max(0, n - 4), b = n + 4; for (int i = a; i <= b; i++) for (int k = 0; k < 88; k++) s[k] += _raw[i][k] / (b - a + 1); float top = s.Max(), all = Math.Max(top, Lone); var q = new float[88]; for (int k = 0; k < 88; k++) q[k] = s[k] >= top * .6f ? Math.Min(1, _raw[n][k] / all) : _raw[n][k] * .3f; _f.Add(q); }
        bool Stays(int n, int k) { float s = 0; for (int i = 2; i < 8; i++) s += _f[n + i][k]; return s > 6 * (Lone > 0 ? .3f : .4f); } int ahead = Hold > 0 ? 8 : 4; for (; _scan + ahead < _f.Count; _scan++) {
            int n = _scan; double t = (_row0 + n) / 100.0; var o = _o[n]; for (int k = 0; k < 88; k++) {
                float v = o[k]; bool hit = n >= 2 && v > Sure && v >= _o[n - 1][k] && _o[n - 1][k] >= _o[n - 2][k] && v >= _o[n + 1][k] && _o[n + 1][k] >= _o[n + 2][k] && (v > _o[n - 1][k] || v > _o[n + 1][k]);
                if (_on[k] >= 0 && !hit) { double age = t - _on[k]; float q = _t[n][k]; bool ends = age > .005 && _f[n][k] <= ThFr || age > .025 && n >= 4 && q > ThOff && q >= _t[n - 1][k] && _t[n - 1][k] >= _t[n - 2][k] && _t[n - 2][k] >= _t[n - 3][k] && q >= _t[n + 1][k] && _t[n + 1][k] >= _t[n + 2][k] && _t[n + 2][k] >= _t[n + 3][k] && !(Hold > 0 && Stays(n, k)); if (ends) { Close(k, t); _run[k] = 0; _shut[k] = _row0 + n; } }
                if (hit) { float l = _o[n - 1][k], r = _o[n + 1][k], d = (r - l) / Math.Max(1e-6f, v - Math.Min(l, r)) / 2; double at = t + Math.Clamp(d, -1, 1) / 100; if (_on[k] >= 0) Close(k, Math.Max(_on[k] + .02, at - .01)); _on[k] = Math.Max(0, at); _vel[k] = _v[n][k]; _run[k] = 0; }
                else if (Hold > 0 && _on[k] < 0) { _run[k] = _f[n][k] > Hold ? _run[k] + 1 : 0; if (_run[k] >= Run) { int b = (int)Math.Max(Math.Max(0, n - Back), _shut[k] + 1 - _row0); for (int i = b + 1; i < n; i++) if (_o[i][k] > _o[b][k]) b = i; if (_o[b][k] >= Near) { _on[k] = (_row0 + b) / 100.0; _vel[k] = _v[b][k]; _run[k] = 0; } else _run[k]--; } } } }
        int cut = Math.Max(0, _scan - Back - 2); if (cut > 400) { foreach (var l in new[] { _o, _t, _f, _v, _raw }) if (l.Count >= cut) l.RemoveRange(0, cut); _row0 += cut; _scan -= cut; } double u = Math.Max(0, (_row0 + _scan - (Hold > 0 ? Back + 1 : 0)) / 100.0); foreach (double q in _on) if (q >= 0) u = Math.Min(u, Math.Max(q, u - 6)); Until = u;
    }
    void Close(int k, double t) { int p = k + 21 + _shift; if (p >= _lo && p <= _hi && t - _on[k] > .03) Put(new(_on[k], t, p, Math.Clamp(_vel[k], .05f, 1))); _on[k] = -1; }
    void Put(PNote n) {
        if (!Strokes) { Fresh.Add(n); return; } if (n.Vel < .5f) { PNote b = default; double near = 9; foreach (var q in _past) { int d = Math.Abs(q.Pitch - n.Pitch); double gap = Math.Abs(q.Off - n.On); if (d is >= 1 and <= 12 && gap < .07 && q.On < n.On - .04 && gap + d * .002 < near) { near = gap + d * .002; b = q; } } n = near < 9 ? n with { Vel = b.Vel, Way = Slur } : n with { Vel = Math.Max(n.Vel, .35f) }; } Fresh.Add(n); _past.Add(n); if (_past.Count > 40) _past.RemoveAt(0);
    }
    void Flush() { double t = (_row0 + _o.Count) / 100.0; for (int k = 0; k < 88; k++) if (_on[k] >= 0) Close(k, t); Until = t; }
}

/// <summary>Drums (ADTOF, Zehren et al.): bass drum 35, snare 38, toms 47, hi-hat 42, cymbals 49.</summary>
public sealed class DrumScribe : Scribe {
    const int N = 2048, Hop = 441, Bands = 84, T = 1000, Step = 800, Edge = 100; static readonly int[] Kind = { 35, 38, 47, 42, 49 }; static readonly float[] Th = { .22f, .24f, .32f, .22f, .30f }; readonly InferenceSession _net; readonly float _gate; readonly List<float> _x = new(), _s = new(), _pk = new(); long _x0 = -N / 2, _frame, _s0, _done; readonly Fft _fft = new(N); readonly float[] _in = new float[T * Bands]; readonly OrtValue _iv; readonly RunOptions _ro = new(); readonly List<float[]> _a = new(); long _row0; int _scan; readonly long[] _last = { -99, -99, -99, -99, -99 }; readonly float[] _lastV = new float[5], _low = new float[N / 2 + 1];
    static readonly float[] Win = Enumerable.Range(0, N).Select(i => .5f - .5f * MathF.Cos(MathF.Tau * i / (N - 1))).ToArray(); static readonly (int from, float[] w)[] Bank = Make();
    public DrumScribe(InferenceSession net, float gate) { _net = net; _gate = gate; _iv = OrtValue.CreateTensorValueFromMemory(_in, new long[] { 1, T, Bands, 1 }); for (int i = 0; i < N / 2; i++) _x.Add(0); }
    static (int, float[])[] Make() {
        var b = new List<int>(); for (double f = 20; f <= 20000 * (1 + 1e-12); f *= Math.Pow(2, 1 / 12.0)) { int k = Math.Clamp((int)Math.Round(f * N / 44100, MidpointRounding.ToZero), 0, N / 2 - 1); if (Math.Abs(f - k * 44100.0 / N) > Math.Abs(f - (k + 1) * 44100.0 / N)) k = Math.Min(N / 2 - 1, k + 1); if (b.Count == 0 || k > b[^1]) b.Add(k); }
        return Enumerable.Range(0, b.Count - 2).Select(i => { int l = b[i], c = b[i + 1], r = b[i + 2]; if (r - l < 2) return (l, new[] { 1f }); var w = new float[r - l]; for (int k = l; k < c; k++) w[k - l] = (k - l) / (float)(c - l); w[c - l] = 1; for (int k = c + 1; k < r; k++) w[k - l] = (r - k) / (float)(r - c); float s = w.Sum(); return (l, w.Select(v => v / s).ToArray()); }).ToArray();
    }
    public override void Feed(ReadOnlySpan<float> x) { foreach (var v in x) _x.Add(v); Frames(); Work(false); }
    public override void End() { for (int i = 0; i < N / 2 + Hop; i++) _x.Add(0); Frames(); Work(true); for (int i = 0; i < 4; i++) _a.Add(new float[5]); Scan(); Until = _frame / 100.0; }
    void Frames() { while (_frame * Hop + N / 2 <= _x0 + _x.Count) { int a = (int)(_frame * Hop - N / 2 - _x0); float pk = 0; for (int i = 0; i < N; i++) { float v = _x[a + i]; pk = Math.Max(pk, Math.Abs(v)); _fft.Re[i] = v * Win[i]; _fft.Im[i] = 0; } _fft.Run(); _pk.Add(pk); for (int k = 0; k < N / 2; k++) _low[k] = MathF.Sqrt(_fft.Re[k] * _fft.Re[k] + _fft.Im[k] * _fft.Im[k]); foreach (var (f, w) in Bank) { float v = 0; for (int k = 0; k < w.Length; k++) v += w[k] * _low[f + k]; _s.Add(MathF.Log10(1 + v)); } _frame++; if (a > 1 << 16) { _x.RemoveRange(0, a); _x0 += a; } } }
    void Work(bool end) {
        while (true) {
            long a = Math.Max(0, _done - Edge); if (_frame <= _done || !end && _frame < a + T) return; int have = (int)Math.Min(T, _frame - a); long upto = end && _frame <= a + T ? _frame : a + T - Edge; int at = (int)(a - _s0); float pk = 0; for (int i = 0; i < have; i++) pk = Math.Max(pk, _pk[at + i]); float[] h = null;
            if (pk > _gate) { Array.Clear(_in); for (int i = 0; i < have * Bands; i++) _in[i] = _s[at * Bands + i]; using var r = _net.Run(_ro, new[] { "mel" }, new[] { _iv }, new[] { "hits" }); h = r[0].GetTensorDataAsSpan<float>().ToArray(); }
            for (long f = _done; f < upto; f++) { var q = new float[5]; if (h != null) Array.Copy(h, (int)(f - a) * 5, q, 0, 5); _a.Add(q); } _done = upto; Scan(); long keep = Math.Max(0, _done - Edge); int cut = (int)(keep - _s0); if (cut > 0) { _s.RemoveRange(0, cut * Bands); _pk.RemoveRange(0, cut); _s0 = keep; } if (end && upto == _frame) return; }
    }
    float Over(int n, int c) { float s = 0; for (int j = n - 10; j <= n + 1; j++) s += _a[Math.Clamp(j, 0, _a.Count - 1)][c]; return Math.Max(0, _a[Math.Clamp(n, 0, _a.Count - 1)][c] - s / 12); }
    void Scan() {
        for (; _scan + 3 < _a.Count; _scan++) for (int c = 0; c < 5; c++) { int n = _scan; float v = Over(n, c); if (v < Th[c] || v < Over(n - 1, c) || v < Over(n - 2, c) || v < Over(n + 1, c)) continue; long f = _row0 + n; if (f - _last[c] <= 2) continue; _last[c] = f; double t = f / 100.0; Fresh.Add(new(t, t + .1, Kind[c], Math.Clamp(.35f + v * .75f, 0, 1))); }
        int cut = _scan - 14; if (cut > 400) { _a.RemoveRange(0, cut); _row0 += cut; _scan -= cut; } Until = (_row0 + _scan) / 100.0;
    }
}

/// <summary>Everything else: Basic Pitch (Spotify), which does not care what the instrument is.</summary>
public sealed class AnyScribe : Scribe {
    const int Win = 43844, Lap = 30 * 256, Step = Win - Lap, Keep = 142; const double Fps = Keep / (Step / 22050.0); readonly InferenceSession _net; readonly float _gate, _pow; readonly bool _one; readonly Resampler _rs = new(22050, 44100); readonly List<float> _x = new(); readonly float[] _in = new float[Win]; readonly OrtValue _iv; readonly RunOptions _ro = new(); readonly string _i, _a, _b; readonly List<float[]> _n = new(), _o = new(); long _row0; int _scan; readonly long[] _on = Enumerable.Repeat(-1L, 88).ToArray(), _good = new long[88]; readonly float[] _sum = new float[88]; readonly double[] _off = new double[88];
    /// <summary>one: a player who sounds one tone at a time, a wind for instance.</summary>
    public AnyScribe(InferenceSession net, float gate, bool one) { _net = net; _gate = gate; _one = one; _pow = one ? .42f : .5f; _iv = OrtValue.CreateTensorValueFromMemory(_in, new long[] { 1, Win, 1 }); _i = net.InputNames[0]; _a = net.OutputNames.First(x => x.EndsWith(":1")); _b = net.OutputNames.First(x => x.EndsWith(":2")); for (int i = 0; i < Lap / 2; i++) _x.Add(0); }
    public override void Feed(ReadOnlySpan<float> x) { _rs.Run(x, _x); while (_x.Count >= Win) Work(); }
    public override void End() { _rs.End(_x); for (int left = _x.Count - Lap / 2; left > 0; left -= Step) { while (_x.Count < Win) _x.Add(0); Work(); } for (int i = 0; i < 16; i++) { _n.Add(new float[88]); _o.Add(new float[88]); } Scan(); for (int k = 0; k < 88; k++) if (_on[k] >= 0) Close(k, _row0 + _scan); Until = 1e9; }
    void Work() {
        float pk = 0; for (int i = 0; i < Win; i++) { _in[i] = _x[i]; pk = Math.Max(pk, Math.Abs(_x[i])); } float[] n = null, o = null; if (pk > _gate) { float g = Math.Min(.7f / pk, 8); for (int i = 0; i < Win; i++) _in[i] *= g; using var r = _net.Run(_ro, new[] { _i }, new[] { _iv }, new[] { _a, _b }); n = r[0].GetTensorDataAsSpan<float>().ToArray(); o = r[1].GetTensorDataAsSpan<float>().ToArray(); }
        for (int f = 0; f < Keep; f++) { float[] Row(float[] s) { var q = new float[88]; if (s != null) Array.Copy(s, (f + 15) * 88, q, 0, 88); return q; } _n.Add(Row(n)); _o.Add(Row(o)); } _x.RemoveRange(0, Step); Scan();
    }
    float On(int f, int k) { float v = _n[f][k], d = Math.Min(v - _n[f - 1][k], v - _n[f - 2][k]); return Math.Max(_o[f][k], d * 1.15f); }
    void Scan() {
        for (; _scan + 3 < _n.Count; _scan++) {
            int n = _scan; if (n < 3) continue; long f = _row0 + n; for (int k = 0; k < 88; k++) {
                float v = _n[n][k], o = On(n, k); bool hit = o > _pow && o > On(n - 1, k) && o >= On(n + 1, k) && _n[n + 1][k] > .22f && (_on[k] < 0 || f - _on[k] > 6); if (hit && k >= 12 && _on[k - 12] >= 0 && _n[n][k - 12] > v * 1.6f && o < .62f) hit = false;
                if (hit && _on[k] >= 0 && o < (_one ? .6f : .85f) && Math.Min(_n[n - 1][k], Math.Min(_n[n - 2][k], _n[n - 3][k])) > .72f * Math.Max(v, _n[n + 1][k])) hit = false; // a held note swells, it does not begin again
                if (_on[k] >= 0) { if (v >= .3f) { _good[k] = f; _sum[k] += v; } if (hit) Close(k, f); else if (f - _good[k] >= 11) Close(k, _good[k] + 1); } if (hit) { _on[k] = f; _good[k] = f; _sum[k] = v; } } }
        int cut = _scan - 6; if (cut > 400) { _n.RemoveRange(0, cut); _o.RemoveRange(0, cut); _row0 += cut; _scan -= cut; } double u = (_row0 + _scan) / Fps; foreach (long q in _on) if (q >= 0) u = Math.Min(u, Math.Max(q / Fps, u - 6)); Until = u;
    }
    void Close(int k, long f) { long a = _on[k]; _on[k] = -1; int len = (int)(f - a); if (len < 7 || a - _off[k] < 3 && len < 9 && _off[k] > 0) return; _off[k] = f; Fresh.Add(new(a / Fps, f / Fps, k + 21, Math.Clamp(_sum[k] / Math.Max(1, len), .1f, 1))); }
}

/// <summary>Singing (GAME, openvpi): cuts a phrase into notes and says how high each one is, gliding and vibrato included.</summary>
public sealed class SingScribe : Scribe {
    readonly InferenceSession _enc, _seg, _est, _d2b, _b2d; readonly float _gate; readonly List<float> _x = new(); long _x0; int _look; readonly RunOptions _ro = new(); const int R = 44100, Steps = 8;
    public SingScribe(string dir, float gate) { InferenceSession S(string n) => Nets.Open(Path.Combine(dir, n + ".onnx"), -1); _enc = S("encoder"); _seg = S("segmenter"); _est = S("estimator"); _d2b = S("dur2bd"); _b2d = S("bd2dur"); _gate = gate; }
    public override void Feed(ReadOnlySpan<float> x) { foreach (var v in x) _x.Add(v); Cut(false); }
    public override void End() { Cut(true); Until = 1e9; }
    /// <summary>Phrases are cut where the voice pauses; a very long one is cut at its quietest place.</summary>
    void Cut(bool end) {
        const int B = R / 50; while (true) {
            int n = _x.Count / B; if (n == 0) return; float Lv(int b) { float p = 0; for (int i = b * B; i < (b + 1) * B; i++) p = Math.Max(p, Math.Abs(_x[i])); return p; }
            int a = 0; while (a < n && Lv(a) < _gate) a++; a = Math.Max(0, a - 5); if (a > 0) { Drop(a * B); n -= a; } if (n < 8) { if (end) return; Until = _x0 / (double)R; return; }
            int still = 0, cut = -1, sung = 0; for (int b = _look = 0; b < n; b++) { if (Lv(b) < _gate) still++; else { still = 0; sung++; } if (still >= 20 && b - still > 50 || still >= 60) { cut = b - still / 2; break; } if (b >= 1000) { int best = b; float lo = 9; for (int c = 600; c < b; c++) { float v = Lv(c); if (v < lo) { lo = v; best = c; } } cut = best; break; } }
            if (cut < 0) { if (!end) { Until = _x0 / (double)R; return; } cut = n; } var w = new float[Math.Min(_x.Count, cut * B)]; _x.CopyTo(0, w, 0, w.Length); Write(w); Drop(w.Length); Until = _x0 / (double)R; }
    }
    void Drop(int n) { _x.RemoveRange(0, n); _x0 += n; }
    static OrtValue V<T_>(T_[] d, params long[] s) where T_ : unmanaged => OrtValue.CreateTensorValueFromMemory(d, s);
    void Write(float[] w) {
        float pk = 0; foreach (float v in w) pk = Math.Max(pk, Math.Abs(v)); if (pk < _gate || w.Length < R / 5) return; float g = Math.Min(.7f / pk, 10); for (int i = 0; i < w.Length; i++) w[i] *= g;
        using var x = V(w, 1, w.Length); using var d = V(new[] { w.Length / (float)R }, 1); using var e = _enc.Run(_ro, new[] { "waveform", "duration" }, new[] { x, d }, new[] { "x_seg", "x_est", "maskT" }); using var d1 = V(new[] { w.Length / (float)R }, 1, 1); using var kb = _d2b.Run(_ro, new[] { "durations", "maskT" }, new[] { d1, e[2] }, new[] { "boundaries" });
        using var lang = V(new long[] { 0 }, 1); using var th = V(new[] { .2f }); using var rad = V(new long[] { 2 }); IDisposableReadOnlyCollection<OrtValue> pb = null; try {
            for (int i = 0; i < Steps; i++) { using var t = V(new[] { i / (float)Steps }, 1); var nx = _seg.Run(_ro, new[] { "x_seg", "language", "known_boundaries", "prev_boundaries", "t", "maskT", "threshold", "radius" }, new[] { e[0], lang, kb[0], pb?[0] ?? kb[0], t, e[2], th, rad }, new[] { "boundaries" }); pb?.Dispose(); pb = nx; }
            using var du = _b2d.Run(_ro, new[] { "boundaries", "maskT" }, new[] { pb[0], e[2] }, new[] { "durations", "maskN" }); using var es = _est.Run(_ro, new[] { "x_est", "boundaries", "maskT", "maskN", "threshold" }, new[] { e[1], pb[0], e[2], du[1], th }, new[] { "presence", "scores" });
            var ds = du[0].GetTensorDataAsSpan<float>(); var mk = du[1].GetTensorDataAsSpan<bool>(); var pr = es[0].GetTensorDataAsSpan<bool>(); var sc = es[1].GetTensorDataAsSpan<float>(); double at = _x0 / (double)R; for (int i = 0; i < ds.Length; i++) { if (mk[i] && pr[i] && ds[i] > .04f && float.IsFinite(sc[i])) { float lv = 0; int a = (int)((at - _x0 / (double)R) * R), b = Math.Min(w.Length, a + (int)(ds[i] * R)); for (int k = Math.Max(0, a); k < b; k++) lv = Math.Max(lv, Math.Abs(w[k])); Fresh.Add(new(at, at + ds[i], (int)MathF.Round(sc[i]), Math.Clamp(lv, .1f, 1))); } if (mk[i]) at += ds[i]; }
        } finally { pb?.Dispose(); }
    }
}
