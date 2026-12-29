using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
namespace Raden.Audio;

public sealed class MoodState {
    /// <summary>Valence and arousal in -1..1; the rest are 0..1.</summary>
    public float Valence, Arousal, Happy = .3f, Sad = .3f, Aggressive = .2f, Relaxed = .4f, Party = .3f, Certainty; public string Label = "", Genre = "", Style = ""; public float[] Tags = new float[56]; public string[] TopTags = Array.Empty<string>();
    public MoodState Clone() { var m = (MoodState)MemberwiseClone(); m.Tags = (float[])Tags.Clone(); return m; }
}

/// <summary>What the music feels like: UPF/Essentia networks (genre embedding, five mood heads, 56 mood/theme tags, valence-arousal).</summary>
public sealed class MoodTracker : IDisposable {
    const int NFft = 512, Hop = 256, Mels = 96, Keep = 400; readonly InferenceSession _eff, _theme, _cnn, _deam; readonly InferenceSession[] _heads; readonly bool[] _posFirst = new bool[5]; readonly string[] _tagNames, _styles;
    readonly float[] _fb, _win = new float[NFft], _fir = new float[63]; readonly Fft _fft = new(NFft); readonly List<float> _x = new(), _y = new(); readonly List<float[]> _mel = new(); readonly object _lk = new(); Thread _th; volatile bool _run, _busy; readonly AutoResetEvent _go = new(false); double _last = -9;
    double[] _ema; double _w; public double LastMs; volatile MoodState _state = new(); public MoodState State => _state; int _epoch; float _keyBias; public void SetKey(bool minor, float conf) => _keyBias = conf > .5f ? (minor ? -.12f : .12f) : 0;
    public MoodTracker(string dir) {
        InferenceSession S(string f, int th = 1) { var o = new SessionOptions { IntraOpNumThreads = th, InterOpNumThreads = 1 }; o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0"); return new InferenceSession(Path.Combine(dir, f + ".onnx"), o); }
        string[] Cl(string f) { using var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, f + ".json"))); return d.RootElement.GetProperty("classes").EnumerateArray().Select(x => x.GetString()).ToArray(); }
        _eff = S("effnet", 2); _theme = S("moodtheme"); _cnn = S("musicnn", 2); _deam = S("deam"); string[] h = { "happy", "sad", "aggressive", "relaxed", "party" }; _heads = h.Select(x => S("mood_" + x)).ToArray(); for (int i = 0; i < 5; i++) _posFirst[i] = !Cl("mood_" + h[i])[0].StartsWith("no"); _tagNames = Cl("moodtheme"); _styles = Cl("effnet");
        var raw = File.ReadAllBytes(Path.Combine(dir, "mel96.bin")); _fb = new float[raw.Length / 4]; Buffer.BlockCopy(raw, 0, _fb, 0, raw.Length); for (int i = 0; i < NFft; i++) _win[i] = .5f - .5f * MathF.Cos(MathF.Tau * i / NFft);
        float s = 0; for (int i = 0; i < 63; i++) { double x = i - 31, fc = 7400.0 / 48000; double v = (x == 0 ? 2 * fc : Math.Sin(2 * Math.PI * fc * x) / (Math.PI * x)) * (.54 + .46 * Math.Cos(Math.PI * x / 31.5)); _fir[i] = (float)v; s += (float)v; } for (int i = 0; i < 63; i++) _fir[i] /= s;
    }
    public void Start() { _run = true; _th = new Thread(() => { while (_run) { _go.WaitOne(500); if (!_busy) continue; try { RunOnce(); } catch (Exception e) { Log.Write("mood: " + e.Message); } _busy = false; } }) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "mood-nn" }; _th.Start(); }
    public void Feed(ReadOnlySpan<float> mono48) {
        foreach (var v in mono48) _x.Add(v); int p = 0; while (p + 63 <= _x.Count) { float a = 0; for (int k = 0; k < 63; k++) a += _x[p + k] * _fir[k]; _y.Add(a); p += 3; } _x.RemoveRange(0, p);
        int q = 0; Span<float> mag = stackalloc float[257]; while (q + NFft <= _y.Count) { for (int i = 0; i < NFft; i++) { _fft.Re[i] = _y[q + i] * _win[i]; _fft.Im[i] = 0; } _fft.Run(); for (int k = 0; k < 257; k++) mag[k] = _fft.Re[k] * _fft.Re[k] + _fft.Im[k] * _fft.Im[k]; var f = new float[Mels]; for (int m = 0; m < Mels; m++) { float s = 0; for (int k = 0; k < 257; k++) s += mag[k] * _fb[m * 257 + k]; f[m] = s; } lock (_lk) { _mel.Add(f); if (_mel.Count > Keep) _mel.RemoveRange(0, 40); } q += Hop; } _y.RemoveRange(0, q);
    }
    public void Reset() { lock (_lk) { _mel.Clear(); _ema = null; _w = 0; _epoch++; } }
    public void MaybeRun(double t) { if (_busy) return; int c; lock (_lk) c = _mel.Count; if (c < 190 || t - _last < (_w < 3 ? 1.0 : 2.2)) return; _last = t; _busy = true; _go.Set(); }
    float[] Out(InferenceSession s, string inp, DenseTensor<float> x, string name = null) { using var r = _run1(s, inp, x); foreach (var v in r) if (name == null || v.Name == name) return ((DenseTensor<float>)v.Value).Buffer.ToArray(); return null; } static IDisposableReadOnlyCollection<DisposableNamedOnnxValue> _run1(InferenceSession s, string i, DenseTensor<float> x) => s.Run(new[] { NamedOnnxValue.CreateFromTensor(i, x) });
    public void RunOnce() {
        float[][] m; int ep; lock (_lk) { if (_mel.Count < 187) return; m = _mel.GetRange(_mel.Count - 187, 187).ToArray(); ep = _epoch; } double e = 0; foreach (var f in m) foreach (var v in f) e += v; e /= m.Length * Mels; if (e < 1e-9) return; float g = (float)Math.Clamp(.35 / e, .01, 1e6); var sw = System.Diagnostics.Stopwatch.StartNew();
        DenseTensor<float> T(int n) { var t = new DenseTensor<float>(new[] { 1, n, Mels }); var sp = t.Buffer.Span; for (int i = 0; i < n; i++) for (int k = 0; k < Mels; k++) sp[i * Mels + k] = MathF.Log10(1 + 10000 * g * m[187 - n + i][k]); return t; }
        float[] act = null, emb = null; using (var r = _run1(_eff, "melspectrogram", T(128))) foreach (var v in r) { var a = ((DenseTensor<float>)v.Value).Buffer.ToArray(); if (v.Name == "activations") act = a; else emb = a; } var et = new DenseTensor<float>(emb, new[] { 1, 1280 });
        var ce = Out(_cnn, "melspectrogram", T(187), "embeddings"); var va = Out(_deam, "model/Placeholder:0", new DenseTensor<float>(ce, new[] { 1, 200 })); var th = Out(_theme, "embeddings", et); var y = new double[2 + 5 + 56 + 400]; y[0] = va[0]; y[1] = va[1]; for (int i = 0; i < 5; i++) { var h = Out(_heads[i], "embeddings", et); y[2 + i] = _posFirst[i] ? h[0] : h[1]; } for (int i = 0; i < 56; i++) y[7 + i] = th[i]; for (int i = 0; i < 400; i++) y[63 + i] = act[i]; LastMs = sw.Elapsed.TotalMilliseconds;
        lock (_lk) { if (ep != _epoch) return; if (_ema == null) { _ema = y; _w = 1; } else { double a = Math.Max(1 / (_w + 1), .09); for (int i = 0; i < y.Length; i++) _ema[i] += (y[i] - _ema[i]) * a; _w++; } }
        var s = new MoodState { Happy = (float)_ema[2], Sad = (float)_ema[3], Aggressive = (float)_ema[4], Relaxed = (float)_ema[5], Party = (float)_ema[6], Certainty = (float)Math.Min(1, _w / 4) }; for (int i = 0; i < 56; i++) s.Tags[i] = (float)_ema[7 + i];
        float dv = (float)Math.Clamp((_ema[0] - 5) / 2.2, -1, 1), da = (float)Math.Clamp((_ema[1] - 5) / 2.2, -1, 1); s.Valence = Math.Clamp(dv * .55f + (s.Happy - s.Sad) * .55f + _keyBias, -1, 1); s.Arousal = Math.Clamp(da * .6f + (s.Aggressive * .6f + s.Party * .5f - s.Relaxed * .7f) * .6f, -1, 1);
        // Tags are ranked against their usual level: "film" fires for everything, "epic" does not.
        s.TopTags = Enumerable.Range(0, 56).Where(i => !Dull.Contains(_tagNames[i])).OrderByDescending(i => s.Tags[i]).Take(4).Select(i => _tagNames[i]).ToArray(); int bs = 0; for (int i = 1; i < 400; i++) if (_ema[63 + i] > _ema[63 + bs]) bs = i; var pr = _styles[bs].Split("---"); s.Genre = pr[0]; s.Style = pr.Length > 1 ? pr[1] : pr[0]; s.Label = Name(s); _state = s;
    }
    static readonly HashSet<string> Dull = new() { "advertising", "background", "commercial", "corporate", "documentary", "film", "movie", "trailer", "game", "sport", "travel", "nature", "soundscape", "christmas", "holiday", "children", "sexy" };
    public float Tag(MoodState s, string n) => s.Tags[Array.IndexOf(_tagNames, n)];
    static string Name(MoodState s) { float v = s.Valence, a = s.Arousal; return s.Aggressive > .75f && a > .2f ? "fierce" : v > .3f ? a > .35f ? "euphoric" : a > -.1f ? "joyful" : "serene" : v > -.12f ? a > .4f ? "electric" : a > 0 ? "groovy" : "dreamy" : a > .35f ? "dark energy" : a > -.05f ? "bittersweet" : "melancholy"; }
    public void Dispose() { _run = false; _go.Set(); _th?.Join(1500); }
}
