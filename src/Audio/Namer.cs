using System.Runtime.InteropServices;
namespace Raden.Audio;

/// <summary>
/// Finds out by itself which song the microphone hears. It asks when sound begins after a pause, when the song that it knows should be over, and now and then in between, because a DJ leaves no pause.
/// All times are counted in sound, not on the clock on the wall.
/// </summary>
public sealed class Namer : IDisposable {
    public enum States { Off, Quiet, Hearing, Known, Unknown, NoAnswer }
    const int Sr = Fingerprint.Rate, Frame = Sr / 20; const double Fr = .05;
    /// <summary>Changes whenever <see cref="Song"/> or <see cref="Cover"/> does.</summary>
    public volatile int Version; public Heard Song { get; private set; } public byte[] Cover { get; private set; } public States State { get; private set; } /// <summary>Counts the answers to "ask again".</summary>
    public volatile int Asked; public bool Busy => _print != null; double _t, _t0; /// <summary>Where the song is now, in seconds, or -1.</summary>
    public double At { get { var s = Song; if (s == null || double.IsNaN(s.At)) return -1; double p = s.At + _t - _t0; return s.Length > 0 && p > s.Length + 2 ? -1 : Math.Max(0, p); } }
    readonly MicGain _mic; readonly Thread _th; readonly AutoResetEvent _ev = new(false); readonly List<float> _in = new(); readonly Third _third = new(); readonly List<float> _tmp = new(); volatile bool _on, _run = true, _again; readonly CancellationTokenSource _stop = new();
    readonly float[] _last = new float[Sr * 4]; long _lp; int _fn; readonly float[] _f = new float[Frame]; Fingerprint _print; double _askAt, _next, _gapAt, _changed = -99, _calm = Calm, _back; float _fast = -90, _song = -90, _up, _down; bool _sound, _manual, _paused; int _miss; string _tag, _maybe; Heard _was; const double Calm = 30, Dj = 15;
    /// <param name="mic">The level of the microphone, or null when a test feeds sound of its own.</param>
    public Namer(MicGain mic, bool live = true) { _mic = mic; if (live) { _th = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "names" }; _th.Start(); } }

    public bool On { get => _on; set { if (_on == value) return; _on = value; _ev.Set(); } }
    /// <summary>Asks at once, with the seconds just heard; for a song that has changed without a pause, or a wrong name.</summary>
    public void Again() { _again = true; _ev.Set(); }
    /// <summary>Called by the thread that receives the sound: 48 kHz stereo.</summary>
    public void Feed(ReadOnlySpan<float> st) { if (!_on) return; _tmp.Clear(); for (int i = 0; i + 1 < st.Length; i += 2) _third.Run((st[i] + st[i + 1]) * .5f, _tmp); lock (_in) { if (_in.Count > Sr * 30) _in.Clear(); _in.AddRange(_tmp); } _ev.Set(); }

    void Loop() { float[] x; while (_run) { _ev.WaitOne(200); if (!_on) { if (State != States.Off) Reset(); lock (_in) _in.Clear(); continue; } lock (_in) { x = _in.ToArray(); _in.Clear(); } try { Work(x); } catch (Exception e) { Log.Write("names: " + e.Message); _print = null; _next = _t + 30; } } }
    void Reset() { _print = null; _again = _manual = _sound = false; _was = null; _miss = 0; _back = 0; _calm = Calm; _lp = 0; _fn = 0; _fast = _song = -90; _up = _down = 0; Set(null, null); State = States.Off; }
    void Set(Heard s, byte[] cover) { if (Song == null && s == null) return; Song = s; Cover = cover; Version++; }

    /// <summary>Works through sound of any length, 16 kHz mono; asks Shazam in between and waits for the answer.</summary>
    public void Work(ReadOnlySpan<float> x) { if (State == States.Off) State = States.Quiet; if (_again) { _again = false; _manual = true; _was = null; Begin(3.6, "asked for"); } foreach (float v in x) { _f[_fn++] = v; if (_fn == Frame) { _fn = 0; Step(); } } }
    void Step() {
        _t += Fr; double e = 0; foreach (float v in _f) { _last[_lp++ % _last.Length] = v; e += v * v; } float db = (float)(10 * Math.Log10(e / Frame + 1e-10)); _fast += (db - _fast) * .35f;
        // ---- a pause: clearly quieter than the music before it. In a loud room the step is smaller than in a quiet one.
        float floor = _mic == null ? -70 : _mic.FloorDb + _mic.Db, step = Math.Clamp(.6f * (_song - floor), 6, 14); bool low = _fast < -62 || _fast < _song - step + (_sound ? 0 : 2) || _mic is { Hears: false };
        if (_sound) { _song += (_fast - _song) * (_song < -80 ? 1 : _fast > _song ? .02f : .008f); _down = low ? _down + (float)Fr : 0; if (_down >= .6f) { _sound = false; _gapAt = _t - .6; _up = 0; } }
        else { _song -= 1.5f * (float)Fr; if (_song < floor + 8) _song = floor + 8; _up = low ? 0 : _up + (float)Fr; if (_up >= .4f) { _sound = true; _down = 0; if (_t - _gapAt >= 1 || Song == null) { _paused = _t - _gapAt >= 1; _back = 0; Begin(.5, "after a pause"); } } else { if (_t - _gapAt > 1 && !_manual && _print != null) { _print = null; State = Song != null ? States.Known : States.Quiet; } if (_t - _gapAt > 10) { if (Song != null) { Log.Write("names: the music is over"); Set(null, null); } _was = null; if (_print == null) State = States.Quiet; } } }
        if (_print != null) { _print.Feed(_f); if (_print.Seconds >= _askAt) Ask(); } else if (_sound && _t >= _next) { _paused = false; Begin(3.6, Song != null ? "check" : "once more"); }
    }
    /// <summary>Starts a fingerprint, with some seconds of what was heard before now.</summary>
    void Begin(double back, string why) { _print = new(); int n = (int)Math.Min(_lp, Math.Min(_last.Length, back * Sr)); var b = new float[n]; for (int i = 0; i < n; i++) b[i] = _last[(_lp - n + i) % _last.Length]; _print.Feed(b); _t0 = Song == null || _manual ? _t - n / (double)Sr : _t0; _began = _t - n / (double)Sr; _askAt = 3; _tag = Guid.NewGuid().ToString(); _maybe = null; if (Song == null || _manual) State = States.Hearing; _why = why; if (_print.Seconds >= _askAt) Ask(); } double _began; string _why = "";
    void Ask() {
        Heard s; double more; try { (s, more) = Shazam.Ask(_print, _tag, _stop.Token).GetAwaiter().GetResult(); } catch (Exception e) { if (_stop.IsCancellationRequested) return; bool slow = e is HttpRequestException { StatusCode: System.Net.HttpStatusCode.TooManyRequests }; Log.Write($"names: no answer, {(e as HttpRequestException)?.StatusCode?.ToString() ?? e.GetType().Name}"); _print = null; if (_manual) { _manual = false; Asked++; } _back = Math.Clamp(_back * 2, 30, 240); _next = _t + (slow ? 600 : _back); State = Song != null ? States.Known : States.NoAnswer; return; }
        double sec = _print.Seconds; if (s != null && s.Skew > .002 && _maybe != s.Id) { _maybe = s.Id; if (sec < 11) { _askAt = sec + 3; return; } s = null; more = 0; } // an answer that does not fit well has to come twice
        if (s == null && more > sec) { _askAt = more; return; } _print = null; bool hand = _manual; _manual = false; if (s != null) Found(s, hand); else Nothing(hand); if (hand) Asked++;
    }
    static string Plain(string s) { int i = s.IndexOfAny(new[] { '(', '[' }); if (i > 1) s = s[..i]; return new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
    /// <summary>Shazam has many songs several times: on an album, as a single, on a collection.</summary>
    static bool Same(Heard a, Heard b) => a != null && b != null && (a.Id == b.Id || Plain(a.Title) == Plain(b.Title) && (Plain(a.Artist).StartsWith(Plain(b.Artist)) || Plain(b.Artist).StartsWith(Plain(a.Artist))));
    void Found(Heard s, bool hand) {
        _miss = 0; _back = 0; State = States.Known; bool same = Same(Song, s); if (!same && !hand && !_paused && Same(_was, s) && _t - _changed < 45) { _next = _t + 12; return; } // while two songs blend, the old one may win once more
        _t0 = _began; if (same) { Song = s with { Id = Song.Id, Title = Song.Title, Artist = Song.Artist, Album = Song.Album, Art = Song.Art }; if (_t - _changed > 300) _calm = Calm; } else {
            _calm = Song != null && !_paused ? Dj : Song == null ? _calm : Calm; Log.Write($"names: '{s.Title}' by '{s.Artist}', {_why}"); byte[] art = null; try { using var c = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token); c.CancelAfter(3500); art = Shazam.Cover(s.Art, c.Token).GetAwaiter().GetResult(); } catch { } _was = Song; _changed = _t; Set(s, art); }
        _next = _t + _calm; if (s.Length > 0 && !double.IsNaN(s.At)) { double end = _t0 + s.Length - s.At + 3; if (end > _t + 3 && end < _next) _next = end; }
    }
    void Nothing(bool hand) {
        if (Song != null && !hand && !_paused && ++_miss < 2) { State = States.Known; _next = _t + 10; return; } // someone may have talked
        if (Song != null) { Log.Write("names: another song, unknown"); _was = Song; Set(null, null); } _miss = 0; State = States.Unknown; _back = _back == 0 ? 15 : Math.Min(_back * 2, 90); _next = _t + _back;
    }
    public void Dispose() { _run = false; _stop.Cancel(); _ev.Set(); _th?.Join(1000); }

    /// <summary>--namer-test: lets it listen to a file of raw sound (48 kHz stereo, 16 bit) and says what it finds when. Seconds after which "ask again" is pressed may be given.</summary>
    public static int Test(string pcm, double[] press) {
        var b = File.ReadAllBytes(pcm); using var n = new Namer(null, false); var th = new Third(); var o = new List<float>(); int v = 0, k = 0; var st = States.Off; int asked = 0; for (long i = 0; i + 4 <= b.Length; i += 4) {
            th.Run((BitConverter.ToInt16(b, (int)i) + BitConverter.ToInt16(b, (int)i + 2)) / 65536f, o); if (o.Count < Frame) continue; if (k < press.Length && n._t >= press[k]) { k++; Console.WriteLine($"{n._t,6:0.0} s  -- pressed"); n.Again(); } var was = n._print; n.Work(CollectionsMarshal.AsSpan(o)); o.Clear(); if (n._print != null && n._print != was) asked++;
            if (n.State != st || n.Version != v) { st = n.State; v = n.Version; Console.WriteLine($"{n._t,6:0.0} s  {st,-8} {(n.Song is { } s ? $"{s.Title} / {s.Artist} / {s.Album}, at {n.At:0.0} of {s.Length:0} s, skew {s.Skew:0.0000}, cover {n.Cover?.Length ?? 0}" : "")}"); }
        } Console.WriteLine($"{n._t:0} s of sound, {asked} fingerprints begun"); return 0;
    }
}
