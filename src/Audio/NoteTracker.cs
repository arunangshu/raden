using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
namespace Raden.Audio;

public struct NoteEvent { public double Time; public int Pitch; public float Vel; public long Id; public double End; /* 0 while still sounding */ }

/// <summary>Live polyphonic transcription with Spotify's Basic Pitch, plus chord and key inference from the transcribed notes.</summary>
public sealed class NoteTracker : IDisposable {
    const int Win = 43844, Hop = 256, Frames = 172, Look = 5; const double Sr = 22050;
    readonly InferenceSession _ort; readonly float[] _ring = new float[1 << 17]; long _n; readonly object _lk = new(); Thread _th; volatile bool _run; readonly AutoResetEvent _go = new(false); volatile bool _busy; double _last = -9;
    long _doneFrame; readonly float[] _act = new float[88]; readonly bool[] _on = new bool[88]; readonly int[] _low = new int[88]; readonly long[] _onFrame = new long[88]; readonly double[] _hist = new double[12]; readonly float[] _chordAcc = new float[12];
    readonly NoteEvent[] _ev = new NoteEvent[512]; long _evN; readonly long[] _evOf = new long[88]; public double LastMs;
    public int Key = -1; public bool Minor; public float KeyConf; public int ChordRoot = -1, ChordType; public int ChordN; public float ChordConf; int _candChord = -1, _candCount;
    public static readonly string[] Names = { "C", "C♯", "D", "E♭", "E", "F", "F♯", "G", "A♭", "A", "B♭", "B" }; static readonly string[] Ct = { "", "m", "7", "maj7", "m7", "sus4", "5" };
    public string KeyName => Key < 0 ? "" : Names[Key] + (Minor ? " minor" : " major"); public string ChordName => ChordRoot < 0 ? "" : Names[ChordRoot] + Ct[ChordType];
    public NoteTracker(string dir) { var o = new SessionOptions { IntraOpNumThreads = 2, InterOpNumThreads = 1 }; o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0"); _ort = new InferenceSession(Path.Combine(dir, "notes.onnx"), o); }
    public void Start() { _run = true; _th = new Thread(() => { while (_run) { _go.WaitOne(500); if (!_busy) continue; try { RunOnce(); } catch (Exception e) { Log.Write("notes: " + e.Message); } _busy = false; } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "notes-nn" }; _th.Start(); }
    public void Feed(ReadOnlySpan<float> pcm22) { lock (_lk) foreach (var v in pcm22) _ring[_n++ & (_ring.Length - 1)] = v; }
    public void MaybeRun(double t) { if (!_busy && t - _last > .055) { _last = t; _busy = true; _go.Set(); } }
    public void Reset() { lock (_lk) { Array.Clear(_hist); Key = -1; KeyConf = 0; ChordRoot = -1; Array.Clear(_act); Array.Clear(_on); } }
    /// <summary>Copies currently sounding note strengths (index 0 = A0) and returns the event counter.</summary>
    public long Snapshot(float[] active) { lock (_lk) { Array.Copy(_act, active, 88); return _evN; } }
    public void Events(long from, List<NoteEvent> dst) { lock (_lk) for (long i = Math.Max(from, _evN - _ev.Length); i < _evN; i++) dst.Add(_ev[i % _ev.Length]); }
    public double EndOf(long id) { lock (_lk) { if (_evN - id >= _ev.Length) return _ev[0].Time; return _ev[id % _ev.Length].End; } }
    static readonly double[] Maj = { 5, 2, 3.5, 2, 4.5, 4, 2, 4.5, 2, 3.5, 1.5, 4 }, Min = { 5, 2, 3.5, 4.5, 2, 4, 2, 4.5, 3.5, 2, 1.5, 4 };
    static readonly int[][] Shapes = { new[] { 0, 4, 7 }, new[] { 0, 3, 7 }, new[] { 0, 4, 7, 10 }, new[] { 0, 4, 7, 11 }, new[] { 0, 3, 7, 10 }, new[] { 0, 5, 7 }, new[] { 0, 7 } };

    public void RunOnce() {
        var t = new DenseTensor<float>(new[] { 1, Win, 1 }); long start; var sp = t.Buffer.Span; float mx = 0;
        lock (_lk) { if (_n < Win) return; start = (_n - Win) / Hop * Hop; for (int i = 0; i < Win; i++) { sp[i] = _ring[(start + i) & (_ring.Length - 1)]; mx = Math.Max(mx, Math.Abs(sp[i])); } }
        long f0 = start / Hop; int from = (int)Math.Max(8, _doneFrame + 1 - f0), to = Frames - 1 - Look; if (from > to) return; if (mx < 1e-3f) { lock (_lk) { for (int p = 0; p < 88; p++) { _act[p] *= .5f; _on[p] = false; } _doneFrame = f0 + to; } return; }
        var sw = System.Diagnostics.Stopwatch.StartNew(); using var res = _ort.Run(new[] { NamedOnnxValue.CreateFromTensor("serving_default_input_2:0", t) }); float[] nt = null, on = null; foreach (var r in res) { if (r.Name.EndsWith(":1")) nt = ((DenseTensor<float>)r.Value).Buffer.ToArray(); else if (r.Name.EndsWith(":2")) on = ((DenseTensor<float>)r.Value).Buffer.ToArray(); } LastMs = sw.Elapsed.TotalMilliseconds;
        lock (_lk) {
            for (int f = from; f <= to; f++) {
                long af = f0 + f; for (int p = 0; p < 88; p++) {
                    float o = on[f * 88 + p], v = nt[f * 88 + p], oP = on[(f - 1) * 88 + p], oN = on[(f + 1) * 88 + p];
                    bool hit = (o > .42f && o >= oP && o > oN && v > .18f || !_on[p] && v > .5f) && af - _onFrame[p] > 7;
                    if (hit && p >= 12 && _on[p - 12] && _act[p - 12] > v * 1.5f && o < .6f) hit = false; // ghost octave
                    if (hit) { _on[p] = true; _low[p] = 0; _onFrame[p] = af; _ev[_evN % _ev.Length] = new NoteEvent { Time = af * Hop / Sr, Pitch = p + 21, Vel = Math.Clamp(Math.Max(o, v), .2f, 1), Id = _evN }; _evOf[p] = _evN; _evN++; }
                    if (_on[p]) { if (v < .22f) { if (++_low[p] > 4) { _on[p] = false; if (_evN - _evOf[p] < _ev.Length) _ev[_evOf[p] % _ev.Length].End = af * Hop / Sr; } } else _low[p] = 0; _act[p] = Math.Max(v, _act[p] * .9f); int pc = (p + 9) % 12; _hist[pc] += v; _chordAcc[pc] += v * (p < 30 ? 1.5f : 1f); } else _act[p] *= .82f;
                }
            }
            _doneFrame = f0 + to; double dk = Math.Pow(.9994, to - from + 1); for (int i = 0; i < 12; i++) _hist[i] *= dk; InferKey(); InferChord((to - from + 1) * Hop / Sr);
        }
    }
    void InferKey() {
        double s = 0; foreach (var h in _hist) s += h; if (s < 40) return; double best = -9, second = -9, cur = -9; int bk = 0; bool bm = false; double mu = s / 12;
        for (int k = 0; k < 12; k++) for (int m = 0; m < 2; m++) { var pr = m == 0 ? Maj : Min; double pm = pr.Average(), a = 0, b = 0, c = 0; for (int i = 0; i < 12; i++) { double x = _hist[(i + k) % 12] - mu, y = pr[i] - pm; a += x * y; b += x * x; c += y * y; } double r = a / Math.Sqrt(b * c + 1e-9); if (k == Key && (m == 1) == Minor) cur = r; if (r > best) { second = best; best = r; bk = k; bm = m == 1; } else if (r > second) second = r; }
        if (Key < 0 || best > cur + .06) { Key = bk; Minor = bm; } KeyConf = (float)Math.Clamp(best, 0, 1);
    }
    void InferChord(double dt) {
        float tot = 0; foreach (var c in _chordAcc) tot += c; if (tot > 3) { float best = 0; int br = -1, bt = 0; for (int r = 0; r < 12; r++) for (int s = 0; s < Shapes.Length; s++) { var sh = Shapes[s]; float inn = 0, mn = 9e9f; foreach (int i in sh) { float v = _chordAcc[(r + i) % 12]; inn += v; mn = Math.Min(mn, v); } float sc = (inn / tot - (sh.Length - 3) * .09f - (sh.Length == 2 ? -.02f : 0) + _chordAcc[r] / tot * .15f) * (mn > tot * .035f ? 1 : .75f) + (r == ChordRoot && s == ChordType ? .04f : 0); if (Key >= 0 && Diatonic(r, s)) sc += .035f; if (sc > best) { best = sc; br = r; bt = s; } }
            ChordConf = best; int id = br * 8 + bt; if (best > .62f) { if (id == ChordRoot * 8 + ChordType) _candCount = 0; else { if (id != _candChord) { _candChord = id; _candCount = 0; } if (++_candCount >= 3) { if (br != ChordRoot || (bt == 1) != (ChordType == 1)) ChordN++; ChordRoot = br; ChordType = bt; _candCount = 0; } } } }
        float d = (float)Math.Exp(-dt / .45); for (int i = 0; i < 12; i++) _chordAcc[i] *= d;
    }
    bool Diatonic(int r, int s) { int d = (r - Key + 12) % 12; bool mi = s is 1 or 4; return Minor ? (mi ? d is 0 or 5 or 7 : d is 3 or 8 or 10) : (mi ? d is 2 or 4 or 9 : d is 0 or 5 or 7); }
    public void Dispose() { _run = false; _go.Set(); _th?.Join(1000); _ort.Dispose(); }
}
