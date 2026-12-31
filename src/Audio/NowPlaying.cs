using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;
namespace Raden.Audio;

/// <summary>Whatever Windows says is playing (Spotify, browsers, ...): title, artist, cover, place in the song, and the remote control for it.</summary>
public sealed class NowPlaying {
    public string Title = "", Artist = "", Album = "", AlbumArtist = ""; public int Track; public byte[] Art; public int Version; public volatile bool Playing, Has;
    /// <summary>What the playing program lets others do.</summary>
    public bool CanPrev, CanNext, CanToggle, CanSeek, CanShuffle, CanRepeat, Shuffle; /// <summary>0 off, 1 the list, 2 this song.</summary>
    public int Repeat;
    /// <summary>The playing program, its icon (64 × 64, BGRA, premultiplied), and how many programs there are to choose from.</summary>
    public string App = ""; public byte[] Icon; public int IconVersion, Apps; public const int IconSize = 64;
    /// <summary>In seconds; 0 when the program does not tell, or for something without an end.</summary>
    public double Length; double _pos, _rate = 1; long _at; static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    public double Position { get { double p = _pos; if (Playing) p += Math.Max(0, (Stopwatch.GetTimestamp() - _at) / (double)Stopwatch.Frequency) * _rate; return Math.Clamp(p, 0, Length > 0 ? Length : 1e6); } }
    volatile bool _run = true; string _key = "", _app = "", _want; double _hold, _gone; readonly SemaphoreSlim _wake = new(0, 1); GlobalSystemMediaTransportControlsSession _s, _heard; string[] _all = Array.Empty<string>();

    public NowPlaying() { new Thread(() => { try { Loop().GetAwaiter().GetResult(); } catch (Exception e) { Log.Write("smtc: " + e.Message); } }) { IsBackground = true, Name = "smtc" }.Start(); }
    void Wake() { try { if (_wake.CurrentCount == 0) _wake.Release(); } catch { } } static bool Plays(GlobalSystemMediaTransportControlsSession x) { try { return x.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; } catch { return false; } }
    async Task Loop() {
        var m = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); m.SessionsChanged += (_, _) => Wake();
        while (_run) {
            try {
                var all = m.GetSessions(); Apps = all.Count; _all = all.Select(x => x.SourceAppUserModelId).ToArray(); if (_want != null) { if (_all.Contains(_want)) _gone = 0; else if (_gone == 0) _gone = Now; else if (Now - _gone > 8) { _want = null; _gone = 0; } } /* between an advertisement and the video a browser is away for a moment */
                var s = _want != null && _gone > 0 ? null : _want != null ? all.First(x => x.SourceAppUserModelId == _want) : all.FirstOrDefault(x => x.SourceAppUserModelId == _app && Plays(x)) ?? all.FirstOrDefault(Plays) ?? all.FirstOrDefault(x => x.SourceAppUserModelId == _app) ?? m.GetCurrentSession(); _s = s; if (s == null && _gone > 0) { Playing = false; await _wake.WaitAsync(500); continue; } Has = s != null; if (s == null) { Playing = false; Length = 0; await _wake.WaitAsync(900); continue; }
                bool other = _heard == null || s.SourceAppUserModelId != _app; GlobalSystemMediaTransportControlsSessionMediaProperties p = null; if (other) { p = await s.TryGetMediaPropertiesAsync(); /* name, icon and song change together */ _app = s.SourceAppUserModelId; _heard = s; s.PlaybackInfoChanged += (_, _) => Wake(); s.TimelinePropertiesChanged += (_, _) => Wake(); s.MediaPropertiesChanged += (_, _) => Wake(); (App, Icon) = AppLook.Of(_app); IconVersion++; }
                if (Now > _hold) {
                    var i = s.GetPlaybackInfo(); var c = i.Controls; bool on = i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; CanPrev = c.IsPreviousEnabled; CanNext = c.IsNextEnabled; CanToggle = c.IsPlayPauseToggleEnabled || c.IsPlayEnabled || c.IsPauseEnabled; CanSeek = c.IsPlaybackPositionEnabled; CanShuffle = c.IsShuffleEnabled; CanRepeat = c.IsRepeatEnabled; Shuffle = i.IsShuffleActive ?? false; Repeat = i.AutoRepeatMode switch { MediaPlaybackAutoRepeatMode.List => 1, MediaPlaybackAutoRepeatMode.Track => 2, _ => 0 };
                    var t = s.GetTimelineProperties(); double len = (t.EndTime - t.StartTime).TotalSeconds, age = (DateTimeOffset.Now - t.LastUpdatedTime).TotalSeconds, rate = i.PlaybackRate is double r && r > 0 ? r : 1; Length = len is > 1 and < 86400 ? len : 0; if (age is < 0 or > 86400) age = 0; _rate = rate; _at = Stopwatch.GetTimestamp(); _pos = (t.Position - t.StartTime).TotalSeconds + (on ? age * rate : 0); Playing = on;
                }
                p ??= await s.TryGetMediaPropertiesAsync(); string k = p.Title + "\n" + p.Artist; if (k != _key && !string.IsNullOrWhiteSpace(p.Title)) { if (!other) { await Task.Delay(350); p = await s.TryGetMediaPropertiesAsync(); } k = p.Title + "\n" + p.Artist; byte[] art = null; if (p.Thumbnail != null) try { using var st = await p.Thumbnail.OpenReadAsync(); var r = new DataReader(st); await r.LoadAsync((uint)st.Size); art = new byte[st.Size]; r.ReadBytes(art); } catch { } _key = k; Title = p.Title; Artist = p.Artist; Album = p.AlbumTitle ?? ""; AlbumArtist = p.AlbumArtist ?? ""; Track = p.TrackNumber; Art = art; Version++; }
            } catch { }
            await _wake.WaitAsync(700);
        }
    }
    public void Stop() { _run = false; Wake(); }

    // ---- the remote control. What was asked for is shown at once, and for a moment news from the program is not allowed to undo it.
    void Send(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> f, double hold = .9) { var s = _s; if (s == null) return; _hold = Now + hold; Task.Run(async () => { try { if (!await f(s)) { Log.Write("the player did not accept that"); _hold = 0; } } catch (Exception e) { Log.Write("media: " + e.Message); _hold = 0; } await Task.Delay((int)(hold * 1000) + 60); Wake(); }); }
    void Settle(double pos, bool playing) { _pos = pos; _at = Stopwatch.GetTimestamp(); Playing = playing; }
    public void Toggle() { bool to = !Playing; Settle(Position, to); Send(async s => to ? await s.TryPlayAsync() || await s.TryTogglePlayPauseAsync() : await s.TryPauseAsync() || await s.TryTogglePlayPauseAsync()); }
    public void Next() => Send(async s => await s.TrySkipNextAsync(), .25); public void Prev() => Send(async s => await s.TrySkipPreviousAsync(), .25);
    public void Seek(double t) { if (Length <= 0) return; t = Math.Clamp(t, 0, Length - .2); Settle(t, Playing); Send(async s => await s.TryChangePlaybackPositionAsync((long)(t * 1e7)), 1.3); }
    public void ToggleShuffle() { bool to = !Shuffle; Shuffle = to; Send(async s => await s.TryChangeShuffleActiveAsync(to)); }
    public void NextRepeat() { int to = Repeat switch { 0 => 1, 1 => 2, _ => 0 }; Repeat = to; Send(async s => await s.TryChangeAutoRepeatModeAsync(to switch { 1 => MediaPlaybackAutoRepeatMode.List, 2 => MediaPlaybackAutoRepeatMode.Track, _ => MediaPlaybackAutoRepeatMode.None })); }
    /// <summary>Shows and controls the next program that has something to play.</summary>
    public void NextApp() { var a = _all; if (a.Length < 2) return; int i = Array.IndexOf(a, _app); for (int k = 1; k <= a.Length; k++) if (a[(i + k) % a.Length] != _app) { _want = a[(i + k) % a.Length]; break; } _hold = 0; Wake(); }
}

/// <summary>Name and icon of a program from the id that Windows gives its media session.</summary>
static class AppLook {
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IShellItem { void BindToHandler(nint c, ref Guid b, ref Guid i, out nint o); void GetParent(out IShellItem p); void GetDisplayName(uint kind, out nint name); void GetAttributes(uint m, out uint a); void Compare(IShellItem o, uint h, out int r); }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IImages { [PreserveSig] int GetImage(long size, int flags, out nint bitmap); }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint bind, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object o);
    [DllImport("gdi32")] static extern unsafe int GetDIBits(nint dc, nint bmp, uint start, uint lines, byte* bits, int* info, uint use); [DllImport("gdi32")] static extern bool DeleteObject(nint h); [DllImport("user32")] static extern nint GetDC(nint w); [DllImport("user32")] static extern int ReleaseDC(nint w, nint dc);
    public static unsafe (string, byte[]) Of(string id) {
        string name = ""; byte[] px = null; const int N = NowPlaying.IconSize; try {
            var g = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"); string exe = null; if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { var pr = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(id)).FirstOrDefault(); try { exe = pr?.MainModule?.FileName; } catch { } }
            if (SHCreateItemFromParsingName("shell:AppsFolder\\" + id, 0, ref g, out var o) != 0 && (exe == null || SHCreateItemFromParsingName(exe, 0, ref g, out o) != 0)) o = null; if (o is IShellItem it) { it.GetDisplayName(0, out nint s); name = Marshal.PtrToStringUni(s) ?? ""; Marshal.FreeCoTaskMem(s); }
            if (o is IImages im && im.GetImage(N | (long)N << 32, 4, out nint h) == 0 && h != 0) { px = new byte[N * N * 4]; var bi = stackalloc int[12]; bi[0] = 40; bi[1] = N; bi[2] = -N; bi[3] = 1 | 32 << 16; nint dc = GetDC(0); fixed (byte* b = px) if (GetDIBits(dc, h, 0, N, b, bi, 0) != N) px = null; ReleaseDC(0, dc); DeleteObject(h); if (px != null) { bool any = false; for (int i = 3; i < px.Length && !any; i += 4) any = px[i] != 0; if (!any) for (int i = 3; i < px.Length; i += 4) px[i] = 255; for (int i = 0; i < px.Length; i += 4) for (int k = 0; k < 3; k++) if (px[i + k] > px[i + 3]) px[i + k] = px[i + 3]; } }
            if (exe != null) try { var d = FileVersionInfo.GetVersionInfo(exe).FileDescription; if (!string.IsNullOrWhiteSpace(d)) name = d; } catch { }
        } catch (Exception e) { Log.Write("app look: " + e.Message); }
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4]; if (name == "") { name = id.Contains('!') ? id[(id.IndexOf('!') + 1)..] : Path.GetFileNameWithoutExtension(id); if (name.Length is 0 or > 24) name = "Media"; } return (name, px);
    }
}
