namespace Raden.Audio;

/// <summary>
/// Brings a microphone to a useful level by itself. It learns how loud the empty room is, measures how loud the music is above that, and amplifies until the music is as loud as a normal recording (up to 60 dB).
/// While there is only the noise of the room it stays shut, so that noise is not taken for music.
/// </summary>
public sealed class MicGain {
    const int Block = Capture.Rate / 100; const float Want = .10f, Top = 1000; float _hl, _hr, _xl, _xr, _g = 4, _gate, _loud, _peak; double _sum; int _n, _blocks, _open, _shut; float _floor = 1e-3f, _fast, _min = 9, _min2 = 9; bool _isOpen;
    /// <summary>Amplification now, in decibels, and whether something louder than the room is heard.</summary>
    public float Db => 20 * MathF.Log10(Math.Max(_g, 1e-3f)); public bool Hears => _isOpen; public float FloorDb => 20 * MathF.Log10(Math.Max(_floor, 1e-6f)); public float Tone { get; private set; } // how far the spectrum stands out from a smooth one, in decibels: under 2 for noise, 4 and more for music
    readonly Fft _fft = new(2048); readonly float[] _ring = new float[2048], _pow = new float[230], _log = new float[230], _dev = new float[120]; int _rp, _spec;
    public void Reset() { _floor = 1e-3f; _blocks = 0; _loud = 0; _fast = 0; _g = 4; _gate = 0; _isOpen = false; _open = _shut = 0; _min = _min2 = 9; Tone = 0; _spec = 0; Array.Clear(_pow); }

    /// <summary>Changes interleaved stereo in place. <paramref name="limit"/> is the loudest the result may be on average, for a microphone that is mixed with the sound of the computer.</summary>
    public void Process(float[] x, int frames, float limit = 1) {
        float want = Math.Min(Want, limit); for (int i = 0; i < frames; i++) {
            // rumble and offset below 40 Hz say nothing about the music and would spoil the measurement
            float l = x[2 * i], r = x[2 * i + 1]; _hl = .9948f * (_hl + l - _xl); _hr = .9948f * (_hr + r - _xr); _xl = l; _xr = r; l = _hl; r = _hr; _ring[_rp++ & 2047] = (l + r) * .5f; if (_rp % 2400 == 0) Peaks(); _sum += (l * l + r * r) * .5f; _peak = Math.Max(_peak, Math.Max(Math.Abs(l), Math.Abs(r)));
            if (++_n == Block) { Measure((float)Math.Sqrt(_sum / Block), want); _sum = 0; _n = 0; _peak *= .9f; }
            float target = _isOpen ? 1 : 0; _gate += (target - _gate) * (target > _gate ? .002f : .0001f); float k = _g * _gate; x[2 * i] = Soft(l * k); x[2 * i + 1] = Soft(r * k); }
    }
    /// <summary>The noise of a room has a smooth spectrum, music has peaks, however quiet it is.</summary>
    void Peaks() {
        for (int i = 0; i < 2048; i++) { _fft.Re[i] = _ring[(_rp + i) & 2047] * (.5f - .5f * MathF.Cos(MathF.Tau * i / 2048)); _fft.Im[i] = 0; } _fft.Run(); _spec++; float a = Math.Max(.06f, 1f / _spec); for (int k = 0; k < 230; k++) { float p = _fft.Re[k + 10] * _fft.Re[k + 10] + _fft.Im[k + 10] * _fft.Im[k + 10]; _pow[k] += (p - _pow[k]) * a; _log[k] = 4.343f * MathF.Log(_pow[k] + 1e-20f); }
        for (int k = 7; k < 127; k++) { float m = 0; for (int j = -7; j <= 7; j++) m += _log[k + j]; _dev[k - 7] = _log[k] - m / 15; } Array.Sort(_dev); float s = 0; for (int k = 108; k < 120; k++) s += _dev[k]; Tone = s / 12;
    }
    static float Soft(float v) { float a = Math.Abs(v); return a < .7f ? v : MathF.Sign(v) * (.7f + .3f * MathF.Tanh((a - .7f) / .3f)); }
    void Measure(float rms, float want) {
        _blocks++; if (rms < 1e-7f) { _isOpen = _isOpen && ++_shut < 60; return; } _fast = _blocks < 12 ? rms : _fast + (rms - _fast) * .12f; if (_blocks < 25) return; /* the first moments of a device are not to be trusted */
        // the quietest moments of the last ten to twenty seconds are the room; it may get louder only slowly, otherwise a long loud song would become "the room"
        _min = Math.Min(_min, _fast); if (_blocks % 1000 == 0) { _min2 = _min; _min = _fast; } float low = Math.Min(_min, _min2); if (_blocks < 1500) low *= .55f; /* at first it may be the music that is quietest */ { if (low < _floor) _floor += (low - _floor) * .2f; else _floor = Math.Min(low, _floor * 1.0004f); }
        float over = _fast / Math.Max(_floor, 1e-7f); bool tonal = Tone > (_isOpen ? 2.6f : 3.2f) && _spec > 12; if (over > 2.6f || tonal) { _shut = 0; if (++_open > 6) _isOpen = true; } else { _open = 0; if (over < 2 && ++_shut > 450) _isOpen = false; }
        if (!_isOpen || over < 2 && !tonal) return; bool fresh = _loud == 0; if (fresh) _loud = _fast; float a = rms > _loud ? .02f : .0035f; _loud += (rms - _loud) * (_blocks < 300 ? 6 * a : a);
        float g = Math.Clamp(want / Math.Max(_loud, 1e-7f), .05f, Top); if (_peak * _g > 1.6f) g = Math.Min(g, 1.2f / _peak); _g = fresh ? g : _g * MathF.Pow(g / _g, g < _g ? .06f : .012f);
    }
}
