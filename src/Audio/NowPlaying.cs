using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;
namespace Raden.Audio;

/// <summary>
/// One program that plays. Windows hands out its state without any protection: whoever asks in the moment in which the state is being replaced gets an object that has been freed already,
/// and the program dies later, when the object is freed once more. Windows replaces the state and then calls the events, one after the other. So everything is copied inside the events,
/// and asked for from outside only at the beginning and when there has been no news for a while, never just after an event.
/// </summary>
sealed class Seat {
    public sealed record State(bool On, bool Pausable, bool Togglable, bool Prev, bool Next, bool Seek, bool CanShuffle, bool CanRepeat, bool Shuffle, int Repeat, double Rate);
    public sealed record Line(double Length, double At, DateTimeOffset When);
    public readonly GlobalSystemMediaTransportControlsSession S; public readonly string Id; public volatile State Now; public volatile Line Place; readonly Action _news; readonly bool _all; Task<GlobalSystemMediaTransportControlsSessionMediaProperties> _words; long _news0, _read; /// <summary>Not asked for anything yet.</summary>
    public bool New { get; private set; } = true; /// <summary>The newest title and cover that have been taken.</summary>
    public GlobalSystemMediaTransportControlsSessionMediaProperties Last;
    /// <summary>words: title, cover and place are wanted as well. Then it waits for the events that come when a program has just begun; else the state is there at once.</summary>
    public Seat(GlobalSystemMediaTransportControlsSession s, Action news, bool words) { S = s; Id = s.SourceAppUserModelId; _news = news; _all = words; s.PlaybackInfoChanged += OnState; if (words) { s.TimelinePropertiesChanged += OnPlace; s.MediaPropertiesChanged += OnWords; _read = Stopwatch.GetTimestamp(); } else Read(); }
    void OnState(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) { ReadState(s); News(); } void OnPlace(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) { ReadPlace(s); News(); } void OnWords(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) { ReadWords(s); News(); }
    void News() { Interlocked.Exchange(ref _news0, Stopwatch.GetTimestamp()); _news?.Invoke(); } static double Since(ref long t) => (Stopwatch.GetTimestamp() - Interlocked.Read(ref t)) / (double)Stopwatch.Frequency;
    void Read() { New = false; Interlocked.Exchange(ref _read, Stopwatch.GetTimestamp()); ReadState(S); if (_all) { ReadPlace(S); ReadWords(S); } }
    /// <summary>In case an event was lost: looks again every few seconds, but only when it is quiet.</summary>
    public void Again() { if (Since(ref _read) > (New ? .2 : 5) && Since(ref _news0) > (New ? .15 : .4)) Read(); }
    void ReadState(GlobalSystemMediaTransportControlsSession s) { try { if (s.GetPlaybackInfo() is not { } i) return; var c = i.Controls; Now = new(i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing, c.IsPauseEnabled, c.IsPlayPauseToggleEnabled || c.IsPlayEnabled || c.IsPauseEnabled, c.IsPreviousEnabled, c.IsNextEnabled, c.IsPlaybackPositionEnabled, c.IsShuffleEnabled, c.IsRepeatEnabled, i.IsShuffleActive ?? false, i.AutoRepeatMode switch { MediaPlaybackAutoRepeatMode.List => 1, MediaPlaybackAutoRepeatMode.Track => 2, _ => 0 }, i.PlaybackRate is double r && r > 0 ? r : 1); } catch { } }
    void ReadPlace(GlobalSystemMediaTransportControlsSession s) { try { if (s.GetTimelineProperties() is not { } t) return; Place = new((t.EndTime - t.StartTime).TotalSeconds, (t.Position - t.StartTime).TotalSeconds, t.LastUpdatedTime); } catch { } }
    void ReadWords(GlobalSystemMediaTransportControlsSession s) { try { Interlocked.Exchange(ref _words, s.TryGetMediaPropertiesAsync().AsTask()); } catch { } }
    /// <summary>Title, artist and cover, if there is something new.</summary>
    public async Task<GlobalSystemMediaTransportControlsSessionMediaProperties> Words() { var w = Interlocked.Exchange(ref _words, null); if (w == null) return null; try { return Last = await w ?? Last; } catch { return null; } }
    public bool On => Now is { On: true };
    public void Drop() { try { S.PlaybackInfoChanged -= OnState; if (_all) { S.TimelinePropertiesChanged -= OnPlace; S.MediaPropertiesChanged -= OnWords; } } catch { } }
}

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
    volatile bool _run = true; string _key = "", _app = "", _want; double _hold, _gone; readonly SemaphoreSlim _wake = new(0, 1); GlobalSystemMediaTransportControlsSession _s; Seat _heard; Seat[] _seats = Array.Empty<Seat>(); volatile bool _stale = true; double _listed; string _current = ""; string[] _all = Array.Empty<string>();

    public NowPlaying() { new Thread(() => { try { Loop().GetAwaiter().GetResult(); } catch (Exception e) { Log.Write("smtc: " + e.Message); } }) { IsBackground = true, Name = "smtc" }.Start(); }
    void Wake() { try { if (_wake.CurrentCount == 0) _wake.Release(); } catch { } }
    /// <summary>The programs that play. news: one came or went, so that all are taken anew; without it only if the list is not the same any more.</summary>
    void List(GlobalSystemMediaTransportControlsSessionManager m, bool news) {
        _listed = Now; var l = m.GetSessions(); _current = m.GetCurrentSession()?.SourceAppUserModelId ?? ""; if (!news && l.Select(x => x.SourceAppUserModelId).SequenceEqual(_seats.Select(x => x.Id))) return; var old = _seats; _seats = l.Select(x => new Seat(x, Wake, true)).ToArray(); foreach (var x in old) x.Drop();
    }
    async Task Loop() {
        var m = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); m.SessionsChanged += (_, _) => { _stale = true; Wake(); }; m.CurrentSessionChanged += (_, _) => { _stale = true; Wake(); };
        while (_run) {
            try {
                if (_stale || Now - _listed > 20) { bool news = _stale; _stale = false; try { List(m, news); } catch { _stale = news; throw; } }
                var all = _seats; foreach (var x in all) x.Again(); Apps = all.Length; _all = all.Select(x => x.Id).ToArray(); if (_want != null) { if (_all.Contains(_want)) _gone = 0; else if (_gone == 0) _gone = Now; else if (Now - _gone > 8) { _want = null; _gone = 0; } } /* between an advertisement and the video a browser is away for a moment */
                var s = _want != null && _gone > 0 ? null : _want != null ? all.First(x => x.Id == _want) : all.FirstOrDefault(x => x.Id == _app && x.On) ?? all.FirstOrDefault(x => x.On) ?? all.FirstOrDefault(x => x.Id == _app) ?? all.FirstOrDefault(x => x.Id == _current) ?? all.FirstOrDefault(); _s = s?.S; if (s == null && _gone > 0) { Playing = false; await _wake.WaitAsync(500); continue; } Has = s != null; if (s == null) { Playing = false; Length = 0; await _wake.WaitAsync(900); continue; } if (s.New && s.Now == null) { await _wake.WaitAsync(80); continue; }
                bool other = _heard == null || s.Id != _app; var p = await s.Words(); if (other) { /* name, icon and song change together */ _app = s.Id; (App, Icon) = AppLook.Of(_app); IconVersion++; p ??= s.Last; } _heard = s;
                if (Now > _hold) {
                    if (s.Now is { } i) { CanPrev = i.Prev; CanNext = i.Next; CanToggle = i.Togglable; CanSeek = i.Seek; CanShuffle = i.CanShuffle; CanRepeat = i.CanRepeat; Shuffle = i.Shuffle; Repeat = i.Repeat; double rate = i.Rate, len = 0, at = 0, age = 0; if (s.Place is { } l) { len = l.Length; at = l.At; age = (DateTimeOffset.Now - l.When).TotalSeconds; } Length = len is > 1 and < 86400 ? len : 0; if (age is < 0 or > 86400) age = 0; _rate = rate; _at = Stopwatch.GetTimestamp(); _pos = at + (i.On ? age * rate : 0); Playing = i.On; }
                }
                if (p != null && p.Title + "\n" + p.Artist is var k && k != _key && !string.IsNullOrWhiteSpace(p.Title)) { if (!other) { await Task.Delay(350); p = await s.Words() ?? p; /* the cover often comes a little later */ } k = p.Title + "\n" + p.Artist; byte[] art = null; if (p.Thumbnail != null) try { using var st = await p.Thumbnail.OpenReadAsync(); var r = new DataReader(st); await r.LoadAsync((uint)st.Size); art = new byte[st.Size]; r.ReadBytes(art); } catch { } _key = k; Title = p.Title; Artist = p.Artist; Album = p.AlbumTitle ?? ""; AlbumArtist = p.AlbumArtist ?? ""; Track = p.TrackNumber; Art = art; Version++; }
            } catch { }
            await _wake.WaitAsync(_seats.Any(x => x.New) ? 80 : 700);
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
