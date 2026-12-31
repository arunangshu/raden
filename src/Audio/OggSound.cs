using Concentus;
using Concentus.Oggfile;
using NAudio.Wave;
using NVorbis;
namespace Raden.Audio;

/// <summary>Ogg files with Vorbis or Opus sound. Windows only opens them where an extra from its store is installed, so Raden brings the decoders along.</summary>
public sealed class OggSound : WaveStream {
    readonly VorbisReader _v; readonly OpusOggReadStream _o; readonly FileStream _f; readonly long _len; long _pos; short[] _p = Array.Empty<short>(); int _at; float[] _b = Array.Empty<float>();
    public override WaveFormat WaveFormat { get; } public override long Length => _len; public override long Position { get => _pos; set => throw new NotSupportedException(); } public string Title = "", Artist = "";

    /// <summary>Null when the file is not an Ogg file with sound of one of the two kinds.</summary>
    public static OggSound Open(string file) {
        var h = new byte[8192]; int n; using (var f = File.OpenRead(file)) n = f.Read(h, 0, h.Length); if (n < 64 || h[0] != 'O' || h[1] != 'g' || h[2] != 'g' || h[3] != 'S') return null;
        var s = h.AsSpan(0, n); bool opus = s.IndexOf("OpusHead"u8) >= 0, vorbis = s.IndexOf("\u0001vorbis"u8) >= 0; return opus || vorbis ? new OggSound(file, opus) : null;
    }
    OggSound(string file, bool opus) {
        if (opus) {
            _f = File.OpenRead(file); _o = new OpusOggReadStream(OpusCodecFactory.CreateDecoder(48000, 2), _f); WaveFormat = new WaveFormat(48000, 16, 2); _len = (long)(_o.TotalTime.TotalSeconds * 48000) * 4;
            string Tag(string k) => _o.Tags?.Fields.FirstOrDefault(x => x.Key.Equals(k, StringComparison.OrdinalIgnoreCase)).Value ?? ""; Title = Tag("TITLE"); Artist = Tag("ARTIST");
        } else { _v = new VorbisReader(file) { ClipSamples = true }; WaveFormat = new WaveFormat(_v.SampleRate, 16, _v.Channels); _len = (long)(_v.TotalTime.TotalSeconds * _v.SampleRate) * WaveFormat.BlockAlign; Title = _v.Tags?.Title ?? ""; Artist = _v.Tags?.Artist ?? ""; }
    }
    public override int Read(byte[] dst, int offset, int count) {
        int want = count / 2, done = 0; var d = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(dst.AsSpan(offset, want * 2));
        if (_v != null) { want -= want % _v.Channels; if (_b.Length < want) _b = new float[want]; while (done < want) { int n = _v.ReadSamples(_b, done, want - done); if (n <= 0) break; done += n; } for (int i = 0; i < done; i++) d[i] = (short)Math.Clamp((int)MathF.Round(_b[i] * 32767), -32768, 32767); }
        else while (done < want) { if (_at >= _p.Length) { if (!_o.HasNextPacket) break; _p = _o.DecodeNextPacket() ?? Array.Empty<short>(); _at = 0; continue; } int n = Math.Min(want - done, _p.Length - _at); _p.AsSpan(_at, n).CopyTo(d[done..]); _at += n; done += n; }
        _pos += done * 2; return done * 2;
    }
    protected override void Dispose(bool disposing) { if (disposing) { _v?.Dispose(); _f?.Dispose(); } base.Dispose(disposing); }
}
