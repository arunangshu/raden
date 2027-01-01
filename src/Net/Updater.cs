using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Raden.Net;

/// <summary>One published version: what has changed in it, and where its installer lies.</summary>
public sealed record Release(Version V, string[] Changes, string Url, long Size, string Sha) { public string File => $"Raden-Setup-{V}.exe"; }
public enum UpState { Offer, Loading, Checking, Ready, Asking, Failed }

/// <summary>Looks at GitHub for newer versions of Raden, fetches the installer and starts it. Without internet, or when nothing is new, nobody notices anything.</summary>
public sealed class Updater {
    const string Home = "https://api.github.com/repos/arunangshu/raden/releases?per_page=60", Files = "https://github.com/arunangshu/raden/releases/download/", Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{8C0B7C56-6C1E-4B0E-9C62-5D1F0E7A3B92}_is1";
    public static Version Mine { get; private set; } = Three(typeof(Updater).Assembly.GetName().Version); static string _feed = Home, _files = Files; static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
    public static bool Testing { get; private set; }
    /// <summary>For tests: another list of versions, only from this computer, and another version that Raden believes to be.</summary>
    public static void Test(string feed, string mine) { if (feed != null && Uri.TryCreate(feed, UriKind.Absolute, out var u) && u.IsLoopback && !u.IsFile) { _feed = feed; _files = u.GetLeftPart(UriPartial.Authority) + "/"; } if (Version.TryParse(mine, out var v)) Mine = Three(v); Testing = feed != null || mine != null; }
    static string Dir => Path.Combine(Log.Dir, Testing ? "update-test" : "update"); static string Signal => Path.Combine(Dir, "raden-setup-started.txt");

    /// <summary>Every version after the installed one, the newest first; null until GitHub has named one.</summary>
    public Release[] News { get; private set; } public Release Newest => News?[0];
    public bool Open; public float Scroll; public double OpenT; public volatile UpState State; public volatile string Error = ""; public long Got; public double Speed; CancellationTokenSource _stop; FileStream _held; volatile bool _ended; int _code; /// <summary>The installation: 0 Windows looks at the installer, 1 it asks for permission, 2 that has been answered. Own: only for this user, so there is no question.</summary>
    public volatile int Step; public volatile bool Own;
    public bool Busy => State is UpState.Loading or UpState.Checking or UpState.Asking; /// <summary>The installer is here and its checksum is right.</summary>
    public bool Have => _held != null; /// <summary>How much of the installer an interrupted download has left.</summary>
    public long Part;

    /// <summary>Somebody waits for the answer.</summary>
    public volatile bool Looking;
    /// <summary>Asks at once because somebody wants to know. Tells true when there is a new version, false when this is the newest, null without an answer.</summary>
    public void Look(Action<bool?> said) { if (Looking) return; Looking = true; _answer = null; Task.Run(async () => { var t = Task.Delay(600); await Ask(1); await t; Looking = false; said(News != null ? true : _answer); }); } bool? _answer;
    /// <summary>Asks GitHub in the background, and once more later if there was no answer.</summary>
    public void Check() => Task.Run(() => Ask(2));
    async Task Ask(int turns) {
        if (!Tidy()) _ = Task.Run(async () => { await Task.Delay(25000); Tidy(); }); // right after an update its installer is still about to end
        for (int turn = 0; turn < turns; turn++) try {
            using var ct = new CancellationTokenSource(9000); using var q = new HttpRequestMessage(HttpMethod.Get, _feed); q.Headers.UserAgent.ParseAdd("Raden/" + Mine); q.Headers.Accept.ParseAdd("application/vnd.github+json"); using var r = await Tools.Http.SendAsync(q, ct.Token); if (!r.IsSuccessStatusCode) { Log.Write($"update: GitHub answers {(int)r.StatusCode}"); return; }
            var n = Newer(await r.Content.ReadAsStringAsync(ct.Token), Mine); Log.Write(n == null ? $"update: {Mine} is the newest" : $"update: {string.Join(", ", n.Select(x => x.V))} after {Mine}"); foreach (var f in Directory.Exists(Dir) ? Directory.GetFiles(Dir) : Array.Empty<string>()) if (n == null || !Path.GetFileName(f).StartsWith(n[0].File) || f.EndsWith(".part") && DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromDays(14)) try { File.Delete(f); Log.Write("update: removed " + Path.GetFileName(f)); } catch { } // only the newest installer is worth its space
            _answer = n != null; if (n == null || News != null) return; string to = Path.Combine(Dir, n[0].File); try { if (File.Exists(to) && await Verify(to, n[0], default)) State = UpState.Ready; else if (File.Exists(to + ".part")) Part = new FileInfo(to + ".part").Length; } catch (Exception e) { Log.Write("update: " + e.Message); } News = n; return;
        } catch (Exception e) { Log.Write("update: " + e.GetType().Name); if (turn + 1 < turns) await Task.Delay(20000); }
    }

    /// <summary>Removes installers that have done their work. False when one is still in use.</summary>
    static bool Tidy() { try { if (Directory.Exists(Dir)) foreach (var f in Directory.GetFiles(Dir)) { var m = Regex.Match(Path.GetFileName(f), @"^Raden-Setup-(\d+\.\d+\.\d+)\.exe"); if (!m.Success || Version.Parse(m.Groups[1].Value) <= Mine) File.Delete(f); } return true; } catch (Exception e) { Log.Write("old installer: " + e.GetType().Name); return false; } }

    /// <summary>Reads GitHub's list. The newest version must have an installer with a checksum; the older ones only tell what they changed.</summary>
    public static Release[] Newer(string json, Version mine) {
        var all = new List<Release>(); using var d = JsonDocument.Parse(json); foreach (var r in d.RootElement.EnumerateArray()) {
            if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean() || !Version.TryParse((r.GetProperty("tag_name").GetString() ?? "").TrimStart('v', 'V'), out var v)) continue; v = Three(v); if (v <= mine) continue; string url = null, sha = null; long size = 0;
            foreach (var a in r.GetProperty("assets").EnumerateArray()) { if (a.GetProperty("name").GetString() != $"Raden-Setup-{v}.exe" || a.GetProperty("state").GetString() != "uploaded") continue; url = a.GetProperty("browser_download_url").GetString(); size = a.GetProperty("size").GetInt64(); sha = a.TryGetProperty("digest", out var g) && g.ValueKind == JsonValueKind.String ? g.GetString().Replace("sha256:", "") : null; }
            string body = r.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : ""; if (sha is not { Length: 64 }) sha = Regex.Match(body, @"(?<![0-9a-fA-F])[0-9a-fA-F]{64}(?![0-9a-fA-F])").Value; bool good = url != null && url.StartsWith(_files, StringComparison.Ordinal) && size > 0 && sha.Length == 64; all.Add(new(v, Changes(body), good ? url : null, size, sha)); }
        all = all.OrderByDescending(x => x.V).SkipWhile(x => x.Url == null).ToList(); return all.Count > 0 ? all.ToArray() : null;
    }
    /// <summary>The list between the marks "changes" and "/changes" in the text of a release (comments that GitHub does not show), or else every line with a bullet.</summary>
    public static string[] Changes(string body) {
        body = body.Replace("\r", ""); var m = Regex.Match(body, @"<!--\s*changes\s*-->(.*?)<!--\s*/changes\s*-->", RegexOptions.Singleline); var o = new List<string>(); bool on = false;
        foreach (var l in (m.Success ? m.Groups[1].Value : body).Split('\n')) { var b = Regex.Match(l, @"^\s*[-*•]\s+(.+)$"); if (b.Success) { o.Add(b.Groups[1].Value.Trim()); on = true; } else if (on && l.StartsWith("  ") && l.Trim() != "") o[^1] += " " + l.Trim(); else on = false; }
        return o.Select(s => Regex.Replace(Regex.Replace(s, @"\[([^\]]*)\]\([^)]*\)", "$1"), @"[`\p{Cc}]", "")).Select(s => s.Length > 320 ? s[..318] + "…" : s).Take(24).ToArray();
    }

    /// <summary>Compares the installer with its checksum and keeps it open, so that nobody can change it any more. A wrong one is deleted.</summary>
    async Task<bool> Verify(string file, Release r, CancellationToken ct) {
        var h = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, true); try { if (h.Length == r.Size && Convert.ToHexString(await SHA256.HashDataAsync(h, ct)).Equals(r.Sha, StringComparison.OrdinalIgnoreCase)) { _held?.Dispose(); _held = h; Log.Write($"update: {r.File} is here"); return true; } } catch { h.Dispose(); throw; } h.Dispose(); File.Delete(file); Log.Write("update: wrong checksum"); return false;
    }

    /// <summary>Fetches the installer and compares it with its checksum. What an interrupted download has brought is used again.</summary>
    public void Load() {
        if (Busy || Newest is not { } r) return; State = UpState.Loading; Error = ""; Got = 0; Speed = 0; _stop = new(); var ct = _stop.Token; _ = Task.Run(async () => {
            string to = Path.Combine(Dir, r.File), part = to + ".part"; long best = 0; for (int turn = 0; ; turn++) try {
                Directory.CreateDirectory(Dir); if (!File.Exists(to)) {
                    long have = File.Exists(part) ? new FileInfo(part).Length : 0; if (have > r.Size) { File.Delete(part); have = 0; } if (new DriveInfo(Path.GetPathRoot(Dir)).AvailableFreeSpace < r.Size - have + (200L << 20)) { Fail($"There is not enough room on the disk. The update needs {(r.Size >> 20) + 200} MB."); return; }
                    if (have < r.Size) {
                        using var q = new HttpRequestMessage(HttpMethod.Get, r.Url); q.Headers.UserAgent.ParseAdd("Raden/" + Mine); if (have > 0) q.Headers.Range = new RangeHeaderValue(have, null); using var a = await Tools.Http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, ct); a.EnsureSuccessStatusCode(); if (a.StatusCode != System.Net.HttpStatusCode.PartialContent) have = 0; Interlocked.Exchange(ref Got, have); Speed = 0; var w = Stopwatch.StartNew(); long from = have; double t0 = 0;
                        using var s = await a.Content.ReadAsStreamAsync(ct); using var f = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20); var b = new byte[1 << 18]; while (true) { using var slow = CancellationTokenSource.CreateLinkedTokenSource(ct); slow.CancelAfter(30000); int n = await s.ReadAsync(b, slow.Token); if (n == 0) break; await f.WriteAsync(b.AsMemory(0, n), ct); long g = Interlocked.Add(ref Got, n); if (g > r.Size) throw new IOException("longer than announced"); double t = w.Elapsed.TotalSeconds; if (t - t0 > 1) { double v = (g - from) / (t - t0); Speed = Speed == 0 ? v : Speed * .8 + v * .2; t0 = t; from = g; } }
                    }
                    if (new FileInfo(part).Length != r.Size) throw new IOException("the download ended early"); File.Move(part, to, true);
                }
                State = UpState.Checking; if (!await Verify(to, r, ct)) throw new InvalidDataException("wrong checksum"); State = UpState.Ready; return;
            } catch (OperationCanceledException) when (ct.IsCancellationRequested) { Drop(part); return; }
            catch (Exception e) { Log.Write($"update: {e.GetType().Name} {e.Message}"); if (Got > best + (4 << 20)) { best = Got; if (e is not InvalidDataException) turn = 0; } /* it got on, so it is worth more patience */ Speed = 0; if (turn >= (e is InvalidDataException ? 1 : 3)) { Fail(e is InvalidDataException ? "The file did not arrive in one piece, so it was not used." : "The update could not be downloaded. It goes on from there next time."); return; } try { State = UpState.Loading; await Task.Delay(2000 << turn, ct); } catch { Drop(part); return; } }
        });
    }
    /// <summary>Cancel gives the space back. Only a download that was cut off goes on where it stopped.</summary>
    void Drop(string part) { try { File.Delete(part); } catch { } Part = 0; State = UpState.Offer; }
    void Fail(string s) { Error = s; State = UpState.Failed; Log.Write("update: " + s); } public void Stop() { _stop?.Cancel(); }
    [System.Runtime.InteropServices.DllImport("user32")] static extern bool AllowSetForegroundWindow(int id);

    /// <summary>Starts the installer. Raden stays open until Windows has given its permission, so a No there changes nothing. Windows reads the whole file before it starts a program from the internet, and whoever starts it has to wait for that, so a thread of its own does it.</summary>
    public void Install() {
        if (Busy || !Have) return; try { File.Delete(Signal); } catch (Exception e) { Log.Write("update: " + e.Message); Fail("The installer could not be started."); return; } Step = 0; Own = false; _ended = false; Error = ""; State = UpState.Asking; string file = Newest.File; AllowSetForegroundWindow(-1);
        new Thread(() => {
            try {
                try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key); Own = k?.GetValue("InstallLocation") is string at && Path.TrimEndingDirectorySeparator(at).Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Program.Base)), StringComparison.OrdinalIgnoreCase); } catch { }
                var w = Stopwatch.StartNew(); using var p = Process.Start(new ProcessStartInfo(Path.Combine(Dir, file)) { UseShellExecute = false, WorkingDirectory = Dir, Arguments = $"/SILENT /UPDATE /RADEN=\"{Dir}\"" + (Own ? " /CURRENTUSER" : "") }); Log.Write($"update: installer started after {w.Elapsed.TotalSeconds:0.0} s{(Own ? ", only for this user" : "")}");
                // the question of Windows is a program as well
                while (!p.WaitForExit(250)) { var ask = Process.GetProcessesByName("consent"); foreach (var q in ask) q.Dispose(); int now = ask.Length > 0 ? 1 : Step > 0 ? 2 : 0; if (now != Step) { Step = now; Log.Write(now == 1 ? "update: Windows asks" : "update: answered"); } } _code = p.ExitCode; _ended = true;
            } catch (Exception e) { Log.Write("update: " + e.Message); Fail("The installer could not be started."); }
        }) { IsBackground = true, Name = "installer" }.Start();
    }
    /// <summary>True as soon as the installer waits for Raden to close.</summary>
    public bool Go() { if (State != UpState.Asking) return false; if (Step == 0) AllowSetForegroundWindow(-1); /* else the question may come up behind this window; the right to it ends with every key */ if (File.Exists(Signal)) { try { File.Delete(Signal); } catch { } return true; } if (_ended) { Log.Write($"update: installer ended with {_code}"); Fail("The update was not installed. Raden needs your permission for it."); } return false; }

    /// <summary>Raden --update-test [file]: what the list on GitHub, or a saved one, means for a version.</summary>
    public static int Try(string file) { Log.Echo = true; string s = file != null && File.Exists(file) ? File.ReadAllText(file) : null; if (s == null) { using var q = new HttpRequestMessage(HttpMethod.Get, _feed); q.Headers.UserAgent.ParseAdd("Raden/" + Mine); s = Tools.Http.Send(q).Content.ReadAsStringAsync().Result; } var n = Newer(s, Mine); Console.WriteLine(n == null ? $"nothing after {Mine}" : $"{n.Length} after {Mine}"); foreach (var r in n ?? Array.Empty<Release>()) { Console.WriteLine($"{r.V}  {r.Size} {r.Sha} {r.Url}"); foreach (var c in r.Changes) Console.WriteLine("   - " + c); } return 0; }
}
