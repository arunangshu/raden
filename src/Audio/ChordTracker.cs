namespace Raden.Audio;

/// <summary>
/// Chords for music that is heard live. Chords change on beats, so they are only shown to change there: within the first moments of a beat when the new chord is already clear,
/// otherwise with the next beat. When the progression repeats, the next chord is known in advance and arrives exactly on time.
/// </summary>
public sealed class ChordTracker : IDisposable {
    const int Ring = 1 << 19; const double Sr = ChordNet.Sr; readonly ChordNet _net; readonly float[] _pcm = new float[Ring]; long _n; readonly object _lk = new(); Thread _th; volatile bool _run, _busy; readonly AutoResetEvent _go = new(false); double _last = -9; int _epoch; public ChordNet Net => _net;
    readonly Dictionary<long, float[]> _cqt = new(); readonly float[] _in = new float[ChordNet.Frames * ChordNet.Bins]; float[] _seg; public double LastMs; public float Gain = 1;
    /// <summary>Beat position at an audio time.</summary>
    public Func<double, (bool locked, double pos, double period, int meter)> Clock; double _t0;
    sealed class Beat { public double T; public float[] P = new float[25], Q = new float[ChordNet.Classes]; public int Id = 24; public bool Bar; public Chord C; } readonly List<Beat> _past = new();
    readonly List<(double t, Chord c)> _show = new(); double _guessAt = -1; int _guess = -1; double _beatT = double.NaN, _free; public int N { get; private set; }
    public ChordTracker(string dir) { _net = new ChordNet(dir); _seg = new float[2 * _net.Half + 1]; }
    public void Start() { _run = true; _th = new Thread(() => { while (_run) { _go.WaitOne(500); if (!_busy) continue; try { RunOnce(); } catch (Exception e) { Log.Write("chords: " + e.Message); } _busy = false; } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "chords-nn" }; _th.Start(); }
    public void Feed(ReadOnlySpan<float> pcm22) { lock (_lk) foreach (var v in pcm22) _pcm[_n++ & (Ring - 1)] = v; }
    public void Reset() { lock (_lk) { _epoch++; _past.Clear(); _show.Clear(); _guess = -1; _guessAt = -1; _beatT = double.NaN; _t0 = _n / Sr; _cqt.Clear(); N++; } }
    public void MaybeRun(double t) { if (!_busy && t - _last > .07) { _last = t; _busy = true; _go.Set(); } }
    /// <summary>The chord on screen at an audio time; may lie a little ahead of the music when the progression is known.</summary>
    public Chord At(double t) { lock (_lk) { for (int i = _show.Count - 1; i >= 0; i--) if (_show[i].t <= t + 1e-3) return _show[i].c; return Chord.None; } }

    public void RunOnce() {
        long n; int ep; lock (_lk) { n = _n; ep = _epoch; } double now = n / Sr; if (now - _t0 < .6) return; var sw = System.Diagnostics.Stopwatch.StartNew(); long f1 = n / ChordNet.Hop, f0 = Math.Max((long)Math.Ceiling(_t0 / ChordNet.FrameDt), f1 - ChordNet.Frames + 1); int cnt = (int)(f1 - f0 + 1); if (cnt < 6) return;
        for (int i = 0; i < cnt; i++) { long f = f0 + i, c = f * ChordNet.Hop; if (!_cqt.TryGetValue(f, out var y)) { y = new float[ChordNet.Bins]; lock (_lk) for (int k = -_net.Half; k <= _net.Half; k++) { long p = c + k; _seg[k + _net.Half] = p < 0 || p >= n || p < n - Ring + 4096 ? 0 : _pcm[p & (Ring - 1)]; } _net.Frame(_seg, 1, y); if (c + _net.Half < n) _cqt[f] = y; } float lg = MathF.Log(Math.Max(Gain, 1e-9f)); for (int b = 0; b < ChordNet.Bins; b++) _in[i * ChordNet.Bins + b] = Math.Max(y[b] + lg, -13.8f); }
        if (_cqt.Count > 260) foreach (var k in _cqt.Keys.Where(k => k < f0).ToList()) _cqt.Remove(k);
        var post = _net.Run(_in, cnt); LastMs = sw.Elapsed.TotalMilliseconds; var (locked, pos, T, meter) = Clock(now); lock (_lk) { if (ep != _epoch) return; Decide(post, f0, cnt, now, locked, pos, T, meter); }
    }
    /// <summary>Mean probabilities of the frames between two moments; the nearest frame when there is none.</summary>
    static void Mean(float[] post, long f0, int cnt, double a, double b, float[] full) { Array.Clear(full); int i0 = (int)(Math.Ceiling(a / ChordNet.FrameDt) - f0), i1 = (int)(Math.Floor(b / ChordNet.FrameDt) - f0); if (i1 < i0) i0 = i1 = (int)(Math.Round((a + b) / 2 / ChordNet.FrameDt) - f0); i0 = Math.Clamp(i0, 0, cnt - 1); i1 = Math.Clamp(i1, i0, cnt - 1); for (int i = i0; i <= i1; i++) for (int k = 0; k < ChordNet.Classes; k++) full[k] += post[i * ChordNet.Classes + k] / (i1 - i0 + 1); }
    static int Best(float[] p) { int b = 0; for (int i = 1; i < p.Length; i++) if (p[i] > p[b]) b = i; return b; }
    readonly float[] _q = new float[ChordNet.Classes], _p = new float[25]; Chord Shown => _show.Count > 0 ? _show[^1].c : Chord.None;
    void Put(double t, Chord c) { if (_show.Count > 0 && _show[^1].t > t - 1e-6) _show.RemoveAt(_show.Count - 1); if (_show.Count == 0 || _show[^1].c != c) { if (_show.Count == 0 || _show[^1].c.Id != c.Id) N++; _show.Add((t, c)); } if (_show.Count > 64) _show.RemoveAt(0); }

    void Decide(float[] post, long f0, int cnt, double now, bool locked, double pos, double T, int meter) {
        if (!locked) { _beatT = double.NaN; Mean(post, f0, cnt, now - .30, now - .05, _q); Array.Clear(_p); ChordNet.Fold(_q, _p, 1); int b = Best(_p); if (b != Shown.Id && _p[b] > .6f && now - _free > .7) { _free = now; Put(now, ChordNet.Pick(b, _q)); } return; }
        double k = Math.Floor(pos), beat = now - (pos - k) * T, el = now - beat; if (double.IsNaN(_beatT)) { _beatT = beat; return; } bool bar(double q) => ((long)q % meter + meter) % meter == 0;
        if (beat - _beatT > .5 * T) { // a new beat: settle the one before it with everything heard since
            for (double t = _beatT; beat - t > .5 * T; t += T) { var o = new Beat { T = t, Bar = bar(k - Math.Round((beat - t) / T)) }; Mean(post, f0, cnt, t + .02, Math.Min(t + T - .04, now), o.Q); ChordNet.Fold(o.Q, o.P, 1); o.Id = Best(o.P); if (o.Id == 24 && _past.Count > 0 && o.P[24] < .7f) { o.P[24] = 0; o.Id = Best(o.P); } o.C = ChordNet.Pick(o.Id, o.Q); _past.Add(o); } if (_past.Count > 260) _past.RemoveRange(0, 32); _beatT = beat;
            // what was not clear in time is shown with this beat, unless the progression says something else comes now
            if (_guessAt < 0 || Math.Abs(_guessAt - beat) > .4 * T) { var o = _past[^1]; if (o.Id != Shown.Id && o.P[o.Id] > o.P[Shown.Id] + .15f && o.P[o.Id] > .45f) Put(beat, o.C); }
        } else _beatT += (beat - _beatT) * .3;
        // ---- this beat, as soon as it can be heard
        double gate = Math.Min(.46, .62 * T); if (el > .17 && el < gate) {
            Mean(post, f0, cnt, beat + .03, now, _q); Array.Clear(_p); ChordNet.Fold(_q, _p, 1); int b = Best(_p); bool half = meter == 4 && bar(k + 2); float need = bar(k) ? .05f : half ? .12f : .26f; if (_guessAt > 0 && Math.Abs(_guessAt - beat) < .4 * T) need = el < .27 ? 9 : .35f; // a prediction stands until there is clear evidence against it
            if (b != Shown.Id && b != 24 && _p[b] > _p[Shown.Id] + need && _p[b] > .42f) Put(beat, ChordNet.Pick(b, _q)); else if (b == Shown.Id && el > .3 && b != 24) { var c = ChordNet.Pick(b, _q); if (c != Shown && _p[b] > .7f && bar(k)) Put(beat, c); }
        }
        // ---- the next beat, if the progression repeats
        double left = beat + T - now; if (left < Math.Max(.16, .3 * T) && Math.Abs(_guessAt - (beat + T)) > .4 * T) { Mean(post, f0, cnt, beat + .03, now, _q); Array.Clear(_p); ChordNet.Fold(_q, _p, 1); _guess = Predict(beat + T, T, meter, Best(_p), out var c); if (_guess >= 0) { _guessAt = beat + T; if (_guess != Shown.Id) Put(beat + T, c); } }
    }
    Beat Near(double t, double tol) { int lo = 0, hi = _past.Count - 1; while (lo < hi) { int m = (lo + hi) / 2; if (_past[m].T < t - tol) lo = m + 1; else hi = m; } return _past.Count > 0 && Math.Abs(_past[lo].T - t) <= tol ? _past[lo] : null; }
    /// <summary>Looks for an earlier passage with the same chords as the last few bars, and reads from there what comes next.</summary>
    int Predict(double t, double T, int meter, int cur, out Chord c) {
        c = Chord.None; double best = .84; int r = -1; for (int bars = 1; bars <= 40; bars++) { int P = bars * meter; if (_past.Count < P + 6) break; double ok = 0, all = 0, cOk = 0, cAll = 0; int len = Math.Min(4 * meter, _past.Count - P); if (Near(t - P * T, .34 * T) is not { } next || next.Id == 24) continue;
            for (int i = 1; i <= len; i++) { var a = i == 1 ? null : Near(t - i * T, .34 * T); var b = Near(t - (i + P) * T, .34 * T); if (b == null || i > 1 && a == null) continue; int ia = i == 1 ? cur : a.Id; double w = Math.Exp(-i / 12.0); bool eq = ia == b.Id; all += w; if (eq) ok += w; var b1 = Near(t - (i + P + 1) * T, .34 * T); if (b1 != null && b1.Id != b.Id) { cAll++; if (eq) cOk++; } }
            if (cAll < 2 || all <= 0) continue; double sc = ok / all * .65 + cOk / cAll * .35 - .0015 * bars; if (sc > best) { best = sc; r = next.Id; c = next.C; } }
        return r;
    }
    public void Dispose() { _run = false; _go.Set(); _th?.Join(1000); _net.Dispose(); }
}
