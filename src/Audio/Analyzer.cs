namespace Raden.Audio;

public sealed class AudioFrame {
    public void From(AudioFrame o) { lock (o) { Time = o.Time; Loud = o.Loud; Drive = o.Drive; Tension = o.Tension; Centroid = o.Centroid; Width = o.Width; Vocal = o.Vocal; Silent = o.Silent; Array.Copy(o.Spec, Spec, Bands); Array.Copy(o.Chroma, Chroma, 12); Array.Copy(o.Wave, Wave, Wave.Length); Array.Copy(o.Lv, Lv, 8); Array.Copy(o.Vowel, Vowel, 5); KickN = o.KickN; SnareN = o.SnareN; HatN = o.HatN; BurstN = o.BurstN; SectionN = o.SectionN; DropN = o.DropN; BreakN = o.BreakN; KickS = o.KickS; SnareS = o.SnareS; HatS = o.HatS; BurstS = o.BurstS; } }
    public const int Bands = 128, WaveN = 512;
    public double Time; public float Loud, Drive, Tension, Centroid, Width, Vocal; public bool Silent = true;
    public readonly float[] Spec = new float[Bands], Chroma = new float[12], Wave = new float[WaveN * 2], Lv = new float[8], Vowel = new float[5];
    public int KickN, SnareN, HatN, BurstN, SectionN, DropN, BreakN; public float KickS, SnareS, HatS, BurstS;
}

/// <summary>Turns raw stereo into musical features at 100 Hz. All levels are self-calibrating, so player volume does not matter.</summary>
public sealed class Analyzer : IDisposable {
    const int Hop = 240, Sr = Capture.Rate; const float HopDt = Hop / (float)Sr;
    public readonly BeatTracker Tracker; public readonly BeatClock Clock = new(); public readonly NoteTracker Notes; public readonly ChordTracker Chords; public readonly VoiceTracker Voice; public readonly MoodTracker Mood; public volatile ISoundIn Input; public readonly object Sync = new();
    readonly float[] _hist = new float[8192 * 2]; int _hp; readonly float[] _mono = new float[Hop]; readonly float[] _in = new float[Hop * 2]; int _inN;
    readonly Fft _f1 = new(1024), _f4 = new(4096), _f2 = new(2048); readonly float[] _w1, _w4, _w2, _m1 = new float[512], _m2 = new float[1024], _old2 = new float[1024], _p1 = new float[512], _p1b = new float[512], _m4 = new float[2048];
    readonly float[] _spec = new float[AudioFrame.Bands], _bandMax = new float[AudioFrame.Bands], _lv = new float[8], _lvMax = new float[8]; readonly float[] _chroma = new float[12];
    long _hop; float _gain = 1, _level = 1e-3f, _rms, _loud, _drive, _dens, _tension, _centroid = .4f, _width, _vocal, _vocAvg = 1e-3f; readonly float[] _vow = new float[5];
    Biquad _k1 = Biquad.HighPass(32, .7f, Sr), _k2 = Biquad.LowPass(105, .7f, Sr), _k3 = Biquad.LowPass(105, .7f, Sr); float _kEnv, _kSlow; readonly float[] _kH = new float[8];
    sealed class Onset { float _m, _d = .05f; float _since = 9; readonly float _k, _ref, _floor; public int N; public float S; float _p1, _p2; public Onset(float k, float refr, float floor) { _k = k; _ref = refr; _floor = floor; }
        public bool Step(float f, float dt) { _since += dt; float th = _m + _k * _d + _floor; bool hit = f > th && f >= _p1 && _since > _ref; if (hit) { _since = 0; N++; S = Math.Clamp((f - _m) / (th * 2.2f + 1e-4f), .25f, 1f); } float a = 1 - MathF.Exp(-dt / 1.2f); float c = Math.Min(f, th * 1.6f); _m += (c - _m) * a; _d += (Math.Abs(c - _m) - _d) * a; _p2 = _p1; _p1 = f; return hit; } }
    readonly Onset _kick = new(2.2f, .16f, .10f), _snare = new(2.4f, .14f, .035f), _hat = new(1.9f, .07f, .03f), _burst = new(1.6f, .12f, .10f);
    public double AudioTime => _hop * (double)HopDt; double _offset = double.NaN; double _silentFor = 99; bool _hadMusic; int _secN, _dropN, _breakN; long _lastBeat = long.MinValue; int _beatsSince = 99; bool _inBreak; int _dropCool;
    readonly List<float[]> _beatFeat = new(); readonly float[] _acc = new float[8]; int _accN; readonly float[] _loudHist = new float[600]; int _lhN;
    readonly AudioFrame[] _ring = new AudioFrame[256]; long _pub; Thread _th; volatile bool _run; public bool OfflineSync; public int NotesEvery = 40; public bool SkipMood, SkipVoice; public string ChordName => Chords.At(AudioTime).Name; /// <summary>The chord to show for the sound that is heard now.</summary>
    public Chord ChordAt(double delay) { double t = StreamNow - delay; return File is { Map: { } m } p ? m.ChordAt(p.FileAt(t, out _)).Up(p.Semi) : Chords.At(t).Up(Semi); }
    /// <summary>How many half tones higher the file is played than it was analysed, and how much faster.</summary>
    public int Semi => File?.Semi ?? 0; public double Speed => File?.Pace ?? 1;
    static readonly System.Diagnostics.Stopwatch Sw = System.Diagnostics.Stopwatch.StartNew(); public static double Now => Sw.Elapsed.TotalSeconds;

    public Analyzer(string modelDir) {
        Notes = new NoteTracker(modelDir); Chords = new ChordTracker(modelDir) { Clock = t => { lock (Sync) return (Clock.Locked, Clock.PosAt(t), Clock.Period, Clock.Meter); } }; Voice = new VoiceTracker(modelDir); Mood = new MoodTracker(modelDir); Tracker = new BeatTracker(modelDir) { Notes = Notes, Chords = Chords }; _w1 = Hann(1024); _w2 = Hann(2048); _w4 = Hann(4096); for (int i = 0; i < _ring.Length; i++) _ring[i] = new AudioFrame(); Array.Fill(_lvMax, 1e-3f); Array.Fill(_bandMax, .3f);
        static float[] Hann(int n) { var w = new float[n]; for (int i = 0; i < n; i++) w[i] = (.5f - .5f * MathF.Cos(MathF.Tau * i / n)) * 2f / n * 2f; return w; }
    }
    /// <summary>Gets everything that is heard, when set.</summary>
    public Recorder Rec; public Namer Names;
    // ---- a file instead of the live sound
    /// <summary>The file that is playing, when there is one.</summary>
    public Player File => Input as Player; long _total; (int root, bool minor) Scale { get { var p = File; var (k, mi) = p is { Map: { Key: >= 0 } m } ? (m.Key, m.Minor) : (Notes.Key, Notes.Minor); return (k < 0 ? k : ((k + (p?.Semi ?? 0)) % 12 + 12) % 12, mi); } } public string KeyName { get { var (k, mi) = Scale; return k < 0 ? "" : NoteTracker.Names[k] + (mi ? " minor" : " major"); } } public int Key => Scale.root;
    public void Listen(ISoundIn x) { if (x is Player p) p.Begin(AudioTime); Input = x; _fresh = true; } volatile bool _fresh;
    /// <summary>The place in the music at a time of the stream: from the map of a file, otherwise from the live clock.</summary>
    bool Beat(double t, out double pos, out double period, out int meter, out float sure, out int gen, out bool map) { gen = 0; map = false; if (File is { Map: { } m } p) { map = true; bool ok = m.At(p.FileAt(t, out gen), out pos, out period, out meter, out sure); period /= p.Pace; return ok; } lock (Sync) { pos = Clock.PosAt(t); period = Clock.Period; meter = Clock.Meter; sure = (float)Clock.Confidence; period /= Speed; return Clock.Locked; } }
    int _bGen = -1; double _bShift, _bPos; bool _bMap;
    /// <summary>The same for the picture: after a jump in the file the count goes on from where it was, in whole bars.</summary>
    public bool BeatAt(double t, out double pos, out double period, out int meter, out float sure) { bool ok = Beat(t, out pos, out period, out meter, out sure, out int gen, out bool map); if (File is { Playing: false }) ok = false; if (map != _bMap || gen != _bGen) { _bMap = map; _bGen = gen; _bShift = map ? Math.Round((_bPos - pos) / 12) * 12 : 0; } pos += _bShift; _bPos = pos; return ok; }

    public void Start(Capture c) { Input = c; Tracker.Start(); Notes.Start(); Chords.Start(); Voice.Start(); Mood.Start(); _run = true; _th = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "audio" }; _th.Start(); }
    void Loop() {
        var buf = new float[9600 * 2]; double last = Now, owe = 0;
        while (_run) {
            Thread.Sleep(4); int n; var inp = Input; if (_fresh) { _fresh = false; _songFlag = true; _offset = double.NaN; } try { n = inp.Pull(buf, 9600, _total); } catch (Exception e) { Log.Write("audio: " + e.Message); n = inp is Player ? 0 : -1; } if (inp is Player) { last = Now; owe = 0; if (n > 0) Process(buf.AsSpan(0, n * 2)); continue; }
            double now = Now, dt = now - last; last = now;
            if (n < 0) { owe += dt * Sr; n = (int)Math.Min(owe, 9600); owe -= n; if (owe > Sr) owe = 0; Array.Clear(buf, 0, n * 2); } else owe = 0;
            if (n > 0) { Rec?.Write(buf.AsSpan(0, n * 2)); Names?.Feed(buf.AsSpan(0, n * 2)); Process(buf.AsSpan(0, n * 2)); } double off = Now - AudioTime; _offset = double.IsNaN(_offset) || Math.Abs(off - _offset) > .25 ? off : _offset + (off - _offset) * (off < _offset ? .05 : .004);
        }
    }
    /// <summary>Audio-stream time that corresponds to this wall-clock instant.</summary>
    public double StreamNow => File is { } p ? p.StreamNow : double.IsNaN(_offset) ? AudioTime : Now - _offset;

    public void Process(ReadOnlySpan<float> st) { _total += st.Length / 2;  for (int i = 0; i < st.Length; i += 2) { _in[_inN * 2] = st[i]; _in[_inN * 2 + 1] = st[i + 1]; if (++_inN == Hop) { _inN = 0; Step(); } } }

    void Step() {
        float e = 0, pk = 0, mid = 0, side = 0, kMax = 0; const int M = 8191;
        for (int i = 0; i < Hop; i++) { float l = _in[2 * i], r = _in[2 * i + 1]; _hist[_hp * 2] = l; _hist[_hp * 2 + 1] = r; _hp = (_hp + 1) & M; float m = (l + r) * .5f, s = (l - r) * .5f; _mono[i] = m; e += m * m; mid += m * m; side += s * s; pk = Math.Max(pk, Math.Abs(m)); }
        _hop++; double t = AudioTime; float rms = MathF.Sqrt(e / Hop); _rms += (rms - _rms) * .12f;
        // ---- silence & automatic gain
        bool quiet = _rms < 2.5e-4f; _silentFor = quiet ? _silentFor + HopDt : 0; bool silent = _silentFor > .6;
        if (!quiet) { float a = _rms > _level ? HopDt / .8f : HopDt / 14f; if (!_hadMusic) { a = .5f; } _level += (_rms - _level) * a; _level = Math.Max(_level, 4e-4f); }
        if (_silentFor > 1.6 && _hadMusic && File == null) { _hadMusic = false; NewSong(); } if (!quiet) _hadMusic = true; _gain = .16f / _level;
        if (_songFlag) { _songFlag = false; NewSong(); }
        Tracker.Feed(_mono); Voice.Gain = _gain * .75f; Voice.Feed(_in); if (silent) Voice.Singing = false; if (!silent) Mood.Feed(_mono); if (!silent) { if (OfflineSync) { if (_hop % 200 == 0 && Tracker.SecondsBuffered > 2.6) Tracker.RunOnce(); if (_hop % NotesEvery == 0) Notes.RunOnce(); if (_hop % 16 == 0) { Chords.Gain = _gain * .75f; Chords.RunOnce(); } if (_hop % 15 == 0 && !SkipVoice) Voice.RunOnce(); if (_hop % 400 == 0 && !SkipMood) { Mood.SetKey(Notes.Minor, Notes.KeyConf); Mood.RunOnce(); } } else { if (File is { MoodNew: true } p) { p.MoodNew = false; Mood.Know(p.MoodSeen); } bool map = File?.Map != null; if (!map) Tracker.MaybeRun(t); Notes.MaybeRun(t); Chords.Gain = _gain * .75f; if (!map) Chords.MaybeRun(t); Voice.MaybeRun(); if (File is { Map: { Key: >= 0 } sm }) Mood.SetKey(sm.Minor, 1); else Mood.SetKey(Notes.Minor, Notes.KeyConf); Mood.MaybeRun(t); } }
        lock (Sync) { Clock.Update(Tracker.Latest, t); if (silent) Clock.Decay(.995); }
        // ---- kick: band-limited envelope, log-derivative (low latency)
        for (int i = 0; i < Hop; i++) { float x = _k3.Run(_k2.Run(_k1.Run(_mono[i] * _gain))); x = Math.Abs(x); _kEnv += (x - _kEnv) * (x > _kEnv ? .02f : .0016f); kMax = Math.Max(kMax, _kEnv); }
        float kl = MathF.Log(1 + 30 * kMax); int ki = (int)(_hop & 7); float old = _kH[(ki + 4) & 7]; _kH[ki] = kl; bool kick = !silent && _kick.Step(Math.Max(0, kl - old), HopDt); 
        // ---- 1024 FFT flux for snare / hats
        Window(_f1, _w1); float sn = 0, ht = 0, tot = 0; for (int k = 1; k < 512; k++) { float m = MathF.Log(1 + 60 * _gain * MathF.Sqrt(_f1.Re[k] * _f1.Re[k] + _f1.Im[k] * _f1.Im[k])); _m1[k] = m; float d = Math.Max(0, m - Math.Max(_p1b[k], .5f * (_p1b[k] + _p1b[Math.Min(511, k + 1)]))); if (k >= 4 && k <= 7) sn += d * 2.5f; if (k >= 36 && k <= 150) sn += d; if (k >= 170 && k <= 340) ht += d; tot += d; }
        Array.Copy(_p1, _p1b, 512); Array.Copy(_m1, _p1, 512); sn /= 125; ht /= 170; bool snare = !silent && _snare.Step(sn, HopDt), hat = !silent && _hat.Step(ht, HopDt); _dens += ((kick ? 1.2f : 0) + (snare ? 1 : 0) + (hat ? .4f : 0) - _dens * HopDt / 1.5f);
        // ---- "burst": share of bins that jump together (the idea from the original Beat Spectral, positive changes only)
        if (_hop % 3 == 0) { Window(_f2, _w2); int c = 0; for (int k = 2; k < 700; k++) { float m = MathF.Log(1 + 40 * _gain * MathF.Sqrt(_f2.Re[k] * _f2.Re[k] + _f2.Im[k] * _f2.Im[k])); if (m > _old2[k] * 1.10f + .045f) c++; _old2[k] = m; } if (!silent) _burst.Step(c / 698f, HopDt * 3); }
        if (_hop % 2 == 0) Spectrum(silent, mid, side); BeatFeatures(t, silent, kick);
        float ld = silent ? 0 : Math.Clamp(_rms / _level * .62f, 0, 1.3f); _loud += (ld - _loud) * (ld > _loud ? .25f : .05f);
        float dr = silent ? 0 : Math.Clamp(.18f + .45f * Math.Min(1.2f, _loud) + .28f * _lv[1] + .055f * _dens, 0, 1); _drive += (dr - _drive) * HopDt / (dr > _drive ? 1.0f : 2.2f);
        if (_hop % 2 == 0) Publish(t, silent);
    }
    volatile bool _songFlag; /// <summary>Call when the player reports a new track: tempo, key and mood start fresh.</summary>
    public void SongChanged() => _songFlag = true;
    void NewSong() { Tracker.Reset(); Notes.Reset(); Chords.Reset(); Voice.Reset(); Mood.Reset(); lock (Sync) Clock.Reset(); _beatFeat.Clear(); _inBreak = false; _beatsSince = 0; }
    void Window(Fft f, float[] w) { int n = f.N, p = (_hp - n) & 8191; for (int i = 0; i < n; i++) { int q = ((p + i) & 8191) * 2; f.Re[i] = (_hist[q] + _hist[q + 1]) * .5f * w[i]; f.Im[i] = 0; } f.Run(); }

    static readonly float[] Edge = { 28, 62, 140, 340, 900, 2600, 6500, 11000, 17000 };
    void Spectrum(bool silent, float mid, float side) {
        // stereo packed FFT: real = mid, imag = side -> gives both spectra from one transform
        int n = 4096, p = (_hp - n) & 8191; for (int i = 0; i < n; i++) { int q = ((p + i) & 8191) * 2; _f4.Re[i] = (_hist[q] + _hist[q + 1]) * .5f * _w4[i]; _f4.Im[i] = (_hist[q] - _hist[q + 1]) * .5f * _w4[i]; } _f4.Run();
        var mask = Voice.Mask; float hz = Sr / 4096f, cs = 0, cw = 0, voc = 0, f1 = 0, f1w = 0, f2 = 0, f2w = 0; Span<float> lv = stackalloc float[8]; Span<float> ch = stackalloc float[12];
        for (int k = 1; k < 2048; k++) {
            float ar = _f4.Re[k], ai = _f4.Im[k], br = _f4.Re[4096 - k], bi = _f4.Im[4096 - k]; float mr = (ar + br) * .5f, mi = (ai - bi) * .5f, sr = (ai + bi) * .5f, si = (br - ar) * .5f;
            float m = MathF.Sqrt(mr * mr + mi * mi) * _gain, s = MathF.Sqrt(sr * sr + si * si) * _gain, a = m + s * .6f; _m4[k] = a; float f = k * hz;
            for (int b = 0; b < 8; b++) if (f >= Edge[b] && f < Edge[b + 1]) { lv[b] += a * a; break; } float w = a * MathF.Sqrt(f); if (f < 12000) { cs += w * MathF.Log2(f / 60); cw += w; }
            if (f > 150 && f < 5000) { float x = f / VoiceNet.Hz; int x0 = (int)x; float v = m * (mask[x0] + (mask[x0 + 1] - mask[x0]) * (x - x0)); voc += v * v; if (f > 280 && f < 950) { f1 += v * v * f; f1w += v * v; } if (f > 950 && f < 3100) { f2 += v * v * f; f2w += v * v; } }
            if (f > 125 && f < 2100 && k > 1) { float pc = 12 * MathF.Log2(f / 440) + 69; int c = ((int)MathF.Round(pc) % 12 + 12) % 12; ch[c] += a * a / MathF.Sqrt(f); }
        }
        float at = silent ? .05f : 1;
        for (int b = 0; b < 8; b++) { float v = MathF.Sqrt(lv[b]); _lvMax[b] = Math.Max(_lvMax[b] * .9992f, Math.Max(v, .004f)); float x = silent ? 0 : MathF.Pow(v / _lvMax[b], .8f); _lv[b] += (x - _lv[b]) * (x > _lv[b] ? .6f : .09f); }
        for (int b = 0; b < AudioFrame.Bands; b++) {
            float fa = 32 * MathF.Pow(500, b / (float)AudioFrame.Bands), fb = 32 * MathF.Pow(500, (b + 1) / (float)AudioFrame.Bands), ka = fa / hz, kb = fb / hz, v; if (kb - ka < 1.5f) { float kc = (ka + kb) * .5f; int k0 = Math.Max(1, (int)kc); v = _m4[k0] + (_m4[k0 + 1] - _m4[k0]) * (kc - (int)kc); } else { v = 0; for (int k = (int)ka; k <= (int)kb && k < 2047; k++) v = Math.Max(v, _m4[k]); }
            float db = 20 * MathF.Log10(v + 1e-7f) + 3.6f * MathF.Log2(fa / 60) + 8, x = Math.Clamp((db + 52) / 52, 0, 1.2f); _bandMax[b] = Math.Max(_bandMax[b] * .9994f, Math.Max(x, .35f)); x = silent ? 0 : MathF.Pow(x / (.45f + .55f * _bandMax[b]), 2.1f); _spec[b] += (x - _spec[b]) * (x > _spec[b] ? .55f : .085f);
        }
        float cm = 1e-9f; for (int i = 0; i < 12; i++) cm = Math.Max(cm, ch[i]); for (int i = 0; i < 12; i++) _chroma[i] += ((silent ? 0 : ch[i] / cm) - _chroma[i]) * .03f;
        if (cw > 0) _centroid += (Math.Clamp(cs / cw / 7f, 0, 1) - _centroid) * .06f; _width += (Math.Clamp(side / (mid + side + 1e-9f) * 2, 0, 1) - _width) * .03f;
        // ---- singing mouth: loudness of the voice alone against its own average while it sings, vowel from two formant centroids; closed when nobody sings
        bool sing = Voice.Singing && !silent; float ve = MathF.Sqrt(voc); if (sing) _vocAvg += (ve - _vocAvg) * (ve > _vocAvg ? .03f : .008f); float open = sing ? Math.Clamp((ve / (_vocAvg + 1e-5f) - .22f) * 1.15f, 0, 1) : 0; _vocal += (open - _vocal) * (open > _vocal ? .45f : sing ? .2f : .30f); if (_vocal < .01f) _vocal = 0;
        Span<float> vw = stackalloc float[5]; VoiceNet.Vowel(f1w > 0 ? f1 / f1w : 500, f2w > 0 ? f2 / f2w : 1500, vw); for (int i = 0; i < 5; i++) _vow[i] += (vw[i] * _vocal - _vow[i]) * .32f;
    }

    // Structure: average features per beat, compare the last bar with what came before -> section changes, breaks, drops.
    void BeatFeatures(double t, bool silent, bool kick) {
        for (int i = 0; i < 7; i++) _acc[i] += _lv[i]; _acc[7] += _loud; _accN++; bool lk = Beat(t, out double bp, out _, out int me, out _, out _, out _); long bt = lk ? (long)Math.Floor(bp) : (long)Math.Floor(t / .5); if (bt == _lastBeat) return; bool down = lk ? ((bt % me) + me) % me == 0 : bt % 4 == 0; _lastBeat = bt;
        var f = new float[8]; for (int i = 0; i < 8; i++) { f[i] = _acc[i] / Math.Max(1, _accN); _acc[i] = 0; } _accN = 0; if (silent) return; _beatFeat.Add(f); if (_beatFeat.Count > 80) _beatFeat.RemoveAt(0); _beatsSince++; _dropCool--;
        int n = _beatFeat.Count; if (n < 9) return; float Avg(int a, int b, int c) { float s = 0; int m = 0; for (int i = Math.Max(0, a); i < Math.Min(n, b); i++) { s += _beatFeat[i][c]; m++; } return m > 0 ? s / m : 0; }
        float bNow = (Avg(n - 2, n, 0) + Avg(n - 2, n, 1)) * .5f, bRef = 0; for (int i = Math.Max(0, n - 48); i < n; i++) bRef = Math.Max(bRef, (_beatFeat[i][0] + _beatFeat[i][1]) * .5f); float lNow = Avg(n - 2, n, 7), lPrev = Avg(n - 10, n - 2, 7);
        bool low = bNow < bRef * .5f; if (low && !_inBreak && n > 12) { _inBreak = true; _breakN++; _beatsInBreak = 0; } if (_inBreak) { _beatsInBreak++; float hi = Avg(n - 2, n, 5) + Avg(n - 2, n, 6); _tension = Math.Clamp(_beatsInBreak / 14f * (.4f + .6f * hi), 0, 1); if (!low && bNow > bRef * .66f) { _inBreak = false; if (_beatsInBreak >= 3 && _dropCool <= 0) { _dropN++; _dropCool = 24; _secN++; _beatsSince = 0; } } } else _tension *= .6f;
        if (down && _beatsSince >= 16 && n >= 20) { float nov = 0; for (int c = 0; c < 8; c++) { float a = Avg(n - 4, n, c), b = Avg(n - 20, n - 4, c); nov += Math.Abs(a - b) * (c is 1 or 4 or 7 ? 1.3f : 1f); } if (nov > .62f || _beatsSince >= 64) { _secN++; _beatsSince = 0; } }
    }
    int _beatsInBreak;

    void Publish(double t, bool silent) {
        var f = _ring[(_pub + 1) % _ring.Length]; lock (f) {
            f.Time = t; f.Silent = silent; f.Loud = _loud; f.Drive = _drive; f.Tension = _tension; f.Centroid = _centroid; f.Width = _width; f.Vocal = _vocal; Array.Copy(_spec, f.Spec, _spec.Length); Array.Copy(_chroma, f.Chroma, 12); Array.Copy(_lv, f.Lv, 8); Array.Copy(_vow, f.Vowel, 5);
            f.KickN = _kick.N; f.KickS = _kick.S; f.SnareN = _snare.N; f.SnareS = _snare.S; f.HatN = _hat.N; f.HatS = _hat.S; f.BurstN = _burst.N; f.BurstS = _burst.S; f.SectionN = _secN; f.DropN = _dropN; f.BreakN = _breakN;
            int p = (_hp - AudioFrame.WaveN * 2) & 8191; for (int i = 0; i < AudioFrame.WaveN; i++) { int q = ((p + i * 2) & 8191) * 2; f.Wave[i * 2] = _hist[q] * _gain; f.Wave[i * 2 + 1] = _hist[q + 1] * _gain; }
        } Interlocked.Increment(ref _pub);
    }
    /// <summary>Newest frame, or one from <paramref name="delay"/> seconds ago (used to match Bluetooth latency).</summary>
    public AudioFrame Get(double delay = 0) { if (File != null) delay = Math.Max(0, AudioTime - StreamNow + delay); long p = Interlocked.Read(ref _pub); int back = (int)Math.Clamp(delay / (2 * HopDt), 0, _ring.Length - 8); return _ring[(int)(((p - back) % _ring.Length + _ring.Length) % _ring.Length)]; }
    /// <summary>What is heard now, for the picture. With a file the analysis is ahead of the loudspeakers, so what a feature needs to rise can be made up for.</summary>
    public void Hear(double delay, AudioFrame f) { var p = File; f.From(Get(p != null ? delay - .025 : delay)); if (p == null) return; var v = Get(delay - .11); lock (v) { f.Vocal = v.Vocal; Array.Copy(v.Vowel, f.Vowel, 5); } if (p.Playing) return; f.Silent = true; f.Vocal = f.Loud = f.Drive = f.Tension = 0; Array.Clear(f.Vowel); Array.Clear(f.Lv); Array.Clear(f.Spec); Array.Clear(f.Wave); }
    /// <summary>The time up to which notes may be shown.</summary>
    public double NotesUntil(double delay) => File != null ? StreamNow - delay + .02 : double.MaxValue;
    public void Dispose() { _run = false; _th?.Join(500); Tracker.Dispose(); Notes.Dispose(); Chords.Dispose(); Voice.Dispose(); Mood.Dispose(); Input?.Dispose(); }
}
