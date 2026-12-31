using System.Numerics;
namespace Raden.Actor;

public sealed class Pose { public const int N = 21; public readonly Quaternion[] Q = new Quaternion[N]; public Vector3 Root; public Pose() { Array.Fill(Q, Quaternion.Identity); }
    public void Copy(Pose p) { Array.Copy(p.Q, Q, N); Root = p.Root; } public void Blend(Pose p, float w) { for (int i = 0; i < N; i++) Q[i] = Quaternion.Slerp(Q[i], p.Q[i], w); Root = Vector3.Lerp(Root, p.Root, w); }
    public void Blend(Pose p, float w, int from, int to) { for (int i = from; i < to; i++) Q[i] = Quaternion.Slerp(Q[i], p.Q[i], w); } }

/// <summary>What a recorded dance is like. Idol: choreographed and bright. Lyric: improvised to sad electronic songs. Groove: improvised to trap and juke.</summary>
public enum Family { Idol, Lyric, Groove }

/// <summary>
/// Choreographs on the fly from recorded dances. They are cut into phrases of a few bars; whenever one ends, the next is chosen so that it carries on from the pose she is in,
/// fits the energy of the music and has not been seen for a long time, and it may be mirrored. Accents (the instants a move lands) are pinned to beats, so it hits on time at any tempo.
/// </summary>
public sealed class Dance {
    // semantic joints: Hips Spine Chest Neck Head | ShL UaL LaL HaL | ShR UaR LaR HaR | UlL LlL FoL ToL | UlR LlR FoR ToR
    public static readonly int[] Par = { -1, 0, 1, 2, 3, 2, 5, 6, 7, 2, 9, 10, 11, 0, 13, 14, 15, 0, 17, 18, 19 };
    sealed class Clip { public string Name; public Family Fam; public int N; public float Dt, Step; public float[] Acc; public Vector3[] Root; public Quaternion[] Q; }
    /// <summary>Four accents of a clip, the unit that phrases are made of.</summary>
    sealed class Unit { public int Clip, Start; public float Energy, Low, Turn, Yaw, High, Steps, On, Off; public Vector3 Mid; public long Used = -99; }
    readonly List<Clip> _c = new(); readonly List<Unit> _u = new(); readonly Random _r = Stage.Seed is int sd ? new(sd) : new(); readonly Pose _a = new(), _b = new(), _p0 = new(), _p1 = new(), _was = new(); public readonly Pose Idle = new();
    struct Seg { public int Clip, Start, Len; public double At; public Vector3 Off; public float Rate, Yaw; public bool Mirror; public Family Fam; public int Unit; } Seg _cur, _prev; bool _has; float _w = 1, _fade = 1.25f; long _picks; int _run; public string Name => _has ? _c[_cur.Clip].Name + "@" + _cur.Start + (_cur.Mirror ? "m" : "") : ""; public Family Now => _cur.Fam; public double Since(double b) => b - _cur.At;
    /// <summary>Test: play only this clip.</summary>
    public string Only;

    public Dance(params string[] files) {
        foreach (var path in files) Load(path); Sample(_c[0], .5, Idle, false); Idle.Root = Vector3.Zero;
        for (int i = 0; i < _c.Count; i++) { var c = _c[i]; for (int s = 0; s + 5 < c.Acc.Length; s += 4) _u.Add(Measure(i, s)); }
        var all = _u.Select(u => u.Energy).OrderBy(x => x).ToArray(); foreach (var u in _u) { int ix = Array.BinarySearch(all, u.Energy); u.Energy = (ix < 0 ? ~ix : ix) / (float)all.Length; } // percentile 0..1
    }
    void Load(string path) {
        using var r = new BinaryReader(File.OpenRead(path)); bool v2 = r.ReadInt32() == 0x32434E44; int n = r.ReadInt32(), nj = r.ReadInt32();
        for (int i = 0; i < n; i++) {
            var c = new Clip(); if (v2) { c.Fam = (Family)r.ReadInt32(); c.Name = System.Text.Encoding.ASCII.GetString(r.ReadBytes(16)).TrimEnd('\0'); } else c.Name = "idol" + i; c.N = r.ReadInt32(); int na = r.ReadInt32(); c.Dt = r.ReadSingle(); c.Acc = new float[na]; for (int k = 0; k < na; k++) c.Acc[k] = r.ReadSingle(); c.Root = new Vector3[c.N]; for (int k = 0; k < c.N; k++) c.Root[k] = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var g = new Quaternion[c.N * nj]; for (int k = 0; k < g.Length; k++) g[k] = v2 ? new(r.ReadInt16() / 32767f, r.ReadInt16() / 32767f, r.ReadInt16() / 32767f, r.ReadInt16() / 32767f) : new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); c.Q = new Quaternion[g.Length];
            for (int f = 0; f < c.N; f++) for (int j = 0; j < nj; j++) { var q = g[f * nj + j]; if (Par[j] >= 0) q = Quaternion.Concatenate(q, Quaternion.Inverse(g[f * nj + Par[j]])); q = Quaternion.Normalize(q); if (f > 0 && Quaternion.Dot(q, c.Q[(f - 1) * nj + j]) < 0) q = -q; c.Q[f * nj + j] = q; }
            c.Step = (c.Acc[^1] - c.Acc[0]) / Math.Max(1, na - 1); _c.Add(c); }
    }
    static float YawOf(Quaternion q) { var d = Vector3.Transform(Vector3.UnitZ, q); return MathF.Atan2(d.X, d.Z); }
    Unit Measure(int ci, int s) {
        var c = _c[ci]; var u = new Unit { Clip = ci, Start = s }; int f0 = (int)(c.Acc[s] / c.Dt), f1 = Math.Min(c.N - 2, (int)(c.Acc[s + 4] / c.Dt)), n = Pose.N, st = Math.Max(1, (int)(.0166f / c.Dt + .5f)); float e = 0, sy = 0, cy = 0; for (int f = f0; f < f1; f++) { for (int j = 0; j < n; j++) e += MathF.Acos(Math.Min(1, Math.Abs(Quaternion.Dot(c.Q[f * n + j], c.Q[(f + 1) * n + j])))); e += Vector3.Distance(c.Root[f], c.Root[f + 1]) * 4; u.Low = Math.Min(u.Low, c.Root[f].Y); float y = YawOf(c.Q[f * n]); sy += MathF.Sin(y); cy += MathF.Cos(y); u.Mid += c.Root[f] / Math.Max(1, f1 - f0); }
        u.Energy = e / Math.Max(.1f, c.Acc[s + 4] - c.Acc[s]); u.Yaw = MathF.Atan2(sy, cy); for (int f = f0; f < f1; f += 2) u.Turn = Math.Max(u.Turn, Math.Abs(Wrap(YawOf(c.Q[f * n]) - u.Yaw)));
        // where her feet come down: how many steps the phrase has, and whether they fall on its even or odd accents
        for (int k = 0; k < 2; k++) { bool air = false; var was = Foot(c, Math.Max(0, f0 - 6), k); for (int f = Math.Max(0, f0 - 6) + 1; f < f1; f++) { var p = Foot(c, f, k); float v = Vector3.Distance(p, was) / c.Dt; was = p; if (!air && v > .40f) air = true; else if (air && v < .20f) { air = false; if (f < f0) continue; float t = f * c.Dt; u.Steps++; int q = s; while (q < s + 4 && c.Acc[q + 1] < t) q++; float w = (t - c.Acc[q]) / (c.Acc[q + 1] - c.Acc[q]); int near = w > .5f ? q + 1 : q; w = 1 - 2 * Math.Min(w, 1 - w); if ((near - s) % 2 == 0) u.On += w; else u.Off += w; } } }
        return u;
    }
    static Vector3 Foot(Clip c, int f, int s) { int o = f * Pose.N, b = 13 + s * 4; var h = c.Q[o]; var g = h * c.Q[o + b]; return c.Root[f] + Vector3.Transform(new Vector3(s == 0 ? .075f : -.075f, 0, 0), h) + Vector3.Transform(new Vector3(0, -.40f, 0), g) + Vector3.Transform(new Vector3(0, -.38f, 0), g * c.Q[o + b + 1]); }
    static float Wrap(float a) { a %= MathF.Tau; return a > MathF.PI ? a - MathF.Tau : a < -MathF.PI ? a + MathF.Tau : a; }
    static Quaternion Mir(Quaternion q) => new(q.X, -q.Y, -q.Z, q.W); static readonly int[] MirIx = { 0, 1, 2, 3, 4, 9, 10, 11, 12, 5, 6, 7, 8, 17, 18, 19, 20, 13, 14, 15, 16 };
    static void Sample(Clip c, double t, Pose p, bool mirror) {
        double f = Math.Clamp(t / c.Dt, 0, c.N - 1.001); int i = (int)f; float u = (float)(f - i); int n = Pose.N; for (int j = 0; j < n; j++) { int s = mirror ? MirIx[j] : j; var q = Quaternion.Slerp(c.Q[i * n + s], c.Q[(i + 1) * n + s], u); p.Q[j] = mirror ? Mir(q) : q; } p.Root = Vector3.Lerp(c.Root[i], c.Root[i + 1], u); if (mirror) p.Root.X = -p.Root.X;
    }
    void SampleSeg(in Seg s, double beat, Pose p, float snap) {
        var c = _c[s.Clip]; double a = Math.Clamp(s.Start + (beat - s.At) * s.Rate, 0, c.Acc.Length - 1.001); int k = (int)a; double u = a - k; u -= snap * Math.Sin(2 * Math.PI * u) / (2 * Math.PI); // slow into and out of the hit, fast between hits
        Sample(c, c.Acc[k] + (c.Acc[k + 1] - c.Acc[k]) * u, p, s.Mirror); if (s.Yaw != 0) { var y = Quaternion.CreateFromAxisAngle(Vector3.UnitY, s.Yaw); p.Q[0] = y * p.Q[0]; p.Root = Vector3.Transform(p.Root, y); } p.Root += s.Off; }

    // joints that matter when two moves are joined: trunk, arms, legs
    static readonly float[] Wj = { .6f, .8f, 1, .3f, .5f, .3f, 1.3f, 1, .3f, .3f, 1.3f, 1, .3f, 1.5f, 1.2f, .5f, 0, 1.5f, 1.2f, .5f, 0 };
    static float Differ(Pose a, Pose b) { float s = 0, w = 0; for (int j = 1; j < Pose.N; j++) { s += Wj[j] * MathF.Acos(Math.Min(1, Math.Abs(Quaternion.Dot(a.Q[j], b.Q[j])))); w += Wj[j]; } return s / w + Math.Abs(a.Root.Y - b.Root.Y) * 1.2f; }
    /// <summary>Accents per beat, so that the move plays near the speed it was danced at.</summary>
    static float RateOf(Clip c, double period) { double k = Math.Log2(period / c.Step); return k > .55 ? k > 1.55 ? 4 : 2 : k < -.62 ? .5f : 1; }

    Seg Pick(double beat, double period, float energy, Family fam, float mix, Pose now, Pose soon) {
        Unit best = null; float bs = 1e9f, cost0, brt = 1; int odd = 0; bool mir = false, first = !_has; int beats = fam == Family.Idol ? 16 : 8; var cur = first ? null : _u[_cur.Unit];
        for (int pass = 0; pass < 2 && best == null; pass++) foreach (var u in _u) {
            var c = _c[u.Clip]; if (Only != null ? !c.Name.Contains(Only) : c.Fam != fam && !(mix > 0 && c.Fam == Family.Groove && fam == Family.Idol || mix > 0 && c.Fam == Family.Idol && fam == Family.Groove) && pass == 0) continue; bool street = fam == Family.Groove && c.Fam == Family.Groove; for (int alt = 0; alt < (street ? 3 : 1); alt++) { float rate = street ? 1 << alt : RateOf(c, period); int need = (int)(beats * rate); if (u.Start + need + 3 >= c.Acc.Length) continue; float fast = c.Step * rate / (float)period; if (street && fast is < .55f or > 2.1f) continue;
            float e = 0, low = 0, turn = 0, yaw = 0, steps = 0, on = 0, off = 0; var home = Vector3.Zero; int k = _u.IndexOf(u), m = 0; for (int q = 0; q < Math.Max(1, need / 4); q++) if (k + q < _u.Count && _u[k + q].Clip == u.Clip) { e += _u[k + q].Energy; low = Math.Min(low, _u[k + q].Low); turn = Math.Max(turn, _u[k + q].Turn); steps += _u[k + q].Steps; on += _u[k + q].On; off += _u[k + q].Off; home += _u[k + q].Mid; yaw += Wrap(_u[k + q].Yaw - u.Yaw); m++; } e /= m; home = c.Root[(int)(u.Start < c.Acc.Length ? c.Acc[u.Start] / c.Dt : 0)] - home / m; yaw = c.Fam == Family.Idol ? 0 : -(u.Yaw + yaw / m) * .92f;
            float aim = fam == Family.Lyric ? .06f + .62f * energy : fam == Family.Groove ? .20f + .65f * energy : .30f + .56f * energy, cost = Math.Abs(e - aim) * 1.6f + Math.Max(0, -.24f - low) * 5 + Math.Max(0, turn - 1.5f) * .35f + (float)_r.NextDouble() * .22f; if (street) { // hip hop is stepped on the beat: a phrase counts by the steps it makes in a beat of this song, at the speed it would be played
                cost += .9f * Math.Abs(Math.Min(steps / m / 4 * rate, 1.5f) - 1.05f) + 1.6f * Math.Max(0, fast - 1.35f) + .9f * Math.Max(0, .85f - fast) + (Math.Abs(Math.Clamp(e + .45f * MathF.Log2(fast), 0, 1.3f) - aim) - Math.Abs(e - aim)) * 1.6f; } long ago = _picks - u.Used; cost += 1.5f * MathF.Exp(-ago / 14f); if (c.Fam != fam) cost += .55f - .45f * mix; if (!first && _cur.Clip == u.Clip) cost += u.Start == (_cur.Start & ~3) + _cur.Len * _cur.Rate && _run < 2 ? 0 : .30f; if (cost > bs) continue;
            for (int w = 0; w < 2; w++) { float d = 0; if (now != null) { var h = Vector3.Transform(home, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw)); if (w == 1) h.X = -h.X; cost0 = .40f * Math.Max(0, new Vector2(h.X - _root.X, h.Z - _root.Z).Length() - .25f); /* a phrase that begins near where she stands */ Sample(c, c.Acc[u.Start], _p0, w == 1); d = Differ(now, _p0) * .75f; Sample(c, c.Acc[u.Start] + c.Step * .5, _p1, w == 1); d += Differ(soon, _p1) * .65f + cost0; } if (cost + d < bs) { bs = cost + d; best = u; mir = w == 1; brt = rate; odd = street && rate > 1 && off > on * 1.2f ? 1 : 0; } }
        } }
        best ??= _u[0]; var cl = _c[best.Clip]; float rt = brt; _run = !first && best.Clip == _cur.Clip ? _run + 1 : 0; int ui = _u.IndexOf(best); for (int q = 0; q < Math.Max(1, (int)(beats * rt) / 4); q++) if (ui + q < _u.Count && _u[ui + q].Clip == best.Clip) _u[ui + q].Used = _picks; _picks++;
        var s = new Seg { Clip = best.Clip, Start = best.Start + odd, Len = beats, At = beat, Rate = rt, Mirror = mir, Fam = cl.Fam, Unit = ui }; if (cl.Fam != Family.Idol) { float sy = 0, cy = 0; for (int q = 0; q < Math.Max(1, (int)(beats * rt) / 4); q++) if (ui + q < _u.Count && _u[ui + q].Clip == best.Clip) { sy += MathF.Sin(_u[ui + q].Yaw); cy += MathF.Cos(_u[ui + q].Yaw); } s.Yaw = -MathF.Atan2(sy, cy) * (mir ? -1 : 1) * .92f; }
        var from = now == null ? Vector3.Zero : _root; SampleSeg(s, beat, _b, 0); var mid = Vector3.Zero; for (int k = 0; k < 8; k++) { SampleSeg(s, beat + s.Len * k / 8.0, _a, 0); mid += _a.Root / 8; } s.Off = new Vector3(-mid.X * .8f + (from.X - _b.Root.X) * .2f, 0, -mid.Z * .8f + (from.Z - _b.Root.Z) * .2f); return s;
    }
    /// <summary>Evaluate at a continuous beat position. Energy 0..1 chooses calmer or wilder phrases; mix lets the two energetic families borrow from each other.</summary>
    public void Eval(double beat, double period, float energy, Family fam, float mix, bool barStart, Pose o, bool force = false) {
        float snap = fam == Family.Lyric ? .25f : .55f; void New(bool cut) { if (_has) { _was.Copy(o); SampleSeg(_cur, beat + .5, _slow, snap); } var s = Pick(Math.Floor(beat), period, energy, fam, mix, _has ? _was : null, _slow); _prev = _cur; _cur = s; _presid = _resid; _presidL = _residL; SampleSeg(s, beat, _b, snap); _resid = cut || !_has ? Vector3.Zero : (_root - _b.Root) * new Vector3(1, 0, 1); Array.Clear(_sg); _w = cut || !_has ? 1 : 0; _has = true; _fade = fam == Family.Lyric ? 2 : 1.25f; _residL = Math.Clamp(_resid.Length() / .42 / period, _fade, s.Len * .95); }
        // the beat has been counted anew: she goes on from where she is, and starts a new phrase on the new count
        double jump = beat - _lastBeat; if (_has && Math.Abs(jump) > .3) { _cur.At += jump; _prev.At += jump; if (Math.Abs(jump - Math.Round(jump)) > .06) New(false); }
        double age = beat - _cur.At; if (!_has || age < -1 || age > _cur.Len + 8) New(true); else if ((age >= _cur.Len || force && age > 2 || age > 3 && _cur.Fam != fam && !(mix > 0 && fam != Family.Lyric && _cur.Fam != Family.Lyric)) && barStart || age > _cur.Len + 3) New(false);
        SampleSeg(_cur, beat, _a, snap); if (_w < 1) { _w = (float)Math.Clamp((beat - _cur.At) / _fade, 0, 1); float e = _w * _w * (3 - 2 * _w); SampleSeg(_prev, beat, _b, snap); for (int i = 0; i < Pose.N; i++) o.Q[i] = Turn(_b.Q[i], _a.Q[i], e, ref _sg[i]); o.Root = Vector3.Lerp(_b.Root + Rest(_prev, _presid, _presidL, beat), _a.Root + Rest(_cur, _resid, _residL, beat), e); } else { o.Copy(_a); o.Root += Rest(_cur, _resid, _residL, beat); } _root = o.Root;
        // nothing turns faster than an arm can: whatever is left of a jump becomes a quick turn
        float max = (float)Math.Clamp((beat - _lastBeat) * period, 0, .05) * 27; if (_lastBeat > 0 && beat > _lastBeat && beat - _lastBeat < 1) for (int i = 0; i < Pose.N; i++) { float d = Math.Min(1, Math.Abs(Quaternion.Dot(_out[i], o.Q[i]))), an = 2 * MathF.Acos(d); if (an > max) o.Q[i] = Quaternion.Slerp(_out[i], o.Q[i], max / an); } _lastBeat = beat; Array.Copy(o.Q, _out, Pose.N);
    }
    // the way back to the middle after a phrase that carried her away is spread over the next phrase, so that she never slides
    Vector3 _root, _resid, _presid; double _residL = 1, _presidL = 1; static Vector3 Rest(in Seg s, Vector3 r, double len, double beat) { float e = (float)Math.Clamp((beat - s.At) / len, 0, 1); return r * (1 - e * e * (3 - 2 * e)); }
    /// <summary>Blends by shrinking the rotation that lies between the two moves. Its sign is followed from frame to frame, because both keep turning and the shorter way round can swap sides, which would flip a joint.</summary>
    static Quaternion Turn(Quaternion a, Quaternion b, float t, ref Quaternion was) {
        var d = Quaternion.Conjugate(b) * a; if (was == default ? d.W < 0 : Quaternion.Dot(d, was) < 0) d = -d; if (d.W < -.60f) d = -d; was = d; float l = MathF.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z); if (l < 1e-5f) return b; float th = MathF.Atan2(l, d.W) * (1 - t), k = MathF.Sin(th) / l; return Quaternion.Normalize(b * new Quaternion(d.X * k, d.Y * k, d.Z * k, MathF.Cos(th))); }
    readonly Quaternion[] _sg = new Quaternion[Pose.N], _out = new Quaternion[Pose.N]; double _lastBeat = -1; readonly Pose _slow = new();
}
