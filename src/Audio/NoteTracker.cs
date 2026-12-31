using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
namespace Raden.Audio;

public struct NoteEvent { public double Time; public int Pitch; public float Vel; public long Id; public double End; /* 0 while still sounding */ }

/// <summary>Live polyphonic transcription with Spotify's Basic Pitch, plus chord and key inference from the transcribed notes.</summary>
public sealed class NoteTracker : IDisposable {
    const int Win = 43844, Hop = 256, Frames = 172, Look = 5; const double Sr = 22050;
    readonly InferenceSession _ort; readonly float[] _ring = new float[1 << 17]; long _n; readonly object _lk = new(); Thread _th; volatile bool _run; readonly AutoResetEvent _go = new(false); volatile bool _busy; double _last = -9;
    long _doneFrame; readonly float[] _act = new float[88]; readonly bool[] _on = new bool[88]; readonly int[] _low = new int[88]; readonly long[] _onFrame = new long[88]; readonly double[] _hist = new double[12];
    readonly NoteEvent[] _ev = new NoteEvent[512]; long _evN; readonly long[] _evOf = new long[88]; public double LastMs;
    public int Key = -1; public bool Minor; public float KeyConf;
    public static readonly string[] Names = { "C", "C♯", "D", "E♭", "E", "F", "F♯", "G", "A♭", "A", "B♭", "B" };
    public string KeyName => Key < 0 ? "" : Names[Key] + (Minor ? " minor" : " major");
    public NoteTracker(string dir) { var o = new SessionOptions { IntraOpNumThreads = 2, InterOpNumThreads = 1 }; o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0"); _ort = new InferenceSession(Path.Combine(dir, "notes.onnx"), o); }
    public void Start() { _run = true; _th = new Thread(() => { while (_run) { _go.WaitOne(500); if (!_busy) continue; try { RunOnce(); } catch (Exception e) { Log.Write("notes: " + e.Message); } _busy = false; } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "notes-nn" }; _th.Start(); }
    public void Feed(ReadOnlySpan<float> pcm22) { lock (_lk) foreach (var v in pcm22) _ring[_n++ & (_ring.Length - 1)] = v; }
    public void MaybeRun(double t) { if (!_busy && t - _last > .055) { _last = t; _busy = true; _go.Set(); } }
    public void Reset() { lock (_lk) { Array.Clear(_hist); Key = -1; KeyConf = 0; Array.Clear(_act); Array.Clear(_on); } }
    readonly float[] _past = new float[256 * 88];
    /// <summary>Copies the note strengths (index 0 = A0) that sound at a time, or the newest, and returns the count of the notes that had begun by then.</summary>
    public long Snapshot(float[] active, double t = double.MaxValue) { lock (_lk) { long f = t > 1e9 ? _doneFrame : Math.Clamp((long)(t * Sr / Hop), Math.Max(0, _doneFrame - 250), _doneFrame); if (f == _doneFrame) Array.Copy(_act, active, 88); else Array.Copy(_past, (int)(f & 255) * 88, active, 0, 88); long n = _evN; while (n > 0 && n > _evN - _ev.Length && _ev[(n - 1) % _ev.Length].Time > t) n--; return n; } }
    public void Events(long from, List<NoteEvent> dst, long to = long.MaxValue) { lock (_lk) for (long i = Math.Max(from, _evN - _ev.Length); i < Math.Min(to, _evN); i++) dst.Add(_ev[i % _ev.Length]); }
    public double EndOf(long id) { lock (_lk) { if (_evN - id >= _ev.Length) return _ev[0].Time; return _ev[id % _ev.Length].End; } }
    static readonly double[] Maj = { 5, 2, 3.5, 2, 4.5, 4, 2, 4.5, 2, 3.5, 1.5, 4 }, Min = { 5, 2, 3.5, 4.5, 2, 4, 2, 4.5, 3.5, 2, 1.5, 4 };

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
                    if (_on[p]) { if (v < .22f) { if (++_low[p] > 4) { _on[p] = false; if (_evN - _evOf[p] < _ev.Length) _ev[_evOf[p] % _ev.Length].End = af * Hop / Sr; } } else _low[p] = 0; _act[p] = Math.Max(v, _act[p] * .9f); int pc = (p + 9) % 12; _hist[pc] += v; } else _act[p] *= .82f; _past[(int)(af & 255) * 88 + p] = _act[p];
                }
            }
            _doneFrame = f0 + to; double dk = Math.Pow(.9994, to - from + 1); for (int i = 0; i < 12; i++) _hist[i] *= dk; InferKey();
        }
    }
    /// <summary>How well a histogram of tones fits a key, -1..1.</summary>
    public static double Fit(double[] h, int k, bool minor) { var pr = minor ? Min : Maj; double mu = h.Average(), pm = pr.Average(), a = 0, b = 0, c = 0; for (int i = 0; i < 12; i++) { double x = h[(i + k) % 12] - mu, y = pr[i] - pm; a += x * y; b += x * x; c += y * y; } return a / Math.Sqrt(b * c + 1e-9); }
    void InferKey() {
        double s = 0; foreach (var h in _hist) s += h; if (s < 40) return; double best = -9, second = -9, cur = -9; int bk = 0; bool bm = false;
        for (int k = 0; k < 12; k++) for (int m = 0; m < 2; m++) { double r = Fit(_hist, k, m == 1); if (k == Key && (m == 1) == Minor) cur = r; if (r > best) { second = best; best = r; bk = k; bm = m == 1; } else if (r > second) second = r; }
        if (Key < 0 || best > cur + .06) { Key = bk; Minor = bm; } KeyConf = (float)Math.Clamp(best, 0, 1);
    }
    public void Dispose() { _run = false; _go.Set(); _th?.Join(1000); _ort.Dispose(); }
}
