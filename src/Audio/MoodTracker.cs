using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
namespace Raden.Audio;

public sealed class MoodState {
    /// <summary>Valence and arousal in -1..1; the rest are 0..1.</summary>
    public float Valence, Arousal, Happy = .3f, Sad = .3f, Aggressive = .2f, Relaxed = .4f, Party = .3f, Certainty; public string Label = "", Genre = "", Style = ""; public float[] Tags = new float[56]; public string[] TopTags = Array.Empty<string>();
    /// <summary>0..1: grand and ceremonial (epic, dramatic, a trailer, an old empire), and dark and uncanny.</summary>
    public float Grand, Eerie; public (string Name, float Score)[] Moods = Array.Empty<(string, float)>();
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
    public void Reset() { lock (_lk) { _mel.Clear(); _ema = null; _w = 0; _known = false; _epoch++; } }
    public void MaybeRun(double t) { if (_busy) return; int c; lock (_lk) c = _mel.Count; if (c < 190 || t - _last < (_w < 3 ? 1.0 : 2.2)) return; _last = t; _busy = true; _go.Set(); }
    float[] Out(InferenceSession s, string inp, DenseTensor<float> x, string name = null) { using var r = _run1(s, inp, x); foreach (var v in r) if (name == null || v.Name == name) return ((DenseTensor<float>)v.Value).Buffer.ToArray(); return null; } static IDisposableReadOnlyCollection<DisposableNamedOnnxValue> _run1(InferenceSession s, string i, DenseTensor<float> x) => s.Run(new[] { NamedOnnxValue.CreateFromTensor(i, x) });
    public void RunOnce() {
        float[][] m; int ep; lock (_lk) { if (_mel.Count < 187) return; m = _mel.GetRange(_mel.Count - 187, 187).ToArray(); ep = _epoch; } var sw = System.Diagnostics.Stopwatch.StartNew(); var y = See(m); LastMs = sw.Elapsed.TotalMilliseconds; if (y == null) return;
        lock (_lk) { if (ep != _epoch) return; if (_ema == null) { _ema = y; _w = 1; } else { double a = Math.Max(1 / (_w + 1), _known ? .035 : .09); for (int i = 0; i < y.Length; i++) _ema[i] += (y[i] - _ema[i]) * a; _w++; } } Settle();
    }
    /// <summary>Everything the networks say about 187 frames (3 s): valence, arousal, five heads, 56 tags, 400 styles.</summary>
    double[] See(float[][] m) {
        double e = 0; foreach (var f in m) foreach (var v in f) e += v; e /= m.Length * Mels; if (e < 1e-9) return null; float g = (float)Math.Clamp(.35 / e, .01, 1e6);
        DenseTensor<float> T(int n) { var t = new DenseTensor<float>(new[] { 1, n, Mels }); var sp = t.Buffer.Span; for (int i = 0; i < n; i++) for (int k = 0; k < Mels; k++) sp[i * Mels + k] = MathF.Log10(1 + 10000 * g * m[187 - n + i][k]); return t; }
        float[] act = null, emb = null; using (var r = _run1(_eff, "melspectrogram", T(128))) foreach (var v in r) { var a = ((DenseTensor<float>)v.Value).Buffer.ToArray(); if (v.Name == "activations") act = a; else emb = a; } var et = new DenseTensor<float>(emb, new[] { 1, 1280 });
        var ce = Out(_cnn, "melspectrogram", T(187), "embeddings"); var va = Out(_deam, "model/Placeholder:0", new DenseTensor<float>(ce, new[] { 1, 200 })); var th = Out(_theme, "embeddings", et); var y = new double[2 + 5 + 56 + 400]; y[0] = va[0]; y[1] = va[1]; for (int i = 0; i < 5; i++) { var h = Out(_heads[i], "embeddings", et); y[2 + i] = _posFirst[i] ? h[0] : h[1]; } for (int i = 0; i < 56; i++) y[7 + i] = th[i]; for (int i = 0; i < 400; i++) y[63 + i] = act[i]; return y;
    }
    bool _known;
    /// <summary>Listens to a number of places spread over a whole file.</summary>
    public double[] Survey(ISound s, int places, CancellationToken stop) {
        const int L = 187 * Hop + NFft; var sum = new double[463]; int n = 0; var st = new float[(L * 3 + 66) * 2]; var x = new float[L]; var fft = new Fft(NFft); Span<float> mag = stackalloc float[257]; for (int p = 0; p < places; p++) {
            stop.ThrowIfCancellationRequested(); s.Read((long)((p + .5) / places * s.Frames) - st.Length / 4, st); for (int i = 0; i < L; i++) { float a = 0; for (int k = 0; k < 63; k++) a += (st[(i * 3 + k) * 2] + st[(i * 3 + k) * 2 + 1]) * .5f * _fir[k]; x[i] = a; }
            var mel = new float[187][]; for (int f = 0; f < 187; f++) { for (int i = 0; i < NFft; i++) { fft.Re[i] = x[f * Hop + i] * _win[i]; fft.Im[i] = 0; } fft.Run(); for (int k = 0; k < 257; k++) mag[k] = fft.Re[k] * fft.Re[k] + fft.Im[k] * fft.Im[k]; var o = mel[f] = new float[Mels]; for (int m = 0; m < Mels; m++) { float a = 0; for (int k = 0; k < 257; k++) a += mag[k] * _fb[m * 257 + k]; o[m] = a; } } var y = See(mel); if (y == null) continue; n++; for (int i = 0; i < sum.Length; i++) sum[i] += y[i]; }
        if (n == 0) return null; for (int i = 0; i < sum.Length; i++) sum[i] /= n; return sum;
    }
    /// <summary>Begins a file with what the survey found; from then on the mood only leans a little towards the passage that is playing.</summary>
    public void Know(double[] y) { if (y == null) return; lock (_lk) { _ema = (double[])y.Clone(); _w = 12; _known = true; _epoch++; } Settle(); }
    void Settle() {
        double[] _ema; lock (_lk) { if (this._ema == null) return; _ema = (double[])this._ema.Clone(); }
        var s = new MoodState { Happy = (float)_ema[2], Sad = (float)_ema[3], Aggressive = (float)_ema[4], Relaxed = (float)_ema[5], Party = (float)_ema[6], Certainty = (float)Math.Min(1, _w / 4) }; for (int i = 0; i < 56; i++) s.Tags[i] = (float)_ema[7 + i];
        float dv = (float)Math.Clamp((_ema[0] - 5) / 2.2, -1, 1), da = (float)Math.Clamp((_ema[1] - 5) / 2.2, -1, 1); s.Valence = Math.Clamp(dv * .55f + (s.Happy - s.Sad) * .55f + _keyBias, -1, 1); s.Arousal = Math.Clamp(da * .6f + (s.Aggressive * .6f + s.Party * .5f - s.Relaxed * .7f) * .6f, -1, 1);
        int bs = 0; for (int i = 1; i < 400; i++) if (_ema[63 + i] > _ema[63 + bs]) bs = i; var pr = _styles[bs].Split("---"); s.Genre = pr[0]; s.Style = pr.Length > 1 ? pr[1] : pr[0]; Judge(s, _state.Label); _state = s;
    }
    /// <summary>How strongly each tag answers to music in general (measured on thirty varied songs). A tag counts for what it says above that.</summary>
    static readonly float[] Usual = { .020f, .014f, .024f, .028f, .034f, .013f, .010f, .020f, .011f, .015f, .021f, .040f, .035f, .013f, .013f, .010f, .019f, .031f, .088f, .023f, .010f, .028f, .018f, .022f, .010f, .010f, .067f, .010f, .011f, .017f, .029f, .085f, .024f, .025f, .077f, .027f, .013f, .010f, .010f, .027f, .010f, .035f, .010f, .030f, .031f, .010f, .017f, .015f, .011f, .016f, .017f, .033f, .010f, .010f, .020f, .026f };
    /// <summary>The moods that can be shown: tags of the network and their weights (H0..H4: the heads happy, sad, aggressive, relaxed, party), and where they lie on the plot of valence and arousal.</summary>
    static readonly (string Name, string Tags, float V, float A)[] Defs = {
        ("Epic", "epic trailer:.6 powerful:.6", -.1f, .45f), ("Dramatic", "dramatic drama", -.4f, .2f), ("Intense", "action:.8 fast:.5", -.1f, .75f), ("Energetic", "energetic:.8 sport:.4 upbeat:.4", .4f, .7f), ("Happy", "happy fun:.7 upbeat:.4 H0", .7f, .3f), ("Playful", "funny:.7 children:.8", .6f, .2f), ("Uplifting", "uplifting motivational:.8 positive:.6", .6f, .45f),
        ("Hopeful", "hopeful inspiring:.7", .4f, 0), ("Romantic", "romantic love:.7 sexy:.5 ballad:.35", .2f, -.35f), ("Sad", "sad:1.2 H1", -.6f, -.5f), ("Melancholic", "melancholic:1.4 ballad:.3 H1:.8", -.4f, -.4f), ("Emotional", "emotional", -.2f, -.2f), ("Calm", "calm relaxing:.8 soft:.8 slow:.4 H3", .1f, -.75f), ("Meditative", "meditative nature:.5", -.1f, -.8f), ("Dreamy", "dream:1.2", .05f, -.5f), ("Cosmic", "space soundscape:.5", -.2f, -.5f),
        ("Dark", "dark heavy:.4", -.6f, .05f), ("Groovy", "groovy deep:.6 cool:.6", .35f, .2f), ("Summery", "summer:.7", .6f, .3f), ("Party", "party H4:.7", .5f, .75f), ("Adventurous", "adventure", .2f, .45f), ("Festive", "christmas:.6 holiday:.6", .5f, .1f), ("Fierce", "heavy H2", -.2f, .85f) };
    (int, float)[][] _def;
    /// <summary>The dominant mood is the one whose tags stand out most. It has to be beaten clearly before the name on screen changes.</summary>
    void Judge(MoodState s, string was) {
        _def ??= Defs.Select(d => d.Tags.Split(' ').Select(q => { var p = q.Split(':'); float w = p.Length > 1 ? float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture) : 1; return (p[0].Length == 2 && p[0][0] == 'H' ? -1 - (p[0][1] - '0') : Array.IndexOf(_tagNames, p[0]), w); }).ToArray()).ToArray(); float[] head = { s.Happy, s.Sad, s.Aggressive, s.Relaxed, s.Party }; var r = new (string Name, float Score)[Defs.Length];
        for (int i = 0; i < r.Length; i++) { float v = 0; foreach (var (k, w) in _def[i]) if (k < 0) { float h = Math.Max(0, (head[-1 - k] - .55f) / .45f); v += w * .16f * h * h; } else v += w * Math.Max(0, s.Tags[k] * MathF.Log(s.Tags[k] / Usual[k] + 1e-6f)); float dv = s.Valence - Defs[i].V, da = s.Arousal - Defs[i].A; r[i] = (Defs[i].Name, v + .07f * MathF.Exp(-(dv * dv + da * da) * 3)); }
        float M(string n) { foreach (var q in r) if (q.Name == n) return q.Score; return 0; } static float Sat(float x) => Math.Clamp(x, 0, 1); string st = s.Style; bool old = st is "Neofolk" or "Medieval" or "Score" or "Soundtrack" or "Theme" or "Raï" or "Hindustani" or "Indian Classical" or "Tribal" or "Romani" or "African" or "Opera" or "Choral", odd = st is "Dark Ambient" or "Drone" or "Dungeon Synth" or "Horrorcore" or "Gothic Metal" or "Goth Rock" or "Darkwave" or "Noise" or "Industrial" or "Musique Concrète" or "Experimental" or "Abstract" or "Witch House" or "Score" or "Soundtrack" or "Theme";
        float light = M("Happy") + M("Playful") + M("Romantic") + M("Party") + M("Summery"); s.Grand = Sat((M("Epic") + .9f * M("Dramatic") + .8f * M("Adventurous") + .35f * M("Intense")) * (old ? 1.5f : 1) / .62f - .12f - 1.2f * light - .5f * M("Fierce")); if (!old) s.Grand *= 1 - .85f * Sat((s.Relaxed - .65f) / .18f); s.Eerie = Sat((M("Dark") + .45f * M("Cosmic") + .4f * M("Dramatic")) * (odd ? 1.6f : 1) / .55f - .15f - 1.5f * light - .5f * M("Epic") - .8f * M("Energetic") - .8f * M("Fierce"));
        s.Moods = r.OrderByDescending(q => q.Score).Take(4).ToArray(); s.Label = s.Moods[0].Name; float keep = M(was); if (_w > 3 && keep > 0 && s.Moods[0].Score < keep * 1.25f + .015f) s.Label = was; s.TopTags = s.Moods.Where(q => q.Name != s.Label && q.Score > .30f * s.Moods[0].Score && q.Score > .05f).Take(2).Select(q => q.Name).ToArray();
    }
    public float Tag(MoodState s, string n) => s.Tags[Array.IndexOf(_tagNames, n)];
    public void Dispose() { _run = false; _go.Set(); _th?.Join(1500); }
}
