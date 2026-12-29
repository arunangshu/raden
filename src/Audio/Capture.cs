using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
namespace Raden.Audio;

[Flags] public enum Source { System = 1, Mic = 2, Both = 3 }

/// <summary>WASAPI loopback ("whatever is playing") and/or microphone, delivered as 48 kHz stereo.
/// Follows the Windows default device automatically and survives unplugging.</summary>
public sealed class Capture : IDisposable, IMMNotificationClient {
    public const int Rate = 48000;
    sealed class Loop : WasapiCapture {
        public Loop(MMDevice d) : base(d, true, 20) { }
        protected override AudioClientStreamFlags GetAudioClientStreamFlags() => AudioClientStreamFlags.Loopback | base.GetAudioClientStreamFlags();
    }
    sealed class Feed {
        public readonly StereoRing Ring = new(Rate * 2); public WasapiCapture Cap; public long LastTick; public string Name = "";
        double _pos; float _pl, _pr;
        public void Push(byte[] b, int bytes, WaveFormat f) {
            int ch = f.Channels, bps = f.BitsPerSample / 8, fr = bytes / (bps * ch); if (fr == 0) return;
            bool flt = bps == 4 && (f.Encoding == WaveFormatEncoding.IeeeFloat || f is WaveFormatExtensible { SubFormat: var g } && g == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
            double step = (double)f.SampleRate / Rate;
            unsafe { fixed (byte* p0 = b) { byte* p = p0; for (int i = 0; i < fr; i++) {
                float S(int c) { byte* q = p + (i * ch + c) * bps; return flt ? *(float*)q : bps == 2 ? *(short*)q / 32768f : bps == 4 ? *(int*)q / 2147483648f : ((q[0] << 8 | q[1] << 16 | q[2] << 24) >> 8) / 8388608f; }
                float l = S(0), r = ch > 1 ? S(1) : l; if (ch >= 6) { float c = S(2) * .7f; l += c; r += c; }
                if (f.SampleRate == Rate) Ring.Write(l, r);
                else { while (_pos < 1) { Ring.Write(_pl + (l - _pl) * (float)_pos, _pr + (r - _pr) * (float)_pos); _pos += step; } _pos -= 1; _pl = l; _pr = r; }
            } } }
            LastTick = Environment.TickCount64;
        }
    }
    readonly MMDeviceEnumerator _enum = new(); readonly Feed _sys = new(), _mic = new(); volatile bool _dirty = true; long _retry; Source _src; readonly string _force;
    public string SystemName => _sys.Name; public string MicName => _mic.Name; public string Error { get; private set; }
    public bool Bluetooth { get; private set; }
    public Source Mode { get => _src; set { _src = value; _dirty = true; } }
    public Capture(Source s, string forceDevice = null) { _src = s; _force = forceDevice; _enum.RegisterEndpointNotificationCallback(this); }

    void Open(Feed f, bool loop) {
        Close(f);
        try {
            MMDevice d = null;
            if (loop && _force != null) d = _enum.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).FirstOrDefault(x => x.FriendlyName.Contains(_force, StringComparison.OrdinalIgnoreCase));
            d ??= loop ? _enum.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia) : _enum.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
            f.Name = d.FriendlyName;
            if (loop) try { Bluetooth = d.Properties.Contains(EnumeratorKey) && (d.Properties[EnumeratorKey].Value as string ?? "").StartsWith("BTH", StringComparison.OrdinalIgnoreCase); } catch { Bluetooth = false; }
            var c = loop ? new Loop(d) : new WasapiCapture(d, true, 20);
            c.DataAvailable += (_, e) => f.Push(e.Buffer, e.BytesRecorded, c.WaveFormat);
            c.RecordingStopped += (_, e) => { if (e.Exception != null) { _dirty = true; } };
            f.Cap = c; c.StartRecording(); Error = null;
        } catch (Exception ex) { Error = (loop ? "System audio: " : "Microphone: ") + ex.Message; f.Cap = null; f.Name = ""; _retry = Environment.TickCount64 + 2000; }
    }
    static readonly PropertyKey EnumeratorKey = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);
    static void Close(Feed f) { var c = f.Cap; f.Cap = null; f.Name = ""; if (c != null) { try { c.StopRecording(); } catch { } try { c.Dispose(); } catch { } } }

    /// <summary>Called from the analysis thread. Fills interleaved stereo and returns the frame count available now.</summary>
    public int Pull(float[] dst, int maxFrames) {
        long now = Environment.TickCount64;
        if (_dirty || (_retry != 0 && now > _retry)) {
            _dirty = false; _retry = 0;
            if ((_src & Source.System) != 0) Open(_sys, true); else Close(_sys);
            if ((_src & Source.Mic) != 0) Open(_mic, false); else Close(_mic);
        }
        bool s = _sys.Cap != null && now - _sys.LastTick < 120, m = _mic.Cap != null && now - _mic.LastTick < 120;
        if (s) {
            int n = _sys.Ring.Read(dst, maxFrames, false);
            if (m) { int over = _mic.Ring.Available - n - Rate / 20; if (over > 0) _mic.Ring.Skip(over); _mic.Ring.Read(dst, n, true); }
            return n;
        }
        return m ? _mic.Ring.Read(dst, maxFrames, false) : -1; // -1: nothing is playing, caller advances with silence
    }
    public void Dispose() { try { _enum.UnregisterEndpointNotificationCallback(this); } catch { } Close(_sys); Close(_mic); }
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string id) { if (role == Role.Multimedia) _dirty = true; }
    public void OnDeviceStateChanged(string id, DeviceState s) { } public void OnDeviceAdded(string id) { } public void OnDeviceRemoved(string id) { } public void OnPropertyValueChanged(string id, PropertyKey k) { }
}
