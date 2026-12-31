using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
namespace Raden.Audio;

/// <summary>A chord as it is shown: root 0..11 (C = 0) and quality; root -1 means none.</summary>
public readonly record struct Chord(int Root, int Quality) {
    public static readonly Chord None = new(-1, 0);
    // the network's fourteen qualities, in its order
    static readonly string[] Ql = { "m", "", "dim", "aug", "m6", "6", "m7", "m(maj7)", "maj7", "7", "dim7", "m7♭5", "sus2", "sus4" };
    public static bool IsMinor(int q) => q is 0 or 2 or 4 or 6 or 7 or 10 or 11;
    public bool Minor => IsMinor(Quality); public string Name => Root < 0 ? "" : NoteTracker.Names[Root] + Ql[Quality];
    /// <summary>Root and major or minor: 0..23, or 24 for no chord.</summary>
    public int Id => Root < 0 ? 24 : Root + (Minor ? 12 : 0);
    /// <summary>The same chord some half tones higher.</summary>
    public Chord Up(int semi) => Root < 0 || semi == 0 ? this : this with { Root = ((Root + semi) % 12 + 12) % 12 };
}

/// <summary>Bi-directional Transformer for Chord recognition (Park et al., ISMIR 2019) with its constant-Q input: 144 bins, 24 per octave from C1, one frame every 2048 samples at 22.05 kHz.</summary>
public sealed class ChordNet : IDisposable {
    public const int Bins = 144, Hop = 2048, Frames = 108, Classes = 170; public const double Sr = 22050, FrameDt = Hop / Sr;
    readonly InferenceSession _ort; readonly float[][] _c = new float[Bins][], _s = new float[Bins][]; public readonly int Half;
    public ChordNet(string dir, int threads = 1) {
        var o = new SessionOptions { IntraOpNumThreads = threads, InterOpNumThreads = 1 }; o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0"); _ort = new InferenceSession(Path.Combine(dir, "chords.onnx"), o);
        double r = Math.Pow(2, 1 / 24.0), q = (r * r + 1) / (r * r - 1); for (int k = 0; k < Bins; k++) { double f = 32.70319566 * Math.Pow(2, k / 24.0), n = q * Sr / f; int h = (int)(n / 2); Half = Math.Max(Half, h); var c = _c[k] = new float[2 * h + 1]; var s = _s[k] = new float[2 * h + 1]; double sum = 0; for (int i = -h; i <= h; i++) sum += .5 + .5 * Math.Cos(2 * Math.PI * i / n); double g = Math.Sqrt(n) / sum; for (int i = -h; i <= h; i++) { double w = (.5 + .5 * Math.Cos(2 * Math.PI * i / n)) * g, a = 2 * Math.PI * f * i / Sr; c[i + h] = (float)(w * Math.Cos(a)); s[i + h] = (float)(w * Math.Sin(a)); } }
    }
    static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b) { var va = MemoryMarshal.Cast<float, Vector<float>>(a); var vb = MemoryMarshal.Cast<float, Vector<float>>(b); var t = Vector<float>.Zero; for (int i = 0; i < va.Length; i++) t += va[i] * vb[i]; float s = Vector.Sum(t); for (int i = va.Length * Vector<float>.Count; i < a.Length; i++) s += a[i] * b[i]; return s; }
    /// <summary>One frame from 2 × Half + 1 samples around its centre.</summary>
    public void Frame(ReadOnlySpan<float> x, float gain, Span<float> dst) { for (int k = 0; k < Bins; k++) { int n = _c[k].Length; var y = x.Slice(Half - n / 2, n); float a = Dot(y, _c[k]), b = Dot(y, _s[k]); dst[k] = MathF.Log(MathF.Sqrt(a * a + b * b) * gain + 1e-6f); } }
    /// <summary>Probability of every chord class for each frame.</summary>
    public float[] Run(float[] frames, int n) { var t = new DenseTensor<float>(frames.AsMemory(0, n * Bins), new[] { 1, n, Bins }); using var r = _ort.Run(new[] { NamedOnnxValue.CreateFromTensor("cqt", t) }); var y = ((DenseTensor<float>)r.First().Value).Buffer.ToArray(); for (int i = 0; i < y.Length; i++) y[i] = MathF.Exp(y[i]); return y; }
    /// <summary>Adds up the qualities: 0..11 major, 12..23 minor, 24 no chord.</summary>
    public static void Fold(ReadOnlySpan<float> p, Span<float> o, float w) { for (int r = 0; r < 12; r++) for (int q = 0; q < 14; q++) o[r + (Chord.IsMinor(q) ? 12 : 0)] += p[r * 14 + q] * w; o[24] += (p[168] + p[169]) * w; }
    /// <summary>The chord for one of the 25 folded classes; anything beyond a plain triad has to be clear.</summary>
    public static Chord Pick(int id, ReadOnlySpan<float> p) { if (id == 24) return Chord.None; int root = id % 12; bool mi = id >= 12; float all = 1e-9f, best = 0; int b = mi ? 0 : 1; for (int q = 0; q < 14; q++) if (Chord.IsMinor(q) == mi) { float v = p[root * 14 + q]; all += v; if (v > best) { best = v; b = q; } } return new(root, best > .55f * all ? b : mi ? 0 : 1); }
    public void Dispose() => _ort.Dispose();
}
