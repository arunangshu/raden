using Windows.Media.Control;
namespace Raden.Audio;

/// <summary>Everything else on this computer that plays and lets itself be paused: Spotify, browsers, video players, whatever shows itself in the media controls of Windows.</summary>
public static class Others {
    /// <summary>For tests: only programs with this in their name are touched. A test without it leaves everything alone.</summary>
    static readonly string Only = Arg("--others"); static readonly bool Test = App.Scripted || Environment.GetCommandLineArgs().Contains("--mute"); static string Arg(string n) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, n); return i > 0 && i + 1 < a.Length ? a[i + 1] : null; }
    public sealed record Held(List<GlobalSystemMediaTransportControlsSession> All, string Names) { public static readonly Held None = new(new(), ""); }

    /// <summary>Pauses them all and comes back when they are quiet, or after a short while if one of them does not listen.</summary>
    public static Task<Held> Pause() => Task.Run(async () => {
        if (Test && Only == null) return Held.None; try {
            var w = System.Diagnostics.Stopwatch.StartNew(); var m = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); var seats = m.GetSessions().Where(s => Only == null || s.SourceAppUserModelId.Contains(Only, StringComparison.OrdinalIgnoreCase)).Select(s => new Seat(s, null, false)).ToList(); try {
            var l = seats.Where(s => s.On).ToList(); if (l.Count == 0) return Held.None;
            var ok = await Task.WhenAll(l.Select(async s => { try { if (s.Now.Pausable && await s.S.TryPauseAsync()) return true; return s.Now.Togglable && s.On && await s.S.TryTogglePlayPauseAsync(); } catch (Exception e) { Log.Write("pausing: " + e.Message); return false; } })); l = l.Where((_, i) => ok[i]).ToList();
            while (w.ElapsedMilliseconds < 700 && l.Any(s => s.On)) await Task.Delay(15); var names = l.Select(s => AppLook.Of(s.Id).Item1).Where(n => n != "").Distinct().ToList(); Log.Write($"paused {l.Count} other player(s) in {w.ElapsedMilliseconds} ms"); return new Held(l.Select(s => s.S).ToList(), names.Count > 1 ? string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1] : names.FirstOrDefault() ?? ""); } finally { foreach (var s in seats) s.Drop(); }
        } catch (Exception e) { Log.Write("other players: " + e.Message); return Held.None; } });
    /// <summary>Lets those go on that are still paused.</summary>
    public static void Resume(Held h) { if (h.All.Count > 0) _ = Task.Run(async () => { foreach (var s in h.All) try { var q = new Seat(s, null, false); q.Drop(); if (!q.On) await s.TryPlayAsync(); } catch (Exception e) { Log.Write("going on: " + e.Message); } Log.Write($"{h.All.Count} other player(s) go on"); }); }
}
