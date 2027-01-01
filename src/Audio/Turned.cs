using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace Raden.Audio;

/// <summary>A sound as it is heard with another pitch and speed, from the beginning to the end, for saving.</summary>
public sealed class Turned : ISound {
    readonly ISound _s; readonly int _semi; readonly double _speed; readonly Transposer _t = new(); public long Frames { get; }
    public Turned(ISound s, int semi, double speed) { _s = s; _semi = semi; _speed = speed; Frames = (long)Math.Ceiling(s.Frames / speed); } float _gain = 1;
    public void Read(long frame, Span<float> stereo) { _t.Read(_s, frame * _speed, stereo, _semi, _speed); if (_gain != 1) foreach (ref float v in stereo) v *= _gain; }
    /// <summary>Loud songs can become a little louder at their peaks when they are changed. Looks for the highest one and turns the whole song down by as much, so that nothing is cut off.</summary>
    public Turned Fit(Action<float> progress) { var b = new float[8192]; float top = 0; for (long at = 0; at < Frames; at += b.Length / 2) { Read(at, b); foreach (float v in b) top = Math.Max(top, Math.Abs(v)); progress(at / (float)Frames); } if (top > .99f) _gain = .99f / top; return this; }
}

/// <summary>The sound of a song that is played, read through a door of its own: the song may be closed meanwhile, and the sound stays until this is finished.</summary>
public sealed class PcmAgain : ISound, IDisposable {
    readonly FileStream _f; readonly SafeFileHandle _h; byte[] _tmp = Array.Empty<byte>(); public long Frames { get; }
    public PcmAgain(Pcm p) { _f = new FileStream(p.Path_, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); _h = _f.SafeFileHandle; Frames = p.Frames; }
    public void Read(long frame, Span<float> d) { d.Clear(); int n = d.Length / 2, skip = (int)Math.Clamp(-frame, 0, n); n = (int)Math.Min(n, Frames - frame); if (n <= skip) return; int by = (n - skip) * 4, got = 0; if (_tmp.Length < by) _tmp = new byte[by]; while (got < by) { int r = RandomAccess.Read(_h, _tmp.AsSpan(got, by - got), (frame + skip) * 4 + got); if (r <= 0) break; got += r; } var s = MemoryMarshal.Cast<byte, short>(_tmp.AsSpan(0, got)); for (int i = 0; i < s.Length; i++) d[skip * 2 + i] = s[i] / 32768f; }
    public void Dispose() => _f.Dispose();
}
