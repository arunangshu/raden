using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.Wave;
namespace Raden.Net;

/// <summary>What is needed to listen to a video before it is fetched: where its sound is, which part people play again most, and small pictures of it.</summary>
public sealed class Peek {
    public string Sound = "", Agent = "", Info, Role = ""; public double Length; public long Size; /// <summary>The sound comes as a list of short pieces.</summary>
    public bool Pieces; /// <summary>Asked for in the quick way, which may miss some of the larger pictures. Good: the sound is as good as it gets.</summary>
    public bool Quick, Good; public DateTime Asked = DateTime.UtcNow;
    /// <summary>How often each part is played again, 0 to 1, or null when the site does not say.</summary>
    public float[] Replay; /// <summary>The start of the favourite part in seconds, or -1.</summary>
    public double Hot = -1; /// <summary>Where the listening was left, or -1.</summary>
    public double Left = -1;
    public string[] Pages = Array.Empty<string>(); public int TileW, TileH, Cols, Rows; public double Every; readonly ConcurrentDictionary<int, (byte[] px, int w, int h)> _got = new(); readonly ConcurrentDictionary<int, byte> _asked = new();
    /// <summary>A little before the favourite part, so that one hears it coming; without one a third of the way in, where most songs have begun in earnest.</summary>
    public double Start => Left >= 0 ? Left : Math.Min(Pieces ? 300 : 1e9, Hot >= 0 ? Math.Max(0, Hot - 3) : Length > 45 ? Length * .32 : 0);
    /// <summary>The still picture for a time: its sheet, and its place on it. Null while it is not there.</summary>
    public (int page, byte[] px, int w, int h, int col, int row)? Still(double t, string ff, CancellationToken ct) {
        if (Pages.Length == 0 || Every <= 0) return null; int i = Math.Max(0, (int)(t / Every)), per = Cols * Rows, p = i / per; if (p >= Pages.Length) { p = Pages.Length - 1; i = per - 1; } if (!_got.TryGetValue(p, out var g)) { if (_asked.TryAdd(p, 0)) _ = Task.Run(async () => { try { _got[p] = await Sheet(ff, Pages[p], ct); } catch (Exception e) { if (ct.IsCancellationRequested) _asked.TryRemove(p, out byte _); else Log.Write("stills: " + e.Message); } }); return null; }
        int rows = Math.Max(1, g.h / TileH), k = Math.Min(i % per, rows * Cols - 1); return (p, g.px, g.w, g.h, k % Cols, k / Cols);
    }
    /// <summary>The sheets are WebP, which not every Windows can read, so ffmpeg does it.</summary>
    async Task<(byte[], int, int)> Sheet(string ff, string url, CancellationToken ct) {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct); end.CancelAfter(15000); var p = Tools.Open(ff, new[] { "-v", "error", "-nostdin", "-i", url, "-frames:v", "1", "-f", "rawvideo", "-pix_fmt", "bgra", "pipe:1" }); try { using var m = new MemoryStream(); await p.StandardOutput.BaseStream.CopyToAsync(m, end.Token); int w = TileW * Cols, h = (int)(m.Length / 4 / w); if (h < TileH || m.Length != (long)w * h * 4) throw new IOException($"{m.Length} bytes do not make a sheet"); var b = m.ToArray(); for (int i = 3; i < b.Length; i += 4) b[i] = 255; return (b, w, h); } finally { Tools.Close(p); }
    }
}

public static partial class Finder {
    /// <summary>Asks for everything a preview needs. YouTube now and then hands out addresses that it refuses afterwards, all but their first megabyte; then another question helps.</summary>
    public static async Task<Peek> Listen(string url, string info, CancellationToken ct, Action<string, float> tell = null) {
        bool tube = url.Contains("youtube.com"), slow = !tube; async Task<Peek> One(string have, bool quick, CancellationToken c) { var k = Peek(have ?? await Info(url, c, tell, quick)); k.Quick = quick; bool no = await Refused(k, c); if (no || quick) Log.Write($"{(quick ? "quick" : "full")} answer as {k.Role}{(no ? ", refused" : "")}"); return no ? null : k; }
        try { if (await One(info, info == null && !slow, ct) is { } k) return k; } catch (NetError e) when (info == null && !slow && e.Kind is "engine" or "other" or "auth" or "site") { Log.Write("the quick question was not enough"); slow = true; }
        // both ways at once then: the quick one is often lucky the second time, the full one speaks to YouTube as a television, which is hardly ever refused
        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct); var run = new List<Task<Peek>> { One(null, false, end.Token) }; if (!slow) run.Add(One(null, true, end.Token)); Exception last = null; while (run.Count > 0) { var t = await Task.WhenAny(run); run.Remove(t); try { if (await t is { } k) { end.Cancel(); foreach (var r in run) _ = r.ContinueWith(x => x.Exception); return k; } } catch (Exception e) { ct.ThrowIfCancellationRequested(); if (last is not NetError { Kind: not "other" }) last = e; } }
        throw last ?? new NetError("refused", "YouTube refuses this video at the moment. Please try again.");
    }
    public static async Task<bool> Refused(Peek k, CancellationToken ct) {
        if (k.Pieces) return false; try { using var end = CancellationTokenSource.CreateLinkedTokenSource(ct); end.CancelAfter(6000); using var q = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, k.Sound); long at = k.Size > 3_000_000 ? k.Size / 2 : Math.Max(0, k.Size - 2000); q.Headers.Range = new(at, at + 999); if (k.Agent != "") { q.Headers.UserAgent.Clear(); q.Headers.TryAddWithoutValidation("User-Agent", k.Agent); } using var r = await Tools.Http.SendAsync(q, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, end.Token); return (int)r.StatusCode is 401 or 403 or 410; } catch (Exception) when (!ct.IsCancellationRequested) { return false; }
    }
    /// <summary>Reads out of yt-dlp's answer what a preview needs.</summary>
    public static Peek Peek(string info) {
        using var d = JsonDocument.Parse(info); var j = d.RootElement; if (j.O("live_status")?.GetString() is "is_live" or "is_upcoming") throw new NetError("gone", "This is a live broadcast. It can be heard when it is over."); var k = new Peek { Info = info, Length = j.D("duration") }; var all = j.O("formats").L().ToList(); if (all.Count == 0) all.Add(j);
        // only the sound if possible, in the language of the video, not too large, and not the half minute that some shops give away
        var f = all.Where(e => e.S("url").StartsWith("http") && e.S("acodec") != "none" && !(e.S("acodec") == "" && e.S("vcodec") == "" && e.S("width") != "") && e.S("protocol") is "" or "http" or "https" or "m3u8" or "m3u8_native" && e.O("has_drm") is not { ValueKind: JsonValueKind.True }).OrderBy(e => e.S("vcodec") is "none" ? 0 : 1).ThenByDescending(e => e.S("language_preference") == "" ? -1 : e.D("language_preference")).ThenBy(e => e.S("format_id").Contains("preview") || e.S("format_id").Contains("drc") ? 1 : 0).ThenBy(e => e.S("protocol").StartsWith("m3u8") ? 1 : 0).ThenBy(e => Math.Abs((e.D("abr") > 0 ? e.D("abr") : e.D("tbr") > 0 ? e.D("tbr") : 240) - 130)).Cast<JsonElement?>().FirstOrDefault(); if (f is not { } s) throw new NetError("other", "This one cannot be heard before it is downloaded.");
        k.Sound = s.S("url"); k.Role = System.Text.RegularExpressions.Regex.Match(k.Sound, @"[?&]c=(\w+)").Groups[1].Value; k.Pieces = s.S("protocol").StartsWith("m3u8"); k.Size = (long)s.D("filesize"); k.Good = all.Any(e => e.S("vcodec") == "none" && e.D("abr") >= 110 && !e.S("protocol").StartsWith("m3u8")); k.Agent = s.O("http_headers", "User-Agent")?.GetString() ?? "";
        // the curve of the replays. Every video begins at its beginning, and many people skip its end, so these two say nothing
        var h = j.O("heatmap").L().Select(e => (float)e.D("value")).ToArray(); if (h.Length >= 20 && k.Length > 30) { k.Replay = h; var m = new float[h.Length]; for (int i = 0; i < m.Length; i++) m[i] = (h[Math.Max(0, i - 1)] + 2 * h[i] + h[Math.Min(m.Length - 1, i + 1)]) / 4; int from = Math.Max(2, (int)Math.Ceiling(8 / k.Length * m.Length)), to = m.Length - Math.Max(3, m.Length / 25), at = from; for (int i = from; i < to; i++) if (m[i] > m[at]) at = i; float mid = m.OrderBy(v => v).ElementAt(m.Length / 2); if (m[at] > mid * 1.15f + .02f) k.Hot = at * k.Length / m.Length; }
        var b = all.Where(e => e.S("format_id").StartsWith("sb") && e.D("width") > 0 && e.D("rows") > 0 && e.D("fps") > 0 && e.O("fragments").L().Any()).OrderBy(e => e.D("width") >= 150 ? e.D("width") : 9000 - e.D("width")).Cast<JsonElement?>().FirstOrDefault(); if (b is { } q) { k.TileW = (int)q.D("width"); k.TileH = (int)q.D("height"); k.Cols = (int)q.D("columns"); k.Rows = (int)q.D("rows"); k.Every = 1 / q.D("fps"); k.Pages = q.O("fragments").L().Select(e => e.S("url")).Where(u => u.StartsWith("http")).ToArray(); } return k;
    }
}

/// <summary>The sound of a video straight from the internet. What has come in stays for some minutes, so that small jumps are heard at once.</summary>
public sealed class PeekSound : IWaveProvider, IDisposable {
    const int Rate = 48000, Blk = 4800, Ahead = 30, Behind = 360; public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);
    sealed class Feed { public long From, Have; public int Gone; public readonly List<short[]> B = new(); public bool End; public volatile bool Off; public Process P; public readonly StringBuilder Err = new(); }
    readonly bool _pieces; readonly string _ff, _url, _agent; readonly double _len; readonly object _lk = new(); Feed _f; long _at; float _g, _rise = 1f / (Rate * .25f), _v; bool _out, _off; float[] _tail = Array.Empty<float>(); int _tailAt; WasapiOut _dev; long _heard; public float Volume;
    public volatile string Error; /// <summary>The place that is heard now.</summary>
    public double Position { get { lock (_lk) return Math.Max(_f.From, _at - (_dev != null ? Rate / 16 : 0)) / (double)Rate; } }
    /// <summary>Nothing has come in yet for the place that is wanted.</summary>
    public bool Waiting { get { lock (_lk) return !_f.End && _at >= _f.From + _f.Have; } } public bool Begun { get { lock (_lk) return _heard > 0; } } public bool Ended { get { lock (_lk) return _f.End && _f.Have > 0 && _at >= _f.From + _f.Have; } }
    public int Feeds { get; private set; } public double Ready { get { lock (_lk) return (_f.From + _f.Have) / (double)Rate; } }

    public PeekSound(string ff, Peek k, double at, float volume, bool play = true) { _ff = ff; _url = k.Sound; _agent = k.Agent; _pieces = k.Pieces; _len = k.Length; Volume = volume; Start(at); if (play) _ = Task.Run(Open); }
    void Open() { try { var o = new WasapiOut(AudioClientShareMode.Shared, true, 60); o.PlaybackStopped += (_, e) => { if (e.Exception != null && !_off) { Log.Write("preview output: " + e.Exception.Message); Error ??= "The loudspeakers were taken away."; } }; o.Init(this); lock (_lk) if (_off) { o.Dispose(); return; } else _dev = o; o.Play(); } catch (Exception e) { Log.Write("preview output: " + e.Message); Error = "There is no output for sound."; } }
    void Start(double t) { if (_f != null) { _f.Off = true; var p = _f.P; if (p != null) Task.Run(() => Tools.Close(p)); } _at = (long)(t * Rate); var f = _f = new Feed { From = _at }; Feeds++; new Thread(() => Pump(f)) { IsBackground = true, Name = "preview" }.Start(); }
    void Pump(Feed f) {
        try {
            var a = new List<string> { "-v", "error", "-nostdin" }; if (_agent != "") a.AddRange(new[] { "-user_agent", _agent }); a.AddRange(new[] { "-reconnect", "1", "-reconnect_streamed", "1", "-reconnect_delay_max", "3" }); var go = new[] { "-ss", (f.From / (double)Rate).ToString("0.000", CultureInfo.InvariantCulture) }; /* ffmpeg finds no place in a list of pieces; there it has to hear everything before it */ if (!_pieces) a.AddRange(go); a.AddRange(new[] { "-i", _url }); if (_pieces) a.AddRange(go); a.AddRange(new[] { "-vn", "-sn", "-f", "s16le", "-ar", "48000", "-ac", "2", "pipe:1" });
            var p = Tools.Open(_ff, a, l => { lock (f.Err) if (f.Err.Length < 2000) f.Err.AppendLine(l); }); f.P = p; if (f.Off) { Tools.Close(p); return; } var s = p.StandardOutput.BaseStream; var b = new byte[Blk * 4]; while (!f.Off) {
                int n = 0, r; while (n < b.Length && (r = s.Read(b, n, b.Length - n)) > 0) n += r; if (n >= 4) { var q = new short[n / 4 * 2]; Buffer.BlockCopy(b, 0, q, 0, q.Length * 2); lock (_lk) { f.B.Add(q); f.Have += n / 4; while ((long)(f.Gone + 1) * Blk + f.From < _at - (long)Behind * Rate) f.B[f.Gone++] = null; } } if (n < b.Length) break;
                while (!f.Off) { lock (_lk) if (f.From + f.Have - _at < (long)Ahead * Rate) break; Thread.Sleep(60); } }
            if (f.Off) return; p.WaitForExit(2000); lock (_lk) f.End = true; if (f.Have == 0 && f.From / (double)Rate < _len - 2) { string e; lock (f.Err) e = f.Err.ToString(); Log.Write("preview: " + System.Text.RegularExpressions.Regex.Replace(e.Split('\n')[0].Trim(), @"https?://\S+", "(address)")); Error = "The sound of this video does not come."; }
        } catch (Exception e) { if (!f.Off) { Log.Write("preview: " + e.Message); Error = "The sound of this video does not come."; } } finally { if (f.P != null) Tools.Close(f.P); }
    }
    /// <summary>Goes to another place. What sounds now ends softly.</summary>
    public void Seek(double t) { lock (_lk) { t = Math.Clamp(t, 0, Math.Max(0, _len > 0 ? _len - .5 : t)); long to = (long)(t * Rate); var w = new float[960]; int n = 0; for (; n < 480 && Take(_at + n, out float l, out float r); n++) { float k = _g * (1 - n / 480f) * _v; w[n * 2] = l * k; w[n * 2 + 1] = r * k; } _tail = w[..(n * 2)]; _tailAt = 0; _g = 0; _rise = 1f / 960; if (to >= _f.From + (long)_f.Gone * Blk && to < _f.From + _f.Have) _at = to; else Start(t); } }
    bool Take(long at, out float l, out float r) { long i = at - _f.From; l = r = 0; if (i < 0 || i >= _f.Have) return false; var b = _f.B[(int)(i / Blk)]; int k = (int)(i % Blk) * 2; if (b == null || k + 1 >= b.Length) return false; l = b[k] / 32768f; r = b[k + 1] / 32768f; return true; }
    public int Read(byte[] buffer, int offset, int count) {
        var d = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(buffer.AsSpan(offset, count)); d.Clear(); lock (_lk) { float vol = Volume * Volume; for (int i = 0; i + 1 < d.Length; i += 2) { if (_tailAt + 1 < _tail.Length) { d[i] = _tail[_tailAt]; d[i + 1] = _tail[_tailAt + 1]; _tailAt += 2; } _v += (vol - _v) * .004f; if (_out) { _g = Math.Max(0, _g - 1f / (Rate * .07f)); if (_g <= 0) continue; } if (!Take(_at, out float l, out float r)) { _g = 0; continue; } if (!_out) _g = Math.Min(1, _g + _rise); d[i] += l * _g * _v; d[i + 1] += r * _g * _v; _at++; _heard++; } } return count;
    }
    /// <summary>Fades out and puts everything away.</summary>
    public void Dispose() { lock (_lk) { if (_out) return; _out = true; } _ = Task.Run(async () => { await Task.Delay(190); WasapiOut o; lock (_lk) { _off = true; o = _dev; _dev = null; _f.Off = true; } try { o?.Dispose(); } catch { } if (_f.P != null) Tools.Close(_f.P); lock (_lk) _f.B.Clear(); }); }
}
