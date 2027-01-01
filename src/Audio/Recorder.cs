using System.Runtime.InteropServices;
using System.Text.Json;
using NAudio.MediaFoundation;
using NAudio.Wave;
namespace Raden.Audio;

public enum RecState { Idle, Recording, Paused, Kept, Saving }

/// <summary>Records what Raden hears. The sound goes to a file in the application folder while it runs, so a long recording needs no memory and survives a crash; it is converted when the user has chosen a name.</summary>
public sealed class Recorder {
    static string Temp => Path.Combine(Log.Dir, "recording.tmp"); FileStream _f; byte[] _b = new byte[9600 * 8]; readonly object _lk = new(); long _frames; volatile RecState _st;
    public RecState State => _st; public double Seconds => Interlocked.Read(ref _frames) / (double)Capture.Rate; public float Peak { get; private set; } public float Progress { get; private set; } public string Error;

    // ---- what was playing meanwhile
    /// <summary>A song that is on the recording: since which second, and for how long it was heard.</summary>
    public sealed class Song { public string Title { get; set; } = ""; public string Artist { get; set; } = ""; public string Album { get; set; } = ""; public string AlbumArtist { get; set; } = ""; public int Track { get; set; } public double At { get; set; } public double Heard { get; set; } public byte[] Art { get; set; } internal bool Same(Song o) => Title == o.Title && Artist == o.Artist; }
    sealed class Notes_ { public DateTime Began { get; set; } = DateTime.Now; public List<Song> Songs { get; set; } = new(); }
    static string Beside => Path.Combine(Log.Dir, "recording.json"); Notes_ _n = new();
    /// <summary>Called while a song plays and is being recorded; notes it down so that it can go into the file.</summary>
    public void Hears(NowPlaying p, float dt) => Hears(p.Title, p.Artist, p.Album, p.AlbumArtist, p.Track, p.Art, .8, dt);
    /// <param name="late">How many seconds ago the song began that is reported for the first time now.</param>
    public void Hears(string title, string artist, string album, string albumArtist, int track, byte[] art, double late, float dt) {
        if (_st != RecState.Recording || title == "") return; var s = _n.Songs.LastOrDefault(); if (s == null || s.Title != title || s.Artist != artist) { s = new Song { Title = title, Artist = artist, Album = album, AlbumArtist = albumArtist, Track = track, Art = art, At = _n.Songs.Count == 0 && Seconds < 3 ? 0 : Math.Max(0, Seconds - late) }; lock (_n) _n.Songs.Add(s); Note(); } s.Heard += dt;
    }
    void Note() { try { lock (_n) File.WriteAllText(Beside, JsonSerializer.Serialize(_n)); } catch (Exception e) { Log.Write("recording: " + e.Message); } }
    /// <summary>The song that was heard for (almost) all of the time, otherwise null.</summary>
    Song Main { get { lock (_n) { var g = _n.Songs.GroupBy(s => (s.Title, s.Artist)).Select(q => (q.OrderByDescending(s => s.Heard).First(), q.Sum(s => s.Heard))).OrderByDescending(q => q.Item2).ToArray(); return g.Length > 0 && g[0].Item2 >= .8 * g.Sum(q => q.Item2) ? g[0].Item1 : null; } } }
    static string One(IEnumerable<string> q, string other = "") { var d = q.Where(x => x != "").Distinct().ToArray(); return d.Length == 1 ? d[0] : d.Length == 0 ? "" : other; }
    /// <summary>For the suggested file name: the song, or the album of several songs.</summary>
    public string Title { get { if (Main is { } s) return s.Title + (s.Artist != "" ? " - " + s.Artist : ""); lock (_n) { string al = One(_n.Songs.Select(q => q.Album)); return al == "" ? "" : al + (One(_n.Songs.Select(q => q.Artist)) is { Length: > 0 } a ? " - " + a : ""); } } }
    /// <summary>What is written into the file. A recording of several songs has the name of the file as its title and tells in the comment which song begins when.</summary>
    SongTags Tell(string path) {
        lock (_n) { string by = $"Recorded with Raden on {_n.Began:yyyy-MM-dd}"; var l = _n.Songs; if (l.Count == 0) return new(Comment: by); if (l.Count > 1) by += "\n" + string.Join("\n", l.Where(s => s.Heard > 3).Select(s => $"{(int)s.At / 60}:{(int)s.At % 60:00} {s.Title}{(s.Artist != "" ? " - " + s.Artist : "")}"));
            if (Main is { } m) return new(m.Title, m.Artist, m.Album, m.AlbumArtist, m.Track, by, m.Art); var big = l.OrderByDescending(s => s.Heard).First(); return new(Path.GetFileNameWithoutExtension(path), One(l.Select(s => s.Artist), "Various artists"), One(l.Select(s => s.Album)), One(l.Select(s => s.AlbumArtist)), 0, by, big.Art); }
    }

    public Recorder() { try { var i = new FileInfo(Temp); if (i.Exists && i.Length > Capture.Rate * 8 * 2L) { _frames = i.Length / 8; _st = RecState.Kept; try { if (File.Exists(Beside)) _n = JsonSerializer.Deserialize<Notes_>(File.ReadAllText(Beside)) ?? new(); } catch { } } } catch { } }

    public void Start() { lock (_lk) { if (_st == RecState.Paused) { _st = RecState.Recording; return; } if (_st is RecState.Recording or RecState.Saving) return; try { Directory.CreateDirectory(Log.Dir); _f?.Dispose(); _f = new FileStream(Temp, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 18); _frames = 0; Error = null; _n = new(); try { File.Delete(Beside); } catch { } _st = RecState.Recording; } catch (Exception e) { Error = "Recording: " + e.Message; Log.Write(Error); } } }
    public void Pause() { lock (_lk) if (_st == RecState.Recording) _st = RecState.Paused; }
    /// <summary>Ends the recording and keeps it until it is saved or thrown away.</summary>
    public void Stop() { lock (_lk) { if (_st is not (RecState.Recording or RecState.Paused)) return; _f?.Dispose(); _f = null; _st = _frames > Capture.Rate / 4 ? RecState.Kept : RecState.Idle; } Note(); }
    public void Discard() { lock (_lk) { if (_st == RecState.Saving) return; _f?.Dispose(); _f = null; _st = RecState.Idle; _frames = 0; Forget(); } }
    void Forget() { foreach (var f in new[] { Temp, Beside }) try { File.Delete(f); } catch { } _n = new(); }

    /// <summary>From the audio thread: interleaved stereo, 48 kHz.</summary>
    public void Write(ReadOnlySpan<float> x) {
        if (_st != RecState.Recording) return; lock (_lk) { if (_st != RecState.Recording || _f == null) return; var src = MemoryMarshal.AsBytes(x); if (_b.Length < src.Length) _b = new byte[src.Length]; src.CopyTo(_b); try { _f.Write(_b, 0, src.Length); } catch (Exception e) { Error = "Recording stopped: " + e.Message; Log.Write(Error); _f.Dispose(); _f = null; _st = _frames > 0 ? RecState.Kept : RecState.Idle; return; } Interlocked.Add(ref _frames, x.Length / 2); float p = 0; foreach (var v in x) p = Math.Max(p, Math.Abs(v)); Peak = Math.Max(p, Peak * .9f); }
    }

    // ---- saving
    public static readonly (string Name, string Ext)[] Formats = { ("MP3 audio", "mp3"), ("AAC audio", "m4a"), ("FLAC, lossless", "flac"), ("WAV, uncompressed", "wav"), ("Windows Media Audio", "wma") };
    public static string Filter => string.Join("|", Formats.Select(f => $"{f.Name} (*.{f.Ext})|*.{f.Ext}"));
    sealed class Source_ : IWaveProvider, IDisposable {
        readonly FileStream _s = new(Temp, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 18); readonly int _bits; readonly Action<float> _p; readonly byte[] _in = new byte[1 << 16]; int _have, _at; uint _rnd = 1; public WaveFormat WaveFormat { get; }
        public Source_(int bits, Action<float> progress) { _bits = bits; _p = progress; WaveFormat = new WaveFormat(Capture.Rate, bits, 2); }
        float Dither() { _rnd ^= _rnd << 13; _rnd ^= _rnd >> 17; _rnd ^= _rnd << 5; float a = (_rnd & 0xFFFF) / 65536f, b = (_rnd >> 16) / 65536f; return a - b; }
        public int Read(byte[] d, int off, int n) {
            int by = _bits / 8, got = 0; while (got + by <= n) { if (_at + 4 > _have) { _have = _s.Read(_in, 0, _in.Length) & ~3; _at = 0; if (_have == 0) break; _p?.Invoke(_s.Position / (float)Math.Max(1, _s.Length)); } float v = Math.Clamp(BitConverter.ToSingle(_in, _at), -1, 1); _at += 4; if (by == 2) { short q = (short)Math.Clamp(MathF.Round(v * 32767 + Dither()), -32768, 32767); d[off + got] = (byte)q; d[off + got + 1] = (byte)(q >> 8); } else { int q = (int)Math.Clamp(v * 8388607.0, -8388608, 8388607); d[off + got] = (byte)q; d[off + got + 1] = (byte)(q >> 8); d[off + got + 2] = (byte)(q >> 16); } got += by; }
            return got;
        }
        public void Dispose() => _s.Dispose();
    }
    /// <summary>Converts the recording to the format of the file name. Runs until done; the recording is only thrown away when that has worked.</summary>
    public void Save(string path) {
        lock (_lk) { if (_st != RecState.Kept) return; _st = RecState.Saving; Progress = 0; } string ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant(), part = Path.Combine(Path.GetDirectoryName(path), "~" + Path.GetFileNameWithoutExtension(path) + ".part." + ext);
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path)); using (var s = new Source_(ext is "flac" or "wav" ? 24 : 16, p => Progress = p)) {
                Encode(s, part, ext); }
            try { Tags.Write(part, Tell(path)); } catch (Exception e) { Log.Write("tags of the recording: " + e); }
            File.Move(part, path, true); _st = RecState.Idle; _frames = 0; Forget();
        } catch { _st = RecState.Kept; try { File.Delete(part); } catch { } throw; }
    }
    /// <summary>Writes the sound in the format of this ending.</summary>
    static void Encode(IWaveProvider src, string to, string ext) {
        if (ext == "wav") WaveFileWriter.CreateWaveFile(to, src); else {
                    MediaFoundationApi.Startup(); Guid sub = ext switch { "mp3" => AudioSubtypes.MFAudioFormat_MP3, "m4a" => AudioSubtypes.MFAudioFormat_AAC, "wma" => AudioSubtypes.MFAudioFormat_WMAudioV8, "flac" => Flac, _ => throw new NotSupportedException($"Raden cannot write .{ext} files") }; int rate = ext switch { "mp3" => 320000, "m4a" => 192000, _ => 256000 };
                    var types = MediaFoundationEncoder.GetOutputMediaTypes(sub).Where(t => t.SampleRate == Capture.Rate && t.ChannelCount == 2).ToArray(); if (types.Length == 0) throw new NotSupportedException($"This Windows has no encoder for .{ext} files"); var mt = ext == "flac" ? types.FirstOrDefault(t => { try { return t.BitsPerSample == 24; } catch { return false; } }) ?? types[0] : types.OrderBy(t => Math.Abs(t.AverageBytesPerSecond * 8 - rate)).First(); using var enc = new MediaFoundationEncoder(mt); enc.Encode(to, src); }
    }
    /// <summary>Any sound that can be read, for the encoders; tells how far it is.</summary>
    sealed class Sound_(ISound s, int bits, Action<float> progress) : IWaveProvider {
        long _at; readonly float[] _f = new float[8192]; int _have, _p; uint _rnd = 1; public WaveFormat WaveFormat { get; } = new WaveFormat(Capture.Rate, bits, 2);
        public int Read(byte[] d, int off, int n) { int by = bits / 8, got = 0; while (got + by <= n) { if (_p >= _have) { int k = (int)Math.Min(_f.Length / 2, s.Frames - _at); if (k <= 0) break; s.Read(_at, _f.AsSpan(0, k * 2)); _at += k; _have = k * 2; _p = 0; progress?.Invoke(_at / (float)s.Frames); } float v = Math.Clamp(_f[_p++], -1, 1); if (by == 2) { _rnd ^= _rnd << 13; _rnd ^= _rnd >> 17; _rnd ^= _rnd << 5; short q = (short)Math.Clamp(MathF.Round(v * 32767 + (v == 0 ? 0 : (_rnd & 0xFFFF) / 65536f - (_rnd >> 16) / 65536f)), -32768, 32767); d[off + got] = (byte)q; d[off + got + 1] = (byte)(q >> 8); } else { int q = (int)Math.Clamp(v * 8388607.0, -8388608, 8388607); d[off + got] = (byte)q; d[off + got + 1] = (byte)(q >> 8); d[off + got + 2] = (byte)(q >> 16); } got += by; } return got; }
    }
    /// <summary>Saves a sound with its tags; the file appears under its name only when it is complete.</summary>
    public static void Save(ISound s, string path, SongTags tags, Action<float> progress) {
        string ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant(), part = Path.Combine(Path.GetDirectoryName(path), "~" + Path.GetFileNameWithoutExtension(path) + ".part." + ext); try { Directory.CreateDirectory(Path.GetDirectoryName(path)); Encode(new Sound_(s, ext is "flac" or "wav" ? 24 : 16, progress), part, ext); try { Tags.Write(part, tags); } catch (Exception e) { Log.Write("tags: " + e); } File.Move(part, path, true); } catch { try { File.Delete(part); } catch { } throw; }
    }
    static readonly Guid Flac = new("0000F1AC-0000-0010-8000-00AA00389B71");
}

/// <summary>The folder for recordings: "Raden" in the download folder that is set for this user, wherever that is.</summary>
public static class Folders {
    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
    public static string Downloads { get { nint p = 0; try { if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out p) == 0) return Marshal.PtrToStringUni(p); } catch { } finally { if (p != 0) Marshal.FreeCoTaskMem(p); } return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); } }
    /// <summary>Another place than the usual one, for tests.</summary>
    public static string Else; public static string Raden { get { if (Else != null) return Else; string d = Path.Combine(Downloads, "Raden"); try { Directory.CreateDirectory(d); return d; } catch { return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic); } } }
    /// <summary>A file name that Windows accepts.</summary>
    public static string Clean(string s) { foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, ' '); s = string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '.'); return s.Length > 120 ? s[..120] : s; }
}
