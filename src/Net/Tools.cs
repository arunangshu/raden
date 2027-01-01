using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace Raden.Net;

/// <summary>What went wrong, in words for the person in front of the screen. Kind: auth, rate, gone, engine, network, drm, other.</summary>
public sealed class NetError(string kind, string text) : Exception(text) { public readonly string Kind = kind; }

/// <summary>The programs that do the fetching: yt-dlp, ffmpeg, and a JavaScript runtime that yt-dlp needs for YouTube. What is installed is used; what is missing is fetched once from its makers, checked, and kept in Raden's own folder.</summary>
public static class Tools {
    public static readonly HttpClient Http = Client(); static HttpClient Client() { var h = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All, MaxAutomaticRedirections = 8 }) { Timeout = TimeSpan.FromSeconds(25) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0 Safari/537.36"); h.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en"); return h; }
    public static string Dir => Path.Combine(Log.Dir, "tools");
    static readonly SemaphoreSlim _one = new(1, 1); static string _yt, _ff, _js; static string Own(string f) => Path.Combine(Dir, f);
    static string OnPath(string exe) { foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)) try { var f = Path.Combine(d.Trim('"', ' '), exe); if (File.Exists(f)) return f; } catch { } return null; }
    /// <summary>For tests: behaves as if nothing were installed.</summary>
    public static bool Bare;

    /// <summary>yt-dlp. Raden's own copy comes first, because that one can be renewed.</summary>
    public static async Task<string> YtDlp(Action<string, float> tell, CancellationToken ct) {
        if (_yt != null && File.Exists(_yt)) return _yt; await _one.WaitAsync(ct); try {
            if (File.Exists(Own("yt-dlp.exe"))) return _yt = Own("yt-dlp.exe"); if (!Bare && OnPath("yt-dlp.exe") is { } p && new FileInfo(p).Length > 4_000_000) return _yt = p; /* the small ones are only starters for a Python that may be out of date */ return _yt = await FetchYtDlp(tell, ct);
        } finally { _one.Release(); }
    }
    static async Task<string> FetchYtDlp(Action<string, float> tell, CancellationToken ct) {
        const string U = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/"; string sums = await Text(U + "SHA2-256SUMS", ct), sum = sums.Split('\n').Select(l => l.Trim()).First(l => l.EndsWith(" yt-dlp.exe")).Split(' ')[0]; var f = await Fetch(U + "yt-dlp.exe", "yt-dlp.exe", sum, "Fetching yt-dlp, only this once", tell, ct); Log.Write("yt-dlp fetched"); return f;
    }
    /// <summary>Sites change and yt-dlp follows: a new copy after an error, or every two weeks.</summary>
    public static async Task<bool> Renew(Action<string, float> tell, CancellationToken ct) { await _one.WaitAsync(ct); try { var f = new FileInfo(Own("yt-dlp.exe")); if (f.Exists && DateTime.UtcNow - f.LastWriteTimeUtc < TimeSpan.FromHours(6)) return false; _yt = await FetchYtDlp(tell, ct); return true; } finally { _one.Release(); } }
    public static bool Old => _yt != null && DateTime.UtcNow - File.GetLastWriteTimeUtc(_yt) > TimeSpan.FromDays(14);

    /// <summary>Is ffmpeg there already?</summary>
    public static bool HasFfmpeg => _ff != null && File.Exists(_ff) || File.Exists(Own("ffmpeg\\ffmpeg.exe")) || !Bare && OnPath("ffmpeg.exe") != null;
    /// <summary>The folder of ffmpeg.</summary>
    public static async Task<string> Ffmpeg(Action<string, float> tell, CancellationToken ct) {
        if (_ff != null && File.Exists(_ff)) return _ff; await _one.WaitAsync(ct); try {
            if (File.Exists(Own("ffmpeg\\ffmpeg.exe"))) return _ff = Own("ffmpeg\\ffmpeg.exe"); if (!Bare && OnPath("ffmpeg.exe") is { } p) return _ff = p;
            const string U = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/", N = "ffmpeg-master-latest-win64-lgpl-shared.zip"; string sums = await Text(U + "checksums.sha256", ct), sum = sums.Split('\n').Select(l => l.Trim()).First(l => l.EndsWith(" " + N)).Split(' ')[0]; var z = await Fetch(U + N, "ffmpeg.zip", sum, "Fetching ffmpeg, only this once", tell, ct);
            var d = Own("ffmpeg"); Directory.CreateDirectory(d); using (var a = ZipFile.OpenRead(z)) foreach (var e in a.Entries.Where(e => e.FullName.Contains("/bin/") && e.Name != "" && e.Name != "ffplay.exe").OrderBy(e => e.Name == "ffmpeg.exe")) e.ExtractToFile(Path.Combine(d, e.Name), true); File.Delete(z); Log.Write("ffmpeg fetched"); return _ff = Own("ffmpeg\\ffmpeg.exe");
        } finally { _one.Release(); }
    }
    /// <summary>The runtime as yt-dlp wants to hear it: "deno:path" or "node:path".</summary>
    public static async Task<string> Js(Action<string, float> tell, CancellationToken ct) {
        if (_js != null) return _js; await _one.WaitAsync(ct); try {
            if (File.Exists(Own("deno.exe"))) return _js = "deno:" + Own("deno.exe"); if (!Bare) { if (OnPath("deno.exe") is { } p && await Version(p) >= 2.03) return _js = "deno:" + p; if (OnPath("node.exe") is { } n && await Version(n) >= 22) return _js = "node:" + n; }
            const string U = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip"; string sum = Regex.Match(await Text(U + ".sha256sum", ct), "[0-9A-Fa-f]{64}").Value; var z = await Fetch(U, "deno.zip", sum, "Fetching deno, only this once", tell, ct); using (var a = ZipFile.OpenRead(z)) a.Entries.First(e => e.Name == "deno.exe").ExtractToFile(Own("deno.exe"), true); File.Delete(z); Log.Write("deno fetched"); return _js = "deno:" + Own("deno.exe");
        } finally { _one.Release(); }
        static async Task<double> Version(string exe) { try { string v = ""; await Run(exe, new[] { "--version" }, l => v += l + " ", null, default, 15); var m = Regex.Match(v, @"(\d+)\.(\d+)"); return m.Success ? int.Parse(m.Groups[1].Value) + int.Parse(m.Groups[2].Value) / 100.0 : 0; } catch { return 0; } }
    }
    static async Task<string> Text(string url, CancellationToken ct) { try { return await Http.GetStringAsync(url, ct); } catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { throw new NetError("network", "The internet cannot be reached at the moment."); } }
    /// <summary>Fetches a file, compares it with the checksum its makers publish, and only then gives it its name.</summary>
    static async Task<string> Fetch(string url, string name, string sha, string what, Action<string, float> tell, CancellationToken ct) {
        Directory.CreateDirectory(Dir); string part = Own(name + ".part"), to = Own(name); if (sha is not { Length: 64 }) throw new NetError("other", "The helper program could not be checked, so it was not used."); for (int turn = 0; ; turn++) try {
            tell?.Invoke(what, 0); using var h = new HttpRequestMessage(HttpMethod.Get, url); using var r = await Http.SendAsync(h, HttpCompletionOption.ResponseHeadersRead, ct); r.EnsureSuccessStatusCode(); long all = r.Content.Headers.ContentLength ?? 0, got = 0; using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var s = await r.Content.ReadAsStreamAsync(ct)) using (var f = File.Create(part)) { var b = new byte[1 << 17]; while (true) { using var slow = CancellationTokenSource.CreateLinkedTokenSource(ct); slow.CancelAfter(30000); int n = await s.ReadAsync(b, slow.Token); if (n == 0) break; hash.AppendData(b, 0, n); await f.WriteAsync(b.AsMemory(0, n), ct); got += n; if (all > 0) tell?.Invoke(what, got / (float)all); } }
            if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(sha, StringComparison.OrdinalIgnoreCase)) throw new IOException("wrong checksum of " + name); File.Move(part, to, true); return to;
        } catch (Exception e) when (!ct.IsCancellationRequested) { Log.Write($"fetch {name}: {e.Message}"); try { File.Delete(part); } catch { } if (turn >= 2) throw new NetError("network", "A helper program could not be fetched. Is the internet there?"); await Task.Delay(1200, ct); }
    }

    /// <summary>Runs a program without a window and hands out its lines. It ends together with the token, and at the latest when Raden closes.</summary>
    public static async Task<int> Run(string exe, IEnumerable<string> args, Action<string> line, Action<string> err, CancellationToken ct, int seconds = 0) {
        var i = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Path.GetTempPath() }; foreach (var a in args) i.ArgumentList.Add(a); i.Environment["PYTHONIOENCODING"] = "utf-8"; i.Environment["PYTHONUTF8"] = "1";
        using var p = new Process { StartInfo = i }; p.OutputDataReceived += (_, e) => { if (e.Data != null) line?.Invoke(e.Data); }; p.ErrorDataReceived += (_, e) => { if (e.Data != null) err?.Invoke(e.Data); }; p.Start(); lock (_live) _live.Add(p); p.StandardInput.Close(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct); if (seconds > 0) end.CancelAfter(seconds * 1000); try { await p.WaitForExitAsync(end.Token); return p.ExitCode; } catch (OperationCanceledException) { Kill(p); if (ct.IsCancellationRequested) throw; throw new NetError("network", "That took too long. Please try again."); } finally { lock (_live) _live.Remove(p); }
    }
    /// <summary>Starts a program that hands out sound or pictures instead of lines. Close ends it.</summary>
    public static Process Open(string exe, IEnumerable<string> args, Action<string> err = null) { var i = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetTempPath() }; foreach (var a in args) i.ArgumentList.Add(a); var p = new Process { StartInfo = i }; p.ErrorDataReceived += (_, e) => { if (e.Data != null) err?.Invoke(e.Data); }; p.Start(); lock (_live) _live.Add(p); p.BeginErrorReadLine(); return p; }
    public static void Close(Process p) { lock (_live) if (!_live.Remove(p)) return; try { if (!p.HasExited) Kill(p); } catch { } p.Dispose(); }
    static readonly List<Process> _live = new(); static void Kill(Process p) { try { p.Kill(true); p.WaitForExit(3000); } catch { } } public static void StopAll() { Process[] l; lock (_live) l = _live.ToArray(); foreach (var p in l) Kill(p); }
}

/// <summary>A sign-in to YouTube, only for the case that YouTube insists on one. Kept encrypted for this Windows user; nothing but cookies of youtube.com is stored.</summary>
public static class Cookies {
    static string Store => Path.Combine(Log.Dir, "youtube.bin"); static readonly byte[] Salt = "Raden.youtube"u8.ToArray(); public static bool Has => File.Exists(Store);
    /// <summary>YouTube has refused the stored sign-in: its cookies are replaced now and then, and old ones stop working.</summary>
    public static bool Worn { get => Has && File.Exists(Store + ".worn"); set { try { if (value && Has) File.WriteAllText(Store + ".worn", ""); else File.Delete(Store + ".worn"); } catch { } } }
    static bool SignedIn(IEnumerable<string> names) { var n = names.ToHashSet(); return n.Contains("SAPISID") || n.Contains("__Secure-1PAPISID") || n.Contains("__Secure-3PAPISID"); }
    /// <summary>Takes a cookies.txt as browser extensions write it. Returns null, or what is wrong with it.</summary>
    public static string Import(string file) {
        try {
            if (new FileInfo(file).Length > 2_000_000) return "That is not a cookies file."; var keep = new List<string>(); var names = new HashSet<string>(); long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); bool any = false, old = false;
            foreach (var l in File.ReadAllText(file).TrimStart('\uFEFF').Split('\n')) { var q = l.TrimEnd('\r'); if (q.StartsWith('#') && !q.StartsWith("#HttpOnly_")) continue; var f = q.Split('\t'); if (f.Length != 7) continue; any = true; string d = f[0].Replace("#HttpOnly_", "").TrimStart('.').ToLowerInvariant(); if (d != "youtube.com" && !d.EndsWith(".youtube.com")) continue; if (double.TryParse(f[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x) && x > 0 && x < now) { old = true; continue; } keep.Add(q); names.Add(f[5]); }
            if (!any) return "That is not a cookies file (Netscape format)."; if (!SignedIn(names)) return old ? "These cookies have expired. Please export new ones." : "There is no YouTube sign-in in this file. Were you signed in?";
            Directory.CreateDirectory(Log.Dir); File.WriteAllBytes(Store, ProtectedData.Protect(Encoding.UTF8.GetBytes("# Netscape HTTP Cookie File\n\n" + string.Join('\n', keep) + "\n"), Salt, DataProtectionScope.CurrentUser)); Worn = false; Log.Write("cookies stored"); return null;
        } catch (Exception e) { Log.Write("cookies: " + e.GetType().Name); return "The file could not be read."; }
    }
    public static void Forget() { Worn = false; try { File.Delete(Store); } catch { } }
    /// <summary>YouTube may have handed out newer cookies during a run that went well; keeping them makes the sign-in last longer.</summary>
    public static void Renewed(string file) { try { var t = File.ReadAllText(file); if (!Has || !SignedIn(t.Split('\n').Select(l => l.Split('\t')).Where(f => f.Length == 7).Select(f => f[5]))) return; File.WriteAllBytes(Store, ProtectedData.Protect(Encoding.UTF8.GetBytes(t), Salt, DataProtectionScope.CurrentUser)); Worn = false; } catch (Exception e) { Log.Write("cookies: " + e.GetType().Name); } }
    /// <summary>Asks YouTube whether it knows the stored sign-in. Null: no answer.</summary>
    public static async Task<bool?> Works(CancellationToken ct) {
        try {
            if (!Has) return null; var t = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Store), Salt, DataProtectionScope.CurrentUser)); var all = t.Split('\n').Select(l => l.TrimEnd('\r').Split('\t')).Where(f => f.Length == 7).GroupBy(f => f[5]).Select(g => $"{g.Key}={g.Last()[6]}"); using var http = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(15) }; using var q = new HttpRequestMessage(HttpMethod.Get, "https://www.youtube.com/"); q.Headers.UserAgent.ParseAdd(Tools.Http.DefaultRequestHeaders.UserAgent.ToString()); q.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", all));
            using var r = await http.SendAsync(q, ct); if ((int)r.StatusCode is >= 300 and < 400) return false; if (!r.IsSuccessStatusCode) return null; var s = await r.Content.ReadAsStringAsync(ct); var m = Regex.Match(s, "\"LOGGED_IN\"\\s*:\\s*(true|false)"); bool? ok = m.Success ? m.Groups[1].Value == "true" : null; Log.Write($"sign-in {(ok == true ? "accepted" : ok == false ? "refused" : "unknown")}"); if (ok is { } k) Worn = !k; return ok;
        } catch (Exception e) when (!ct.IsCancellationRequested) { Log.Write("sign-in check: " + e.GetType().Name); return null; }
    }
    /// <summary>A copy for one run of yt-dlp, which writes into it; the caller deletes it.</summary>
    public static string Lend(string dir) { try { if (!Has) return null; var f = Path.Combine(dir, "c.txt"); File.WriteAllBytes(f, ProtectedData.Unprotect(File.ReadAllBytes(Store), Salt, DataProtectionScope.CurrentUser)); return f; } catch (Exception e) { Log.Write("cookies: " + e.GetType().Name); return null; } }
}
