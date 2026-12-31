using NAudio.CoreAudioApi;
using Raden.Audio;
namespace Raden;

/// <summary>The window's part for the remote control of other programs, and the volume of the computer.</summary>
public sealed partial class App {
    readonly Dictionary<string, float[]> _heard = new(); string _waveKey; float[] _wave; float _waveT, _volT; AudioEndpointVolume _vol; MMDevice _volDev;
    bool MediaOn => P == null && (_set.Source & Source.System) != 0 && Np is { Has: true };
    void MediaTick(float dt) {
        M.Np = MediaOn ? Np : null; M.Spec = St.SpecHist; if (M.Np == null) { M.Wave = null; return; }
        // the volume of the output that Windows uses now
        if ((_volT -= dt) <= 0) { _volT = .3f; try { if (_vol == null) { using var en = new MMDeviceEnumerator(); _volDev = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); _vol = _volDev.AudioEndpointVolume; _volAge = 0; } if (_grab != "mvol") M.Vol = _vol.MasterVolumeLevelScalar; M.VolMute = _vol.Mute; if (++_volAge > 12) DropVolume(); } catch { DropVolume(); M.Vol = -1; _volT = 3; } }
        // what has been heard of this song so far; it is remembered until Raden closes
        string k = $"{Np.Title}\n{Np.Artist}\n{Np.Length:0}"; if (k != _waveKey) { _waveKey = k; _waveT = 1.3f; if (!_heard.TryGetValue(k, out _wave)) { if (_heard.Count > 80) _heard.Clear(); _heard[k] = _wave = new float[Hud.Bars]; } } M.Wave = _wave; _waveT -= dt;
        if (_waveT < 0 && Np.Playing && Np.Length > 5 && _grab == null && !St.Silent) { int i = (int)(Np.Position / Np.Length * Hud.Bars); if (i >= 0 && i < Hud.Bars) _wave[i] = Math.Max(_wave[i], Math.Clamp(.10f + .62f * St.F.Lv1.Z + .30f * St.F.Lv1.W, .08f, 1)); }
    }
    int _volAge; void DropVolume() { try { _vol?.Dispose(); _volDev?.Dispose(); } catch { } _vol = null; _volDev = null; }
    void SetVolume(float v, bool say) { if (_vol == null) return; v = Math.Clamp(v, 0, 1); try { if (_vol.Mute) _vol.Mute = false; _vol.MasterVolumeLevelScalar = v; M.Vol = v; M.VolMute = false; if (say) { Toast($"Volume {v * 100:0} %"); M.ToastT = .7f; } } catch { DropVolume(); } }

    bool MediaDo(string id) {
        if (!MediaOn) return false; switch (id) {
            case "mplay": Np.Toggle(); return true; case "mprev": Np.Prev(); return true; case "mnext": Np.Next(); return true; case "mapp": Np.NextApp(); return true;
            case "mshuf": Np.ToggleShuffle(); Toast(Np.Shuffle ? "Shuffle" : "In order"); return true; case "mrep": Np.NextRepeat(); Toast(Np.Repeat switch { 1 => "Repeats the list", 2 => "Repeats this song", _ => "Plays once" }); return true;
            case "mmute": if (_vol != null) try { _vol.Mute = !_vol.Mute; M.VolMute = _vol.Mute; } catch { DropVolume(); } return true; }
        if (id.StartsWith("mseek=")) { Np.Seek(double.Parse(id[6..], System.Globalization.CultureInfo.InvariantCulture)); return true; } return false;
    }
    bool MediaGrab(string id, Point at) { if (!MediaOn || id is not ("mseek" or "mvol")) return false; _grab = id; _grabX = PicX(at.X); if (id == "mvol") SetVolume(Hd.VolAt(_grabX), false); else { _scrub = Math.Clamp(Hd.SeekAt(_grabX), 0, 1) * Np.Length; M.Scrub = _scrub; M.Fine = 1; } return true; }
    bool MediaWheel(string id, int delta, bool shift) { if (!MediaOn) return false; if (id is "mvol" or "mmute") { SetVolume(M.Vol + Math.Sign(delta) * .04f, true); return true; } if (id == "mseek" && Np.CanSeek) { Np.Seek(Np.Position + Math.Sign(delta) * (shift ? 1 : 5)); return true; } return id is "player" or "mplay" or "mprev" or "mnext" or "mapp" or "mshuf" or "mrep"; }
    bool MediaKey(Keys k) {
        if (!MediaOn) return false; switch (k) { case Keys.Space: if (!Np.CanToggle) return false; Np.Toggle(); return true; case Keys.Control | Keys.Right: Np.Next(); return true; case Keys.Control | Keys.Left: Np.Prev(); return true; case Keys.Up: SetVolume(M.Vol + .04f, true); return true; case Keys.Down: SetVolume(M.Vol - .04f, true); return true; } return false;
    }
}
