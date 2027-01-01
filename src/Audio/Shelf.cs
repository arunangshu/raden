using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Raden.Net;
namespace Raden.Audio;

/// <summary>What can lie in the folder of the downloads, in the order in which the storage box offers it.</summary>
public enum Stuff { Song, Video, Version, Recording, Parts, Notes, Other }

/// <summary>A song, a video, or a folder with the instruments of a song, as it lies on the disk.</summary>
public sealed class Thing {
    public string File = "", Name = "", Title = "", Artist = "", Where = "", Url = "", Note = ""; public Stuff Kind; public long Size; public DateTime Made; public double Seconds; /// <summary>A folder with so many instruments; whether their notes are there too, and how many other files.</summary>
    public int Count, Strange; public bool Folder, Written, Read; /// <summary>Somewhere else than in the folder of the downloads: a song that Raden has played before.</summary>
    public bool Away; /// <summary>What Raden has heard in it, when it has been played before: beats a minute and key. Split: its instruments are there, 1 by the quick model, 2 by the fine one.</summary>
    public double Bpm; public string Scale = ""; public int Split; public string Ext => Folder ? "" : Path.GetExtension(File).TrimStart('.').ToUpperInvariant(); public bool Plays => !Folder && Kind is not (Stuff.Notes or Stuff.Other); internal Words[] Ws;
}

/// <summary>The words of a title and its artist, ready to be compared.</summary>
sealed class Words {
    public readonly string[] T, A; public readonly HashSet<string> All, Kinds = new(); readonly Dictionary<string, string> _nums = new(); static readonly string[] Junk = { "feat", "ft", "featuring", "the", "a", "an", "and", "official", "officially", "video", "videos", "audio", "from", "lyrics", "lyric", "music", "ost", "soundtrack", "hd", "hq", "4k", "mv", "visualizer", "visualiser", "full", "song", "original", "explicit", "remaster", "remastered", "with", "by", "of", "version", "topic" };
    /// <summary>Another recording of the same song: having one does not mean having the other.</summary>
    static readonly string[] Other = { "live", "cover", "remix", "karaoke", "instrumental", "sped up", "speed up", "slowed", "reverb", "nightcore", "8d", "1 hour", "one hour", "10 hours", "loop", "reaction", "tutorial", "lesson", "how to play", "piano", "guitar", "drum", "acoustic", "mashup", "extended", "trailer", "teaser", "preview", "concert", "bass boosted", "vocals only", "acapella", "playlist", "full album", "compilation", "parody", "demo", "ringtone", "unplugged", "orchestral", "metal", "lofi", "8 bit", "music box", "reprise" };
    static readonly Dictionary<string, string> Count = new() { ["one"] = "1", ["two"] = "2", ["three"] = "3", ["four"] = "4", ["five"] = "5", ["six"] = "6", ["seven"] = "7", ["eight"] = "8", ["nine"] = "9", ["ten"] = "10", ["ii"] = "2", ["iii"] = "3", ["iv"] = "4", ["vi"] = "6", ["vii"] = "7", ["viii"] = "8", ["ix"] = "9" };
    public Words(string title, string artist) {
        var guest = Regex.Match(title, @"\s*[\(\[]?\b(?:feat|ft|featuring)\b\.?\s+([^\)\]]+)[\)\]]?", RegexOptions.IgnoreCase); if (guest.Success && guest.Index > 0) { title = title.Remove(guest.Index, guest.Length); artist += " " + guest.Groups[1].Value; }
        string t = " " + Finder.Plain(title) + " ", a = Finder.Plain(artist); foreach (var o in Other) if (t.Contains(" " + o + " ")) { Kinds.Add(o switch { "speed up" => "sped up", "one hour" => "1 hour", _ => o }); string w = t.Replace(" " + o + " ", " "); if (w.Trim() != "") t = w; }
        string[] Cut(string s) { var w = s.Split(' ', StringSplitOptions.RemoveEmptyEntries); var k = w.Where(x => !Junk.Contains(x) && !Regex.IsMatch(x, @"^(19|20)\d\d$")).ToArray(); return (k.Length > 0 ? k : w).Distinct().ToArray(); } T = Cut(t); A = Cut(a); All = T.Concat(A).ToHashSet(); foreach (var w in T) { string n = Count.TryGetValue(w, out var q) ? q : w.Length <= 3 && w.All(char.IsAsciiDigit) ? w.TrimStart('0') : null; if (n != null) _nums[w] = n; }
    }
    /// <summary>A number in the title that the other one does not know: part two is not part one.</summary>
    bool Counts(Words o) => _nums.Any(n => !o.All.Contains(n.Key) && !o._nums.ContainsValue(n.Value)); static bool Far(char c) => c > 0x2E80; // scripts that are written without spaces
    /// <summary>The same word, give or take one letter in a long one.</summary>
    static bool Near(string a, string b) {
        if (a == b) return true; if (Far(a[0]) || Far(b[0])) return a.Length > 1 && b.Length > 1 && (a.Contains(b) || b.Contains(a)); if (Math.Min(a.Length, b.Length) < 5 || Math.Abs(a.Length - b.Length) > 1) return false; int i = 0, j = 0, off = 0; while (i < a.Length && j < b.Length) { if (a[i] == b[j]) { i++; j++; continue; } if (++off > 1) return false; if (a.Length > b.Length) i++; else if (b.Length > a.Length) j++; else { i++; j++; } } return off + (a.Length - i) + (b.Length - j) <= 1;
    }
    /// <summary>How much of these words the others contain, 0 to 1; long words count more. The last one may still be unfinished.</summary>
    static double Share(string[] w, HashSet<string> have, bool typing = false) { double got = 0, all = 0; for (int i = 0; i < w.Length; i++) { double k = w[i].Length; all += k; if (have.Contains(w[i]) || have.Any(h => Near(w[i], h)) || typing && i == w.Length - 1 && k >= 2 && have.Any(h => h.StartsWith(w[i]))) got += k; } return all == 0 ? 0 : got / all; }
    /// <summary>0: something else; from .62 on probably, from .80 on surely the same song.</summary>
    public static double Like(Words want, double length, Words f, double seconds, bool typing = false) {
        double t1 = Share(want.T, f.All, typing); if (t1 < (typing ? .6 : .3)) return 0; double t2 = Share(f.T, want.All); if (typing && t2 < 1) { string l = want.T[^1]; if (l.Length >= 2) t2 = Share(f.T, want.All.Concat(f.T.Where(x => x.StartsWith(l))).ToHashSet()); } double t = Math.Sqrt(t1 * t2); if (t < .5) return 0;
        double a = want.A.Length == 0 || f.A.Length == 0 ? .75 : Math.Max(Share(want.A, f.All), Share(f.A, want.All)), s = t * (.60 + .40 * a); bool timed = length > 0 && seconds > 0; double d = Math.Abs(length - seconds);
        if (timed && d <= 2.5) s += (1 - s) * (a > .3 ? .5 : .25); else if (timed && d > 20) s *= Math.Max(.5, 1 - (d - 20) * .004); if (!want.Kinds.SetEquals(f.Kinds)) s *= .74; bool n1 = want.Counts(f), n2 = f.Counts(want); if (n1 && n2) s *= .5; else if ((n1 || n2) && !typing) s *= .78; return s;
    }
}

/// <summary>The folder of the downloads: what lies in it, what of it is the song somebody asks for, and how to be rid of it.</summary>
public static class Shelf {
    public const double Maybe = .62, Sure = .80; public const string Recorded = "Recorded with Raden";
    static volatile Thing[] _all = Array.Empty<Thing>(); public static Thing[] All => _all; static int _version; public static int Version => Volatile.Read(ref _version); static readonly ConcurrentDictionary<string, Thing> _known = new(); static readonly object _lk = new(); static bool _busy, _again; public static bool Busy { get { lock (_lk) return _busy; } }
    /// <summary>Looks through the folder in the background. The names are there at once, lengths and tags a moment later.</summary>
    public static void Look() { lock (_lk) { if (_busy) { _again = true; return; } _busy = true; } new Thread(() => { for (; ; ) { try { Scan(); } catch (Exception e) { Log.Write("downloads: " + e); } lock (_lk) { if (!_again) { _busy = false; Interlocked.Increment(ref _version); return; } _again = false; } } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "downloads" }.Start(); }
    static void Show(List<Thing> o) { _all = o.OrderByDescending(t => t.Made).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToArray(); Interlocked.Increment(ref _version); }
    static void Scan() {
        var o = new List<Thing>(); string root = Path.GetFullPath(Folders.Raden); Walk(new DirectoryInfo(root), "", 0, o); var played = Library.Files(); var known = Library.Known(); var exact = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); foreach (var (file, _, sec) in played) exact[file] = sec; foreach (var (file, name, sec) in played) { if (file.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) || !File.Exists(file)) continue; try { var t = One(new FileInfo(file), Path.GetFileName(Path.GetDirectoryName(file))); t.Away = true; if (t.Seconds == 0) t.Seconds = sec; if (t.Title == "") Names(t, name); if (t.Kind is Stuff.Song or Stuff.Video) o.Add(t); } catch { } }
        void Exact() { foreach (var t in o) { if (exact.TryGetValue(t.File, out double sec) && sec > 0) t.Seconds = sec; if (known.TryGetValue(t.File, out var q)) (t.Bpm, t.Scale, t.Split) = q; else (t.Bpm, t.Scale, t.Split) = (0, "", 0); } } /* Windows only guesses the length of some MP3 files */
        Exact(); Show(o); if (o.All(t => t.Read || t.Folder)) return; int n = 0; foreach (var t in o) if (!t.Read && !t.Folder) { Tell(t).Wait(8000); t.Read = true; if (++n % 40 == 0) { Exact(); Show(o); } } Exact(); Show(o);
    }
    static bool Hidden(FileSystemInfo f) => (f.Attributes & (System.IO.FileAttributes.Hidden | System.IO.FileAttributes.System | System.IO.FileAttributes.ReparsePoint)) != 0 || f.Name.StartsWith('.');
    static void Walk(DirectoryInfo d, string where, int deep, List<Thing> o) {
        foreach (var f in d.EnumerateFiles()) { if (o.Count > 5000) return; if (Hidden(f) || f.Name.StartsWith('~') || f.Extension.ToLowerInvariant() is ".tags" or ".tmp" or ".new" or ".part" or ".ini") continue; o.Add(One(f, where)); }
        foreach (var s in d.EnumerateDirectories()) { if (Hidden(s) || deep == 0 && s.Name.Equals("Library", StringComparison.OrdinalIgnoreCase) || Same(s.FullName, Library.Root)) continue; try { if (Parts(s) is { } p) o.Add(p); else if (deep < 3) Walk(s, where == "" ? s.Name : where + "\\" + s.Name, deep + 1, o); } catch (Exception e) when (e is UnauthorizedAccessException or IOException) { } }
    }
    public static bool Same(string a, string b) => Path.GetFullPath(a).TrimEnd('\\').Equals(Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    static string Low(FileSystemInfo f) => f.Extension.TrimStart('.').ToLowerInvariant();
    static Thing One(FileInfo f, string where) {
        string key = f.FullName + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks; if (_known.TryGetValue(key, out var k)) { k.Away = false; return k; } string e = Low(f); var t = new Thing { File = f.FullName, Name = Path.GetFileNameWithoutExtension(f.Name), Where = where, Size = f.Length, Made = f.CreationTime < f.LastWriteTime ? f.CreationTime : f.LastWriteTime }; // new details do not make a song new
        t.Kind = Player.VideoExt.Contains(e) ? Stuff.Video : Player.AudioExt.Contains(e) ? Stuff.Song : e is "mid" or "midi" ? Stuff.Notes : Stuff.Other; if (t.Kind is Stuff.Notes or Stuff.Other) t.Read = true; Sort(t); return _known[key] = t;
    }
    /// <summary>A folder that Raden has filled with the instruments of a song, or null.</summary>
    static Thing Parts(DirectoryInfo d) { var fs = d.EnumerateFiles().Where(f => !Hidden(f)).Take(200).ToArray(); var au = fs.Where(f => Player.AudioExt.Contains(Low(f))).ToArray(); int n = au.Count(f => Tail(Path.GetFileNameWithoutExtension(f.Name)) is { } q && IsPart(q)); if (n == 0 || n < au.Length || d.EnumerateDirectories().Any()) return null; bool mid = fs.Any(f => Low(f) == "mid"); return new Thing { File = d.FullName, Name = d.Name, Kind = Stuff.Parts, Folder = true, Count = n, Written = mid, Strange = fs.Length - n - fs.Count(f => Low(f) == "mid"), Size = fs.Sum(f => f.Length), Made = fs.Max(f => f.LastWriteTime) }; }

    // ---- which kind it is: by what stands in the last brackets of the name, and by the note that Raden leaves in its files
    static readonly string[] Inst = new[] { "vocals", "strings", "wind", "piano", "keys", "guitar", "ac_guitar", "e_guitar", "sitar", "pitched_perc", "other", "bass", "drums", "" }.Select(k => new Part(k).Name.ToLowerInvariant()).ToArray();
    /// <summary>The title, and for a changed song or a single instrument also what stands behind it in the name of the file.</summary>
    public static string Called(Thing t) { if (t.Title == "") return t.Name; string q = t.Kind is Stuff.Version or Stuff.Parts ? Tail(t.Name) : null; return q is { Length: > 0 } && !t.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ? $"{t.Title} ({q})" : t.Title; }
    static string Tail(string n) { n = Regex.Replace(n, @" \(\d{1,2}\)$", ""); int b = n.LastIndexOf('('); return b > 0 && n.EndsWith(')') ? n[(b + 1)..^1] : null; } static bool IsPart(string q) => Inst.Contains(q.ToLowerInvariant());
    /// <summary>"+2, 1.10x", "without voice and drums", "0.42-1.10": what Raden adds to the name of a changed song.</summary>
    static bool IsChange(string q) { q = q.ToLowerInvariant(); if (q.StartsWith("own mix")) q = q[7..]; bool mix = q.StartsWith("without ") || q.StartsWith("only "); if (mix) q = q[(q.IndexOf(' ') + 1)..]; return q.Split(new[] { ", ", " and " }, StringSplitOptions.RemoveEmptyEntries).All(w => mix && Inst.Contains(w) || Regex.IsMatch(w, @"^([+-]\d{1,2}|\d\.\d\dx|\d+(\.\d+)+-\d+(\.\d+)+)$")); }
    static void Sort(Thing t) { if (t.Kind is Stuff.Notes or Stuff.Other) return; string q = Tail(t.Name); if (t.Note.StartsWith(Recorded) || t.Url == "" && Regex.IsMatch(t.Name, @"^Recording \d{4}-\d\d-\d\d")) t.Kind = Stuff.Recording; else if (t.Url == "" && q is { Length: > 0 }) t.Kind = IsPart(q) ? Stuff.Parts : IsChange(q) ? Stuff.Version : t.Kind; }
    static async Task Tell(Thing t) {
        try { var f = await StorageFile.GetFileFromPathAsync(t.File); var p = await f.Properties.RetrievePropertiesAsync(new[] { "System.Title", "System.Music.Artist", "System.Media.Duration", "System.Comment" }); string S(string k) => p.TryGetValue(k, out var v) ? v is string[] a ? string.Join(", ", a) : v as string ?? "" : ""; string note = S("System.Comment").Trim(); if (p.TryGetValue("System.Media.Duration", out var d) && d is ulong ticks) t.Seconds = ticks / 1e7; t.Note = note; if (Regex.Match(note, @"^From (https?://\S+)$") is { Success: true } m) t.Url = m.Groups[1].Value; t.Artist = S("System.Music.Artist").Trim(); t.Title = S("System.Title").Trim(); if (t.Title == "" || t.Note == "") try { var own = Retag.ReadNow(t.File); if (t.Title == "") { t.Title = own["TITLE"]; if (t.Artist == "") t.Artist = own["ARTIST"]; } if (t.Note == "" && own["COMMENT"] is { Length: > 0 } note2) { t.Note = note2; if (Regex.Match(note2, @"^From (https?://\S+)$") is { Success: true } m2) t.Url = m2.Groups[1].Value; } } catch (Exception e) { Log.Write("details: " + e.Message); } t.Ws = null; if (t.Kind != Stuff.Video && t.Kind != Stuff.Notes) t.Kind = Stuff.Song; Sort(t); } catch (Exception e) { Log.Write($"downloads: {e.Message}"); }
    }
    static void Names(Thing t, string name) { var n = Finder.Names(name, ""); t.Title = n.Title; t.Artist = n.Artist; t.Ws = null; }

    // ---- is this song here already?
    /// <summary>The things that fit, the best ones first. A link that a file came from is as good as the song itself.</summary>
    public static List<(Thing t, double like)> Find(Song want, string url = null, bool typing = false, bool video = false) {
        var o = new List<(Thing, double)>(); if (want == null && string.IsNullOrEmpty(url)) return o; var w = want == null ? null : new Words(want.Title, want.Artist); if (w != null && w.T.Sum(x => x.Length) < (w.T.Any(x => x[0] > 0x2E80) ? 2 : 3)) w = null;
        foreach (var t in _all) { if (t.Kind is not (Stuff.Song or Stuff.Video or Stuff.Recording)) continue; double s = !string.IsNullOrEmpty(url) && t.Url == url ? 1 : 0; if (s == 0 && w != null) { t.Ws ??= Both(t); foreach (var q in t.Ws) s = Math.Max(s, Words.Like(w, want.Length, q, t.Seconds, typing)); } if (s >= Maybe) o.Add((t, s)); }
        return o.OrderByDescending(x => x.Item2 >= Sure).ThenByDescending(x => Math.Round(x.Item2, 1)).ThenBy(x => x.Item1.Away).ThenByDescending(x => x.Item1.Kind == Stuff.Video == video).ThenByDescending(x => x.Item1.Made).ToList();
    }
    /// <summary>The same song once more, as a sound file beside a video for example.</summary>
    public static bool Twins(Thing a, Thing b) { a.Ws ??= Both(a); b.Ws ??= Both(b); return a.Ws.Any(x => b.Ws.Any(y => Words.Like(x, 0, y, 0) >= .9)); }
    /// <summary>A file may have been renamed, or its tags may be poor: the name and the tags each have a chance.</summary>
    static Words[] Both(Thing t) { var n = Finder.Names(Regex.Replace(t.Name, @" \(\d{1,2}\)$", "").Replace('_', ' '), ""); var o = new List<Words> { new(n.Title, n.Artist) }; if (t.Title != "") o.Add(new(t.Title, t.Artist)); return o.ToArray(); }

    // ---- pictures
    static readonly ConcurrentDictionary<string, (byte[] px, int w, int h)> _covers = new(); static readonly SemaphoreSlim _few = new(2, 2);
    /// <summary>The cover of a song or a picture of a video, as soon as it is there: false until then, and no picture when it has none.</summary>
    public static bool Cover(Thing t, out (byte[] px, int w, int h) c) {
        if (_covers.TryGetValue(t.File, out c)) return c.px != null; if (!t.Plays || !_covers.TryAdd(t.File, default)) return false; _ = Task.Run(async () => { await _few.WaitAsync(); try { var f = await StorageFile.GetFileFromPathAsync(t.File); using var m = new MemoryStream(); byte[] own = null; try { own = Retag.ReadNow(t.File).Cover is { Mime: "image/jpeg" or "image/png" } c0 ? c0.Data : null; } catch (Exception e) { Log.Write("details: " + e.Message); } if (own != null) m.Write(own); else { using var th = await f.GetThumbnailAsync(t.Kind == Stuff.Video ? ThumbnailMode.VideosView : ThumbnailMode.MusicView, 128); if (th == null || th.Type != ThumbnailType.Image) return; await th.AsStreamForRead().CopyToAsync(m); } m.Position = 0; using var big = new Bitmap(m); int most = Math.Max(big.Width, big.Height); using var b = most <= 160 ? new Bitmap(big) : new Bitmap(big, new Size(Math.Max(1, big.Width * 128 / most), Math.Max(1, big.Height * 128 / most))); var px = Gfx.Gpu.Pixels(b); for (int i = 0; i < px.Length; i += 4) { (px[i], px[i + 2]) = (px[i + 2], px[i]); px[i + 3] = 255; } _covers[t.File] = (px, b.Width, b.Height); } catch (Exception e) { Log.Write("cover of a file: " + e.Message); } finally { _few.Release(); } }); return false;
    }
    public static void DropCovers() => _covers.Clear();
    /// <summary>A file has new details: everything known about it is asked for again.</summary>
    public static void Forget(string file) { foreach (var k in _covers.Keys.Where(k => Same(k, file)).ToArray()) _covers.TryRemove(k, out _); }

    // ---- away with it
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct FileOp { public nint Wnd; public uint What; public string From, To; public ushort Flags; public int Stopped; public nint Map; public string Title; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int SHFileOperation(ref FileOp op);
    /// <summary>Puts files and folders into the recycle bin. Where a disk has none, Windows asks before it deletes for good. Returns how many are still there.</summary>
    public static int Bin(IEnumerable<Thing> ts, nint wnd) {
        string root = Path.GetFullPath(Folders.Raden).TrimEnd('\\') + "\\"; int left = 0; foreach (var t in ts) { string p = Path.GetFullPath(t.File); bool There() => t.Folder ? Directory.Exists(p) : File.Exists(p); if (t.Away || !p.StartsWith(root, StringComparison.OrdinalIgnoreCase) || p.Length <= root.Length) { left++; continue; } for (int i = 0; i < 6 && There(); i++) { if (i > 0) Thread.Sleep(250); var op = new FileOp { Wnd = wnd, What = 3, From = p + "\0\0", Flags = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000 }; int r = SHFileOperation(ref op); if (r != 0) Log.Write($"recycle bin: {r:X}"); if (op.Stopped != 0) break; } if (There()) left++; } return left;
    }
}
