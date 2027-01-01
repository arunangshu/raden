using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using NAudio.CoreAudioApi;
using NAudio.MediaFoundation;
using NAudio.Wave;
using Windows.Storage;
using Windows.Storage.FileProperties;
namespace Raden.Audio;

/// <summary>Where the analyser gets its sound from. Returns the number of frames that are due now, -1 when nothing is playing and time goes on in silence. <paramref name="at"/> counts all frames delivered so far.</summary>
public interface ISoundIn : IDisposable { int Pull(float[] dst, int max, long at); }

/// <summary>The decoded sound of a file, 48 kHz stereo in 16 bits, kept on disk so that a long film needs no memory. Any place can be read at once, and a time always means the same sample.</summary>
public sealed class Pcm : ISound, IDisposable {
    readonly FileStream _f; readonly SafeFileHandle _h; long _n; public long Frames => Interlocked.Read(ref _n); readonly object _lk = new();
    /// <summary>Loudness for the picture of the song: one pair (highest, average) for every 1024 frames.</summary>
    public const int Step = 1024; readonly List<(float hi, float av)> _w = new(); float _hi, _lo; double _sq; int _k; double _loud, _loudW;
    public string Path_ => _f.Name; public Pcm() { string d = Path.Combine(Log.Dir, "player"); Directory.CreateDirectory(d); foreach (var old in Directory.GetFiles(d, "*.pcm")) try { using (new FileStream(old, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } File.Delete(old); } catch { /* another window of Raden is playing it */ } _f = new FileStream(Path.Combine(d, Guid.NewGuid().ToString("N") + ".pcm"), FileMode.Create, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.DeleteOnClose); _h = _f.SafeFileHandle; }
    public void Append(byte[] b, int bytes) {
        RandomAccess.Write(_h, b.AsSpan(0, bytes), _n * 4); var s = MemoryMarshal.Cast<byte, short>(b.AsSpan(0, bytes)); lock (_lk) for (int i = 0; i + 1 < s.Length; i += 2) { float m = (s[i] + s[i + 1]) / 65536f; _hi = Math.Max(_hi, Math.Abs(m)); _sq += m * m; if (++_k == Step) { float av = (float)Math.Sqrt(_sq / Step); _w.Add((_hi, av)); if (av > .0015f) { _loud += av * (double)av; _loudW++; } _hi = 0; _sq = 0; _k = 0; } } Interlocked.Add(ref _n, bytes / 4);
    }
    /// <summary>How loud the song is, without its silent parts.</summary>
    public float Level { get { lock (_lk) return _loudW > 0 ? (float)Math.Sqrt(_loud / _loudW) : .05f; } }
    /// <summary>The picture of the song in so many columns, for its full length.</summary>
    public void Shape(float[] hi, float[] av, long total) { lock (_lk) { double per = Math.Max(1, total / (double)Step) / hi.Length; for (int c = 0; c < hi.Length; c++) { int a = (int)(c * per), b = Math.Max(a + 1, (int)((c + 1) * per)); float h = 0, s = 0; int k = 0; for (int i = a; i < b && i < _w.Count; i++) { h = Math.Max(h, _w[i].hi); s += _w[i].av * _w[i].av; k++; } hi[c] = h; av[c] = k > 0 ? MathF.Sqrt(s / k) : 0; } } }
    [ThreadStatic] static byte[] _tmp;
    public void Read(long frame, Span<float> dst) {
        dst.Clear(); int n = dst.Length / 2, skip = (int)Math.Clamp(-frame, 0, n); n = (int)Math.Min(n, Frames - frame); if (n <= skip) return; int by = (n - skip) * 4; if (_tmp == null || _tmp.Length < by) _tmp = new byte[by]; int got = 0; while (got < by) { int r = RandomAccess.Read(_h, _tmp.AsSpan(got, by - got), (frame + skip) * 4 + got); if (r <= 0) break; got += r; } var s = MemoryMarshal.Cast<byte, short>(_tmp.AsSpan(0, got)); for (int i = 0; i < s.Length; i++) dst[skip * 2 + i] = s[i] / 32768f;
    }
    public void Dispose() { try { _f.Dispose(); } catch { } }
}

/// <summary>Plays an audio file, or the sound of a video, and lets the analyser hear it a little ahead of the loudspeakers, so that everything on screen comes exactly on time.</summary>
public sealed class Player : ISoundIn {
    public const double LookAhead = .60; const int Rate = Capture.Rate, Fade = 240; public readonly string File; public string Title, Artist = ""; public byte[] Art; public volatile int TagsVersion; public bool IsVideo { get; private set; }
    public readonly Pcm Sound = new(); public volatile SongMap Map; public volatile bool Ready; public volatile string Error; public float Progress { get; private set; } public bool Decoded { get; private set; } long _total; readonly CancellationTokenSource _stop = new(); readonly BeatTracker _bt; readonly ChordNet _cn; readonly MoodTracker _mood; public double[] MoodSeen; public volatile bool MoodNew;
    /// <summary>Longer pieces start at once; their map follows while they play.</summary>
    const double Long = 15 * 60;

    public static readonly string[] AudioExt = { "mp3", "m4a", "aac", "flac", "wav", "wma", "ogg", "oga", "opus", "aif", "aiff", "ac3", "amr", "3ga", "mka", "m4b" }, VideoExt = { "mp4", "m4v", "mov", "mkv", "webm", "avi", "wmv", "3gp", "3g2", "mpg", "mpeg", "ts", "mts", "m2ts", "asf", "ogv" };
    public static string Filter { get { string L(string[] e) => string.Join(";", e.Select(x => "*." + x)); return $"Audio and video|{L(AudioExt)};{L(VideoExt)}|Audio|{L(AudioExt)}|Video|{L(VideoExt)}|All files|*.*"; } }

    public Player(string file, BeatTracker bt, ChordNet cn, MoodTracker mood) {
        File = file; Title = Path.GetFileNameWithoutExtension(file).Replace('_', ' '); _bt = bt; _cn = cn; _mood = mood; IsVideo = VideoExt.Contains(Path.GetExtension(file).TrimStart('.').ToLowerInvariant());
        _tags = Task.Run(Tags); var pt = new Thread(() => { try { Prepare(); } finally { Working.TryRemove(this, out _); } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "prepare" }; Working[this] = 0; pt.Start(); _out = new Thread(Output) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "output" }; _out.Start();
    }
    readonly Task _tags; async Task Tags() { SongInfo own = null; try { own = await Retag.Read(File); if (own.Cover != null) { Art = Shot.Small(own.Cover.Data); TagsVersion++; } } catch (Exception e) { Log.Write("details: " + e.Message); } try { var f = await StorageFile.GetFileFromPathAsync(File); if (f.ContentType.StartsWith("video")) IsVideo = true; var mp = await f.Properties.GetMusicPropertiesAsync(); if (!string.IsNullOrWhiteSpace(mp.Title)) Title = mp.Title; else if (own?["TITLE"] is { Length: > 0 } ot) Title = ot; Artist = !string.IsNullOrWhiteSpace(mp.Artist) ? mp.Artist : own?["ARTIST"] is { Length: > 0 } oa ? oa : mp.AlbumArtist ?? ""; TagsVersion++; if (Art != null) return; using var th = await f.GetThumbnailAsync(IsVideo ? ThumbnailMode.VideosView : ThumbnailMode.MusicView, 256); if (th != null && th.Type == ThumbnailType.Image) { using var m = new MemoryStream(); await th.AsStreamForRead().CopyToAsync(m); Art = m.ToArray(); TagsVersion++; } } catch (Exception e) { Log.Write("tags: " + e.Message); } }

    // ---- getting ready
    static readonly System.Collections.Concurrent.ConcurrentDictionary<object, byte> Working = new();
    /// <summary>Waits until no file is being analysed any more; the networks may only be put away afterwards.</summary>
    public static bool Quiet(int ms) { var w = System.Diagnostics.Stopwatch.StartNew(); while (!Working.IsEmpty) { if (w.ElapsedMilliseconds > ms) return false; Thread.Sleep(10); } return true; }
    /// <summary>The song as the library knows it: by its sound, its length and sixty-four pieces of it.</summary>
    public string Key { get; private set; } static string KeyOf(Pcm s) { using var h = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256); h.AppendData(BitConverter.GetBytes(s.Frames)); var f = new float[8192]; for (int i = 0; i < 64; i++) { s.Read(s.Frames * i / 64, f); h.AppendData(MemoryMarshal.AsBytes(f.AsSpan())); } return Convert.ToHexString(h.GetHashAndReset())[..20].ToLowerInvariant(); }
    public string Name => Artist != "" ? Artist + " - " + Title : Title; const double WorthKeeping = 20;
    void Keep(Task mood) { Working[Key] = 0; mood.ContinueWith(_ => { try { if (!_stop.IsCancellationRequested || MoodSeen != null) Library.Save(Key, Title, Artist, File, Seconds, Map, MoodSeen); } finally { Working.TryRemove(Key, out byte _); } }); }
    void Prepare() {
        try {
            var sw = System.Diagnostics.Stopwatch.StartNew(); MediaFoundationApi.Startup(); using (WaveStream r = OggSound.Open(File) ?? (WaveStream)new MediaFoundationReader(File)) {
                if (r is OggSound { Title.Length: > 0 } og && Artist == "") { Title = og.Title; Artist = og.Artist; TagsVersion++; }
                _total = (long)(r.TotalTime.TotalSeconds * Rate); var f = r.WaveFormat; IWaveProvider src = r; MediaFoundationResampler rs = null; if (f.SampleRate != Rate || f.Channels != 2 || f.BitsPerSample != 16) src = rs = new MediaFoundationResampler(r, new WaveFormat(Rate, 16, 2)) { ResamplerQuality = 60 };
                var b = new byte[Rate * 4 / 2]; int fill = 0; while (!_stop.IsCancellationRequested) { int n = src.Read(b, fill, b.Length - fill); if (n <= 0) break; fill += n; if (fill < b.Length) continue; Sound.Append(b, fill & ~3); fill = 0; Progress = _total > 0 ? .3f * Math.Min(1, Sound.Frames / (float)_total) : 0; if (Seconds > Long && Sound.Frames > Rate * 5) { Ready = true; Progress = Math.Min(1, Sound.Frames / (float)_total) * .3f; } } if (fill >= 4) Sound.Append(b, fill & ~3); rs?.Dispose(); }
            if (_stop.IsCancellationRequested) return; Decoded = true; _total = Sound.Frames; if (_total < Rate / 5) { Error = "There is no sound in this file"; return; } double t1 = sw.Elapsed.TotalSeconds; float lv = Sound.Level; string key = KeyOf(Sound);
            if (Seconds > WorthKeeping && Library.Load(key, out var kept, out var seen) && Math.Abs(kept.Seconds - Seconds) < .1) { Map = kept; if (seen != null) { MoodSeen = seen; MoodNew = true; } Key = key; Progress = 1; Log.Write($"file '{Path.GetFileName(File)}' {Seconds:0.0} s: decoded in {t1:0.0} s, known from last time, ready after {sw.Elapsed.TotalSeconds:0.0} s"); Ready = true; _tags.Wait(3000); Library.Touch(key, Title, Artist, File); return; } Key = key;
            var mt = Task.Run(() => { try { MoodSeen = _mood.Survey(Sound, Math.Clamp((int)(Seconds / 18), 3, 12), _stop.Token); MoodNew = true; } catch (OperationCanceledException) { } catch (Exception e) { Log.Write("mood of the file: " + e.Message); } });
            if (Seconds > 2) try { Map = SongMap.Make(Sound, lv, _bt, _cn, p => Progress = .3f + .7f * p, _stop.Token, Seconds > Long); } catch (OperationCanceledException) { return; } catch (Exception e) { Log.Write("map: " + e); }
            if (!mt.Wait(4000)) { Log.Write("mood of the file comes later"); Working[mt] = 0; mt.ContinueWith(_ => Working.TryRemove(mt, out byte _)); } Progress = 1; Log.Write($"file '{Path.GetFileName(File)}' {Seconds:0.0} s: decoded in {t1:0.0} s, ready after {sw.Elapsed.TotalSeconds:0.0} s, {Map?.Beats.Length} beats, {Map?.Chords.Length} chords"); Ready = true; if (Map != null && Seconds > WorthKeeping) Keep(Task.WhenAll(mt, _tags));
        } catch (Exception e) { if (_stop.IsCancellationRequested) return; Log.Write("open: " + e); uint hr = (uint)e.HResult; Error = hr is 0xC00D36C4 or 0xC00D5212 or 0xC00D36B4 or 0xC00D36FA ? "Windows cannot decode this kind of file" : hr is 0xC00D36B3 or 0xC00D36BC ? "There is no sound in this file" : e is FileNotFoundException or DirectoryNotFoundException ? "The file is not there any more" : (uint)e.HResult == 0x80070070 ? "There is not enough free space to open this file" : "This file could not be opened"; }
    }

    // ---- controls
    /// <summary>The song in parts, when it has been split; then this is what is heard.</summary>
    public volatile PartSet Mix;
    volatile bool _playing = true; bool _pause0; public bool Playing => _playing && Ready && !Wait; /// <summary>Ready, but something else has to become quiet first.</summary>
    public volatile bool Wait; public bool Loop; public float Volume = .8f; public bool Muted; volatile int _semi; double _speed = 1; readonly Transposer _tr = new(); long _seek = -1; readonly object _lk = new(); int _gen; long _genFile; public double Seconds => _total / (double)Rate;
    /// <summary>Half tones up or down; the speed stays.</summary>
    public int Semi { get => _semi; set => _semi = Math.Clamp(value, -Transposer.Most, Transposer.Most); }
    /// <summary>1 is the speed of the song; the pitch stays.</summary>
    public double Speed { get => Volatile.Read(ref _speed); set => Volatile.Write(ref _speed, Math.Clamp(Math.Round(value, 3), Transposer.Slowest, Transposer.Fastest)); }
    public void Toggle() { lock (_lk) { if (!_playing && _pos >= _total - Rate / 20 && Decoded && _seek < 0) Go(0); _playing = !_playing; } Monitor_(); }
    public void Seek(double t) { lock (_lk) Go((long)(t * Rate)); Monitor_(); } bool _soft; /* goes round: what is heard is still the end of the part */ void Go(long f) { _soft = false; _seek = Math.Clamp(f, 0, Math.Max(0, Sound.Frames - Rate / 100)); _genFile = _seek; _gen++; }
    /// <summary>Two marks in the song, in seconds, or -1. With both of them the part between them is played again and again.</summary>
    public (double a, double b) Marks { get { lock (_lk) return (_from < 0 ? -1 : _from / (double)Rate, _to < 0 ? -1 : _to / (double)Rate); } set { lock (_lk) { long F(double t) => t < 0 ? -1 : Math.Min((long)Math.Round(t * Rate), _total); _from = F(value.a); _to = F(value.b); if (_from < 0 || _to - _from < PartMin * Rate * .9) _to = -1; } } } public const double PartMin = .25; long _from = -1, _to = -1;
    /// <summary>The part is left a moment before its end: the sound fades out, goes back by exactly the length of the part, and has faded in again when the first beat comes. So it goes round in time.</summary>
    double Leave(double sp) => _from >= 0 && _to > _from ? _to - 2 * Fade * sp : -1; void Round(double sp) { double x = _pos + Math.Ceiling(_g * Fade) * sp; Go((long)Math.Round(x - (_to - _from))); _soft = true; }
    /// <summary>After a mark was set: when something else is heard than the part, it begins. Somebody who marks the end a little late still hears everything in time.</summary>
    public void Enter() { lock (_lk) { if (_from < 0 || _to < 0) return; double sp = Speed, late = (_seek >= 0 ? _seek : _pos) - Leave(sp), at = _seek >= 0 && !_soft ? _seek : Heard().file; if (at < _from - .05 * Rate || late > Math.Min(.6 * Rate, (_to - _from) * .5) || late >= 0 && _seek >= 0) Go((long)(_from - Fade * sp)); else if (late >= 0) Round(sp); } Monitor_(); }
    /// <summary>The speed of what is heard now; a new speed takes a moment to reach the loudspeakers.</summary>
    public double Pace { get { lock (_lk) { double p = Played; for (int i = _segs.Count - 1; i >= 0; i--) if (_segs[i].Dev <= p) { if (_segs[i].Speed > 0) return _segs[i].Speed; break; } return Speed; } } }
    /// <summary>The place that is heard now, in seconds.</summary>
    public double Position { get { lock (_lk) return _seek >= 0 && !_soft ? _seek / (double)Rate : Heard().file / Rate; } }

    // ---- what is heard when: the output notes at which frame of the device it began to play from which place, and how fast (0: it stands still)
    readonly record struct Seg(int Gen, long Dev, double File, double Speed); readonly List<Seg> _segs = new(); double _pos; long _dev; int _posGen; float _g; double _clkF; long _clkT; bool _clkOn; bool _fresh = true;
    double Played { get { double f = _clkF; if (_clkOn) f += Math.Min(.05, (System.Diagnostics.Stopwatch.GetTimestamp() - _clkT) / (double)System.Diagnostics.Stopwatch.Frequency) * Rate; return Math.Min(f, _dev); } }
    (int gen, double file) Heard() { double p = Played; for (int i = _segs.Count - 1; i >= 0; i--) { var s = _segs[i]; if (s.Dev <= p || i == 0) return (s.Gen, s.File + Math.Max(0, p - s.Dev) * s.Speed); } return (_gen, _genFile); }
    void Mark(double speed) { _segs.Add(new(_posGen, _dev, _pos, speed)); if (_segs.Count > 200) _segs.RemoveRange(0, 100); }
    float[] _blk = new float[9600];
    /// <summary>Fills the next frames for the loudspeakers. Every stop, start and jump gets a short fade.</summary>
    void Fill(Span<float> d) {
        lock (_lk) {
            int n = d.Length / 2, i = 0; d.Clear(); float vol = Muted ? 0 : Volume * Volume; double sp = Speed, runs = _segs.Count > 0 && !_fresh ? _segs[^1].Speed : 0; int semi = _semi; void Halt() { if (runs != 0) Mark(runs = 0); } _fresh = false; if (_segs.Count == 0) Mark(0);
            while (i < n) {
                if (_seek >= 0 && _g <= 0) { _pos = _seek; _posGen = _gen; _seek = -1; Mark(runs = 0); }
                bool stop = !_playing || !Ready || Wait || _seek >= 0; if (stop && _g <= 0) { Halt(); int z = n - i; _dev += z; i = n; break; }
                long left = (long)Math.Ceiling((Sound.Frames - _pos) / sp); if (left <= 0) { if (!Decoded) { Halt(); _dev += n - i; i = n; break; } _g = 0; if ((Loop || _to > 0) && _seek < 0) { Go(Math.Max(0, _to > 0 ? _from : 0)); continue; } _playing = false; Mark(runs = 0); continue; }
                if (runs != sp) Mark(runs = sp); int k = (int)Math.Min(Math.Min(n - i, left), 2400); double leave = Leave(sp); bool near = _seek < 0 && _pos < leave; if (near) k = Math.Min(k, Math.Max(1, (int)Math.Ceiling((leave - _pos) / sp))); if (stop) k = Math.Min(k, Math.Max(1, (int)Math.Ceiling(_g * Fade))); _tr.Read(Mix ?? (ISound)Sound, _pos, _blk.AsSpan(0, k * 2), semi, sp); float dg = (stop ? -1f : 1f) / Fade; for (int q = 0; q < k; q++) { _g = Math.Clamp(_g + dg, 0, 1); _v += (vol - _v) * .004f; d[(i + q) * 2] = _blk[q * 2] * _g * _v; d[(i + q) * 2 + 1] = _blk[q * 2 + 1] * _g * _v; } _pos += k * sp; _dev += k; i += k; if (near && _pos >= leave) Round(sp);
            }
        }
    }
    float _v;

    // ---- the analyser's side
    readonly List<(int gen, long at, long file)> _feeds = new(); long _feed; int _feedGen = -1; double _was;
    public int Pull(float[] dst, int max, long at) {
        long p; int n; lock (_lk) { if (!Ready) return 0; if (_feedGen != _gen) { _feedGen = _gen; _feed = _genFile; _feeds.Add((_gen, at, _genFile)); if (_feeds.Count > 64) _feeds.RemoveRange(0, 32); } var (g, f) = Heard(); double h = g == _gen ? f : _genFile; n = (int)Math.Clamp(Math.Min(h + LookAhead * Math.Max(1, Speed) * Rate - _feed, Sound.Frames - _feed), 0, max); if (n == 0) return 0; p = _feed; _feed += n; } Sound.Read(p, dst.AsSpan(0, n * 2)); return n;
    }
    public void Begin(double stream) => _was = stream;
    /// <summary>The time of the analysed stream that is heard now.</summary>
    public double StreamNow { get { lock (_lk) { var (g, f) = Heard(); for (int i = _feeds.Count - 1; i >= 0; i--) if (_feeds[i].gen == g) return _was = (_feeds[i].at + f - _feeds[i].file) / Rate; return _was; } } }
    /// <summary>The place in the file for a time of the stream, and the count of jumps before it.</summary>
    public double FileAt(double stream, out int gen) { lock (_lk) { double s = stream * Rate; for (int i = _feeds.Count - 1; i >= 0; i--) if (_feeds[i].at <= s || i == 0) { gen = _feeds[i].gen; return (_feeds[i].file + s - _feeds[i].at) / Rate; } gen = _gen; return 0; } }

    // ---- the output device
    readonly Thread _out; volatile bool _run = true; readonly AutoResetEvent _ev = new(false), _go = new(false); public string DeviceName = ""; public volatile bool Bluetooth; void Monitor_() => _go.Set();
    void Output() {
        using var en = new MMDeviceEnumerator(); while (_run) {
            AudioClient ac = null; try {
                using var dev = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); string id = dev.ID; DeviceName = dev.FriendlyName; Bluetooth = Capture.IsBluetooth(dev); ac = dev.AudioClient; var fmt = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2); ac.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback | AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality, 800000, 0, fmt, Guid.Empty); ac.SetEventHandle(_ev.SafeWaitHandle.DangerousGetHandle()); int size = ac.BufferSize; var rc = ac.AudioRenderClient; var ck = ac.AudioClockClient; double fq = ck.Frequency; long base_;
                lock (_lk) { var h = Heard(); _clkOn = false; base_ = _dev; _clkF = _dev; if (_segs.Count > 0 && _seek < 0) { _pos = h.file; _g = 0; Mark(0); _fresh = true; } }
                void Put(int k) { if (k <= 0) return; nint p = rc.GetBuffer(k); unsafe { Fill(new Span<float>((void*)p, k * 2)); } rc.ReleaseBuffer(k, AudioClientBufferFlags.None); }
                void Clock() { ck.GetPosition(out ulong pos, out ulong q); long now = System.Diagnostics.Stopwatch.GetTimestamp(); double at = q / 1e7 * System.Diagnostics.Stopwatch.Frequency; lock (_lk) { _clkF = base_ + pos / fq * Rate; _clkT = (long)Math.Min(now, at); _clkOn = true; } }
                Put(size); ac.Start(); long chk = Environment.TickCount64, quiet = chk; while (_run) {
                    if (!_ev.WaitOne(500)) throw new Exception("the output device does not ask for sound"); Put(size - ac.CurrentPadding); Clock(); long now = Environment.TickCount64; if (now - chk > 1000) { chk = now; using var d2 = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); if (d2.ID != id) break; }
                    if (Playing || _seek >= 0) quiet = now; else if (Ready && now - quiet > 8000) { ac.Stop(); lock (_lk) _clkOn = false; while (_run && !Playing && _seek < 0) _go.WaitOne(500); quiet = Environment.TickCount64; if (_run) ac.Start(); } }
            } catch (Exception e) { if (_run) { Log.Write("output: " + e.Message); lock (_lk) _clkOn = false; Thread.Sleep(600); } } finally { try { ac?.Stop(); } catch { } ac?.Dispose(); } }
    }
    public void Dispose() { _stop.Cancel(); _run = false; _go.Set(); _ev.Set(); _out.Join(800); Mix = null; /* the window closes the parts, perhaps they are being saved */ Task.Delay(1500).ContinueWith(_ => Sound.Dispose()); }
}
