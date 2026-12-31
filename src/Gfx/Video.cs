using System.Runtime.InteropServices;
using Vortice.DXGI;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
namespace Raden.Gfx;

/// <summary>The picture of a video file. Windows decodes it, on the graphics card where possible; the sound comes from the player, and the picture follows it.</summary>
public sealed class Video : IDisposable {
    [DllImport("d3d11.dll")] static extern int CreateDirect3D11SurfaceFromDXGISurface(nint dxgi, out nint surface);
    readonly Gpu G; MediaPlayer _mp; IDirect3DSurface _sf; public Tex Pic { get; private set; } public bool Has { get; private set; } public float Aspect { get; private set; } = 16 / 9f; volatile bool _new, _open, _dead; double _rate = 1, _jumpT = -9; bool _runs; Windows.Media.MediaTimelineController _tl; int _w, _h; public int Shown;
    public Video(Gpu g, string file) {
        G = g; Task.Run(async () => { try {
            var f = await StorageFile.GetFileFromPathAsync(file); var mp = new MediaPlayer { IsMuted = true, AutoPlay = false, IsVideoFrameServerEnabled = true, RealTimePlayback = false }; mp.CommandManager.IsEnabled = false; mp.VideoFrameAvailable += (_, _) => _new = true; mp.MediaFailed += (_, e) => { Log.Write($"video: {e.Error} {e.ErrorMessage}"); _dead = true; };
            mp.MediaOpened += (s, _) => { _w = (int)s.PlaybackSession.NaturalVideoWidth; _h = (int)s.PlaybackSession.NaturalVideoHeight; Log.Write($"video {_w}x{_h}"); if (_w > 0 && _h > 0) _open = true; }; _tl = new Windows.Media.MediaTimelineController(); mp.TimelineController = _tl; mp.Source = MediaSource.CreateFromStorageFile(f); if (_dead) mp.Dispose(); else _mp = mp; } catch (Exception e) { Log.Write("video: " + e.Message); _dead = true; } });
    }
    /// <summary>Once per picture: keeps the video at the place that is heard and fetches its newest frame.</summary>
    public void Update(double pos, bool playing, double now, double speed = 1) {
        if (!_open || _dead || _mp == null) return; try {
            if (Pic == null) { float k = Math.Min(1, Math.Min(1280f / _w, 1280f / _h)); int w = Math.Max(16, (int)(_w * k)) & ~1, h = Math.Max(16, (int)(_h * k)) & ~1; Aspect = _w / (float)_h; Pic = G.Target(w, h, Format.B8G8R8A8_UNorm); using var d = Pic.T.QueryInterface<IDXGISurface>(); Marshal.ThrowExceptionForHR(CreateDirect3D11SurfaceFromDXGISurface(d.NativePointer, out var p)); _sf = WinRT.MarshalInterface<IDirect3DSurface>.FromAbi(p); Marshal.Release(p); }
            // the picture follows a timeline that runs by itself at the speed of the sound; it is only touched after a jump, and trimmed when the two clocks drift apart
            double off = _tl.Position.TotalSeconds - pos; Off = off; if (Math.Abs(off) > (playing ? .12 * Math.Max(1, speed) : .02) && now - _jumpT > .10) { _tl.Position = TimeSpan.FromSeconds(Math.Max(0, pos)); _jumpT = now; } else { double r = playing && Math.Abs(off) > .012 ? speed * Math.Clamp(1 - off * .4, .97, 1.03) : speed; if (Math.Abs(r - _rate) > .004 || r == speed && _rate != speed) _tl.ClockRate = _rate = r; }
            if (playing != _runs) { _runs = playing; if (playing) _tl.Resume(); else _tl.Pause(); }
            if (_new) { _new = false; _mp.CopyFrameToVideoSurface(_sf); Has = true; Shown++; }
        } catch (Exception e) { Log.Write("video: " + e.Message); _dead = true; Has = false; }
    }
    public double Off;
    public void Dispose() { _dead = true; var m = _mp; _mp = null; if (m != null) Task.Run(() => { try { m.TimelineController = null; m.Source = null; m.Dispose(); } catch { } }); _sf = null; Pic?.Dispose(); Pic = null; Has = false; }
}
