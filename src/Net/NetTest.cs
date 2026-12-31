using System.Diagnostics;
namespace Raden.Net;
/// <summary>Raden --net-test "words or link" [--get mp3|mp4 folder] [--bare]: what is found, and whether it can be fetched.</summary>
static class NetTest {
    public static int Run(string what, string kind, string folder, double len, string cookies) {
        Log.Echo = true; if (cookies != null) Console.WriteLine("cookies: " + (Cookies.Import(cookies) ?? "stored")); var w = Stopwatch.StartNew(); float last = -1; void Tell(string s, float p) { if (p < 0 || Math.Abs(p - last) > .25f) { last = p; Console.WriteLine($"  {w.Elapsed.TotalSeconds,5:0.0} s {s} {p:0.00}"); } }
        try { var q = what.Split('|'); var f = (q.Length > 1 ? Finder.Search(new Song(q[1], q[0], q.Length > 2 ? q[2] : "", len), Tell, default) : Finder.Look(what, Tell, default)).GetAwaiter().GetResult(); Console.WriteLine($"{w.Elapsed.TotalSeconds:0.0} s, {(f.Direct ? "direct" : "search")} heading '{f.Heading}' want {(f.Want == null ? "-" : $"'{f.Want.Title}' by '{f.Want.Artist}' from '{f.Want.Album}' {f.Want.Length:0} s, picture {f.Want.ArtUrl.Length > 0}")}");
            foreach (var h in f.Hits.Take(6)) Console.WriteLine($"  {h.Score,5:0.0} {Hud.Clock(h.Length),6} {h.Views,12:n0} {(h.Verified ? "V" : " ")} {h.Title} | {h.Channel} | {h.Site} | {h.Url}{(h.Of != null ? " (song)" : "")}"); if (kind == null) return 0;
            var hit = f.Hits[0]; if (hit.Of != null) { f = Finder.Search(hit.Of, Tell, default).GetAwaiter().GetResult(); hit = f.Hits[0]; } var song = f.Want ?? Finder.Names(hit.Title, hit.Channel, hit.Length); var j = new Job(hit, song, kind == "mp4", Path.Combine(folder, Raden.Audio.Folders.Clean(song.Artist + " - " + song.Title) + "." + kind)); j.Start(); w.Restart(); string st = ""; while (j.State is JobState.Waiting or JobState.Working) { if (j.Step != st || Math.Abs(j.Progress - last) > .2f) { st = j.Step; last = j.Progress; Console.WriteLine($"  {w.Elapsed.TotalSeconds,5:0.0} s {j.Step} {j.Progress:0.00} {j.Speed}"); } Thread.Sleep(100); } Console.WriteLine($"{j.State} after {w.Elapsed.TotalSeconds:0.0} s {j.Error?.Kind} {j.Error?.Message}\n{j.To}"); return j.State == JobState.Done ? 0 : 1;
        } catch (NetError e) { Console.WriteLine($"{w.Elapsed.TotalSeconds:0.0} s ERROR {e.Kind}: {e.Message}"); return 1; } finally { Tools.StopAll(); }
    }
}
