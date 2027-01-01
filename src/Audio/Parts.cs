using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace Raden.Audio;

public enum PartState { Choosing, Working, Done, Failed }

/// <summary>One instrument of the split song: its sound, its notes, and what the listener wants to hear of it.</summary>
public sealed class Part {
    public readonly string Kind, Name; public readonly int Order; public readonly List<PNote> Notes = new(); /// <summary>Loudness for every 40 ms, 0..255; 3.6 steps for a decibel above -70.</summary>
    public readonly List<byte> Lev = new(); public double Heard; /// <summary>Chosen: as long as some are chosen, only they are heard.</summary>
    public bool Solo; public float Vol = 1; public bool Here { get; internal set; } internal volatile ISound Snd; internal float G = 1; internal float Want = 1; internal double Longest; public int Version; internal int Loud; readonly int[] _hist = new int[256];
    /// <summary>Drums have no pitches; a singer or a flute sounds one tone at a time.</summary>
    public bool Drums => Kind == "drums"; public bool Single => Kind is "vocals" or "bass" or "wind"; public bool Written => Kind != "sfx";
    public Part(string kind) { Kind = kind; (Name, Order) = kind switch { "vocals" => ("Voice", 0), "strings" => ("Strings", 1), "wind" => ("Winds", 2), "piano" => ("Piano", 3), "keys" => ("Keys", 4), "guitar" => ("Guitar", 5), "ac_guitar" => ("Acoustic guitar", 5), "e_guitar" => ("Electric guitar", 6), "sitar" => ("Sitar", 7), "pitched_perc" => ("Bells", 8), "other" => ("Others", 9), "bass" => ("Bass", 10), "drums" => ("Drums", 11), _ => ("Effects", 12) }; }
    public float Level(double t) { lock (Lev) { int i = (int)(t * 25); return i < 0 || i >= Lev.Count ? 0 : Lev[i] / 255f; } }
    internal float Db(double a, double b) { lock (Lev) { int m = 0; for (int i = Math.Max(0, (int)(a * 25)); i <= (int)(b * 25) && i < Lev.Count; i++) m = Math.Max(m, Lev[i]); return m / 3.6f - 70; } }
    internal void Add(byte[] l) { lock (Lev) { Lev.AddRange(l); foreach (byte b in l) _hist[b]++; } }
    /// <summary>How long the part is at least this loud, in seconds, and how loud it is in its strongest second and a half.</summary>
    internal double Above(float db) { lock (Lev) { int from = Math.Clamp((int)((db + 70) * 3.6f), 0, 255), n = 0; for (int i = from; i < 256; i++) n += _hist[i]; return n / 25.0; } }
    internal float Peak() { lock (Lev) { int n = 0; for (int i = 255; i > 0; i--) if ((n += _hist[i]) >= 38) return i / 3.6f - 70; return -70; } }
    /// <summary>So many seconds of notes.</summary>
    internal double Sounds { get { lock (Notes) return Notes.Sum(n => n.Off - n.On); } }
    internal void Add(PNote n) { lock (Notes) { int i = Notes.Count; while (i > 0 && Notes[i - 1].On > n.On) i--; Notes.Insert(i, n); Longest = Math.Max(Longest, n.Off - n.On); Version++; } }
    /// <summary>The notes that touch this stretch of time, in order.</summary>
    public void Between(double a, double b, List<PNote> to) { to.Clear(); lock (Notes) { int lo = 0, hi = Notes.Count; double f = a - Math.Min(Longest, 20); while (lo < hi) { int m = (lo + hi) / 2; if (Notes[m].On < f) lo = m + 1; else hi = m; } for (; lo < Notes.Count && Notes[lo].On < b; lo++) if (Notes[lo].Off > a) to.Add(Notes[lo]); } }
}

/// <summary>Sound as it comes from the splitter, raw and still growing.</summary>
sealed class RawSound(string path) : ISound, IDisposable {
    readonly SafeFileHandle _h = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); [ThreadStatic] static byte[] _b; public long Frames => RandomAccess.GetLength(_h) / 4; public void Dispose() => _h.Dispose();
    public void Read(long frame, Span<float> d) { d.Clear(); int n = d.Length / 2, skip = (int)Math.Clamp(-frame, 0, n), by = (n - skip) * 4, got = 0; if (by == 0) return; if (_b == null || _b.Length < by) _b = new byte[by]; while (got < by) { int r = RandomAccess.Read(_h, _b.AsSpan(got, by - got), (frame + skip) * 4 + got); if (r <= 0) break; got += r; } var s = MemoryMarshal.Cast<byte, short>(_b.AsSpan(0, got & ~3)); for (int i = 0; i < s.Length; i++) d[skip * 2 + i] = s[i] / 32768f; }
}

/// <summary>A song taken apart. The work happens in a second process; afterwards the parts are packed and put into the library, for the next time the same song is played.</summary>
public sealed class PartSet : ISound, IDisposable {
    /// <summary>The folder of the instruments inside the folder of the song.</summary>
    public static string Sub(bool fine) => fine ? "12 players" : "6 players"; public PartState State { get; private set; } = PartState.Choosing; public string Error; public bool Fine { get; private set; } public Part[] All { get; private set; } = Array.Empty<Part>(); long _ready; readonly Pcm _song; readonly double _seconds; readonly string _key, _title, _artist; Process _p; bool _gone; readonly bool[] _known = new bool[2]; string _dir; volatile bool _stop; double _t0; readonly object _lk = new(); readonly float _level; public int Version;
    /// <summary>So many seconds of the song are split.</summary>
    public double Ready => Interlocked.Read(ref _ready) / 48000.0; public double Seconds => _seconds; public double Heard { get { var a = All.Where(p => p.Written).ToArray(); return a.Length == 0 ? 0 : a.Min(p => p.Heard); } }
    public double Began => _t0; static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    /// <summary>What still has to be done, 0..1; the sound counts for more than the notes.</summary>
    public float Progress => State == PartState.Done ? 1 : (float)Math.Clamp(.8 * Ready / _seconds + .2 * Math.Min(Ready, Heard) / _seconds, 0, 1); public double Left { get { double p = Progress, e = Now - _t0; return p < .04 || State != PartState.Working ? -1 : e / p * (1 - p); } }
    public static readonly (int ix, string name, long mem) Card = SplitWork.Card();
    /// <summary>The fine way needs much memory on the graphics card; the quick way also works without one.</summary>
    public static bool CanFine => Card.mem >= 11L << 30; static bool CardForQuick => Card.mem >= 3500L << 20; public bool OnCard => Fine || CardForQuick;

    public PartSet(Pcm song, double seconds, string key, string title, string artist) { _song = song; _seconds = seconds; _level = 20 * MathF.Log10(song.Level + 1e-5f); _key = key; _title = title; _artist = artist; Know(); foreach (bool fine in new[] { true, false }) if (_known[fine ? 1 : 0]) { Fine = fine; Load(Kept(fine) ?? Folder(fine)); if (State == PartState.Done) return; } }
    /// <summary>Where the splitter works, and where the packed instruments are kept.</summary>
    string Folder(bool fine) => Path.Combine(Library.Work, _key + (fine ? "-12" : "-6")); string Kept(bool fine) { var d = Library.Find(_key); return d != null && Whole(Path.Combine(d, Sub(fine))) ? Path.Combine(d, Sub(fine)) : null; }
    public bool Known(bool fine) => _known[fine ? 1 : 0]; void Know() { foreach (bool f in new[] { false, true }) _known[f ? 1 : 0] = Kept(f) != null || Whole(Folder(f)); }
    static string FileOf(string dir, string kind) { string n = new Part(kind).Name; foreach (var f in new[] { n + ".flac", n + Faint + ".flac", kind + ".pcm" }) if (File.Exists(Path.Combine(dir, f))) return Path.Combine(dir, f); return null; } const string Faint = " (hardly anything)";
    /// <summary>True when the notes are complete and the sound of every instrument is there.</summary>
    internal static bool Whole(string d) { try { string f = Path.Combine(d, SplitWork.Info); if (!File.Exists(f)) return false; string head = File.ReadLines(f).First(); if (!head.StartsWith("parts " + SplitWork.Version + " ")) return false; using (var s = File.OpenRead(f)) { var b = new byte[16]; s.Position = Math.Max(0, s.Length - 16); int n = s.ReadAtLeast(b, 16, false); if (!System.Text.Encoding.ASCII.GetString(b, 0, n).TrimEnd().EndsWith("\ndone")) return false; } return head.Split(' ')[3].Split(',').All(k => FileOf(d, k) != null); } catch { return false; } }
    void Load(string dir) { try { _dir = dir; foreach (var l in File.ReadLines(Path.Combine(dir, SplitWork.Info))) Hear(l); File.SetLastWriteTimeUtc(Path.Combine(dir, SplitWork.Info), DateTime.UtcNow); Log.Write($"parts from last time: {string.Join(", ", All.Where(p => p.Here).Select(p => p.Name))}"); } catch (Exception e) { Log.Write("old parts: " + e.Message); foreach (var p in All) (p.Snd as IDisposable)?.Dispose(); All = Array.Empty<Part>(); State = PartState.Choosing; } }

    public void Start(bool fine) {
        Stop(); lock (_lk) { Fine = fine; Error = null; _ready = 0; All = Array.Empty<Part>(); if (_known[fine ? 1 : 0]) { Load(Kept(fine) ?? Folder(fine)); if (State == PartState.Done) return; } _dir = Folder(fine); State = PartState.Working; _t0 = Now; _stop = false; }
        try {
            Sweep(_dir); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); Directory.CreateDirectory(_dir); int dev = fine || CardForQuick ? Card.ix : -1; var si = new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8, WorkingDirectory = AppContext.BaseDirectory };
            foreach (var a in new[] { "--split-work", _song.Path_, "--into", _dir, "--device", dev.ToString(), "--parent", Environment.ProcessId.ToString() }) si.ArgumentList.Add(a); if (fine) si.ArgumentList.Add("--fine"); var p = Process.Start(si); _p = p; Log.Write($"splitting into {(fine ? 12 : 6)} parts, process {p.Id}, {(dev < 0 ? "processor" : Card.name)}");
            new Thread(() => { try { while (p.StandardOutput.ReadLine() is { } l) if (!_stop && _p == p) Hear(l); p.WaitForExit(); } catch (Exception e) { Log.Write("parts: " + e.Message); try { p.Kill(); p.WaitForExit(2000); } catch { } } if (!_stop && _p == p && State == PartState.Working) { State = PartState.Failed; Error ??= "The splitting stopped unexpectedly"; if (Ready < 2) All = Array.Empty<Part>(); Log.Write($"splitting ended with code {(p.HasExited ? p.ExitCode : 0)}"); } p.Dispose(); }) { IsBackground = true, Name = "parts" }.Start();
        } catch (Exception e) { Log.Write("split: " + e); State = PartState.Failed; Error = e is IOException && (uint)e.HResult == 0x80070070 ? "There is not enough free space" : "The splitting could not start"; }
    }
    /// <summary>One line from the worker, or from the notes it left behind.</summary>
    void Hear(string l) {
        var w = l.Split(' ', 6); Part P() => All.FirstOrDefault(p => p.Kind == w[1]); double D(int i) => double.Parse(w[i], SplitWork.Inv); switch (w[0]) {
            case "parts": var ps = w[3].Split(',').Select(k => new Part(k)).OrderBy(p => p.Order).ToArray(); foreach (var p in ps) { string f = FileOf(_dir, p.Kind) ?? throw new FileNotFoundException("no sound of " + p.Kind); p.Snd = f.EndsWith(".flac") ? new FlacFile(f) : new RawSound(f); } All = ps; break;
            case "lev": P()?.Add(Convert.FromBase64String(w[3])); break;
            case "sound": Interlocked.Exchange(ref _ready, long.Parse(w[1])); Look(); break;
            case "note": { var p = P(); if (p == null) break; double a = D(2), b = D(3); if (Real(p, a, b)) p.Add(new PNote(a, b, int.Parse(w[4]), float.Parse(w[5], SplitWork.Inv))); break; }
            case "heard": { var p = P(); if (p != null) p.Heard = D(2); break; }
            case "done": foreach (var p in All) p.Heard = _seconds; Interlocked.Exchange(ref _ready, _song.Frames); Look(); foreach (var p in All) if (p.Here && p.Written && !p.Drums && (p.Sounds < Math.Min(3, _seconds * .03) || Stray(p))) { p.Here = false; Version++; } State = PartState.Done; Pack(); if (_t0 > 0) Log.Write($"split after {Now - _t0:0.0} s: {string.Join(", ", All.Where(p => p.Here).Select(p => $"{p.Name} {p.Notes.Count}"))}; faint: {string.Join(", ", All.Where(p => !p.Here).Select(p => $"{p.Name} {p.Peak():0}"))}"); break;
            case "fail": Error = w[1] == "memory" ? Fine ? "The graphics card has too little free memory for twelve parts" : "There is too little free memory" : w[1] == "disk" ? "There is not enough free space" : "The song could not be split"; if (Ready < 2) All = Array.Empty<Part>(); State = PartState.Failed; Log.Write(l); break; }
    }
    /// <summary>What leaks over from another instrument is faint; it is no note of this one.</summary>
    bool Real(Part p, double a, double b) { float v = p.Db(a, Math.Min(b, a + .25) + .04), top = p.Peak(); return v > -56 && v > top - 30 && v > _level - 36; }
    /// <summary>A few very long notes in a whole song are a held chord mistaken for a singer.</summary>
    bool Stray(Part p) => p.Kind == "vocals" && _seconds > 40 && p.Notes.Count < 8 && p.Sounds > 1.5 * p.Notes.Count;
    /// <summary>An instrument takes its seat when it has been clearly heard for a while.</summary>
    void Look() { foreach (var p in All) if (!p.Here && p.Above(_level - 17) > Math.Min(2.4, _seconds * .02) && (p.Kind != "sfx" || p.Above(_level - 12) > 4)) { p.Here = true; Version++; } }
    /// <summary>What a splitting that ended badly has left behind.</summary>
    public static void Sweep(string keep = null) { try { var h = new DirectoryInfo(Library.Work); if (!h.Exists) return; foreach (var d in h.GetDirectories()) { if (d.FullName == keep || Whole(d.FullName) || DateTime.UtcNow - d.LastWriteTimeUtc < TimeSpan.FromHours(2)) continue; try { d.Delete(true); Log.Write("unfinished parts removed"); } catch { } } } catch (Exception e) { Log.Write("old parts: " + e.Message); } }
    /// <summary>Finished parts that have not found their way into the library, because Raden was closed too early: the song puts them there when it is opened again.</summary>
    public static (long size, string[] dirs) Loose() { try { if (!Directory.Exists(Library.Work)) return (0, Array.Empty<string>()); string[] busy; lock (_busy) busy = _busy.ToArray(); var ds = Directory.GetDirectories(Library.Work).Where(d => Whole(d) && !busy.Contains(d)).ToArray(); return (ds.Sum(d => new DirectoryInfo(d).EnumerateFiles().Sum(OnDisk)), ds); } catch { return (0, Array.Empty<string>()); } }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetCompressedFileSizeW(string f, out uint high); static long OnDisk(FileInfo f) { uint lo = GetCompressedFileSizeW(f.FullName, out uint hi); return lo == uint.MaxValue ? f.Length : (long)hi << 32 | lo; }
    public void Stop() { _stop = true; var p = _p; _p = null; bool was = State is PartState.Working or PartState.Failed; if (p != null) try { if (!p.HasExited) { p.Kill(); p.WaitForExit(2000); } } catch { } Part[] old; lock (_lk) { old = All; All = Array.Empty<Part>(); State = PartState.Choosing; } foreach (var q in old) (q.Snd as IDisposable)?.Dispose(); if (!_gone) Know(); if (was && _dir != null) try { Directory.Delete(_dir, true); } catch (Exception e) { Log.Write("parts: " + e.Message); } }
    public void Dispose() { _gone = true; Stop(); }

    // ---- into the library
    static int _packing; static readonly HashSet<string> _busy = new(); /// <summary>True while instruments are being packed; Raden closes afterwards.</summary>
    public static bool Packing => Volatile.Read(ref _packing) > 0;
    /// <summary>Packs the finished parts as FLAC and moves them to the song in the library, beside the music.</summary>
    void Pack() {
        string from = _dir; bool fine = Fine; if (!from.StartsWith(Library.Work, StringComparison.OrdinalIgnoreCase)) return; lock (_busy) if (!_busy.Add(from)) return; var ps = All; Interlocked.Increment(ref _packing); new Thread(() => {
            string tmp = null; try {
                var sw = Stopwatch.StartNew(); string song = Library.Make(_key, _artist != "" ? _artist + " - " + _title : _title), to = Path.Combine(song, Sub(fine)); tmp = to + " " + Guid.NewGuid().ToString("N")[..6]; Directory.CreateDirectory(tmp); string Name(Part p) => p.Name + (p.Here ? "" : Faint) + ".flac";
                Parallel.ForEach(ps, new ParallelOptions { MaxDegreeOfParallelism = 3 }, p => { var t = Thread.CurrentThread; var was = t.Priority; t.Priority = ThreadPriority.Lowest; try { using var raw = File.OpenHandle(Path.Combine(from, p.Kind + ".pcm"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); Flac.Write(raw, RandomAccess.GetLength(raw) / 4, Path.Combine(tmp, Name(p)), new[] { ("TITLE", $"{_title} ({p.Name})"), ("ARTIST", _artist), ("ALBUM", _title) }, default); } finally { t.Priority = was; } });
                File.Copy(Path.Combine(from, SplitWork.Info), Path.Combine(tmp, SplitWork.Info)); if (Directory.Exists(to)) Directory.Delete(to, true); Directory.Move(tmp, to); tmp = null; var old = new List<IDisposable>(); lock (_lk) if (All == ps && !_gone) { var nw = ps.Select(p => new FlacFile(Path.Combine(to, Name(p)))).ToArray(); for (int i = 0; i < ps.Length; i++) { old.Add(ps[i].Snd as IDisposable); ps[i].Snd = nw[i]; } _dir = to; }
                Thread.Sleep(old.Count > 0 ? 700 : 0); foreach (var o in old) o?.Dispose(); Directory.Delete(from, true); Log.Write($"parts packed in {sw.Elapsed.TotalSeconds:0.0} s, {new DirectoryInfo(to).EnumerateFiles().Sum(f => f.Length) / 1e6:0} MB");
            } catch (Exception e) { Log.Write("packing: " + e); try { if (tmp != null) Directory.Delete(tmp, true); } catch { } } finally { lock (_busy) _busy.Remove(from); Interlocked.Decrement(ref _packing); }
        }) { IsBackground = false, Name = "pack", Priority = ThreadPriority.BelowNormal }.Start();
    }

    // ---- the mixer
    /// <summary>Some are chosen, but not all: then only they are heard.</summary>
    public bool AnySolo { get { bool on = false, off = false; foreach (var p in All) if (p.Solo) on = true; else if (p.Here) off = true; return on && off; } } public bool Changed => All.Any(p => p.Solo || p.Vol < .995f);
    /// <summary>True when the song is finished and something of it is switched off or turned down.</summary>
    public bool Mixed { get { if (State != PartState.Done) return false; bool any = AnySolo; return All.Any(p => p.Here && (p.Vol < .995f || any && !p.Solo)); } }
    /// <summary>The mix in a few words: "without voice", "only keys and bass".</summary>
    public string Told { get {
        if (!Mixed) return ""; var here = All.Where(p => p.Here).ToArray(); var on = here.Where(p => Share(p) > .001f).ToArray(); var off = here.Except(on).ToArray(); return on.Length == 0 ? "silence" : off.Length == 0 ? "own mix" : off.Length <= on.Length && off.Length <= 3 ? "without " + Names(off) : on.Length <= 3 ? "only " + Names(on) : "own mix"; } }
    public static string Names(Part[] ps) { var n = ps.Select(p => p.Name.ToLowerInvariant()).ToArray(); return n.Length < 2 ? string.Concat(n) : string.Join(", ", n[..^1]) + " and " + n[^1]; }
    /// <summary>The mix as it is at this moment, for saving: it has its own way to the sound, so the song may be closed and the mix be changed meanwhile.</summary>
    public ISound Now_() { var s = new MixNow { Song = new PcmAgain(_song) }; try { lock (_lk) { s.Rest = All.Min(Share); foreach (var p in All) { float g = Share(p) - s.Rest; if (g < 1e-4f) continue; string f = FileOf(_dir, p.Kind) ?? throw new FileNotFoundException("The sound of " + p.Name.ToLowerInvariant() + " is gone"); s.Parts.Add((f.EndsWith(".flac") ? new FlacFile(f) : new RawSound(f), g)); } } return s; } catch { s.Dispose(); throw; } }
    sealed class MixNow : ISound, IDisposable { public PcmAgain Song; public float Rest; public readonly List<(ISound s, float g)> Parts = new(); float[] _a = Array.Empty<float>(); public long Frames => Song.Frames; public void Dispose() { Song.Dispose(); foreach (var (s, _) in Parts) (s as IDisposable)?.Dispose(); } public void Read(long frame, Span<float> d) { Song.Read(frame, d); for (int i = 0; i < d.Length; i++) d[i] *= Rest; if (_a.Length < d.Length) _a = new float[d.Length]; var a = _a.AsSpan(0, d.Length); foreach (var (s, g) in Parts) { s.Read(frame, a); for (int i = 0; i < d.Length; i++) d[i] += a[i] * g; } } }
    public void Everyone() { foreach (var p in All) { p.Solo = false; p.Vol = 1; } }
    /// <summary>How much of a part is to be heard.</summary>
    public float Share(Part p) => AnySolo && !p.Solo ? 0 : p.Vol * p.Vol;
    public long Frames => _song.Frames; [ThreadStatic] static float[] _a; float _rest = 1;
    /// <summary>The song with the wishes of the listener. As long as everybody plays it is the song itself, sample for sample; what belongs to no part goes with the quietest.</summary>
    public void Read(long frame, Span<float> d) {
        _song.Read(frame, d); var ps = All; int n = d.Length / 2; if (ps.Length == 0) return; bool cut = frame + n > Interlocked.Read(ref _ready), flat = true; float least = 1; foreach (var p in ps) { p.Want = cut ? 1 : Share(p); least = Math.Min(least, p.Want); if (p.Want != 1 || p.G != 1) flat = false; } if (flat && _rest == 1) return; if (cut && frame > Interlocked.Read(ref _ready)) { foreach (var p in ps) p.G = 1; _rest = 1; return; }
        if (_a == null || _a.Length < d.Length) { _a = new float[d.Length]; } float most = n / 1440f, r0 = _rest, r1 = _rest + Math.Clamp(least - _rest, -most, most), dr = (r1 - r0) / n; _rest = MathF.Abs(r1 - least) < 1e-4f ? least : r1; for (int i = 0; i < n; i++) { float g = r0 + dr * i; d[2 * i] *= g; d[2 * i + 1] *= g; }
        // rest * song + sum of (gain - rest) * part
        foreach (var p in ps) { float g0 = p.G, g1 = g0 + Math.Clamp(p.Want - g0, -most, most); p.G = MathF.Abs(g1 - p.Want) < 1e-4f ? p.Want : g1; if (g0 == r0 && g1 == r1) continue; Raw(p, frame, _a.AsSpan(0, d.Length)); float dg = (g1 - g0) / n; for (int i = 0; i < n; i++) { float g = g0 + dg * i - (r0 + dr * i); d[2 * i] += _a[2 * i] * g; d[2 * i + 1] += _a[2 * i + 1] * g; } }
    }
    static void Raw(Part p, long frame, Span<float> d) { try { if (p.Snd is { } s) { s.Read(frame, d); return; } } catch (Exception e) when (e is ObjectDisposedException or IOException or InvalidDataException) { } d.Clear(); }
    /// <summary>One part alone, to be saved.</summary>
    public ISound Only(Part p) => new One(p, Frames); sealed class One(Part p, long n) : ISound { public long Frames => n; public void Read(long frame, Span<float> d) => Raw(p, frame, d); }
}

/// <summary>Writes the notes as a MIDI file, with the bars and the tempo of the song, so that any music program can show them as a score.</summary>
public static class MidiFile {
    const int Tpq = 480;
    public static void Write(string path, IReadOnlyList<Part> parts, SongMap map, int semi, string title, double speed = 1) {
        using var f = File.Create(path); void B(params byte[] b) => f.Write(b); void I4(int v) => B((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        // every beat of the song is a quarter; the tempo follows the player
        var bt = map is { Beats.Length: > 4 } ? map.Beats : null; int lead = 0; double Tick(double t) { if (bt == null) return Math.Max(0, t * 2 * Tpq); int i = Array.BinarySearch(bt, t); if (i < 0) i = ~i - 1; if (i < 0) return Math.Max(0, t / bt[0] * lead * Tpq); i = Math.Min(i, bt.Length - 2); return Math.Max(0, (lead + i + (t - bt[i]) / (bt[i + 1] - bt[i])) * Tpq); }
        int meter = map != null && bt != null ? map.Meter[0] : 4; int up = 0; if (bt != null) { lead = Math.Max(1, (int)Math.Round(bt[0] / (bt[1] - bt[0]))); int d = 0; while (d < bt.Length - 1 && map.Num[d] % map.Meter[d] != 0) d++; meter = map.Meter[d]; up = (lead + d) % meter; } // what comes before the first whole bar is a short bar of its own, so that the notes stay in time with the sound
        B("MThd"u8.ToArray()); I4(6); B(0, 1); B((byte)((parts.Count + 1) >> 8), (byte)(parts.Count + 1)); B(Tpq >> 8, Tpq & 255);
        void Track(List<(long t, int o, byte[] d)> ev) { using var m = new MemoryStream(); long at = 0; foreach (var (t, _, d) in ev.OrderBy(e => e.t).ThenBy(e => e.o)) { Var(m, t - at); at = t; m.Write(d); } Var(m, Tpq); m.Write(new byte[] { 0xFF, 0x2F, 0 }); B("MTrk"u8.ToArray()); I4((int)m.Length); m.WriteTo(f); }
        static void Var(Stream m, long v) { var s = new Stack<byte>(); s.Push((byte)(v & 127)); while ((v >>= 7) > 0) s.Push((byte)(v & 127 | 128)); foreach (byte b in s) m.WriteByte(b); } static byte[] Name(string n) { var u = System.Text.Encoding.UTF8.GetBytes(n); if (u.Length > 120) u = u[..120]; return new byte[] { 0xFF, 3, (byte)u.Length }.Concat(u).ToArray(); }
        static byte[] Bar(int n) => new byte[] { 0xFF, 0x58, 4, (byte)n, 2, 24, 8 }; var c = new List<(long, int, byte[])> { (0, 0, Name(title)), (0, 1, Bar(up > 0 ? up : meter)) }; if (up > 0) c.Add((up * Tpq, 1, Bar(meter))); void Tempo(long t, double per) { int us = (int)Math.Clamp(per / speed * 1e6, 30000, 8000000); c.Add((t, 2, new byte[] { 0xFF, 0x51, 3, (byte)(us >> 16), (byte)(us >> 8), (byte)us })); }
        if (bt == null) Tempo(0, .5); else { Tempo(0, Math.Max(.03, bt[0] / lead)); for (int i = 0; i + 1 < bt.Length; i++) { Tempo((lead + i) * Tpq, bt[i + 1] - bt[i]); if (lead + i > up && map.Num[i] % map.Meter[i] == 0 && map.Meter[i] != meter) c.Add(((lead + i) * Tpq, 1, Bar(meter = map.Meter[i]))); } }
        Track(c); int ch = 0; foreach (var p in parts) {
            int k = p.Drums ? 9 : ch == 9 ? ++ch : ch; if (!p.Drums) ch++; k &= 15; byte prog = p.Kind switch { "vocals" => 53, "strings" => 48, "wind" => 73, "piano" => 0, "keys" => 4, "guitar" or "ac_guitar" => 25, "e_guitar" => 27, "sitar" => 104, "pitched_perc" => 11, "bass" => 33, _ => 0 }; var ev = new List<(long, int, byte[])> { (0, 0, Name(p.Name)) }; if (!p.Drums) ev.Add((0, 1, new[] { (byte)(0xC0 | k), prog })); PNote[] ns; lock (p.Notes) ns = p.Notes.ToArray();
            foreach (var g in ns.GroupBy(n => n.Pitch)) { var l = g.OrderBy(n => n.On).ToArray(); for (int i = 0; i < l.Length; i++) { int q = Math.Clamp(p.Drums ? g.Key switch { 35 => 36, 47 => 45, _ => g.Key } : g.Key + semi, 0, 127); long a = (long)Math.Round(Tick(l[i].On)), b = Math.Max(a + 12, (long)Math.Round(Tick(p.Drums ? l[i].On + .1 : l[i].Off))); if (i + 1 < l.Length) b = Math.Min(b, Math.Max(a + 1, (long)Math.Round(Tick(l[i + 1].On)) - 1)); ev.Add((a, 5, new[] { (byte)(0x90 | k), (byte)q, (byte)Math.Clamp(24 + l[i].Vel * 103, 1, 127) })); ev.Add((b, 4, new[] { (byte)(0x80 | k), (byte)q, (byte)0 })); } }
            Track(ev); }
    }
}
