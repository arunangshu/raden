using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
namespace Raden.Audio;

public record struct BeatEstimate(double Period, double BeatTime, double Confidence, int DownbeatOffset, int Meter, double DownbeatConfidence, long Serial);

/// <summary>Runs the "Beat This!" transformer over the last ~20 s of whatever is playing and fits a tempo grid to it.
/// The grid is then extrapolated by <see cref="BeatClock"/>, so inference latency never shows up on screen.</summary>
public sealed class BeatTracker : IDisposable {
    const int NFft = 1024, Hop = 441, Mels = 128, MaxFrames = 1000; public const double FrameDt = Hop / 22050.0;
    readonly InferenceSession _ort; readonly float[] _fb; readonly int[] _lo = new int[Mels], _hi = new int[Mels];
    readonly Fft _fft = new(NFft); readonly float[] _win = new float[NFft]; readonly List<float> _pcm = new(); long _pcmStart; // absolute 22.05k index of _pcm[0]
    readonly Down22 _down = new(); readonly List<float[]> _mel = new(); long _melStart; readonly object _lock = new();
    Thread _th; volatile bool _run; readonly AutoResetEvent _go = new(false); double _lastRun = -9; volatile bool _busy;
    public BeatEstimate Latest; public double LastInferenceMs; public float[] DebugBeat;

    public BeatTracker(string dir) {
        var o = new SessionOptions { IntraOpNumThreads = 3, InterOpNumThreads = 1, GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        _ort = new InferenceSession(Path.Combine(dir, "beat_this_small.onnx"), o);
        var raw = File.ReadAllBytes(Path.Combine(dir, "mel128.bin")); _fb = new float[raw.Length / 4]; Buffer.BlockCopy(raw, 0, _fb, 0, raw.Length);
        for (int m = 0; m < Mels; m++) { _lo[m] = 513; for (int k = 0; k < 513; k++) if (_fb[m * 513 + k] > 0) { _lo[m] = Math.Min(_lo[m], k); _hi[m] = k + 1; } if (_lo[m] == 513) _lo[m] = 0; }
        for (int i = 0; i < NFft; i++) _win[i] = 0.5f - 0.5f * MathF.Cos(MathF.Tau * i / NFft);
        _pcm.AddRange(new float[NFft / 2]); _pcmStart = -NFft / 2;
    }
    public void Start() { _run = true; _th = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "beat-nn" }; _th.Start(); }

    /// <summary>Feed 48 kHz mono in order.</summary>
    public NoteTracker Notes; public ChordTracker Chords;
    public void Feed(ReadOnlySpan<float> mono) {
        int had = _pcm.Count; _down.Run(mono, _pcm); { var fresh = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_pcm).Slice(had); Notes?.Feed(fresh); Chords?.Feed(fresh); }
        long next = _melStart + _mel.Count; Span<float> mag = stackalloc float[513];
        while ((next * Hop + NFft / 2) - _pcmStart <= _pcm.Count) {
            int a = (int)(next * Hop - NFft / 2 - _pcmStart);
            for (int i = 0; i < NFft; i++) { _fft.Re[i] = _pcm[a + i] * _win[i]; _fft.Im[i] = 0; }
            _fft.Run();
            for (int k = 0; k < 513; k++) mag[k] = MathF.Sqrt(_fft.Re[k] * _fft.Re[k] + _fft.Im[k] * _fft.Im[k]) / 32f;
            var f = new float[Mels]; for (int m = 0; m < Mels; m++) { float s = 0; for (int k = _lo[m]; k < _hi[m]; k++) s += mag[k] * _fb[m * 513 + k]; f[m] = s; }
            lock (_lock) { _mel.Add(f); if (_mel.Count > MaxFrames + 200) { _mel.RemoveRange(0, 200); _melStart += 200; } }
            next++;
        }
        int drop = (int)Math.Max(0, next * Hop - NFft / 2 - _pcmStart); if (drop > 16384) { _pcm.RemoveRange(0, drop); _pcmStart += drop; }
    }
    /// <summary>Forget everything before now (track change / silence).</summary>
    public void Reset() { lock (_lock) { _melStart += _mel.Count; _mel.Clear(); Latest = default; _serial++; } }
    public double SecondsBuffered { get { lock (_lock) return _mel.Count * FrameDt; } }
    long _serial;
    public void MaybeRun(double audioTime) { double have = SecondsBuffered; double every = have < 8 ? 0.35 : have < 14 ? 0.6 : 1.0; if (!_busy && have >= 2.6 && audioTime - _lastRun >= every) { _lastRun = audioTime; _busy = true; _go.Set(); } }
    void Loop() { while (_run) { _go.WaitOne(500); if (!_busy) continue; try { RunOnce(); } catch (Exception e) { Log.Write("beat: " + e.Message); } _busy = false; } }

    public void RunOnce() {
        float[][] fr; long start, ser; lock (_lock) { int n0 = Math.Min(_mel.Count, MaxFrames); fr = _mel.GetRange(_mel.Count - n0, n0).ToArray(); start = _melStart + _mel.Count - n0; ser = _serial; }
        int n = fr.Length; if (n < 100) return; var sw = System.Diagnostics.Stopwatch.StartNew();
        // Level-normalise so a quiet player volume looks like a mastered track to the network.
        double e = 0; foreach (var f in fr) { double s = 0; foreach (var v in f) s += v; e += s / Mels; } e /= n; if (e < 1e-6) return; float g = (float)Math.Clamp(0.045 / e, 0.2, 400);
        var t = new DenseTensor<float>(new[] { 1, n, Mels }); var sp = t.Buffer.Span; for (int i = 0; i < n; i++) for (int m = 0; m < Mels; m++) sp[i * Mels + m] = MathF.Log(1 + 1000 * g * fr[i][m]);
        using var res = _ort.Run(new[] { NamedOnnxValue.CreateFromTensor("spect", t) }); float[] b = null, d = null;
        foreach (var r in res) if (r.Name == "beat") b = r.AsEnumerable<float>().ToArray(); else d = r.AsEnumerable<float>().ToArray();
        LastInferenceMs = sw.Elapsed.TotalMilliseconds; DebugBeat = b;
        var est = Fit(b, d, start); if (est.Period > 0) lock (_lock) if (ser == _serial) Latest = est with { Serial = Latest.Serial + 1 };
    }

    /// <summary>Beat and downbeat activations for a piece of 22.05 kHz sound that begins half a window before its first frame. Can be called from several threads.</summary>
    public void Raw(float[] x, int n, float gain, out float[] b, out float[] d) {
        b = d = null; var t = new DenseTensor<float>(new[] { 1, n, Mels }); var sp = t.Buffer.Span; var fft = new Fft(NFft); Span<float> mag = stackalloc float[513]; double e = 0; for (int f = 0; f < n; f++) { for (int i = 0; i < NFft; i++) { fft.Re[i] = x[f * Hop + i] * _win[i]; fft.Im[i] = 0; } fft.Run(); for (int k = 0; k < 513; k++) mag[k] = MathF.Sqrt(fft.Re[k] * fft.Re[k] + fft.Im[k] * fft.Im[k]) / 32f; for (int m = 0; m < Mels; m++) { float s = 0; for (int k = _lo[m]; k < _hi[m]; k++) s += mag[k] * _fb[m * 513 + k]; sp[f * Mels + m] = s; e += s; } }
        e /= (double)n * Mels; if (e < 1e-6) return; float g = (float)Math.Clamp(.045 / e, gain * .05, gain * 2.5); for (int i = 0; i < sp.Length; i++) sp[i] = MathF.Log(1 + 1000 * g * sp[i]); using var res = _ort.Run(new[] { NamedOnnxValue.CreateFromTensor("spect", t) }); foreach (var r in res) if (r.Name == "beat") b = r.AsEnumerable<float>().ToArray(); else d = r.AsEnumerable<float>().ToArray();
    }

    static double Sig(double x) => 1 / (1 + Math.Exp(-x));
    static BeatEstimate Fit(float[] b, float[] d, long start) {
        int n = b.Length; var pk = new List<(double t, double w, double d)>();
        for (int i = 1; i < n - 2; i++) {
            if (b[i] < -1.0f) continue; bool top = true; for (int k = Math.Max(0, i - 4); k <= Math.Min(n - 1, i + 4); k++) if (b[k] > b[i] || (b[k] == b[i] && k < i)) { top = false; break; } if (!top) continue;
            double l = b[i - 1], c = b[i], r = b[i + 1], den = l - 2 * c + r, off = Math.Abs(den) > 1e-6 ? Math.Clamp(0.5 * (l - r) / den, -.5, .5) : 0, dm = -20; for (int k = Math.Max(0, i - 2); k <= Math.Min(n - 1, i + 2); k++) dm = Math.Max(dm, d[k]);
            pk.Add((i + off, Sig(c), Sig(dm)));
        }
        if (pk.Count < 5) return default;
        // Period: strongest cluster of inter-beat intervals, recent ones weigh more.
        double best = 0, bs = 0; var iv = new List<(double p, double w)>();
        for (int i = 1; i < pk.Count; i++) { double rec = Math.Exp((pk[i].t - n) / 500); iv.Add((pk[i].t - pk[i - 1].t, rec * pk[i].w * pk[i - 1].w)); if (i > 1) iv.Add(((pk[i].t - pk[i - 2].t) / 2, .5 * rec * pk[i].w * pk[i - 2].w)); }
        foreach (var (p, _) in iv) { if (p < 10.5 || p > 75) continue; double s = 0; foreach (var (q, w) in iv) { double z = (q - p) / (p * .035); s += w * Math.Exp(-z * z); } s *= Math.Exp(-.5 * Math.Pow(Math.Log2(p / 26.0) / 1.0, 2)); if (s > bs) { bs = s; best = p; } }
        if (best == 0) return default;
        BeatEstimate Regress(double from, double T, out double resid, out int used) {
            resid = 1; used = 0; var q = pk.Where(x => x.t >= from).ToList(); if (q.Count < 4) return default; double t0 = q[^1].t; // anchor at the newest beat, walk backwards
            var idx = new int[q.Count]; var ok = new bool[q.Count]; int last = q.Count - 1; ok[last] = true;
            for (int it = 0; it < 4; it++) {
                double curT = t0; int curK = 0; for (int i = last; i >= 0; i--) { double kk = (curT - q[i].t) / T; int k = (int)Math.Round(kk); idx[i] = curK - k; ok[i] = Math.Abs(kk - k) < .17 && (i == last || k > 0); if (ok[i]) { curK = idx[i]; curT = curT * .35 + q[i].t * .65 + (-k * T) * .35; } }
                double sw = 0, sx = 0, sy = 0, sxx = 0, sxy = 0; for (int i = 0; i <= last; i++) if (ok[i]) { double w = q[i].w * Math.Exp((q[i].t - n) / 450); sw += w; sx += w * idx[i]; sy += w * q[i].t; sxx += w * idx[i] * idx[i]; sxy += w * idx[i] * q[i].t; }
                double den = sw * sxx - sx * sx; if (Math.Abs(den) < 1e-9) return default; double nT = (sw * sxy - sx * sy) / den; if (nT < 10 || nT > 80) return default; T = nT; t0 = (sy - T * sx) / sw;
            }
            double er = 0, ew = 0; int lo = 0; for (int i = 0; i <= last; i++) if (ok[i]) { double w = q[i].w * Math.Exp((q[i].t - n) / 450); er += w * Math.Pow((q[i].t - (t0 + T * idx[i])) / T, 2); ew += w; used++; lo = Math.Min(lo, idx[i]); }
            resid = Math.Sqrt(er / Math.Max(ew, 1e-9)); double cover = used / (double)Math.Max(1, -lo + 1), junk = 0; for (int i = 0; i <= last; i++) if (!ok[i]) { double fr = (q[i].t - t0) / T; fr -= Math.Floor(fr); junk += Math.Abs(fr - .5) < .13 ? .15 : 1; }
            double conf = Math.Clamp(cover, 0, 1) * Math.Exp(-resid * 9) * Math.Exp(-junk / Math.Max(4, used)) * Math.Min(1, used / 7.0);
            if (T * FrameDt < 60 / 185.0) { // faster than anyone dances: fold to half time on the stronger parity
                double[] par = new double[2]; for (int i = 0; i <= last; i++) if (ok[i]) par[((idx[i] % 2) + 2) % 2] += (q[i].w + 2 * q[i].d) * Math.Exp((q[i].t - n) / 600);
                int keep = par[1] > par[0] ? 1 : 0; t0 -= keep * T; for (int i = 0; i <= last; i++) { int k = idx[i] + keep; if ((k & 1) != 0) ok[i] = false; idx[i] = k / 2; } T *= 2; }
            // Bar position: which beat (mod 4 or 3) carries the downbeat activation.
            int bm = 4, bo = 0; double bc = 0; foreach (int m in new[] { 4, 3 }) { var acc = new double[m]; var cnt = new double[m]; for (int i = 0; i <= last; i++) if (ok[i]) { int r = ((idx[i] % m) + m) % m; double w = Math.Exp((q[i].t - n) / 600); acc[r] += w * q[i].d; cnt[r] += w; } double tot = 0, mx = -1; int mi = 0; for (int r = 0; r < m; r++) { double v = acc[r] / Math.Max(cnt[r], .3); tot += v; if (v > mx) { mx = v; mi = r; } } double contrast = mx - (tot - mx) / (m - 1); if (m == 3) contrast = contrast * .85 - .08; if (contrast > bc) { bc = contrast; bm = m; bo = mi; } }
            return new BeatEstimate(T * FrameDt, (start + t0) * FrameDt, conf, bo, bm, bc, 0);
        }
        var full = Regress(0, best, out var r1, out _); if (n > 450) { var rec = Regress(n - 380, best, out var r2, out var u2); if (rec.Period > 0 && u2 >= 6 && (full.Period == 0 || rec.Confidence > full.Confidence + .12)) return rec; }
        return full;
    }
    public void Dispose() { _run = false; _go.Set(); _th?.Join(1500); _ort.Dispose(); }
}

/// <summary>Continuous musical clock. Glides onto new estimates, snaps only when the evidence is repeated, never runs backwards.</summary>
public sealed class BeatClock {
    public double Period = 0.5, Anchor; public long Index; public int Meter = 4; public double Confidence; public bool Locked; long _seen; int _disagree, _barVotes, _octave, _tries, _age; double _pendT, _pendA; int _bar; readonly double[] _vote = new double[12];
    public double Bpm => 60 / Period;
    /// <summary>Beat position at an audio time; integer part = beat number, multiples of Meter (after BarOffset) are downbeats.</summary>
    public double PosAt(double t) => Index + (t - Anchor) / Period - _bar;
    public void Reset() { Locked = false; Confidence = 0; _disagree = 0; _octave = 0; _tries = 0; Array.Clear(_vote); }
    public void Decay(double k) => Confidence *= k;
    public void Update(in BeatEstimate e, double now) {
        if (e.Serial == _seen || e.Period <= 0) return; _seen = e.Serial;
        // move the anchor to the beat nearest "now" on the current grid
        double T = e.Period, est = e.BeatTime + Math.Round((now - e.BeatTime) / T) * T;
        if (!Locked) { if (e.Confidence < Math.Max(.15, .56 - .035 * _tries++)) { Confidence = Math.Max(Confidence, e.Confidence * .5); return; } Period = T; Anchor = est; Index = (long)Math.Round((double)Index); Locked = true; _tries = 0; _age = 0; Confidence = e.Confidence; _disagree = 0; Vote(e, est); return; }
        _age++; double k = Math.Round((now - Anchor) / Period); Anchor += k * Period; Index += (long)k;
        // Half/double-time readings describe the same grid: keep refining in the current octave, switch only on long insistence.
        double oct = Math.Log2(T / Period); bool flip = Math.Abs(Math.Abs(oct) - 1) < .06;
        if (flip) { if (++_octave < 24) { if (oct > 0) { T /= 2; est = e.BeatTime + Math.Round((now - e.BeatTime) / T) * T; } else { double a = est - Anchor; a -= Math.Round(a / Period) * Period; if (Math.Abs(a) > T * .5) est -= Math.Sign(a) * T; T *= 2; } double er = est - Anchor; er -= Math.Round(er / Period) * Period; if (Math.Abs(er) < Period * .12) { Anchor += er * .3; Period += (T - Period) * .3; } return; } _octave = 0; Period = e.Period; Anchor = est; Array.Clear(_vote); return; }
        _octave = Math.Max(0, _octave - 2);
        double err = est - Anchor; err -= Math.Round(err / Period) * Period; double pe = err / Period, te = Math.Abs(T / Period - 1);
        if (Math.Abs(pe) < .14 && te < .045) { double g = Math.Clamp(.25 + .5 * e.Confidence, .2, .7); Anchor += err * g; Period += (T - Period) * g; Confidence += (e.Confidence - Confidence) * .35; _disagree = 0; Vote(e, Anchor); }
        else {
            bool same = _disagree > 0 && Math.Abs(T / _pendT - 1) < .04; _disagree = same ? _disagree + 1 : 1; _pendT = T; _pendA = est; Confidence *= .93;
            int need = e.Confidence > .75 ? 2 : e.Confidence > .5 ? 3 : 5; bool young = _age < 16 && e.Confidence > Confidence + .06; if (young) need = 2; /* the first lock used little context: later readings know better */ if (_disagree >= need && e.Confidence > (young ? .28 : .35)) { Period = T; Anchor = est; _disagree = 0; Confidence = e.Confidence; Array.Clear(_vote); Vote(e, est); }
        }
    }
    void Vote(in BeatEstimate e, double anchor) {
        // e.DownbeatOffset counts beats relative to e.BeatTime; translate into our index space.
        if (e.DownbeatConfidence < .05) return; long idx = Index + (long)Math.Round((e.BeatTime - anchor) / Period); int m = e.Meter; if (m != Meter) { if (++_barVotes > 6) { Meter = m; Array.Clear(_vote); _barVotes = 0; } else return; } else _barVotes = Math.Max(0, _barVotes - 1);
        int r = (int)(((idx + e.DownbeatOffset) % m + m) % m); for (int i = 0; i < m; i++) _vote[i] *= .86; _vote[r] += e.DownbeatConfidence; int b = 0; for (int i = 1; i < m; i++) if (_vote[i] > _vote[b]) b = i; if (_vote[b] > _vote[_bar % m] * 1.25 + .05) _bar = b;
    }
}
