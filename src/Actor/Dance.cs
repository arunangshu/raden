using System.Numerics;
namespace Raden.Actor;

public sealed class Pose { public const int N = 21; public readonly Quaternion[] Q = new Quaternion[N]; public Vector3 Root; public Pose() { Array.Fill(Q, Quaternion.Identity); }
    public void Copy(Pose p) { Array.Copy(p.Q, Q, N); Root = p.Root; } public void Blend(Pose p, float w) { for (int i = 0; i < N; i++) Q[i] = Quaternion.Slerp(Q[i], p.Q[i], w); Root = Vector3.Lerp(Root, p.Root, w); } }

/// <summary>Mocap whose accents (the instants a move lands) are pinned to beats, so the choreography hits on time at any tempo.</summary>
public sealed class Dance {
    // semantic joints: Hips Spine Chest Neck Head | ShL UaL LaL HaL | ShR UaR LaR HaR | UlL LlL FoL ToL | UlR LlR FoR ToR
    public static readonly int[] Par = { -1, 0, 1, 2, 3, 2, 5, 6, 7, 2, 9, 10, 11, 0, 13, 14, 15, 0, 17, 18, 19 };
    sealed class Clip { public int N; public float Dt; public float[] Acc, Energy; public Vector3[] Root; public Quaternion[] Q; }
    readonly Clip[] _c; readonly Random _r = new(7); readonly Pose _a = new(), _b = new(); public readonly Pose Idle = new();
    struct Seg { public int Clip, Start, Len; public double At; public Vector3 Off; public float Rate; public bool Mirror; } Seg _cur, _prev; bool _has; float _w = 1; readonly Queue<int> _recent = new();
    public Dance(string path) {
        using var r = new BinaryReader(File.OpenRead(path)); r.ReadInt32(); _c = new Clip[r.ReadInt32()]; int nj = r.ReadInt32();
        for (int i = 0; i < _c.Length; i++) {
            var c = _c[i] = new Clip { N = r.ReadInt32() }; int na = r.ReadInt32(); c.Dt = r.ReadSingle(); c.Acc = new float[na]; for (int k = 0; k < na; k++) c.Acc[k] = r.ReadSingle(); c.Root = new Vector3[c.N]; for (int k = 0; k < c.N; k++) c.Root[k] = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var g = new Quaternion[c.N * nj]; for (int k = 0; k < g.Length; k++) g[k] = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); c.Q = new Quaternion[g.Length];
            for (int f = 0; f < c.N; f++) for (int j = 0; j < nj; j++) { var q = g[f * nj + j]; if (Par[j] >= 0) q = Quaternion.Normalize(Quaternion.Concatenate(q, Quaternion.Inverse(g[f * nj + Par[j]]))); if (f > 0 && Quaternion.Dot(q, c.Q[(f - 1) * nj + j]) < 0) q = -q; c.Q[f * nj + j] = q; }
            c.Energy = new float[na]; for (int k = 0; k + 1 < na; k++) { float e = 0; int f0 = (int)(c.Acc[k] / c.Dt), f1 = (int)(c.Acc[k + 1] / c.Dt); for (int f = f0; f < f1; f++) { for (int j = 0; j < nj; j++) e += 1 - Math.Abs(Quaternion.Dot(c.Q[f * nj + j], c.Q[(f + 1) * nj + j])); e += Vector3.Distance(c.Root[f], c.Root[f + 1]) * .4f; } c.Energy[k] = e / Math.Max(1, f1 - f0); }
        }
        var all = _c.SelectMany(c => c.Energy).OrderBy(x => x).ToArray(); foreach (var c in _c) for (int k = 0; k < c.Energy.Length; k++) c.Energy[k] = Array.BinarySearch(all, c.Energy[k]) is var ix && ix < 0 ? ~ix / (float)all.Length : ix / (float)all.Length; // percentile 0..1
        Sample(_c[0], .5, Idle, false); Idle.Root = Vector3.Zero;
    }
    static Quaternion Mir(Quaternion q) => new(q.X, -q.Y, -q.Z, q.W); static readonly int[] MirIx = { 0, 1, 2, 3, 4, 9, 10, 11, 12, 5, 6, 7, 8, 17, 18, 19, 20, 13, 14, 15, 16 };
    static void Sample(Clip c, double t, Pose p, bool mirror) {
        double f = Math.Clamp(t / c.Dt, 0, c.N - 1.001); int i = (int)f; float u = (float)(f - i); int n = Pose.N; for (int j = 0; j < n; j++) { int s = mirror ? MirIx[j] : j; var q = Quaternion.Slerp(c.Q[i * n + s], c.Q[(i + 1) * n + s], u); p.Q[j] = mirror ? Mir(q) : q; } p.Root = Vector3.Lerp(c.Root[i], c.Root[i + 1], u); if (mirror) p.Root.X = -p.Root.X;
    }
    void SampleSeg(in Seg s, double beat, Pose p, float snap) {
        var c = _c[s.Clip]; double a = Math.Clamp(s.Start + (beat - s.At) * s.Rate, 0, c.Acc.Length - 1.001); int k = (int)a; double u = a - k; u -= snap * Math.Sin(2 * Math.PI * u) / (2 * Math.PI); // slow into and out of the hit, fast between hits
        Sample(c, c.Acc[k] + (c.Acc[k + 1] - c.Acc[k]) * u, p, s.Mirror); p.Root += s.Off; }
    Seg Pick(double beat, double period, float energy, Vector3 from) {
        float rate = period < .355 ? .5f : period > .80 ? 2f : 1f; int len = rate == .5f ? 8 : 16; float best = 1e9f; Seg s = default;
        for (int i = 0; i < _c.Length; i++) { var c = _c[i]; for (int st = 0; st + len + 2 < c.Acc.Length; st += 4) { float e = 0; for (int k = 0; k < len; k++) e += c.Energy[st + k]; e /= len; float cost = Math.Abs(e - (.22f + .56f * energy)) * 1.6f + (float)_r.NextDouble() * .3f; if (_recent.Contains(i * 1000 + st / 8)) cost += .5f; if (cost < best) { best = cost; s = new Seg { Clip = i, Start = st, Len = (int)(len / rate), At = beat, Rate = rate, Mirror = _r.Next(2) == 0 }; } } }
        _recent.Enqueue(s.Clip * 1000 + s.Start / 8); if (_recent.Count > 7) _recent.Dequeue(); s.Off = Vector3.Zero; SampleSeg(s, beat, _b, 0); var mid = Vector3.Zero; for (int k = 0; k < 8; k++) { SampleSeg(s, beat + s.Len * k / 8.0, _a, 0); mid += _a.Root / 8; } s.Off = new Vector3(-mid.X * .8f + (from.X - _b.Root.X) * .2f, 0, -mid.Z * .8f + (from.Z - _b.Root.Z) * .2f); return s;
    }
    /// <summary>Evaluate at a continuous beat position. Energy 0..1 chooses calmer or wilder phrases.</summary>
    public void Eval(double beat, double period, float energy, bool barStart, Pose o, bool force = false) {
        if (!_has) { _cur = Pick(Math.Floor(beat), period, energy, Vector3.Zero); _has = true; _w = 1; }
        if (beat < _cur.At - 1 || beat - _cur.At > _cur.Len + 8) { _prev = _cur; _cur = Pick(Math.Floor(beat), period, energy, o.Root); _w = 1; }
        else if ((beat - _cur.At >= _cur.Len || force && beat - _cur.At > 2) && barStart || beat - _cur.At > _cur.Len + 3) { _prev = _cur; _cur = Pick(Math.Floor(beat), period, energy, o.Root); _w = 0; }
        SampleSeg(_cur, beat, _a, .55f); if (_w < 1) { _w = (float)Math.Clamp((beat - _cur.At) / 1.25, 0, 1); float e = _w * _w * (3 - 2 * _w); SampleSeg(_prev, beat, _b, .55f); o.Copy(_b); o.Blend(_a, e); } else o.Copy(_a);
    }
}
