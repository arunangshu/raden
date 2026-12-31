using System.Net.Http.Headers;
using System.Text.Json;
namespace Raden.Audio;

/// <summary>What Shazam says about a piece of sound. <paramref name="At"/>: where in the song it begins, in seconds, not a number when unknown; <paramref name="Length"/>: of the whole song, 0 when unknown;
/// <paramref name="Skew"/>: how far speed and pitch are from the original. Wrong answers tend to have a large one, but so does a record that a DJ plays faster.</summary>
public sealed record Heard(string Id, string Title, string Artist, string Album, string Art, double At, double Length, double Skew);

/// <summary>
/// A fingerprint of sound for Shazam: the loudest points of the spectrum in four bands, as time, pitch and strength. No sound can be made from it again that would be more than a few peeps.
/// Method and layout after shazam-for-real by Aleksey Martynov (ISC licence, see THIRD-PARTY-NOTICES).
/// </summary>
public sealed class Fingerprint {
    public const int Rate = 16000; const int Step = 128, Win = 2048, Bins = Win / 2 + 1, Wide = 45, Tall = 10, Lo = 32, Hi = 704; const float Least = 1f / 512 / 512; static readonly float Ln0 = MathF.Log(Least); static readonly float[] Edge = { 250, 520, 1450, 3500, 5500 };
    static readonly float[] Hann = Enumerable.Range(0, Win).Select(i => (float)(.5 - .5 * Math.Cos(2 * Math.PI * i / (Win - 1)))).ToArray();
    readonly record struct Peak(int T, float Bin, float Mag); readonly Fft _fft = new(Win); readonly float[] _ring = new float[Win]; readonly List<float[]> _s = new(); readonly List<Peak>[] _band = { new(), new(), new(), new() }; int _n, _part;
    public int Samples => _n / Step * Step; public double Seconds => _n / (double)Rate; public int Peaks => _band.Sum(b => b.Count);

    /// <summary>Mono, 16 kHz.</summary>
    public void Feed(ReadOnlySpan<float> x) { foreach (float v in x) { _ring[_n++ % Win] = v; if (++_part == Step) { _part = 0; if (_n >= Win) Stripe(); } } }
    void Stripe() {
        int p = _n % Win; for (int i = 0; i < Win; i++) { _fft.Re[i] = _ring[(p + i) % Win] * Hann[i]; _fft.Im[i] = 0; } _fft.Run(); var m = new float[Bins]; for (int k = 0; k < Bins; k++) m[k] = 2 * (_fft.Re[k] * _fft.Re[k] + _fft.Im[k] * _fft.Im[k]); _s.Add(m);
        int t = _s.Count - Wide - 1; if (t < Wide) return; var c = _s[t]; for (int k = Lo; k < Hi; k++) {
            float v = c[k]; if (v < Least || c[k - 1] >= v || c[k + 1] >= v || !Top(t, k, v, 3, Tall) || !Top(t, k, v, Wide, 1)) continue; float a = Mag(c[k - 1]), b = Mag(v), g = Mag(c[k + 1]), bin = k + (a - g) / (a - 2 * b + g) / 2, f = bin * Rate / Win; for (int q = 0; q < 4; q++) if (f >= Edge[q] && f < Edge[q + 1]) _band[q].Add(new(t, bin, b)); }
    }
    bool Top(int t, int k, float v, int dt, int dk) { for (int i = -dt; i <= dt; i++) { var s = _s[t + i]; for (int j = -dk; j <= dk; j++) if ((i != 0 || j != 0) && s[k + j] >= v) return false; } return true; }
    static float Mag(float v) => 18 * 1024 * (1 - MathF.Log(Math.Max(v, 1e-20f)) / Ln0);

    /// <summary>The fingerprint of everything fed so far, in the form that Shazam reads.</summary>
    public byte[] Bytes() {
        var parts = new byte[4][]; int most = 12 + _s.Count / 12; for (int q = 0; q < 4; q++) {
            using var o = new MemoryStream(); using var w = new BinaryWriter(o); int at = 0; foreach (var p in _band[q].OrderByDescending(p => p.Mag).Take(most).OrderBy(p => p.T)) { if (p.T - at >= 100) { w.Write((byte)255); w.Write(at = p.T); } w.Write((byte)(p.T - at)); w.Write((ushort)Math.Clamp(p.Mag, 1, 65535)); w.Write((ushort)Math.Clamp(64 * p.Bin, 64, 65535)); at = p.T; } while (o.Length % 4 != 0) w.Write((byte)0); parts[q] = o.ToArray(); }
        int body = 8 + parts.Sum(p => 8 + p.Length); using var all = new MemoryStream(); using var h = new BinaryWriter(all); void U(uint v) => h.Write(v);
        U(0xCAFE2580); U(0); U((uint)body); U((10u << 25 | 1u << 20 | 3u << 15 | 7u << 10) ^ 0x80000000); U(0); U(0); U(0); U(3u << 27); U(0); U(0); U((uint)Samples); U(0x007C0000); U(0x40000000); U((uint)body); for (int q = 0; q < 4; q++) { U(0x60030040 + (uint)q); U((uint)parts[q].Length); h.Write(parts[q]); }
        var b = all.ToArray(); BitConverter.TryWriteBytes(b.AsSpan(4), Crc(b.AsSpan(8))); return b;
    }
    static uint Crc(ReadOnlySpan<byte> d) { uint c = ~0u; foreach (byte b in d) { c ^= b; for (int i = 0; i < 8; i++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; } return ~c; }
}

/// <summary>Asks Shazam which song a fingerprint belongs to. Nothing else leaves the computer: no sound, no name, no place, and a new random number instead of an identity at every start of Raden.</summary>
public static class Shazam {
    static readonly string Me = Guid.NewGuid().ToString(); static readonly HttpClient Http = Make(); static HttpClient Make() { var h = new HttpClient { Timeout = TimeSpan.FromSeconds(8) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("Raden/1.1"); return h; }
    /// <summary>The song, or how much sound in seconds Shazam wants to hear before it is asked again (0: it does not know this song). Throws when there is no answer.</summary>
    public static async Task<(Heard song, double more)> Ask(Fingerprint f, string tag, CancellationToken ct = default) {
        var body = JsonSerializer.SerializeToUtf8Bytes(new { signatures = new[] { new { uri = "data:audio/vnd.shazam.sig;base64," + Convert.ToBase64String(f.Bytes()), samplems = (int)(f.Samples * 1000L / Fingerprint.Rate) } }, timezone = "GMT" }); using var c = new ByteArrayContent(body); c.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var r = await Http.PostAsync($"https://amp.shazam.com/match/v1/en/US/android/{Me}/{tag}", c, ct); r.EnsureSuccessStatusCode(); using var d = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct)); return Read(d.RootElement);
    }
    /// <summary>The cover of a song, from Apple's picture servers only.</summary>
    public static async Task<byte[]> Cover(string url, CancellationToken ct = default) { if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https" || !(u.Host.EndsWith(".mzstatic.com") || u.Host.EndsWith(".shazam.com"))) return null; using var r = await Http.GetAsync(u, HttpCompletionOption.ResponseHeadersRead, ct); if (!r.IsSuccessStatusCode || r.Content.Headers.ContentLength is > 4_000_000) return null; var b = await r.Content.ReadAsByteArrayAsync(ct); return b.Length is > 100 and < 4_000_000 ? b : null; }
    static JsonElement? In(JsonElement e, params string[] path) { foreach (var p in path) { if (e.ValueKind == JsonValueKind.Array) { if (e.GetArrayLength() == 0) return null; e = e[0]; } if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return null; } return e; }
    static string Str(JsonElement e, params string[] path) => In(e, path) is { ValueKind: JsonValueKind.String } s ? s.GetString() : ""; static double Num(JsonElement e, double none, params string[] path) => In(e, path) is { ValueKind: JsonValueKind.Number } n ? n.GetDouble() : none;
    internal static (Heard, double) Read(JsonElement root) {
        if (In(root, "results", "matches", "id") is not { } idv) return (null, Num(root, 0, "results", "retry", "retryInMilliseconds") / 1000); string id = idv.ToString(); if (In(root, "resources", "shazam-songs", id, "attributes") is not { } a) return (null, 0);
        var song = In(root, "resources", "shazam-songs", id).Value; string album = Str(song, "relationships", "albums", "data", "id"); if (album != "") album = Str(root, "resources", "albums", album, "attributes", "name"); if (album.EndsWith(" - Single")) album = "";
        return (new(id, Str(a, "title"), Str(a, "artist"), album, Str(a, "images", "coverArt"), Num(song, double.NaN, "meta", "matchOffset"), Num(song, 0, "meta", "duration"), Math.Max(Math.Abs(Num(song, 0, "meta", "timeSkew")), Math.Abs(Num(song, 0, "meta", "frequencySkew")))), 0);
    }

    /// <summary>--name-test: names a file of raw sound (48 kHz stereo, 16 bit) from a given second on.</summary>
    public static int Test(string pcm, double from) {
        var b = File.ReadAllBytes(pcm); var f = new Fingerprint(); var d = new Third(); double next = 3; var o = new List<float>(); string tag = Guid.NewGuid().ToString(); for (long i = (long)(from * 48000) * 4; i + 4 <= b.Length; i += 4) {
            o.Clear(); d.Run((BitConverter.ToInt16(b, (int)i) + BitConverter.ToInt16(b, (int)i + 2)) / 65536f, o); if (o.Count == 0) continue; f.Feed(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(o)); if (f.Seconds < next || f.Samples * (long)1000 / Fingerprint.Rate < next * 1000) continue;
            var t = System.Diagnostics.Stopwatch.StartNew(); var (s, more) = Ask(f, tag).GetAwaiter().GetResult(); Console.WriteLine($"{f.Seconds:0.0} s heard, {f.Peaks} peaks, {f.Bytes().Length} bytes, answer in {t.ElapsedMilliseconds} ms: {(s != null ? s.ToString() : $"nothing, ask again at {more:0.0} s")}"); if (s != null) return 0; if (more <= next) return 1; next = more; } return 1;
    }
}

/// <summary>48 kHz to 16 kHz, one sample at a time.</summary>
public sealed class Third {
    const int N = 72; static readonly float[] H = Make(); readonly float[] _z = new float[N]; int _p, _k; static float[] Make() { var h = new float[N]; double s = 0; for (int i = 0; i < N; i++) { double x = i - (N - 1) / 2.0, w = .42 - .5 * Math.Cos(2 * Math.PI * (i + .5) / N) + .08 * Math.Cos(4 * Math.PI * (i + .5) / N); s += h[i] = (float)(w * Math.Sin(2 * Math.PI * 7000 / 48000 * x) / (Math.PI * x)); } for (int i = 0; i < N; i++) h[i] /= (float)s; return h; }
    public void Run(float x, List<float> to) { _z[_p] = x; _p = (_p + 1) % N; if (++_k < 3) return; _k = 0; float y = 0; for (int i = 0; i < N; i++) y += _z[(_p + i) % N] * H[i]; to.Add(y); }
}
