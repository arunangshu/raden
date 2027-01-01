using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using NAudio.MediaFoundation;
using NAudio.Wave;
using Raden.Net;
namespace Raden.Audio;

/// <summary>A picture as it lies in a file.</summary>
public sealed record Pic(byte[] Data, string Mime) {
    public static string Kind(byte[] b) => b is not { Length: > 16 } ? "" : b[0] == 0xFF && b[1] == 0xD8 ? "image/jpeg" : b[0] == 0x89 && b[1] == 0x50 ? "image/png" : b[0] == 'G' && b[1] == 'I' && b[2] == 'F' ? "image/gif" : b[0] == 'B' && b[1] == 'M' ? "image/bmp" : b[0] == 'R' && b[8] == 'W' && b[9] == 'E' ? "image/webp" : "";
    public static Pic Of(byte[] b) => b is { Length: > 16 } ? new(b, Kind(b) is { Length: > 0 } k ? k : "image/jpeg") : null;
    public string Ext => Mime switch { "image/png" => "png", "image/gif" => "gif", "image/bmp" => "bmp", "image/webp" => "webp", _ => "jpg" };
}

/// <summary>Something that cannot be done with a file, in words for the person in front of the screen.</summary>
public sealed class RetagError(string text) : Exception(text);

/// <summary>What a sound or video file tells about its music: words under the names below, and its cover.</summary>
public sealed class SongInfo {
    public sealed record Entry(string Key, string Value, bool Many = false);
    /// <summary>The kind of file, and why its words or its cover cannot be changed; empty when they can.</summary>
    public string Form = "", No = "", NoCover = ""; public readonly List<Entry> All = new(); public Pic Cover; /// <summary>Things only programs care about. They are kept, but not shown.</summary>
    public int Hidden;
    public string this[string key] => All.FirstOrDefault(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value ?? "";
    static readonly Regex Technical = new(@"^(replaygain|r128_|itun|musicbrainz|acoustid|accurate|major_brand|minor_version|compatible_brands|creation_time|encod|handler_name|wmfsdk|isvbr|wm/(media|uniq|encod|provider|wmcp|wmcollection|wmcontent)|device|tsse|tenc|tlen|tflt|tsiz|tden|tdtg|tdly|tmed|waveformat|cuesheet|\u00A9too|purd|apid|traktor|serato|energylevel|software$|duration$)", RegexOptions.IgnoreCase);
    internal void Add(string key, string value, bool many = false) { if (string.IsNullOrWhiteSpace(key) || value == null) return; value = value.Replace("\r\n", "\n").Replace('\r', '\n').Trim(' ', '\0', '\n', '\t'); if (Technical.IsMatch(key)) { Hidden++; return; } key = Array.Find(Retag.Main, k => k.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? key; int i = All.FindIndex(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase)); if (i < 0) All.Add(new(key, value, many)); else if (value != "" && !All[i].Value.Split("; ").Contains(value)) All[i] = new(All[i].Key, All[i].Value == "" ? value : All[i].Value + "; " + value, true); }
}

/// <summary>Changes title, artist, cover and the other details of a file that exists already. Only what is asked for changes: every other detail stays as it is, byte for byte, and so does the sound. The new file is written beside the old one, compared with it, and only then takes its place.</summary>
public static class Retag {
    public enum Kind { None, Mp3, Wav, Aiff, Flac, Ogg, Mp4, Wma, Ff }
    /// <summary>The details everybody knows. A file may have more.</summary>
    public static readonly string[] Main = { "TITLE", "ARTIST", "ALBUM", "ALBUMARTIST", "TRACK", "DISC", "YEAR", "GENRE", "COMPOSER", "COMMENT" };
    const string Odd = "This file is built in an unusual way, so Raden leaves it as it is.";

    // ---- numbers in files
    internal static uint U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at)); internal static uint L32(byte[] b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at)); internal static int L16(byte[] b, int at) => b[at] | b[at + 1] << 8; internal static long L64(byte[] b, int at) => BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(at));
    internal static byte[] Be(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, v); return b; } internal static byte[] Le(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); return b; } internal static byte[] Le2(int v) => new[] { (byte)v, (byte)(v >> 8) };
    internal static byte[] Join(params byte[][] p) { var o = new byte[p.Sum(x => x.Length)]; int at = 0; foreach (var x in p) { x.CopyTo(o, at); at += x.Length; } return o; } internal static string Lat(byte[] b, int at, int n) => Encoding.Latin1.GetString(b, at, n); internal static byte[] Lat(string s) => Encoding.Latin1.GetBytes(s);
    static byte[] Take(Stream s, long n) { if (n < 0 || n > 512 << 20 || s.Position + n > s.Length) throw new RetagError(Odd); var b = new byte[n]; s.ReadExactly(b); return b; }
    static void Copy(Stream s, Stream d, long at, long n) { s.Position = at; var b = new byte[1 << 18]; while (n > 0) { int k = s.Read(b, 0, (int)Math.Min(n, b.Length)); if (k <= 0) throw new EndOfStreamException(); d.Write(b, 0, k); n -= k; } }
    static FileStream Look(string file) => new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);

    /// <summary>The kind of file, told by what is in it and not by its name.</summary>
    public static Kind Of(string file, out string form) {
        string ext = Path.GetExtension(file).TrimStart('.').ToLowerInvariant(); form = ext.ToUpperInvariant(); using var s = Look(file); var h = new byte[16]; if (s.ReadAtLeast(h, 16, false) < 16) return Kind.None; string a = Lat(h, 0, 4), c = Lat(h, 8, 4), b = Lat(h, 4, 4);
        if (a == "fLaC") return Kind.Flac; if (a == "OggS") return Kind.Ogg; if (a == "RIFF" && c == "WAVE") return Kind.Wav; if (a == "RIFF" && c == "AVI ") return Kind.Ff; if (a == "FORM" && c is "AIFF" or "AIFC") return Kind.Aiff; if (b is "ftyp" or "moov" or "mdat" or "wide" or "free" or "skip") return Kind.Mp4; if (U32(h, 0) == 0x1A45DFA3) return Kind.Ff; if (h.AsSpan().SequenceEqual(AsfHead)) return Kind.Wma;
        if (ext is "mp3" or "mp2" or "mpga") { long at = a.StartsWith("ID3") ? Id3.Length(h) : 0; if (at > 0 && at + 4 < s.Length) { s.Position = at; var q = new byte[4]; s.ReadExactly(q); if (Lat(q, 0, 4) == "fLaC") return Kind.None; } return at > 0 || h[0] == 0xFF && (h[1] & 0xE0) == 0xE0 ? Kind.Mp3 : Kind.None; } return Kind.None;
    }

    // ---- reading
    /// <summary>Reads the details. For Matroska and AVI this needs ffmpeg, which is fetched when <paramref name="fetch"/> says so and it is not there.</summary>
    public static async Task<SongInfo> Read(string file, bool fetch = false, Action<string, float> tell = null, CancellationToken ct = default) { var k = Of(file, out var form); if (k != Kind.Ff) return ReadNow(file); if (!fetch && !Tools.HasFfmpeg) return new SongInfo { Form = form, No = "later" }; return await FfRead(await Tools.Ffmpeg(tell, ct), file, form, ct); }
    /// <summary>The same at once, for all kinds of files that Raden reads by itself.</summary>
    public static SongInfo ReadNow(string file) {
        var k = Of(file, out var form); var o = new SongInfo { Form = form }; if (k is Kind.None or Kind.Ff) { o.No = k == Kind.Ff ? "later" : form is "AAC" or "AC3" or "AMR" ? $"An {form} file has no place for a title or a cover. MP3, M4A, FLAC and most others do." : $"Raden can't change the details of this kind of file ({form})."; o.NoCover = o.No; return o; }
        using var s = Look(file); switch (k) {
            case Kind.Mp3: { var (tag, _, v1) = Mp3Parts(s); if (tag > 0) { s.Position = 0; Id3.Parse(Take(s, tag), false).Read(o); } if (v1 != null && o.All.Count == 0) V1Read(v1, o); break; }
            case Kind.Wav or Kind.Aiff: { foreach (var c in Chunks(s, k == Kind.Wav)) if (c.id.ToUpperInvariant() == "ID3 ") { s.Position = c.at + 8; Id3.Parse(Take(s, c.n), false).Read(o); } foreach (var c in Chunks(s, k == Kind.Wav)) if (k == Kind.Wav && c.id == "LIST" && c.n >= 4) { s.Position = c.at + 8; var b = Take(s, c.n); if (Lat(b, 0, 4) == "INFO") foreach (var (id, v) in InfoList(b)) if (InfoKeys.TryGetValue(id, out var key) && o[key] == "") o.Add(key, v); } else if (k == Kind.Aiff && AiffKeys.TryGetValue(c.id, out var key2) && o[key2] == "") { s.Position = c.at + 8; o.Add(key2, Encoding.Latin1.GetString(Take(s, c.n))); } break; }
            case Kind.Flac: { foreach (var (type, b) in Blocks(s)) if (type == 4) Vorb.Parse(b, 0).Read(o); else if (type == 6 && Vorb.Picture(b) is { } q && (o.Cover == null || q.front && !_front(o))) { o.Cover = q.pic; _fronts.AddOrUpdate(o, q.front); } break; }
            case Kind.Ogg: { var (pk, _, _, _) = OggHead(s); Vorb.Parse(pk[0], Skip(pk[0])).Read(o); break; }
            case Kind.Mp4: { var top = Boxes(s); var mv = top.FirstOrDefault(b => b.id == "moov"); if (mv.id == null) throw new RetagError(Odd); s.Position = mv.at; new Ilst(Take(s, mv.n)).Read(o); break; }
            case Kind.Wma: new Asf(s).Read(o); break;
        }
        return o;
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SongInfo, object> _fronts = new(); static bool _front(SongInfo o) => _fronts.TryGetValue(o, out var f) && f is true;

    // ---- writing
    /// <summary>Changes the words in <paramref name="text"/> (an empty one is taken out) and, when there is one, the cover. <paramref name="free"/> is called just before the new file takes the place of the old one.</summary>
    public static async Task Write(string file, IReadOnlyDictionary<string, string> text, Pic cover, Func<Task> free = null, Action<string, float> tell = null, CancellationToken ct = default) {
        var was = new FileInfo(file); if (!was.Exists) throw new RetagError("The file is not there any more."); if (was.IsReadOnly) throw new RetagError("This file is write-protected. You can change that in its properties in Windows."); long size = was.Length; var time = was.LastWriteTimeUtc; var kind = Of(file, out var form); if (kind == Kind.None) throw new RetagError($"Raden can't change the details of this kind of file ({form}).");
        try { if (new DriveInfo(Path.GetPathRoot(was.FullName)).AvailableFreeSpace < size + (cover?.Data.Length ?? 0) + (64 << 20)) throw new RetagError("There is not enough free space on this disk."); } catch (ArgumentException) { } // a folder of the network has no letter
        string id = Guid.NewGuid().ToString("N")[..10], ext = was.Extension, neu = Path.Combine(was.DirectoryName, $"~{id}{ext}"), old = Path.Combine(was.DirectoryName, $"~{id}.old{ext}"); var before = await Read(file, true, tell, ct);
        try {
            tell?.Invoke("Writing", -1); if (kind == Kind.Ff) await FfWrite(await Tools.Ffmpeg(tell, ct), file, neu, before, text, cover, ct); else { using var s = Look(file); using var d = new FileStream(neu, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 1 << 18); Build(kind, s, d, text, cover); d.Flush(true); } ct.ThrowIfCancellationRequested();
            tell?.Invoke("Checking", -1); await Check(kind, file, neu, before, text, cover, ct); if (free != null) await free(); was.Refresh(); if (!was.Exists) throw new RetagError("The file is not there any more."); if (was.Length != size || was.LastWriteTimeUtc != time) throw new RetagError("Another program has changed this file in the meantime. Please try again."); await Swap(file, neu, old);
        } catch (UnauthorizedAccessException) { throw new RetagError("Windows does not let Raden change files in this folder."); } catch (IOException e) when ((uint)e.HResult is 0x80070020 or 0x80070021) { throw new RetagError("Another program is using this file. Close it there and try again."); } catch (IOException e) when ((uint)e.HResult is 0x80070070 or 0x80070027) { throw new RetagError("There is not enough free space on this disk."); } catch (Exception e) when (e is IndexOutOfRangeException or ArgumentOutOfRangeException or EndOfStreamException or InvalidDataException or OverflowException or InvalidOperationException) { Log.Write("details: " + e); throw new RetagError(Odd); }
        finally { for (int i = 0; i < 6 && File.Exists(neu); i++) try { File.Delete(neu); } catch { Thread.Sleep(100); } }
    }
    /// <summary>The new file takes the place of the old one. Virus scanners and previews hold files for moments, so it tries for a while; the old file is only deleted when the new one is in its place.</summary>
    static async Task Swap(string file, string neu, string old) {
        try { for (int i = 0; ; i++) try { try { File.Replace(neu, file, old, true); } catch (IOException e) when ((uint)e.HResult is 0x80070001 or 0x80070032 or 0x80070078) { /* a disk that cannot do this in one step */ File.Move(file, old); try { File.Move(neu, file); } catch { File.Move(old, file); throw; } } break; } catch (Exception e) when (e is IOException or UnauthorizedAccessException && i < 24 && File.Exists(neu)) { Back(file, old); await Task.Delay(150); } }
        finally { Back(file, old); } // whatever happened, the song is there under its own name
        for (int i = 0; i < 20 && File.Exists(old) && File.Exists(file); i++) try { File.Delete(old); } catch { await Task.Delay(150); }
    }

    static void Back(string file, string old) {
        for (int i = 0; i < 20 && !File.Exists(file) && File.Exists(old); i++) try { File.Move(old, file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
        if (!File.Exists(file) && File.Exists(old)) { Log.Write("details: the old file could not get its name back, it is " + old); throw new RetagError($"Windows stopped halfway. Your song is safe, but it is now called {Path.GetFileName(old)} in the same folder."); }
    }

    static void Build(Kind k, Stream s, Stream d, IReadOnlyDictionary<string, string> t, Pic c) {
        switch (k) {
            case Kind.Mp3: { var (tag, end, v1) = Mp3Parts(s); s.Position = 0; var id = tag > 0 ? Id3.Parse(Take(s, tag), true) : new Id3(); id.Edit(t, c); d.Write(id.Bytes(1024)); Copy(s, d, tag, end - tag); if (v1 != null) { V1Edit(v1, t); d.Write(v1); } break; }
            case Kind.Wav or Kind.Aiff: {
                bool wav = k == Kind.Wav; var cs = Chunks(s, wav); s.Position = 0; d.Write(Take(s, 12)); bool tag = false, info = false; byte[] N(int n) => wav ? Le((uint)n) : Be((uint)n); void Put(string id, byte[] b) { d.Write(Lat(id)); d.Write(N(b.Length)); d.Write(b); if ((b.Length & 1) == 1) d.WriteByte(0); }
                foreach (var q in cs) { s.Position = q.at + 8; if (q.id.ToUpperInvariant() == "ID3 ") { var id = Id3.Parse(Take(s, q.n), true); if (!tag) { id.Edit(t, c); tag = true; } Put(q.id, id.Bytes(0)); continue; } if (wav && q.id == "LIST" && q.n >= 4) { var b = Take(s, q.n); if (Lat(b, 0, 4) == "INFO") { Put("LIST", InfoEdit(b, t)); info = true; continue; } s.Position = q.at + 8; } if (!wav && AiffKeys.TryGetValue(q.id, out var key) && t.TryGetValue(key, out var v)) { if (v != "" && v.All(x => x < 256)) Put(q.id, Lat(v)); continue; } d.Write(Lat(q.id)); d.Write(wav ? Le((uint)q.n) : Be((uint)q.n)); Copy(s, d, q.at + 8, q.n); if ((q.n & 1) == 1) d.WriteByte(0); }
                if (wav && !info) { var b = InfoEdit(Lat("INFO"), t); if (b.Length > 4) Put("LIST", b); } if (!tag) { var id = new Id3(); id.Edit(t, c); Put(wav ? "id3 " : "ID3 ", id.Bytes(0)); } if (d.Length - 8 > uint.MaxValue) throw new RetagError("This file is too large for that."); d.Position = 4; d.Write(wav ? Le((uint)(d.Length - 8)) : Be((uint)(d.Length - 8))); break; }
            case Kind.Flac: {
                var l = Blocks(s); long at = s.Position; int vc = l.FindIndex(b => b.type == 4); var v = vc >= 0 ? Vorb.Parse(l[vc].b, 0) : new Vorb(); v.Edit(t, null); var nb = (4, v.Bytes()); if (vc >= 0) l[vc] = nb; else l.Insert(1, nb);
                if (c != null) { int pi = l.FindIndex(b => b.type == 6 && Vorb.Picture(b.b) is { front: true }); if (pi < 0) pi = l.FindIndex(b => b.type == 6); var p = (6, Vorb.Picture(c)); if (pi >= 0) l[pi] = p; else l.Add(p); }
                d.Write("fLaC"u8); for (int i = 0; i < l.Count; i++) { if (l[i].b.Length > 0xFFFFFF) throw new RetagError("That is too much for this kind of file."); d.Write(Be((uint)((i == l.Count - 1 ? 128 : 0) | l[i].type) << 24 | (uint)l[i].b.Length)); d.Write(l[i].b); } Copy(s, d, at, s.Length - at); break; }
            case Kind.Ogg: OggBuild(s, d, t, c); break;
            case Kind.Mp4: Mp4Build(s, d, t, c); break;
            case Kind.Wma: { var a = new Asf(s); a.Edit(t, c); a.Save(s, d); break; }
        }
    }

    // ---- is the new file as good as the old one?
    static string Norm(string s) => string.Join("; ", s.Replace("\r", "").Split(';').Select(x => x.Trim()).Where(x => x != ""));
    static async Task Check(Kind k, string file, string neu, SongInfo was, IReadOnlyDictionary<string, string> t, Pic c, CancellationToken ct) {
        var now = k == Kind.Ff ? await FfRead(await Tools.Ffmpeg(null, ct), neu, was.Form, ct) : ReadNow(neu);
        string Now(string key) { if (k != Kind.Ff || now[key] != "") return now[key]; return now.All.FirstOrDefault(e => Plain(e.Key) == Plain(key))?.Value ?? ""; } // Matroska writes MY_OWN for "My own"
        foreach (var (key, v) in t) { string a = Norm(Now(key)), b = Norm(v); if (a != b && !(key == "YEAR" && a.Length >= 4 && b.StartsWith(a))) { Log.Write($"details: {key} is '{a}' and not '{b}'"); throw new RetagError($"This kind of file has no place for this: {Said(key)}."); } }
        foreach (var e in was.All) if (!t.Keys.Any(q => q.Equals(e.Key, StringComparison.OrdinalIgnoreCase) || k == Kind.Ff && Plain(q) == Plain(e.Key)) && now[e.Key] != e.Value) { Log.Write($"details: {e.Key} was '{e.Value}' and is '{now[e.Key]}'"); throw new RetagError(Odd); }
        var pic = c ?? was.Cover; if (pic != null && (now.Cover == null || !now.Cover.Data.AsSpan().SequenceEqual(pic.Data)) || pic == null && now.Cover != null) { Log.Write("details: the cover is not the one it should be"); throw new RetagError(c != null ? "This kind of file has no place for a cover." : Odd); }
        bool same; if (k == Kind.Ff) { string ff = await Tools.Ffmpeg(null, ct); var h = await Task.WhenAll(FfHash(ff, file, ct), FfHash(ff, neu, ct)); same = h[0] != "" && h[0] == h[1]; } else { using var a = Look(file); using var b = Look(neu); same = k == Kind.Ogg ? OggSame(a, b) : Same(a, Sound(k, a), b, Sound(k, b)) && (k != Kind.Mp4 || Mp4Same(a, b)); }
        if (!same) { Log.Write("details: the sound is not the same"); throw new RetagError(Odd); } var (ha, la) = Hear(file); var (hb, lb) = Hear(neu); if (ha != null && (hb == null || !ha.AsSpan().SequenceEqual(hb) || k != Kind.Mp3 && Math.Abs(la - lb) > .12)) { Log.Write($"details: it does not sound the same, {la:0.00} and {lb:0.00} s"); throw new RetagError(Odd); }
    }
    /// <summary>The places in a file that hold its sound and its picture.</summary>
    static List<(long at, long n)> Sound(Kind k, Stream s) { switch (k) {
            case Kind.Mp3: { var (tag, end, _) = Mp3Parts(s); return new() { (tag, end - tag) }; } case Kind.Flac: { s.Position = 0; Blocks(s); return new() { (s.Position, s.Length - s.Position) }; }
            case Kind.Wav or Kind.Aiff: return Chunks(s, k == Kind.Wav).Where(c => c.id.ToUpperInvariant() != "ID3 " && c.id != "LIST" && !AiffKeys.ContainsKey(c.id)).Select(c => (c.at + 8, c.n)).ToList(); case Kind.Mp4: return Boxes(s).Where(b => b.id is not ("moov" or "mfra")).Select(b => (b.at, b.n)).ToList(); default: { s.Position = 0; long h = L64(Take(s, 24), 16); return new() { (h, s.Length - h) }; } } }
    static bool Same(Stream a, List<(long at, long n)> x, Stream b, List<(long at, long n)> y) { if (x.Count != y.Count) return false; var p = new byte[1 << 18]; var q = new byte[1 << 18]; for (int i = 0; i < x.Count; i++) { if (x[i].n != y[i].n) return false; a.Position = x[i].at; b.Position = y[i].at; for (long left = x[i].n; left > 0;) { int n = (int)Math.Min(left, p.Length); a.ReadExactly(p, 0, n); b.ReadExactly(q, 0, n); if (!p.AsSpan(0, n).SequenceEqual(q.AsSpan(0, n))) return false; left -= n; } } return true; }
    /// <summary>The first seconds, decoded in the same way as for playing, and the length. Null when it cannot be played at all.</summary>
    static (byte[] pcm, double len) Hear(string file) { try { MediaFoundationApi.Startup(); using WaveStream r = OggSound.Open(file) ?? (WaveStream)new MediaFoundationReader(file); var b = new byte[Math.Min(r.WaveFormat.AverageBytesPerSecond * 3, 4 << 20) / 8 * 8]; int n = 0; while (n < b.Length) { int k = r.Read(b, n, b.Length - n); if (k <= 0) break; n += k; } return n == 0 ? (null, 0) : (b[..n], r.TotalTime.TotalSeconds); } catch (Exception e) { Log.Write("details: cannot hear it, " + e.Message); return (null, 0); } }
    public static string Said(string key) => key.ToUpperInvariant() switch { "ALBUMARTIST" => "Album artist", "BPM" => "BPM", "ISRC" => "ISRC", _ => key.Length > 1 && key.All(c => !char.IsLower(c)) ? char.ToUpperInvariant(key[0]) + key[1..].ToLowerInvariant().Replace('_', ' ') : key };

    // ---- MP3: a tag before the sound, and perhaps a small old one of 128 bytes at the very end
    static (long tag, long end, byte[] v1) Mp3Parts(Stream s) { s.Position = 0; var h = Take(s, 10); long tag = Lat(h, 0, 3) == "ID3" ? Id3.Length(h) : 0; if (tag > s.Length) throw new RetagError(Odd); byte[] v1 = null; if (s.Length - tag > 128) { s.Position = s.Length - 128; var b = Take(s, 128); if (Lat(b, 0, 3) == "TAG") v1 = b; } return (tag, s.Length - (v1 != null ? 128 : 0), v1); }
    static readonly (string key, int at, int n)[] V1Places = { ("TITLE", 3, 30), ("ARTIST", 33, 30), ("ALBUM", 63, 30), ("YEAR", 93, 4), ("COMMENT", 97, 28) };
    static void V1Read(byte[] b, SongInfo o) { foreach (var (key, at, n) in V1Places) { string v = Lat(b, at, n).Split('\0')[0].Trim(); if (v != "") o.Add(key, v); } if (b[125] == 0 && b[126] != 0) o.Add("TRACK", b[126].ToString()); if (b[127] < Genres.Length) o.Add("GENRE", Genres[b[127]]); }
    static void V1Edit(byte[] b, IReadOnlyDictionary<string, string> t) { foreach (var (key, at, n) in V1Places) if (t.TryGetValue(key, out var v)) { Array.Clear(b, at, n); if (v.All(c => c < 256 && c != '\n')) Lat(v.Length > n ? v[..n] : v).CopyTo(b, at); } if (t.TryGetValue("TRACK", out var k)) { b[125] = 0; b[126] = byte.TryParse(k.Split('/')[0], out var q) ? q : (byte)0; } if (t.TryGetValue("GENRE", out var g)) { int i = Array.FindIndex(Genres, x => x.Equals(g, StringComparison.OrdinalIgnoreCase)); b[127] = (byte)(i < 0 ? 255 : i); } }
    internal static readonly string[] Genres = "Blues,Classic Rock,Country,Dance,Disco,Funk,Grunge,Hip-Hop,Jazz,Metal,New Age,Oldies,Other,Pop,R&B,Rap,Reggae,Rock,Techno,Industrial,Alternative,Ska,Death Metal,Pranks,Soundtrack,Euro-Techno,Ambient,Trip-Hop,Vocal,Jazz+Funk,Fusion,Trance,Classical,Instrumental,Acid,House,Game,Sound Clip,Gospel,Noise,Alternative Rock,Bass,Soul,Punk,Space,Meditative,Instrumental Pop,Instrumental Rock,Ethnic,Gothic,Darkwave,Techno-Industrial,Electronic,Pop-Folk,Eurodance,Dream,Southern Rock,Comedy,Cult,Gangsta,Top 40,Christian Rap,Pop/Funk,Jungle,Native American,Cabaret,New Wave,Psychedelic,Rave,Showtunes,Trailer,Lo-Fi,Tribal,Acid Punk,Acid Jazz,Polka,Retro,Musical,Rock & Roll,Hard Rock,Folk,Folk-Rock,National Folk,Swing,Fast Fusion,Bebop,Latin,Revival,Celtic,Bluegrass,Avantgarde,Gothic Rock,Progressive Rock,Psychedelic Rock,Symphonic Rock,Slow Rock,Big Band,Chorus,Easy Listening,Acoustic,Humour,Speech,Chanson,Opera,Chamber Music,Sonata,Symphony,Booty Bass,Primus,Porn Groove,Satire,Slow Jam,Club,Tango,Samba,Folklore,Ballad,Power Ballad,Rhythmic Soul,Freestyle,Duet,Punk Rock,Drum Solo,A Cappella,Euro-House,Dance Hall,Goa,Drum & Bass,Club-House,Hardcore Techno,Terror,Indie,BritPop,Negerpunk,Polsk Punk,Beat,Christian Gangsta Rap,Heavy Metal,Black Metal,Crossover,Contemporary Christian,Christian Rock,Merengue,Salsa,Thrash Metal,Anime,JPop,Synthpop".Split(',');

    // ---- WAV and AIFF: chunks with a name and a length
    static List<(string id, long at, long n)> Chunks(Stream s, bool wav) { var o = new List<(string, long, long)>(); long at = 12; while (at + 8 <= s.Length) { s.Position = at; var h = Take(s, 8); long n = wav ? L32(h, 4) : U32(h, 4); string id = Lat(h, 0, 4); if (at + 8 + n > s.Length || id.Any(c => c is < ' ' or > '~')) throw new RetagError(Odd); o.Add((id, at, n)); at += 8 + n + (n & 1); } return o; }
    static readonly Dictionary<string, string> InfoKeys = new() { ["INAM"] = "TITLE", ["IART"] = "ARTIST", ["IPRD"] = "ALBUM", ["ICRD"] = "YEAR", ["IGNR"] = "GENRE", ["ITRK"] = "TRACK", ["ICMT"] = "COMMENT", ["ICOP"] = "COPYRIGHT", ["IMUS"] = "COMPOSER" }, AiffKeys = new() { ["NAME"] = "TITLE", ["AUTH"] = "ARTIST", ["ANNO"] = "COMMENT", ["(c) "] = "COPYRIGHT" };
    static IEnumerable<(string id, string v)> InfoList(byte[] b) { for (int at = 4; at + 8 <= b.Length;) { int n = (int)L32(b, at + 4); if (n < 0 || at + 8 + n > b.Length) yield break; yield return (Lat(b, at, 4), Lat(b, at + 8, n).Split('\0')[0]); at += 8 + n + (n & 1); } }
    /// <summary>The old list knows only simple letters. What does not fit is left out there and stands in the newer tag.</summary>
    static byte[] InfoEdit(byte[] b, IReadOnlyDictionary<string, string> t) {
        var m = new MemoryStream(); m.Write(Lat("INFO")); var left = t.Where(p => InfoKeys.ContainsValue(p.Key)).ToDictionary(p => p.Key, p => p.Value); void Put(string id, string v) { if (v == "" || v.Any(c => c > 255)) return; var q = Lat(v + "\0"); m.Write(Lat(id)); m.Write(Le((uint)q.Length)); m.Write(q); if ((q.Length & 1) == 1) m.WriteByte(0); }
        for (int at = 4; at + 8 <= b.Length;) { int n = (int)L32(b, at + 4); if (n < 0 || at + 8 + n > b.Length) throw new RetagError(Odd); string id = Lat(b, at, 4); if (InfoKeys.TryGetValue(id, out var key) && t.ContainsKey(key)) { if (left.Remove(key, out var v)) Put(id, v); } else { m.Write(b, at, 8 + n); if ((n & 1) == 1) m.WriteByte(0); } at += 8 + n + (n & 1); }
        foreach (var (key, v) in left) Put(InfoKeys.First(p => p.Value == key).Key, v); return m.ToArray();
    }

    // ---- FLAC: blocks before the sound
    static List<(int type, byte[] b)> Blocks(Stream s) { s.Position = 0; if (Lat(Take(s, 4), 0, 4) != "fLaC") throw new RetagError(Odd); var o = new List<(int, byte[])>(); for (bool last = false; !last;) { var h = Take(s, 4); last = (h[0] & 128) != 0; o.Add((h[0] & 127, Take(s, h[1] << 16 | h[2] << 8 | h[3]))); } return o; }

    // ---- Ogg: pages with a number and a checksum each; the second packet holds the words and the cover
    static readonly uint[] Crc = Enumerable.Range(0, 256).Select(i => { uint r = (uint)i << 24; for (int k = 0; k < 8; k++) r = (r & 0x80000000) != 0 ? r << 1 ^ 0x04C11DB7 : r << 1; return r; }).ToArray();
    sealed class Page { public byte[] H, B; public int Flags => H[5]; public uint Serial => L32(H, 14); public long Time => L64(H, 6); public uint No => L32(H, 18); public void Save(Stream d) { Le(0).CopyTo(H, 22); uint c = 0; foreach (var b in H) c = c << 8 ^ Crc[c >> 24 ^ b]; foreach (var b in B) c = c << 8 ^ Crc[c >> 24 ^ b]; Le(c).CopyTo(H, 22); d.Write(H); d.Write(B); } }
    static Page Next(Stream s) { if (s.Position >= s.Length) return null; var h = Take(s, 27); if (Lat(h, 0, 4) != "OggS" || h[4] != 0) throw new RetagError(Odd); var seg = Take(s, h[26]); return new Page { H = Join(h, seg), B = Take(s, seg.Sum(x => x)) }; }
    static int Skip(byte[] p) => Lat(p, 0, 7) == "\u0003vorbis" ? 7 : p.Length > 8 && Lat(p, 0, 8) == "OpusTags" ? 8 : throw new RetagError(Odd);
    /// <summary>The packets after the first page that come before the sound, that first page, and the number of the last page they use.</summary>
    static (List<byte[]> packets, Page first, uint last, long end) OggHead(Stream s) {
        s.Position = 0; var first = Next(s); int need = first.B.Length > 8 && Lat(first.B, 0, 7) == "\u0001vorbis" ? 2 : first.B.Length > 8 && Lat(first.B, 0, 8) == "OpusHead" ? 1 : throw new RetagError(Odd); var o = new List<byte[]>(); var m = new MemoryStream(); uint last = first.No;
        while (o.Count < need) { var p = Next(s); if (p == null || p.Serial != first.Serial || (p.Flags & 2) != 0) throw new RetagError("This file holds more than one stream, so Raden leaves it as it is."); last = p.No; int at = 0; for (int i = 27; i < p.H.Length; i++) { m.Write(p.B, at, p.H[i]); at += p.H[i]; if (p.H[i] == 255) continue; if (o.Count == need) throw new RetagError(Odd); o.Add(m.ToArray()); m.SetLength(0); } if (o.Count == need && m.Length > 0) throw new RetagError(Odd); } return (o, first, last, s.Position);
    }
    static void OggBuild(Stream s, Stream d, IReadOnlyDictionary<string, string> t, Pic c) {
        var (pk, first, last, end) = OggHead(s); int sk = Skip(pk[0]); var v = Vorb.Parse(pk[0], sk); v.Edit(t, c); pk[0] = Join(pk[0][..sk], v.Bytes()); first.Save(d); uint no = first.No;
        var lace = new List<(byte n, bool ends)>(); foreach (var p in pk) { for (int i = 0; i < p.Length / 255; i++) lace.Add((255, false)); lace.Add(((byte)(p.Length % 255), true)); } var all = Join(pk.ToArray()); int at = 0; bool open = false;
        for (int i = 0; i < lace.Count; i += 255) { var seg = lace.Skip(i).Take(255).ToArray(); int n = seg.Sum(x => x.n); var h = new byte[27 + seg.Length]; Lat("OggS").CopyTo(h, 0); h[5] = (byte)(open ? 1 : 0); BinaryPrimitives.WriteInt64LittleEndian(h.AsSpan(6), seg.Any(x => x.ends) ? 0 : -1); Le(first.Serial).CopyTo(h, 14); Le(++no).CopyTo(h, 18); h[26] = (byte)seg.Length; for (int k = 0; k < seg.Length; k++) h[27 + k] = seg[k].n; new Page { H = h, B = all[at..(at + n)] }.Save(d); at += n; open = !seg[^1].ends; }
        s.Position = end; uint by = no - last; while (Next(s) is { } p) { if (p.Serial == first.Serial) Le(p.No + by).CopyTo(p.H, 18); p.Save(d); }
    }
    static bool OggSame(Stream a, Stream b) { var x = OggHead(a); var y = OggHead(b); if (!x.first.B.AsSpan().SequenceEqual(y.first.B) || x.packets.Count != y.packets.Count || x.packets.Count > 1 && !x.packets[1].AsSpan().SequenceEqual(y.packets[1])) return false; uint no = y.last; for (; ; ) { var p = Next(a); var q = Next(b); if (p == null || q == null) return p == q; if (p.Serial != q.Serial || p.Time != q.Time || p.Flags != q.Flags || !p.B.AsSpan().SequenceEqual(q.B) || p.Serial == x.first.Serial && p.No - x.last != q.No - y.last) return false; } }

    // ---- MP4, M4A and MOV: boxes in boxes; "moov" holds the details and the places of the sound
    static List<(string id, long at, long n)> Boxes(Stream s) { var o = new List<(string, long, long)>(); long at = 0; while (at + 8 <= s.Length) { s.Position = at; var h = Take(s, 8); long n = U32(h, 0); if (n == 1) n = BinaryPrimitives.ReadInt64BigEndian(Take(s, 8)); else if (n == 0) n = s.Length - at; if (n < 8 || at + n > s.Length) throw new RetagError(Odd); o.Add((Lat(h, 4, 4), at, n)); at += n; } return o; }
    static void Mp4Build(Stream s, Stream d, IReadOnlyDictionary<string, string> t, Pic c) {
        var top = Boxes(s); int mi = top.FindIndex(b => b.id == "moov"); if (mi < 0 || top.Count(b => b.id == "moov") > 1) throw new RetagError(Odd); var mv = top[mi]; s.Position = mv.at; var old = Take(s, mv.n); var q = new Ilst(old); q.Edit(t, c); var moov = q.Save(); long by = moov.Length - mv.n;
        if (top.Any(b => b.id == "moof")) { if (top.FindIndex(b => b.id == "sidx") is >= 0 and var si && si < mi) throw new RetagError(Odd); foreach (var b in top.Where(b => b.id == "moof")) { s.Position = b.at; var m = Take(s, b.n); foreach (var tr in Ilst.Kids(m, 8, m.Length).Where(x => x.id == "traf")) foreach (var h in Ilst.Kids(m, tr.at + 8, tr.at + tr.n).Where(x => x.id == "tfhd")) if ((m[h.at + 11] & 1) != 0) throw new RetagError(Odd); } }
        foreach (var b in top.Where(b => b.id == "meta")) { s.Position = b.at; if (Lat(Take(s, b.n), 0, (int)b.n).Contains("iloc")) throw new RetagError(Odd); } Ilst.Move(moov, 8, moov.Length, mv.at, by);
        foreach (var b in top) if (b.id == "moov") d.Write(moov); else if (b.id == "mfra") { s.Position = b.at; var m = Take(s, b.n); Ilst.MoveList(m, mv.at, by); d.Write(m); } else Copy(s, d, b.at, b.n);
    }
    /// <summary>Every piece of sound and picture has to be found at the same place of its box as before.</summary>
    static bool Mp4Same(Stream a, Stream b) { List<(int box, long at)> P(Stream s) { var top = Boxes(s); var mv = top.First(x => x.id == "moov"); s.Position = mv.at; var l = new List<long>(); Ilst.Places(Take(s, mv.n), l); return l.Select(at => { int i = top.FindIndex(x => at >= x.at && at <= x.at + x.n); return (i, i < 0 ? at : at - top[i].at); }).ToList(); } return P(a).SequenceEqual(P(b)); }

    static readonly byte[] AsfHead = new Guid("75B22630-668E-11CF-A6D9-00AA0062CE6C").ToByteArray();

    // ---- Matroska, WebM and AVI: ffmpeg writes the file anew without touching sound and picture
    static readonly Dictionary<string, string> FfNames = new() { ["ALBUMARTIST"] = "album_artist", ["YEAR"] = "date" }; static string FfKey(string k) { string q = k.Replace(" ", "").Replace("_", "").ToUpperInvariant(); return q switch { "DATE" => "YEAR", "PARTNUMBER" or "TRACKNUMBER" => "TRACK", "DISCNUMBER" => "DISC", "PRODUCT" => "ALBUM", _ => Main.Contains(q) ? q : k }; }
    static async Task<SongInfo> FfRead(string ff, string file, string form, CancellationToken ct) {
        var o = new SongInfo { Form = form }; if (form is not ("MKV" or "MKA")) o.NoCover = $"{(form == "AVI" ? "An AVI" : "A " + (form == "WEBM" ? "WebM" : form))} file has no place for a cover."; var b = new StringBuilder(); int r = await Tools.Run(ff, new[] { "-v", "error", "-nostdin", "-i", file, "-f", "ffmetadata", "-" }, l => b.Append(l).Append('\n'), null, ct, 60); if (r != 0) throw new RetagError("This file could not be read.");
        string key = null; var v = new StringBuilder(); void Done() { if (key != null) o.Add(FfKey(key), v.ToString()); key = null; v.Clear(); } var t = b.ToString(); int at = t.IndexOf('\n') + 1; // names and values, with a backslash before everything that means something
        while (at < t.Length) { if (key == null && t[at] == '[') break; /* parts of the file have their own */ var q = new StringBuilder(); bool name = true; for (; at < t.Length; at++) { char c = t[at]; if (c == '\\' && at + 1 < t.Length) { q.Append(t[++at]); continue; } if (c == '\n') { at++; break; } if (c == '=' && name) { key = q.ToString(); q.Clear(); name = false; continue; } q.Append(c); } v.Append(q); if (!name) Done(); else v.Clear(); }
        if (o.NoCover == "") { var p = Tools.Open(ff, new[] { "-v", "error", "-nostdin", "-i", file, "-map", "0:v", "-map", "-0:V", "-c", "copy", "-frames:v", "1", "-f", "image2pipe", "-" }); try { var m = new MemoryStream(); await p.StandardOutput.BaseStream.CopyToAsync(m, ct); if (m.Length > 100) o.Cover = Pic.Of(m.ToArray()); } finally { Tools.Close(p); } } return o;
    }
    /// <summary>ffmpeg takes the pictures that lie in a Matroska file for films, so they are taken out first and attached again.</summary>
    static async Task FfWrite(string ff, string file, string neu, SongInfo was, IReadOnlyDictionary<string, string> t, Pic c, CancellationToken ct) {
        bool mk = Path.GetExtension(neu).ToLowerInvariant() is ".mkv" or ".mka"; if (c != null && !mk) throw new RetagError("This kind of file has no place for a cover."); string dir = Path.Combine(Path.GetTempPath(), $"raden-{Guid.NewGuid():N}"); Directory.CreateDirectory(dir); try {
            var pics = new List<(int at, string name, string mime)>(); int other = 0; if (mk) { var l = new List<string>(); await Tools.Run(ff, new[] { "-hide_banner", "-nostdin", "-i", file }, null, q => { lock (l) l.Add(q); }, ct, 60); for (int i = 0; i < l.Count; i++) { var m = Regex.Match(l[i], @"^\s*Stream #0:(\d+)[^:]*: (\w+)"); if (!m.Success) continue; if (m.Groups[2].Value == "Attachment") other++; if (!l[i].Contains("(attached pic)")) continue; string name = "", mime = ""; for (int k = i + 1; k < l.Count && !Regex.IsMatch(l[k], @"^\s*Stream #"); k++) { var v = Regex.Match(l[k], @"^\s*(filename|mimetype)\s*: (.*)$"); if (v.Success) { if (v.Groups[1].Value == "filename") name = v.Groups[2].Value.Trim(); else mime = v.Groups[2].Value.Trim(); } } pics.Add((int.Parse(m.Groups[1].Value), name, mime)); } }
            var a = new List<string> { "-v", "error", "-nostdin", "-n", "-i", file, "-map", "0" }; if (mk) { a.AddRange(new[] { "-map", "-0:v", "-map", "0:V?" }); for (int i = 0, n = c != null ? Math.Max(1, pics.Count) : pics.Count; i < n; i++) { string f = Path.Combine(dir, $"{i}.img"), name, mime; if (i == 0 && c != null) { await File.WriteAllBytesAsync(f, c.Data, ct); name = "cover." + c.Ext; mime = c.Mime; } else { if (await Tools.Run(ff, new[] { "-v", "error", "-nostdin", "-i", file, "-map", $"0:{pics[i].at}", "-c", "copy", "-frames:v", "1", "-f", "image2pipe", f }, null, null, ct, 60) != 0) throw new RetagError(Odd); (_, name, mime) = pics[i]; if (mime == "") mime = Pic.Kind(File.ReadAllBytes(f)); if (name == "") name = "picture " + (i + 1); } a.AddRange(new[] { "-attach", f, $"-metadata:s:t:{other + i}", "mimetype=" + mime, $"-metadata:s:t:{other + i}", "filename=" + name }); } }
            a.AddRange(new[] { "-c", "copy", "-map_metadata", "0", "-map_chapters", "0" }); void Put(string k, string v) { a.Add("-metadata"); a.Add((FfNames.TryGetValue(k, out var q) ? q : Main.Contains(k) ? k.ToLowerInvariant() : was.All.FirstOrDefault(e => Plain(e.Key) == Plain(k))?.Key ?? k) + "=" + v); } if (!mk) foreach (var e in was.All) if (!t.Keys.Any(k => Plain(k) == Plain(e.Key))) Put(e.Key, e.Value); /* AVI reads some under another name than it writes */ foreach (var (k, v) in t) Put(k, v);
            a.Add(neu); string says = ""; int r = await Tools.Run(ff, a, null, l => says = l, ct); if (r != 0) { Log.Write("details: ffmpeg says " + says); throw new RetagError(Odd); }
        } finally { try { Directory.Delete(dir, true); } catch { } }
    }
    static string Plain(string x) => x.Replace(" ", "").Replace("_", "").ToUpperInvariant();
    /// <summary>For tests: changes a file as the JSON list says, and writes down what it tells afterwards.</summary>
    public static int Test(string file, string set, string cover) {
        string no = ""; Log.Echo = true; var w = System.Diagnostics.Stopwatch.StartNew(); try { var t = set == null ? new() : System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(set)); if (t.Count > 0 || cover != null) Write(file, t, cover == null ? null : Pic.Of(File.ReadAllBytes(cover))).GetAwaiter().GetResult(); } catch (RetagError e) { no = e.Message; } double took = w.Elapsed.TotalSeconds; SongInfo o; try { o = Read(file, true).GetAwaiter().GetResult(); } catch (Exception e) { o = new SongInfo { No = e.Message }; }
        using var says = Console.OpenStandardOutput(); says.Write(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { refused = no, took, form = o.Form, no = o.No, nocover = o.NoCover, hidden = o.Hidden, cover = o.Cover == null ? "" : $"{o.Cover.Mime} {o.Cover.Data.Length} {Convert.ToHexString(System.Security.Cryptography.MD5.HashData(o.Cover.Data))}", all = o.All.Select(e => new[] { e.Key, e.Value }) }, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n")); return no == "" ? 0 : 1;
    }
    static async Task<string> FfHash(string ff, string file, CancellationToken ct) { var b = new StringBuilder(); int r = await Tools.Run(ff, new[] { "-v", "error", "-nostdin", "-i", file, "-map", "0:V?", "-map", "0:a?", "-map", "0:s?", "-c", "copy", "-f", "streamhash", "-hash", "md5", "-" }, l => b.AppendLine(l), null, ct); return r == 0 ? b.ToString() : ""; }
}
