using Windows.Media.Control;
using Windows.Storage.Streams;
namespace Raden.Audio;

/// <summary>Title / artist / cover art of whatever Windows says is playing (Spotify, browsers, ...).</summary>
public sealed class NowPlaying {
    public string Title = "", Artist = ""; public byte[] Art; public int Version; public bool Playing; volatile bool _run = true; string _key = "";
    public NowPlaying() { new Thread(() => { try { Loop().GetAwaiter().GetResult(); } catch (Exception e) { Log.Write("smtc: " + e.Message); } }) { IsBackground = true, Name = "smtc" }.Start(); }
    async Task Loop() {
        var m = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        while (_run) {
            try {
                var s = m.GetSessions().FirstOrDefault(x => x.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) ?? m.GetCurrentSession(); Playing = s?.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                if (s != null) { var p = await s.TryGetMediaPropertiesAsync(); string k = p.Title + "\n" + p.Artist; if (k != _key && !string.IsNullOrWhiteSpace(p.Title)) { await Task.Delay(350); p = await s.TryGetMediaPropertiesAsync(); k = p.Title + "\n" + p.Artist; byte[] art = null; if (p.Thumbnail != null) try { using var st = await p.Thumbnail.OpenReadAsync(); var r = new DataReader(st); await r.LoadAsync((uint)st.Size); art = new byte[st.Size]; r.ReadBytes(art); } catch { } _key = k; Title = p.Title; Artist = p.Artist; Art = art; Version++; } }
            } catch { }
            await Task.Delay(700);
        }
    }
    public void Stop() => _run = false;
}
