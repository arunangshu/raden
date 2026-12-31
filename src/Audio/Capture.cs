using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
namespace Raden.Audio;

[Flags] public enum Source { System = 1, Mic = 2, Both = 3 }

/// <summary>WASAPI loopback ("whatever is playing") and/or microphone, delivered as 48 kHz stereo.
/// Follows the Windows default device automatically and survives unplugging.</summary>
public sealed class Capture : ISoundIn, IMMNotificationClient {
    public const int Rate = 48000;
    sealed class Loop : WasapiCapture {
        public Loop(MMDevice d) : base(d, true, 20) { }
        protected override AudioClientStreamFlags GetAudioClientStreamFlags() => AudioClientStreamFlags.Loopback | base.GetAudioClientStreamFlags();
    }
    /// <summary>A microphone without the voice filter of its driver, which takes steady music for background noise and removes it.</summary>
    sealed class RawMic : WasapiCapture {
        public readonly bool Raw; public RawMic(MMDevice d) : base(d, true, 20) {
            try {
                const System.Reflection.BindingFlags P = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance; var ac = (AudioClient)typeof(WasapiCapture).GetField("audioClient", P).GetValue(this); var o = typeof(AudioClient).GetFields(P).Select(f => f.GetValue(ac)).First(v => v != null && System.Runtime.InteropServices.Marshal.IsComObject(v));
                var q = new Props { Size = 16, Category = 0, Options = 1 }; ((IClient2)o).SetClientProperties(ref q); WaveFormat = ac.MixFormat; Raw = true;
            } catch (Exception e) { Log.Write("microphone without raw mode: " + e.Message); }
        }
        struct Props { public uint Size; public int Offload, Category, Options; }
        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("726778CD-F60A-4eda-82DE-E47610CD78AA"), System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        interface IClient2 { void Initialize(); void GetBufferSize(); void GetStreamLatency(); void GetCurrentPadding(); void IsFormatSupported(); void GetMixFormat(); void GetDevicePeriod(); void Start(); void Stop(); void Reset(); void SetEventHandle(); void GetService(); void IsOffloadCapable(); void SetClientProperties(ref Props p); }
    }
    sealed class Feed {
        public readonly StereoRing Ring = new(Rate * 2); public bool Fake; public WasapiCapture Cap; public long LastTick; public string Name = "";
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
    /// <summary>One device for a short measurement: what it hears, as mono, and the time the first frame stands for.</summary>
    public sealed class Ear : IDisposable {
        readonly Feed _f = new(); readonly WasapiCapture _c; readonly List<float> _x = new(); double _from = double.MaxValue; readonly float[] _b = new float[Rate];
        public Ear(bool loop) { using var en = new MMDeviceEnumerator(); var d = en.GetDefaultAudioEndpoint(loop ? DataFlow.Render : DataFlow.Capture, Role.Multimedia); _c = loop ? new Loop(d) : new RawMic(d); _c.DataAvailable += (_, e) => { lock (_x) { double now = Analyzer.Now; _f.Push(e.Buffer, e.BytesRecorded, _c.WaveFormat); int n; while ((n = _f.Ring.Read(_b, Rate / 2, false)) > 0) for (int i = 0; i < n; i++) _x.Add((_b[2 * i] + _b[2 * i + 1]) * .5f); if (_x.Count > 0) _from = Math.Min(_from, now - _x.Count / (double)Rate); } }; _c.StartRecording(); }
        public (float[] x, double from) Take() { lock (_x) return (_x.ToArray(), _from); } public void Dispose() { try { _c.StopRecording(); } catch { } try { _c.Dispose(); } catch { } }
    }
    readonly MMDeviceEnumerator _enum = new(); readonly Feed _sys = new(), _mic = new(); volatile bool _dirty = true; long _retry; Source _src; readonly string _force;
    public string SystemName => _sys.Name; public string MicName => _mic.Name; public string Error { get; private set; }
    public bool Bluetooth { get; private set; }
    public Source Mode { get => _src; set { _src = value; _dirty = true; } }
    public Capture(Source s, string forceDevice = null) { _src = s; _force = forceDevice; _enum.RegisterEndpointNotificationCallback(this); }

    /// <summary>For tests: raw sound (48 kHz stereo, 16 bit) that takes the place of the microphone.</summary>
    public static string MicFile;
    int _fakes; void Pretend(Feed f) { int me = ++_fakes; f.Fake = true; f.Name = "Test"; new Thread(() => { var b = File.ReadAllBytes(MicFile); var w = new WaveFormat(Rate, 16, 2); var c = System.Diagnostics.Stopwatch.StartNew(); int at = 0; var p = new byte[3840]; while (at + p.Length <= b.Length && f.Fake && me == _fakes) { while (at < c.Elapsed.TotalSeconds * Rate * 4 && at + p.Length <= b.Length) { Array.Copy(b, at, p, 0, p.Length); at += p.Length; f.Push(p, p.Length, w); } Thread.Sleep(5); } }) { IsBackground = true }.Start(); }
    void Open(Feed f, bool loop) {
        Close(f); if (!loop && MicFile != null) { Pretend(f); return; }
        try {
            MMDevice d = null;
            if (loop && _force != null) d = _enum.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).FirstOrDefault(x => x.FriendlyName.Contains(_force, StringComparison.OrdinalIgnoreCase));
            d ??= loop ? _enum.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia) : _enum.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
            f.Name = d.FriendlyName;
            if (loop) Bluetooth = IsBluetooth(d);
            WasapiCapture c = loop ? new Loop(d) : new RawMic(d); if (c is RawMic { Raw: var raw }) Log.Write($"microphone '{f.Name}' raw {raw}, {c.WaveFormat}");
            c.DataAvailable += (_, e) => f.Push(e.Buffer, e.BytesRecorded, c.WaveFormat);
            c.RecordingStopped += (_, e) => { if (e.Exception != null) { _dirty = true; } };
            f.Cap = c; c.StartRecording(); Error = null;
        } catch (Exception ex) { Error = (loop ? "System audio: " : "Microphone: ") + ex.Message; f.Cap = null; f.Name = ""; _retry = Environment.TickCount64 + 2000; }
    }
    public static bool IsBluetooth(MMDevice d) { try { return d.Properties.Contains(EnumeratorKey) && (d.Properties[EnumeratorKey].Value as string ?? "").StartsWith("BTH", StringComparison.OrdinalIgnoreCase); } catch { return false; } }
    static readonly PropertyKey EnumeratorKey = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);
    static void Close(Feed f) { f.Fake = false; var c = f.Cap; f.Cap = null; f.Name = ""; if (c != null) { try { c.StopRecording(); } catch { } try { c.Dispose(); } catch { } } }

    /// <summary>The automatic level of the microphone.</summary>
    public readonly MicGain Level = new(); float[] _mb = new float[9600 * 2]; float _sysLoud; string _micWas = "";
    /// <summary>Called from the analysis thread. Fills interleaved stereo and returns the frame count available now.</summary>
    public int Pull(float[] dst, int maxFrames, long at) {
        long now = Environment.TickCount64;
        if (_dirty || (_retry != 0 && now > _retry)) {
            _dirty = false; _retry = 0;
            if ((_src & Source.System) != 0) Open(_sys, true); else Close(_sys);
            if ((_src & Source.Mic) != 0) Open(_mic, false); else Close(_mic); if (_mic.Name != _micWas) { _micWas = _mic.Name; Level.Reset(); }
        }
        bool s = _sys.Cap != null && now - _sys.LastTick < 120, m = (_mic.Cap != null || _mic.Fake) && now - _mic.LastTick < 120;
        if (s) {
            int n = _sys.Ring.Read(dst, maxFrames, false);
            if (m) { int over = _mic.Ring.Available - n - Rate / 20; if (over > 0) _mic.Ring.Skip(over); if (_mb.Length < n * 2) _mb = new float[n * 2]; Array.Clear(_mb, 0, n * 2); int got = _mic.Ring.Read(_mb, n, false); double e = 0; for (int i = 0; i < n * 2; i++) e += dst[i] * dst[i]; float rms = n > 0 ? (float)Math.Sqrt(e / (2 * n)) : 0; _sysLoud += (rms - _sysLoud) * .02f; /* next to music from the computer the microphone is a voice in the choir, not the main thing */ Level.Process(_mb, got, _sysLoud > .002f ? Math.Max(.01f, .5f * _sysLoud) : 1); for (int i = 0; i < got * 2; i++) dst[i] += _mb[i]; }
            return n;
        }
        if (!m) return -1; { int n = _mic.Ring.Read(dst, maxFrames, false); Level.Process(dst, n); return n; } // -1: nothing is playing, caller advances with silence
    }
    public void Dispose() { try { _enum.UnregisterEndpointNotificationCallback(this); } catch { } Close(_sys); Close(_mic); }
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string id) { if (role == Role.Multimedia) _dirty = true; }
    public void OnDeviceStateChanged(string id, DeviceState s) { } public void OnDeviceAdded(string id) { } public void OnDeviceRemoved(string id) { } public void OnPropertyValueChanged(string id, PropertyKey k) { }
}
