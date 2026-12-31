using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
namespace Raden.Audio;

/// <summary>What a saved file tells about its music.</summary>
public sealed record SongTags(string Title = "", string Artist = "", string Album = "", string AlbumArtist = "", int Track = 0, string Comment = "", byte[] Cover = null);

/// <summary>Writes title, artist, album and cover into a sound file, in the way that is usual for its format: ID3 in MP3 and WAV, Vorbis comments in FLAC, atoms in M4A, header objects in WMA.</summary>
public static class Tags {
    public static void Write(string file, SongTags t) {
        string ext = Path.GetExtension(file).TrimStart('.').ToLowerInvariant(), tmp = file + ".tags"; if (ext == "wav") { Wav(file, t); return; }
        try { using (var s = File.OpenRead(file)) using (var d = File.Create(tmp)) switch (ext) { case "mp3": Mp3(s, d, t); break; case "flac": FlacFile(s, d, t); break; case "m4a" or "mp4": M4a(s, d, t); break; case "wma": Wma(s, d, t); break; default: return; } File.Move(tmp, file, true); } finally { try { File.Delete(tmp); } catch { } }
    }
    readonly record struct Pic(byte[] Data, string Mime, int W, int H);
    /// <summary>The cover as it is, or as a smaller JPEG when the format needs that.</summary>
    static Pic? Cover(byte[] art, int most = 4_000_000) {
        if (art == null || art.Length < 16) return null; try { using var im = Image.FromStream(new MemoryStream(art)); bool jpg = art[0] == 0xFF && art[1] == 0xD8, png = art[0] == 0x89 && art[1] == 0x50; if ((jpg || png) && art.Length <= most) return new(art, jpg ? "image/jpeg" : "image/png", im.Width, im.Height); var enc = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid); using var ep = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L) } };
            for (int side = 1000; side >= 100; side = side * 3 / 4) { double k = Math.Min(1, side / (double)Math.Max(im.Width, im.Height)); int w = Math.Max(1, (int)(im.Width * k)), h = Math.Max(1, (int)(im.Height * k)); using var b = new Bitmap(w, h, PixelFormat.Format24bppRgb); using (var g = Graphics.FromImage(b)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(im, 0, 0, w, h); } var m = new MemoryStream(); b.Save(m, enc, ep); if (m.Length <= most) return new(m.ToArray(), "image/jpeg", w, h); } } catch (Exception e) { Log.Write("cover: " + e.Message); } return null;
    }
    static void Be(Stream s, uint v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, v); s.Write(b); } static void Le(Stream s, uint v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); s.Write(b); } static void Le2(Stream s, int v) { s.WriteByte((byte)v); s.WriteByte((byte)(v >> 8)); }
    static byte[] Take(Stream s, long n) { var b = new byte[n]; s.ReadExactly(b); return b; } static uint U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at)); static ulong L64(byte[] b, int at) => BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan(at));

    // ---- MP3: an ID3 2.3 tag before the sound
    static byte[] Id3(SongTags t) {
        var m = new MemoryStream(); void Frame(string id, params byte[][] parts) { m.Write(Encoding.ASCII.GetBytes(id)); Be(m, (uint)parts.Sum(p => p.Length)); m.Write(new byte[2]); foreach (var p in parts) m.Write(p); } byte[] U(string s) => new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes(s)).ToArray(); void Txt(string id, string s) { if (!string.IsNullOrEmpty(s)) Frame(id, new byte[] { 1 }, U(s)); }
        Txt("TIT2", t.Title); Txt("TPE1", t.Artist); Txt("TALB", t.Album); Txt("TPE2", t.AlbumArtist); if (t.Track > 0) Txt("TRCK", t.Track.ToString()); if (!string.IsNullOrEmpty(t.Comment)) Frame("COMM", new byte[] { 1, (byte)'e', (byte)'n', (byte)'g', 0xFF, 0xFE, 0, 0 }, U(t.Comment)); if (Cover(t.Cover) is { } c) Frame("APIC", new byte[] { 0 }, Encoding.ASCII.GetBytes(c.Mime), new byte[] { 0, 3, 0 }, c.Data);
        int n = (int)m.Length; return Encoding.ASCII.GetBytes("ID3").Concat(new byte[] { 3, 0, 0, (byte)(n >> 21 & 127), (byte)(n >> 14 & 127), (byte)(n >> 7 & 127), (byte)(n & 127) }).Concat(m.ToArray()).ToArray();
    }
    static void Mp3(Stream s, Stream d, SongTags t) { var h = new byte[10]; int n = s.ReadAtLeast(h, 10, false); s.Position = n == 10 && h[0] == 'I' && h[1] == 'D' && h[2] == '3' ? 10 + (h[6] << 21 | h[7] << 14 | h[8] << 7 | h[9]) : 0; d.Write(Id3(t)); s.CopyTo(d); }

    // ---- WAV: the same tag as a chunk at the end, and the old kind of text next to it where its letters suffice
    static void Wav(string file, SongTags t) {
        var m = new MemoryStream(); void Chunk(Stream to, string id, byte[] b) { to.Write(Encoding.ASCII.GetBytes(id)); Le(to, (uint)b.Length); to.Write(b); if ((b.Length & 1) == 1) to.WriteByte(0); } var info = new MemoryStream(); info.Write("INFO"u8); void Txt(string id, string s) { if (!string.IsNullOrEmpty(s) && s.All(c => c < 256)) Chunk(info, id, Encoding.Latin1.GetBytes(s + "\0")); } Txt("INAM", t.Title); Txt("IART", t.Artist); Txt("IPRD", t.Album); Txt("ICMT", t.Comment); if (t.Track > 0) Txt("ITRK", t.Track.ToString()); Txt("ISFT", "Raden"); Chunk(m, "LIST", info.ToArray()); Chunk(m, "id3 ", Id3(t));
        using var f = new FileStream(file, FileMode.Open, FileAccess.ReadWrite); if (f.Length + m.Length + 8 > uint.MaxValue) return; f.Position = f.Length; if ((f.Length & 1) == 1) f.WriteByte(0); m.WriteTo(f); f.Position = 4; Le(f, (uint)(f.Length - 8));
    }

    // ---- FLAC: blocks after the first one
    static void FlacFile(Stream s, Stream d, SongTags t) {
        if (!Take(s, 4).AsSpan().SequenceEqual("fLaC"u8)) throw new InvalidDataException("not a FLAC file"); var keep = new List<(int type, byte[] b)>(); for (bool last = false; !last;) { var h = Take(s, 4); last = (h[0] & 128) != 0; int type = h[0] & 127; var b = Take(s, h[1] << 16 | h[2] << 8 | h[3]); if (type is not (1 or 4 or 6)) keep.Add((type, b)); }
        var v = new MemoryStream(); void Str(string q) { var b = Encoding.UTF8.GetBytes(q); Le(v, (uint)b.Length); v.Write(b); } var f = new List<string>(); void Txt(string k, string q) { if (!string.IsNullOrEmpty(q)) f.Add(k + "=" + q); } Txt("TITLE", t.Title); Txt("ARTIST", t.Artist); Txt("ALBUM", t.Album); Txt("ALBUMARTIST", t.AlbumArtist); if (t.Track > 0) Txt("TRACKNUMBER", t.Track.ToString()); Txt("COMMENT", t.Comment); Str("Raden"); Le(v, (uint)f.Count); f.ForEach(Str); keep.Add((4, v.ToArray()));
        if (Cover(t.Cover) is { } c) { var p = new MemoryStream(); Be(p, 3); Be(p, (uint)c.Mime.Length); p.Write(Encoding.ASCII.GetBytes(c.Mime)); Be(p, 0); Be(p, (uint)c.W); Be(p, (uint)c.H); Be(p, 24); Be(p, 0); Be(p, (uint)c.Data.Length); p.Write(c.Data); keep.Add((6, p.ToArray())); }
        d.Write("fLaC"u8); for (int i = 0; i < keep.Count; i++) { Be(d, (uint)((i == keep.Count - 1 ? 128 : 0) | keep[i].type) << 24 | (uint)keep[i].b.Length); d.Write(keep[i].b); } s.CopyTo(d);
    }

    // ---- M4A: a list of items inside the "moov" box
    static byte[] Box(string id, params byte[][] parts) { var b = new byte[8 + parts.Sum(p => p.Length)]; BinaryPrimitives.WriteUInt32BigEndian(b, (uint)b.Length); Encoding.Latin1.GetBytes(id).CopyTo(b, 4); int at = 8; foreach (var p in parts) { p.CopyTo(b, at); at += p.Length; } return b; }
    static void M4a(Stream s, Stream d, SongTags t) {
        var top = new List<(string id, long at, long n)>(); while (s.Position + 8 <= s.Length) { long at = s.Position; var h = Take(s, 8); long n = U32(h, 0); if (n == 1) n = (long)BinaryPrimitives.ReadUInt64BigEndian(Take(s, 8)); else if (n == 0) n = s.Length - at; if (n < 8 || at + n > s.Length) throw new InvalidDataException("damaged box"); top.Add((Encoding.Latin1.GetString(h, 4, 4), at, n)); s.Position = at + n; }
        var mv = top.First(b => b.id == "moov"); s.Position = mv.at; var old = Take(s, mv.n); byte[] Item(string id, int kind, byte[] v) => Box(id, Box("data", new byte[] { 0, 0, 0, (byte)kind, 0, 0, 0, 0 }, v)); var it = new List<byte[]>(); void Txt(string id, string q) { if (!string.IsNullOrEmpty(q)) it.Add(Item(id, 1, Encoding.UTF8.GetBytes(q))); }
        Txt("\u00A9nam", t.Title); Txt("\u00A9ART", t.Artist); Txt("\u00A9alb", t.Album); Txt("aART", t.AlbumArtist); if (t.Track > 0) it.Add(Item("trkn", 0, new byte[] { 0, 0, (byte)(t.Track >> 8), (byte)t.Track, 0, 0, 0, 0 })); Txt("\u00A9cmt", t.Comment); Txt("\u00A9too", "Raden"); if (Cover(t.Cover) is { } c) it.Add(Item("covr", c.Mime == "image/png" ? 14 : 13, c.Data));
        var kids = new List<byte[]>(); for (int at = 8; at + 8 <= old.Length;) { int n = (int)U32(old, at); if (n < 8 || at + n > old.Length) throw new InvalidDataException("damaged box"); if (Encoding.Latin1.GetString(old, at + 4, 4) is not ("udta" or "meta")) kids.Add(old[at..(at + n)]); at += n; }
        kids.Add(Box("udta", Box("meta", new byte[4], Box("hdlr", new byte[8], "mdirappl"u8.ToArray(), new byte[9]), Box("ilst", it.ToArray())))); var moov = Box("moov", kids.ToArray());
        // when the sound comes after this box it moves, and the table of its places has to follow
        long by = moov.Length - old.Length; if (top.Any(b => b.id == "mdat" && b.at > mv.at)) Move(moov, 8, moov.Length, by);
        foreach (var b in top) { if (b.id == "moov") { d.Write(moov); continue; } s.Position = b.at; var buf = new byte[1 << 16]; for (long left = b.n; left > 0;) { int n = s.Read(buf, 0, (int)Math.Min(left, buf.Length)); if (n <= 0) throw new EndOfStreamException(); d.Write(buf, 0, n); left -= n; } }
        static void Move(byte[] b, int at, int end, long by) { while (at + 8 <= end) { int n = (int)U32(b, at); if (n < 8) return; string id = Encoding.Latin1.GetString(b, at + 4, 4); if (id is "trak" or "mdia" or "minf" or "stbl") Move(b, at + 8, at + n, by); else if (id == "stco") for (int i = 0, k = (int)U32(b, at + 12); i < k; i++) { var q = b.AsSpan(at + 16 + i * 4); BinaryPrimitives.WriteUInt32BigEndian(q, (uint)(BinaryPrimitives.ReadUInt32BigEndian(q) + by)); } else if (id == "co64") for (int i = 0, k = (int)U32(b, at + 12); i < k; i++) { var q = b.AsSpan(at + 16 + i * 8); BinaryPrimitives.WriteUInt64BigEndian(q, (ulong)((long)BinaryPrimitives.ReadUInt64BigEndian(q) + by)); } at += n; } }
    }

    // ---- WMA: two objects in the header
    static readonly byte[] Head = G("75B22630-668E-11CF-A6D9-00AA0062CE6C"), Desc = G("75B22633-668E-11CF-A6D9-00AA0062CE6C"), More = G("D2D0A440-E307-11D2-97F0-00A0C95EA850"), Props = G("8CABDCA1-A947-11CF-8EE4-00C00C205365"); static byte[] G(string s) => new Guid(s).ToByteArray();
    static void Wma(Stream s, Stream d, SongTags t) {
        var h = Take(s, 30); if (!h.AsSpan(0, 16).SequenceEqual(Head)) throw new InvalidDataException("not a WMA file"); long size = (long)L64(h, 16); int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(24)); static byte[] W(string q) => Encoding.Unicode.GetBytes(q + "\0"); static byte[] Obj(byte[] id, byte[] b) { var o = new byte[24 + b.Length]; id.CopyTo(o, 0); BinaryPrimitives.WriteUInt64LittleEndian(o.AsSpan(16), (ulong)o.Length); b.CopyTo(o, 24); return o; }
        var keep = new List<byte[]>(); var ent = new List<byte[]>(); string[] mine = { "WM/AlbumTitle", "WM/AlbumArtist", "WM/TrackNumber", "WM/Picture" }; void Add(string name, int type, byte[] v) { var m = new MemoryStream(); var nm = W(name); Le2(m, nm.Length); m.Write(nm); Le2(m, type); Le2(m, v.Length); m.Write(v); ent.Add(m.ToArray()); }
        for (int i = 0; i < count; i++) { var oh = Take(s, 24); long n = (long)L64(oh, 16); var b = Take(s, n - 24); var id = oh.AsSpan(0, 16); if (id.SequenceEqual(Desc)) continue; if (id.SequenceEqual(More)) { int k = BitConverter.ToUInt16(b, 0), at = 2; for (int j = 0; j < k; j++) { int nl = BitConverter.ToUInt16(b, at), vl = BitConverter.ToUInt16(b, at + 4 + nl), all = 6 + nl + vl; if (!mine.Contains(Encoding.Unicode.GetString(b, at + 2, nl).TrimEnd('\0'))) ent.Add(b[at..(at + all)]); at += all; } continue; } keep.Add(oh.Concat(b).ToArray()); }
        { var m = new MemoryStream(); var q = new[] { W(t.Title), W(t.Artist), W(""), W(t.Comment), W("") }; foreach (var x in q) Le2(m, x.Length); foreach (var x in q) m.Write(x); keep.Add(Obj(Desc, m.ToArray())); }
        if (!string.IsNullOrEmpty(t.Album)) Add(mine[0], 0, W(t.Album)); if (!string.IsNullOrEmpty(t.AlbumArtist)) Add(mine[1], 0, W(t.AlbumArtist)); if (t.Track > 0) Add(mine[2], 3, BitConverter.GetBytes((uint)t.Track)); if (Cover(t.Cover, 60000) is { } c) { var m = new MemoryStream(); m.WriteByte(3); Le(m, (uint)c.Data.Length); m.Write(W(c.Mime)); m.Write(W("")); m.Write(c.Data); Add(mine[3], 1, m.ToArray()); }
        { var m = new MemoryStream(); Le2(m, ent.Count); ent.ForEach(e => m.Write(e)); keep.Add(Obj(More, m.ToArray())); }
        long now = 30 + keep.Sum(k => (long)k.Length); foreach (var k in keep) if (k.AsSpan(0, 16).SequenceEqual(Props)) BinaryPrimitives.WriteUInt64LittleEndian(k.AsSpan(40), (ulong)(s.Length - size + now)); BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(16), (ulong)now); BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(24), (uint)keep.Count); d.Write(h); keep.ForEach(k => d.Write(k)); s.Position = size; s.CopyTo(d);
    }
}
