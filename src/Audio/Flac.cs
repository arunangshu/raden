using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
namespace Raden.Audio;

/// <summary>Writes 48 kHz stereo in 16 bits as FLAC (RFC 9639), so that the kept instruments are small and every music program can play them. Every block is in the seek table, so any place can be read at once.</summary>
public static class Flac {
    public const int Block = 4096, Rate = 48000, MaxOrder = 12; const int Prec = 12;

    /// <summary>Bits, highest first, with room for one frame.</summary>
    sealed class Bits {
        public byte[] B = new byte[Block * 4 + 4096]; public int N; ulong _a; int _k;
        public void Put(uint v, int n) { if (n == 0) return; _a = _a << n | (n == 32 ? v : v & ((1u << n) - 1)); _k += n; while (_k >= 8) { _k -= 8; if (N == B.Length) Array.Resize(ref B, N * 2); B[N++] = (byte)(_a >> _k); } }
        public void Zeros(int n) { while (n > 24) { Put(0, 24); n -= 24; } Put(0, n); }
        public void Even() { if (_k > 0) Put(0, 8 - _k); } public void Clear() { N = 0; _a = 0; _k = 0; }
    }
    static readonly byte[] C8 = Table8(); static readonly ushort[] C16 = Table16();
    static byte[] Table8() { var t = new byte[256]; for (int i = 0; i < 256; i++) { int c = i; for (int k = 0; k < 8; k++) c = (c & 128) != 0 ? c << 1 ^ 7 : c << 1; t[i] = (byte)c; } return t; }
    static ushort[] Table16() { var t = new ushort[256]; for (int i = 0; i < 256; i++) { int c = i << 8; for (int k = 0; k < 8; k++) c = (c & 0x8000) != 0 ? c << 1 ^ 0x8005 : c << 1; t[i] = (ushort)c; } return t; }

    /// <summary>One channel of a block, ready to be written: how it is predicted and what is left over.</summary>
    sealed class Plan { public int Kind, Order, Shift, Part; public long Cost; public readonly int[] Coef = new int[MaxOrder], Res = new int[Block]; public readonly byte[] K = new byte[64]; }
    sealed class Work { public readonly int[][] Ch = { new int[Block], new int[Block], new int[Block], new int[Block] }; public readonly Plan[] P = { new(), new(), new(), new() }; public readonly double[] W = new double[Block], Win = new double[Block]; public int WinN; public readonly Bits Out = new(); public readonly byte[] Raw = new byte[Block * 4]; public readonly long[] Sums = new long[128]; }

    static uint Zig(int r) => (uint)(r << 1 ^ r >> 31);
    /// <summary>The best way to write what is left over, and how many bits that needs.</summary>
    static long Rice(Work w, Plan p, int n) {
        int top = 0; while (top < 5 && (n >> top + 1) << top + 1 == n && n >> top + 1 > MaxOrder) top++; var s = w.Sums; int parts = 1 << top, len = n >> top, at = p.Order; for (int i = 0; i < parts; i++) { long q = 0; int e = (i + 1) * len; for (; at < e; at++) q += Zig(p.Res[at]); s[i] = q; }
        long best = long.MaxValue; Span<byte> k = stackalloc byte[64]; for (int o = top; o >= 0; o--) { parts = 1 << o; len = n >> o; long all = 6; for (int i = 0; i < parts; i++) { int c = len - (i == 0 ? p.Order : 0); long b = long.MaxValue; int bk = 0, g = s[i] <= c ? 0 : Math.Max(0, BitOperations.Log2((ulong)(s[i] / Math.Max(1, c))) - 1); for (int q = Math.Max(0, g - 1); q <= Math.Min(14, g + 2); q++) { long x = (long)c * (q + 1) + (s[i] >> q); if (x < b) { b = x; bk = q; } } k[i] = (byte)bk; all += b + 4; } if (all < best) { best = all; p.Part = o; k[..parts].CopyTo(p.K); } for (int i = 0; i < parts / 2; i++) s[i] = s[2 * i] + s[2 * i + 1]; }
        return best;
    }
    static void Fixed(int[] x, int n, int order, int[] r) { if (order == 0) Array.Copy(x, r, n); else if (order == 1) for (int i = 1; i < n; i++) r[i] = x[i] - x[i - 1]; else for (int i = 2; i < n; i++) r[i] = x[i] - 2 * x[i - 1] + x[i - 2]; }
    static long Rough(int[] x, int n) { long s = 0; for (int i = 2; i < n; i++) s += Math.Abs(x[i] - 2 * x[i - 1] + x[i - 2]); return s; }

    static void Choose(Work w, int c, int n, int bps, Plan spare) {
        var x = w.Ch[c]; var p = w.P[c]; bool flat = true; for (int i = 1; i < n && flat; i++) flat = x[i] == x[0]; if (flat) { p.Kind = 0; p.Cost = 8 + bps; return; }
        p.Kind = 2; p.Order = 0; Fixed(x, n, 0, p.Res); p.Cost = 8 + Rice(w, p, n); void Take() { if (spare.Cost >= p.Cost) return; p.Kind = spare.Kind; p.Order = spare.Order; p.Shift = spare.Shift; p.Part = spare.Part; p.Cost = spare.Cost; Array.Copy(spare.Coef, p.Coef, MaxOrder); Array.Copy(spare.Res, p.Res, n); Array.Copy(spare.K, p.K, 64); }
        if (n > 4) { spare.Kind = 2; spare.Order = 2; Fixed(x, n, 2, spare.Res); spare.Cost = 8 + 2 * bps + Rice(w, spare, n); Take(); }
        if (n > 64) {
            if (w.WinN != n) { w.WinN = n; for (int i = 0; i < n; i++) { double u = i / (n - 1.0), t = u < .25 ? .5 - .5 * Math.Cos(Math.PI * u * 4) : u > .75 ? .5 - .5 * Math.Cos(Math.PI * (1 - u) * 4) : 1; w.Win[i] = t; } } for (int i = 0; i < n; i++) w.W[i] = x[i] * w.Win[i];
            Span<double> r = stackalloc double[MaxOrder + 1], a = stackalloc double[MaxOrder], b = stackalloc double[MaxOrder]; for (int l = 0; l <= MaxOrder; l++) { var u = w.W.AsSpan(l, n - l); var v = w.W.AsSpan(0, n - l); var vu = MemoryMarshal.Cast<double, Vector<double>>(u); var vv = MemoryMarshal.Cast<double, Vector<double>>(v); var t = Vector<double>.Zero; for (int i = 0; i < vu.Length; i++) t += vu[i] * vv[i]; double s = Vector.Sum(t); for (int i = vu.Length * Vector<double>.Count; i < u.Length; i++) s += u[i] * v[i]; r[l] = s; }
            double e = r[0] * (1 + 1e-9) + 1e-3; a.Clear(); for (int m = 0; m < MaxOrder; m++) {
                double g = r[m + 1]; for (int j = 0; j < m; j++) g -= a[j] * r[m - j]; g /= e; a.CopyTo(b); a[m] = g; for (int j = 0; j < m; j++) a[j] = b[j] - g * b[m - 1 - j]; e *= 1 - g * g; if (e <= 0) break; int o = m + 1; if (o is not (6 or MaxOrder)) continue;
                double mx = 0; for (int j = 0; j < o; j++) mx = Math.Max(mx, Math.Abs(a[j])); if (mx < 1e-6) continue; int sh = Prec - 2 - (int)Math.Floor(Math.Log2(mx)); if (sh < 0) continue; sh = Math.Min(sh, 15); double left = 0; const int Lim = (1 << Prec - 1) - 1; for (int j = 0; j < o; j++) { double q = a[j] * (1 << sh) + left; int z = (int)Math.Clamp(Math.Round(q), -Lim - 1, Lim); left = q - z; spare.Coef[j] = z; }
                spare.Kind = 3; spare.Order = o; spare.Shift = sh; Predict(x, n, spare); spare.Cost = 8 + o * bps + 9 + o * Prec + Rice(w, spare, n); Take(); }
        }
        if (p.Cost >= 8 + (long)n * bps) { p.Kind = 1; p.Cost = 8 + (long)n * bps; }
    }
    static void Predict(int[] x, int n, Plan p) { int o = p.Order, sh = p.Shift; var c = p.Coef; var r = p.Res; for (int i = o; i < n; i++) { int s = 0; for (int j = 0; j < o; j++) s += c[j] * x[i - 1 - j]; r[i] = x[i] - (s >> sh); } }
    static void Sub(Bits o, int[] x, Plan p, int n, int bps) {
        void Head(int t) => o.Put((uint)t << 1, 8); if (p.Kind == 0) { Head(0); o.Put((uint)x[0], bps); return; } if (p.Kind == 1) { Head(1); for (int i = 0; i < n; i++) o.Put((uint)x[i], bps); return; } Head(p.Kind == 2 ? 8 + p.Order : 32 + p.Order - 1); for (int i = 0; i < p.Order; i++) o.Put((uint)x[i], bps);
        if (p.Kind == 3) { o.Put(Prec - 1, 4); o.Put((uint)p.Shift, 5); for (int j = 0; j < p.Order; j++) o.Put((uint)p.Coef[j], Prec); } o.Put(0, 2); o.Put((uint)p.Part, 4); int len = n >> p.Part, at = p.Order; for (int i = 0; i < 1 << p.Part; i++) { int k = p.K[i]; o.Put((uint)k, 4); for (int e = (i + 1) * len; at < e; at++) { uint u = Zig(p.Res[at]); o.Zeros((int)(u >> k)); o.Put(1u << k | u & ((1u << k) - 1), k + 1); } }
    }
    static void Frame(Work w, int n, long number, Plan spare) {
        var s = MemoryMarshal.Cast<byte, short>(w.Raw.AsSpan(0, n * 4)); int[] l = w.Ch[0], r = w.Ch[1], m = w.Ch[2], d = w.Ch[3]; for (int i = 0; i < n; i++) { l[i] = s[2 * i]; r[i] = s[2 * i + 1]; d[i] = l[i] - r[i]; m[i] = l[i] + r[i] >> 1; }
        long cl = Rough(l, n), cr = Rough(r, n), cm = Rough(m, n), cd = Rough(d, n), best = cl + cr; int way = 1; if (cl + cd < best) { best = cl + cd; way = 8; } if (cr + cd < best) { best = cr + cd; way = 9; } if (cm + cd < best) way = 10; var (a, b) = way switch { 1 => (0, 1), 8 => (0, 3), 9 => (3, 1), _ => (2, 3) }; int ba = a == 3 ? 17 : 16, bb = b == 3 ? 17 : 16; Choose(w, a, n, ba, spare); Choose(w, b, n, bb, spare);
        var o = w.Out; o.Clear(); o.Put(0xFFF8, 16); o.Put(n == Block ? 12u : 7u, 4); o.Put(10, 4); o.Put((uint)way, 4); o.Put(4, 3); o.Put(0, 1); uint u = (uint)number; if (u < 0x80) o.Put(u, 8); else if (u < 0x800) { o.Put(0xC0 | u >> 6, 8); o.Put(0x80 | u & 63, 8); } else if (u < 0x10000) { o.Put(0xE0 | u >> 12, 8); o.Put(0x80 | u >> 6 & 63, 8); o.Put(0x80 | u & 63, 8); } else { o.Put(0xF0 | u >> 18, 8); o.Put(0x80 | u >> 12 & 63, 8); o.Put(0x80 | u >> 6 & 63, 8); o.Put(0x80 | u & 63, 8); }
        if (n != Block) o.Put((uint)(n - 1), 16); byte c8 = 0; for (int i = 0; i < o.N; i++) c8 = C8[c8 ^ o.B[i]]; o.Put(c8, 8); Sub(o, w.Ch[a], w.P[a], n, ba); Sub(o, w.Ch[b], w.P[b], n, bb); o.Even(); ushort c = 0; for (int i = 0; i < o.N; i++) c = (ushort)(c << 8 ^ C16[c >> 8 ^ o.B[i]]); o.Put(c, 16);
    }

    /// <summary>Packs raw sound into a FLAC file. Where the raw file is empty, almost nothing is written.</summary>
    public static void Write(SafeFileHandle raw, long frames, string path, IEnumerable<(string, string)> tags, CancellationToken stop) {
        using var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 18); int blocks = (int)((frames + Block - 1) / Block); var info = new byte[34]; f.Write("fLaC"u8); void Head(int type, bool last, int len) => f.Write(new[] { (byte)(type | (last ? 128 : 0)), (byte)(len >> 16), (byte)(len >> 8), (byte)len }); Head(0, false, 34); f.Write(info);
        using var tg = new MemoryStream(); void Str(string s) { var b = Encoding.UTF8.GetBytes(s); var l = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(l, b.Length); tg.Write(l); tg.Write(b); } Str("Raden"); var ts = tags.Where(t => !string.IsNullOrEmpty(t.Item2)).ToArray(); { var l = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(l, ts.Length); tg.Write(l); } foreach (var (k, v) in ts) Str(k + "=" + v); Head(4, false, (int)tg.Length); tg.WriteTo(f);
        int step = Math.Max(1, (blocks + 900_000 - 1) / 900_000), pts = (blocks + step - 1) / step; var table = new byte[pts * 18]; Head(3, true, table.Length); long tableAt = f.Position; f.Write(table); long first = f.Position; using var md = IncrementalHash.CreateHash(HashAlgorithmName.MD5); var w = new Work(); var spare = new Plan(); int least = int.MaxValue, most = 0;
        for (int i = 0; i < blocks; i++) {
            if ((i & 63) == 0) stop.ThrowIfCancellationRequested(); int n = (int)Math.Min(Block, frames - (long)i * Block), by = n * 4, got = 0; var b = w.Raw.AsSpan(0, by); while (got < by) { int r = RandomAccess.Read(raw, b[got..], (long)i * Block * 4 + got); if (r <= 0) break; got += r; } b[got..].Clear(); md.AppendData(b);
            Frame(w, n, i, spare); if (i % step == 0) { var e = table.AsSpan(i / step * 18); BinaryPrimitives.WriteInt64BigEndian(e, (long)i * Block); BinaryPrimitives.WriteInt64BigEndian(e[8..], f.Position - first); BinaryPrimitives.WriteUInt16BigEndian(e[16..], (ushort)n); } f.Write(w.Out.B, 0, w.Out.N); least = Math.Min(least, w.Out.N); most = Math.Max(most, w.Out.N); }
        BinaryPrimitives.WriteUInt16BigEndian(info, Block); BinaryPrimitives.WriteUInt16BigEndian(info.AsSpan(2), Block); info[4] = (byte)(least >> 16); info[5] = (byte)(least >> 8); info[6] = (byte)least; info[7] = (byte)(most >> 16); info[8] = (byte)(most >> 8); info[9] = (byte)most; ulong z = (ulong)Rate << 44 | 1UL << 41 | 15UL << 36 | (ulong)frames; BinaryPrimitives.WriteUInt64BigEndian(info.AsSpan(10), z); md.GetHashAndReset().CopyTo(info, 18); f.Position = 8; f.Write(info); f.Position = tableAt; f.Write(table); f.Flush();
    }
}

/// <summary>Reads back what <see cref="Flac"/> has written, at any place. The last blocks stay unpacked, so that reading on costs nothing.</summary>
public sealed class FlacFile : ISound, IDisposable {
    readonly SafeFileHandle _h; readonly long[] _at; readonly long _first; public long Frames { get; } readonly object _lk = new(); readonly (int ix, short[] s, long used)[] _keep = new (int, short[], long)[4]; long _tick; byte[] _b = new byte[1 << 15]; readonly int[] _x = new int[Flac.Block], _y = new int[Flac.Block];
    public FlacFile(string path) {
        _h = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete); try {
            var b = new byte[8]; long p = 4; RandomAccess.Read(_h, b.AsSpan(0, 4), 0); if (!b.AsSpan(0, 4).SequenceEqual("fLaC"u8)) throw new InvalidDataException("no FLAC file"); for (bool last = false; !last;) {
                if (RandomAccess.Read(_h, b.AsSpan(0, 4), p) < 4) throw new InvalidDataException("the FLAC file is cut off"); last = b[0] > 127; int type = b[0] & 127, len = b[1] << 16 | b[2] << 8 | b[3]; p += 4;
                if (type == 0) { var q = new byte[34]; RandomAccess.Read(_h, q, p); ulong z = BinaryPrimitives.ReadUInt64BigEndian(q.AsSpan(10)); Frames = (long)(z & 0xFFFFFFFFF); if (z >> 44 != Flac.Rate || (z >> 41 & 7) != 1 || (z >> 36 & 31) != 15 || BinaryPrimitives.ReadUInt16BigEndian(q) != Flac.Block) throw new InvalidDataException("not written by Raden"); }
                else if (type == 3) { var q = new byte[len]; int got = 0; while (got < len) { int r = RandomAccess.Read(_h, q.AsSpan(got), p + got); if (r <= 0) break; got += r; } _at = new long[len / 18 + 1]; for (int i = 0; i < len / 18; i++) { if (BinaryPrimitives.ReadInt64BigEndian(q.AsSpan(i * 18)) != (long)i * Flac.Block) throw new InvalidDataException("not written by Raden"); _at[i] = BinaryPrimitives.ReadInt64BigEndian(q.AsSpan(i * 18 + 8)); } } p += len; }
            _first = p; if (_at == null || _at.Length - 1 != (Frames + Flac.Block - 1) / Flac.Block) throw new InvalidDataException("not written by Raden"); _at[^1] = RandomAccess.GetLength(_h) - p; for (int i = 1; i < _at.Length; i++) if (_at[i] <= _at[i - 1]) throw new InvalidDataException("the FLAC file is cut off");
        } catch { _h.Dispose(); throw; }
        for (int i = 0; i < 4; i++) _keep[i].ix = -1;
    }
    public void Dispose() => _h.Dispose();
    public void Read(long frame, Span<float> d) {
        d.Clear(); int n = d.Length / 2, i = (int)Math.Clamp(-frame, 0, n); lock (_lk) while (i < n) { long f = frame + i; if (f >= Frames) return; int ix = (int)(f / Flac.Block), o = (int)(f % Flac.Block), len = (int)Math.Min(Flac.Block, Frames - (long)ix * Flac.Block), k = Math.Min(n - i, len - o); var s = Get(ix, len); for (int q = 0; q < 2 * k; q++) d[2 * i + q] = s[2 * o + q] / 32768f; i += k; }
    }
    short[] Get(int ix, int len) { int old = 0; for (int i = 0; i < 4; i++) { if (_keep[i].ix == ix) { _keep[i].used = ++_tick; return _keep[i].s; } if (_keep[i].used < _keep[old].used) old = i; } var s = _keep[old].s ?? new short[Flac.Block * 2]; _keep[old] = (-1, s, 0); Unpack(ix, len, s); _keep[old] = (ix, s, ++_tick); return s; }

    int _p, _bit; uint Bits(int n) { uint v = 0; while (n > 0) { int can = 8 - _bit, k = Math.Min(can, n); v = v << k | (uint)(_b[_p] >> can - k & (1 << k) - 1); _bit += k; n -= k; if (_bit == 8) { _bit = 0; _p++; } } return v; }
    int Signed(int n) => (int)(Bits(n) << 32 - n) >> 32 - n; int Unary() { int z = 0; while (true) { int left = _b[_p] << _bit & 255; if (left == 0) { z += 8 - _bit; _bit = 0; _p++; if (_p >= _b.Length - 8) throw new InvalidDataException("damaged"); continue; } int c = BitOperations.LeadingZeroCount((uint)left) - 24; z += c; _bit += c + 1; if (_bit == 8) { _bit = 0; _p++; } return z; } }
    void Unpack(int ix, int n, short[] s) {
        int by = (int)(_at[ix + 1] - _at[ix]); if (_b.Length < by + 16) _b = new byte[by + 1024]; int got = 0; while (got < by) { int r = RandomAccess.Read(_h, _b.AsSpan(got, by - got), _first + _at[ix] + got); if (r <= 0) throw new EndOfStreamException(); got += r; } Array.Clear(_b, by, 16); _p = 2; _bit = 0; int size = (int)Bits(4); Bits(4); int way = (int)Bits(4); Bits(4); int lead = BitOperations.LeadingZeroCount((uint)(byte)~_b[_p] ) - 24; _p += Math.Max(1, lead); if (size == 7) _p += 2; _p++;
        Channel(_x, n, way == 9 ? 17 : 16); Channel(_y, n, way is 8 or 10 ? 17 : 16); int[] x = _x, y = _y; switch (way) { case 8: for (int i = 0; i < n; i++) y[i] = x[i] - y[i]; break; case 9: for (int i = 0; i < n; i++) x[i] += y[i]; break; case 10: for (int i = 0; i < n; i++) { int d = y[i], m = x[i] << 1 | d & 1; x[i] = m + d >> 1; y[i] = m - d >> 1; } break; } for (int i = 0; i < n; i++) { s[2 * i] = (short)x[i]; s[2 * i + 1] = (short)y[i]; }
    }
    void Channel(int[] x, int n, int bps) {
        int t = (int)Bits(8) >> 1; if (t == 0) { Array.Fill(x, Signed(bps), 0, n); return; } if (t == 1) { for (int i = 0; i < n; i++) x[i] = Signed(bps); return; } int o = t >= 32 ? t - 31 : t - 8, sh = 0; if (o > Flac.MaxOrder || t is > 12 and < 32) throw new InvalidDataException("not written by Raden"); for (int i = 0; i < o; i++) x[i] = Signed(bps); Span<int> c = stackalloc int[Flac.MaxOrder]; if (t >= 32) { int pr = (int)Bits(4) + 1; sh = Signed(5); for (int j = 0; j < o; j++) c[j] = Signed(pr); } Bits(2);
        int part = (int)Bits(4), len = n >> part, at = o; for (int i = 0; i < 1 << part; i++) { int k = (int)Bits(4); for (int e = (i + 1) * len; at < e; at++) { uint u = (uint)Unary() << k | Bits(k); x[at] = (int)(u >> 1) ^ -(int)(u & 1); } }
        if (t >= 32) for (int i = o; i < n; i++) { int s = 0; for (int j = 0; j < o; j++) s += c[j] * x[i - 1 - j]; x[i] += s >> sh; } else if (o == 1) for (int i = 1; i < n; i++) x[i] += x[i - 1]; else if (o == 2) for (int i = 2; i < n; i++) x[i] += 2 * x[i - 1] - x[i - 2];
    }
}
