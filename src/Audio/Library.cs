using System.Text.Json;
namespace Raden.Audio;

/// <summary>One song Raden remembers, as the list of kept songs shows it.</summary>
public sealed record Kept(string Dir, string Key, string Name, double Seconds, long Size, long Parts, bool Quick, bool Fine, string File, DateTime Used, string ByQuick = "", string ByFine = "") { public bool Playable => File != "" && System.IO.File.Exists(File); }

/// <summary>What Raden has found out about songs, in ordinary folders under Downloads\Raden\Library: beats, chords, key and mood, and the instruments of split songs as FLAC files. A song is known by its sound, so it may be renamed, moved or given other tags.</summary>
public static class Library {
    static string _root; /// <summary>Another place than the usual one, for tests; the work in progress goes there as well.</summary>
    public static string Root { get => _root ?? Path.Combine(Folders.Raden, "Library"); set => _root = value; } public static string Work => _root != null ? Path.Combine(_root, "work") : Path.Combine(Log.Dir, "parts");
    public const string Info = "song.json"; const int Version = 1; static readonly object _lk = new(); static string Mark(string key) => $"[{key[..12]}]"; const string NoName = "Song";

    /// <summary>The folder of a song, or null.</summary>
    public static string Find(string key) { try { var r = Root; return Directory.Exists(r) ? Directory.EnumerateDirectories(r).FirstOrDefault(d => d.EndsWith(Mark(key), StringComparison.OrdinalIgnoreCase)) : null; } catch { return null; } }
    /// <summary>The folder of a song, made when it is not there. A folder that had to do without a name gets it now.</summary>
    public static string Make(string key, string name) {
        lock (_lk) { name = Folders.Clean(name ?? "").Replace('[', '(').Replace(']', ')'); if (name.Length > 90) name = name[..90].Trim(' ', '.'); if (name == "") name = NoName; string d = Find(key), to = Path.Combine(Root, $"{name} {Mark(key)}"); if (d == null) { Directory.CreateDirectory(to); return to; } if (name != NoName && Path.GetFileName(d) == $"{NoName} {Mark(key)}") try { Directory.Move(d, to); return to; } catch (Exception e) { Log.Write("library: " + e.Message); } return d; }
    }

    // ---- beats, chords, key, mood
    /// <summary>What is known about a song from last time.</summary>
    public static bool Load(string key, out SongMap map, out double[] mood) {
        map = null; mood = null; try {
            string d = Find(key), f = d == null ? null : Path.Combine(d, Info); if (f == null || !File.Exists(f)) return false; using var j = JsonDocument.Parse(File.ReadAllBytes(f)); var r = j.RootElement; if (r.GetProperty("version").GetInt32() != Version || r.GetProperty("key").GetString() != key || !r.TryGetProperty("music", out var m) || m.GetProperty("made").GetInt32() != SongMap.Made) return false;
            map = SongMap.Read(m); if (r.TryGetProperty("mood", out var q)) mood = q.EnumerateArray().Select(x => x.GetDouble()).ToArray(); return true;
        } catch (Exception e) { Log.Write("library: " + e.Message); map = null; mood = null; return false; }
    }
    public static void Save(string key, string title, string artist, string file, double seconds, SongMap map, double[] mood) {
        try {
            string d = Make(key, artist != "" ? artist + " - " + title : title), f = Path.Combine(d, Info), t = f + ".new"; lock (_lk) { using (var s = File.Create(t)) using (var w = new Utf8JsonWriter(s, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })) {
                w.WriteStartObject(); w.WriteString("about", "Kept by Raden, so that this song is ready at once the next time. This folder may be deleted at any time."); w.WriteNumber("version", Version); w.WriteString("key", key); w.WriteString("title", title); w.WriteString("artist", artist); w.WriteNumber("seconds", Math.Round(seconds, 2)); w.WriteString("file", file); if (map != null) { w.WritePropertyName("music"); map.Write(w); } if (mood != null) { w.WriteStartArray("mood"); foreach (double x in mood) w.WriteNumberValue(Math.Round(x, 6)); w.WriteEndArray(); } w.WriteEndObject(); } File.Move(t, f, true); }
        } catch (Exception e) { Log.Write("library: " + e.Message); }
    }
    /// <summary>The song has been played again, perhaps from another place.</summary>
    public static void Touch(string key, string title, string artist, string file) {
        try { string d = Make(key, artist != "" ? artist + " - " + title : title), f = Path.Combine(d, Info); lock (_lk) { if (!File.Exists(f)) return; string was; using (var j = JsonDocument.Parse(File.ReadAllBytes(f))) was = j.RootElement.TryGetProperty("file", out var x) ? x.GetString() : ""; if (was != file) { var n = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(f)); n["file"] = file; File.WriteAllText(f, n.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })); } else File.SetLastWriteTimeUtc(f, DateTime.UtcNow); } } catch (Exception e) { Log.Write("library: " + e.Message); }
    }

    // ---- the list of kept songs
    static long Weight(string dir) { try { return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); } catch { return 0; } }
    public static List<Kept> All() {
        var o = new List<Kept>(); try { if (!Directory.Exists(Root)) return o; foreach (var d in Directory.EnumerateDirectories(Root)) {
            string n = Path.GetFileName(d), key = "", name = n, file = ""; int b = n.LastIndexOf('['); if (b < 0 || !n.EndsWith(']') || n.Length - b != 14) continue; name = n[..b].Trim(); double sec = 0; string f = Path.Combine(d, Info); DateTime used = Directory.GetLastWriteTimeUtc(d); if (File.Exists(f)) try { used = File.GetLastWriteTimeUtc(f); using var j = JsonDocument.Parse(File.ReadAllBytes(f)); var r = j.RootElement; key = r.GetProperty("key").GetString(); sec = r.GetProperty("seconds").GetDouble(); file = r.TryGetProperty("file", out var x) ? x.GetString() ?? "" : ""; } catch { }
            string q = Path.Combine(d, PartSet.Sub(false)), p = Path.Combine(d, PartSet.Sub(true)); long parts = Weight(q) + Weight(p); o.Add(new(d, key == "" ? n[(b + 1)..^1] : key, name, sec, Weight(d), parts, PartSet.Whole(q), PartSet.Whole(p), file, used, PartSet.MadeIn(q), PartSet.MadeIn(p))); } } catch (Exception e) { Log.Write("library: " + e.Message); } o.Sort((a, b) => b.Used.CompareTo(a.Used)); return o;
    }
    static readonly Dictionary<string, (DateTime at, string file, string name, double sec)> _files = new();
    /// <summary>Where the songs lay that have been played before, with their names and lengths.</summary>
    public static List<(string file, string name, double sec)> Files() {
        var o = new List<(string, string, double)>(); try { if (!Directory.Exists(Root)) return o; foreach (var d in Directory.EnumerateDirectories(Root)) { string f = Path.Combine(d, Info); if (!File.Exists(f)) continue; try { var at = File.GetLastWriteTimeUtc(f); if (!_files.TryGetValue(f, out var k) || k.at != at) { using var j = JsonDocument.Parse(File.ReadAllBytes(f)); var r = j.RootElement; string S(string n) => r.TryGetProperty(n, out var x) ? x.GetString() ?? "" : ""; k = _files[f] = (at, S("file"), S("artist") != "" ? S("artist") + " - " + S("title") : S("title"), r.GetProperty("seconds").GetDouble()); } if (k.file != "") o.Add((k.file, k.name, k.sec)); } catch { } } } catch (Exception e) { Log.Write("library: " + e.Message); } return o;
    }
    static readonly Dictionary<string, (DateTime at, string file, double bpm, string scale)> _heard = new();
    /// <summary>What has been heard in the songs that were played before, by their files: beats a minute, key, and whether their instruments are there.</summary>
    public static Dictionary<string, (double bpm, string scale, int split)> Known() {
        var o = new Dictionary<string, (double, string, int)>(StringComparer.OrdinalIgnoreCase); try { if (!Directory.Exists(Root)) return o; foreach (var d in Directory.EnumerateDirectories(Root)) { string f = Path.Combine(d, Info); if (!File.Exists(f)) continue; try {
            var at = File.GetLastWriteTimeUtc(f); if (!_heard.TryGetValue(f, out var k) || k.at != at) { using var j = JsonDocument.Parse(File.ReadAllBytes(f)); var r = j.RootElement; double bpm = 0; string scale = ""; if (r.TryGetProperty("music", out var m)) { scale = m.GetProperty("scale").GetString() ?? ""; var p = m.GetProperty("period").EnumerateArray().Select(x => x.GetDouble()).Where(x => x > .1).OrderBy(x => x).ToArray(); if (p.Length > 8) bpm = 60 / p[p.Length / 2]; } k = _heard[f] = (at, r.TryGetProperty("file", out var n) ? n.GetString() ?? "" : "", bpm, scale); }
            if (k.file != "") o[k.file] = (k.bpm, k.scale, PartSet.Whole(Path.Combine(d, PartSet.Sub(true))) ? 2 : PartSet.Whole(Path.Combine(d, PartSet.Sub(false))) ? 1 : 0); } catch { } } } catch (Exception e) { Log.Write("library: " + e.Message); } return o;
    }
    /// <summary>Room left on the disk of the library.</summary>
    public static long Free { get { try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Root))).AvailableFreeSpace; } catch { return -1; } } }
    /// <summary>Deletes what is kept of a song, or only its split instruments. The song file itself is somewhere else and is never touched.</summary>
    public static bool Remove(Kept k, bool onlyParts) { if (!Inside(k.Dir)) return false; try { if (onlyParts) { foreach (bool fine in new[] { false, true }) { var p = Path.Combine(k.Dir, PartSet.Sub(fine)); if (Directory.Exists(p)) Directory.Delete(p, true); } } else Directory.Delete(k.Dir, true); return true; } catch (Exception e) { Log.Write("library: " + e.Message); return false; } }
    static bool Inside(string d) { string r = Path.GetFullPath(Root).TrimEnd('\\') + "\\", p = Path.GetFullPath(d); return p.StartsWith(r, StringComparison.OrdinalIgnoreCase) && p.Length > r.Length && !p[r.Length..].Contains('\\') && Path.GetFileName(p).EndsWith(']'); }
}
