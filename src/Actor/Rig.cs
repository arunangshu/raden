using System.Numerics;
namespace Raden.Actor;

/// <summary>Bones, spring chains and face of one character. Produces skinning matrices and morphed face vertices.</summary>
public sealed class Rig {
    public readonly Pmx X; public readonly Matrix4x4[] Skin; readonly Quaternion[] _own, _loc, _g; readonly Vector3[] _gp, _t; readonly int[] _order; public readonly float[] MorphW; public readonly Vector3[] MorphPos; readonly bool[] _touched; readonly List<int> _touch = new(); public bool MorphDirty; readonly Dictionary<string, float> _want = new();
    readonly int[] _sem; readonly int _groove, _chest3, _twL, _twR, _hwL, _hwR, _toL, _toR, _eyeL, _eyeR, _head; readonly Vector3 _hipPivot; readonly List<(int b, Vector3 ax, float k, bool thumb, int finger, bool left)> _fing = new(); public float CurlL = 1, CurlR = 1, Peace; public Matrix4x4[] G;
    public sealed class Chain { public int[] J; public Vector3[] Tail, Prev; public float[] Len; public float Stiff, Drag, Grav, Radius, Wind; public Vector3[] Rest; public bool Tip; } public readonly List<Chain> Chains = new(); readonly List<(int a, int b, float r, Vector3 oa, Vector3 ob)> _caps = new(); float _acc; public Vector3 Offset; public float Yaw;
    public Vector3 BonePos(int b) => _gp[b]; public Quaternion BoneRot(int b) => _g[b]; public int Head => _head; public int HandL, HandR, FootL, FootR, Chest; public float MinFoot; readonly int _tail = -1; public bool Air; public float Wag, TailLow, TailAmp = .2f; public double TailPh; public Vector3 Gust;
    static readonly string[] Sem = { "グルーブ", "上半身", "上半身2", "首", "頭", "左肩", "左腕", "左ひじ", "左手首", "右肩", "右腕", "右ひじ", "右手首", "左足", "左ひざ", "左足首", "左つま先", "右足", "右ひざ", "右足首", "右つま先" };
    int B(string n) => X.BoneIx[n];
    public Rig(Pmx x) {
        X = x; int n = x.B.Length; Skin = new Matrix4x4[n]; G = new Matrix4x4[n]; _own = new Quaternion[n]; _loc = new Quaternion[n]; _g = new Quaternion[n]; _gp = new Vector3[n]; _t = new Vector3[n]; Array.Fill(_own, Quaternion.Identity); _order = Enumerable.Range(0, n).OrderBy(i => x.B[i].Layer).ThenBy(i => i).ToArray(); MorphW = new float[x.Mo.Count]; MorphPos = x.V.Select(v => v.P).ToArray(); _touched = new bool[x.V.Length];
        _sem = Sem.Select(B).ToArray(); _groove = B("グルーブ"); _chest3 = B("上半身3"); _twL = B("左腕捩"); _twR = B("右腕捩"); _hwL = B("左手捩"); _hwR = B("右手捩"); _toL = B("左足先EX"); _toR = B("右足先EX"); _eyeL = B("左目"); _eyeR = B("右目"); _head = B("頭"); HandL = B("左中指１"); HandR = B("右中指１"); FootL = B("左足首"); FootR = B("右足首"); Chest = B("上半身2");
        _hipPivot = (x.B[B("左足")].Pos + x.B[B("右足")].Pos) * .5f;
        foreach (var s in new[] { "左", "右" }) { string[] fn = { "親指", "人指", "中指", "薬指", "小指" }; for (int f = 0; f < 5; f++) { string[] dg = f == 0 ? new[] { "０", "１", "２" } : new[] { "１", "２", "３" }; var dir = Vector3.Normalize(x.B[B(s + fn[f] + dg[1])].Pos - x.B[B(s + fn[f] + dg[0])].Pos); var down = -Vector3.UnitY; if (f == 0) down = Vector3.Normalize(new Vector3(s == "左" ? .5f : -.5f, -.3f, -1f)); var ax = Vector3.Normalize(Vector3.Cross(dir, down)); for (int k = 0; k < 3; k++) _fing.Add((B(s + fn[f] + dg[k]), ax, (f == 0 ? .22f : .24f + .05f * f) * (k == 0 ? .8f : 1.1f), f == 0, f, s == "左")); } }
        void Ch(string pre, int cnt, float st, float dr, float gr, float rad, float wind) { var j = Enumerable.Range(1, cnt).Select(k => B($"{pre}-{k:00}")).ToArray(); AddChain(j, st, dr, gr, rad, wind); }
        for (int i = 1; i <= 7; i++) Ch($"髪_{i:00}", 4, 26f, .16f, .6f, .012f, .25f); Ch("髪_08", 13, 1.35f, .085f, 3.7f, .055f, 1f); Ch("髪_09", 13, 1.35f, .085f, 3.7f, .055f, 1f); if (x.BoneIx.ContainsKey("尾-01")) { Ch("尾", 11, 9f, .16f, .9f, .012f, .28f); _tail = B("尾-01"); }
        foreach (var b in x.B) if (b.Name.StartsWith("装飾_") && b.Name.Contains("-01_") && !b.Name.Contains("Coat")) { int i = B(b.Name); int e = Array.FindIndex(x.B, q => q.Parent == i); if (e > 0) AddChain(new[] { i, e }, b.Name.Contains("Skirt") ? 34f : 30f, .22f, .5f, .02f, .3f); }
        void Cap(string a, string b, float r, Vector3 oa = default, Vector3 ob = default) => _caps.Add((B(a), B(b), r, oa, ob)); Cap("頭", "頭", .098f, new(0, .055f, 0), new(0, .105f, 0)); Cap("首", "上半身2", .055f); Cap("上半身2", "上半身", .092f); Cap("下半身", "下半身", .115f, new(0, -.04f, 0), new(0, -.10f, 0)); foreach (var s in new[] { "左", "右" }) { Cap(s + "腕", s + "ひじ", .042f); Cap(s + "ひじ", s + "手首", .060f); Cap(s + "足", s + "ひざ", .072f); Cap(s + "ひざ", s + "足首", .052f); }
        Array.Fill(_g, Quaternion.Identity); Fk(); foreach (var c in Chains) ResetChain(c);
    }
    void AddChain(int[] j, float st, float dr, float gr, float rad, float wind) { int n = j.Length - 1; var c = new Chain { J = j, Tail = new Vector3[n], Prev = new Vector3[n], Len = new float[n], Rest = new Vector3[n], Stiff = st, Drag = dr, Grav = gr, Radius = rad, Wind = wind }; for (int i = 0; i < n; i++) { var d = X.B[j[i + 1]].Pos - X.B[j[i]].Pos; c.Len[i] = d.Length(); c.Rest[i] = Vector3.Normalize(d); } Chains.Add(c); }
    void ResetChain(Chain c) { for (int i = 0; i < c.Tail.Length; i++) c.Tail[i] = c.Prev[i] = _gp[c.J[i]] + Vector3.Transform(c.Rest[i], _g[c.J[i]]) * c.Len[i]; }

    static void SwingTwist(Quaternion q, Vector3 ax, out Quaternion sw, out Quaternion tw) { float d = q.X * ax.X + q.Y * ax.Y + q.Z * ax.Z; tw = new Quaternion(ax.X * d, ax.Y * d, ax.Z * d, q.W); float l = tw.Length(); tw = l < 1e-5f ? Quaternion.Identity : Quaternion.Normalize(tw); sw = q * Quaternion.Conjugate(tw); }
    public void SetPose(Pose p, Quaternion look, Vector3 eye) {
        for (int i = 1; i < Pose.N; i++) _own[_sem[i]] = p.Q[i]; _own[_sem[2]] = Quaternion.Slerp(Quaternion.Identity, p.Q[2], .68f); _own[_chest3] = Quaternion.Slerp(Quaternion.Identity, p.Q[2], .32f); _own[_head] = p.Q[4] * look;
        void Arm(int ua, int tw, int la, int hand, int ht) { var ax = Vector3.Normalize(X.B[la].Pos - X.B[ua].Pos); SwingTwist(_own[ua], ax, out var s, out var t); _own[ua] = s; _own[tw] = t; var ax2 = Vector3.Normalize(X.B[hand].Pos - X.B[la].Pos); SwingTwist(_own[hand], ax2, out var s2, out var t2); _own[ht] = t2; _own[hand] = Quaternion.Conjugate(t2) * (s2 * t2); } // hand = twist * rest
        Arm(_sem[6], _twL, _sem[7], _sem[8], _hwL); Arm(_sem[10], _twR, _sem[11], _sem[12], _hwR); _own[_toL] = p.Q[16]; _own[_toR] = p.Q[20];
        var rot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw); var hip = rot * p.Q[0]; _own[_groove] = hip; var org = X.B[_groove].Pos; var pv = _hipPivot; _t[_groove] = (pv + Vector3.Transform(p.Root, rot) + Offset) - Vector3.Transform(pv - org, hip) - org;
        foreach (var (b, ax, k, th, f, lf) in _fing) { float a = k * (lf ? CurlL : CurlR); if (Peace > 0) a = f is 1 or 2 ? a * (1 - Peace) : th ? a + Peace * .5f : a + Peace * 1.1f; _own[b] = Quaternion.CreateFromAxisAngle(ax, a); } if (_tail >= 0) _own[_tail] = Quaternion.CreateFromYawPitchRoll(Wag, 0, 0); _own[_eyeL] = _own[_eyeR] = Quaternion.CreateFromYawPitchRoll(eye.X, eye.Y, 0); Fk();
        // keep the lower foot on the water surface
        float mn = Math.Min(Sole(FootL, _sem[16]), Sole(FootR, _sem[20])); MinFoot = mn; if (mn < 0) { _t[_groove].Y -= mn; Fk(); } else if (mn < .05f && !Air) { _t[_groove].Y -= mn; Fk(); }
    }
    float Sole(int ankle, int toe) => Math.Min(_gp[ankle].Y - X.B[ankle].Pos.Y + .0f, _gp[toe].Y - X.B[toe].Pos.Y);
    void Fk(int[] only = null) {
        foreach (int i in _order) { var b = X.B[i]; var q = _own[i]; if (b.AppendTo >= 0 && b.AppendTo != _head) { var s = _loc[b.AppendTo]; var r = b.AppendRatio; if (b.Name.StartsWith("腰キャンセル")) r = 0; if (b.Name == "上半身3") r = 0; if (r != 0) { var a = Quaternion.Slerp(Quaternion.Identity, r < 0 ? Quaternion.Conjugate(s) : s, Math.Abs(r)); q = q * a; } } _loc[i] = q;
            if (b.Parent < 0) { _g[i] = q; _gp[i] = b.Pos + _t[i]; } else { var pq = _g[b.Parent]; _g[i] = Quaternion.Normalize(pq * q); _gp[i] = _gp[b.Parent] + Vector3.Transform(b.Pos - X.B[b.Parent].Pos + _t[i], pq); } }
    }
    /// <summary>Verlet spring chains for hair, skirt and sleeves at a fixed 120 Hz.</summary>
    public void Simulate(float dt, float time, float windAmp, float lift) {
        _acc = Math.Min(_acc + dt, .05f); const float H = 1 / 120f; while (_acc >= H) {
            _acc -= H; time += H; foreach (var c in Chains) {
                int root = X.B[c.J[0]].Parent; var pq = c.J[0] == _tail ? _g[root] * _own[_tail] : _g[root]; if (Vector3.Distance(_gp[c.J[0]], c.Tail[0]) > .8f) ResetChain(c); var pos = _gp[c.J[0]]; int n = c.Tail.Length; bool tail = c.J[0] == _tail;
                for (int i = 0; i < n; i++) {
                    float fr = i / (float)n, st = c.Stiff * (1 - .55f * fr); if (tail) pq *= Curve(i, n); var rest = Vector3.Transform(c.Rest[i], pq); var w = new Vector3(MathF.Sin(time * 1.3f + pos.Y * 2f + c.J[0]) * .7f + MathF.Sin(time * 2.9f + pos.Y * 5) * .3f, .15f * MathF.Sin(time * 1.9f + i * .4f), MathF.Cos(time * 1.1f + pos.Y * 3f) * .5f) * (windAmp * c.Wind);
                    var cur = c.Tail[i]; var next = cur + (cur - c.Prev[i]) * (1 - c.Drag * .45f) + (rest * st + new Vector3(0, -c.Grav * (1 - lift * .8f), 0) + w + Gust * c.Wind) * (H * H * 6f); var free = next;
                    next = pos + Vector3.Normalize(next - pos) * c.Len[i];
                    if (c.Wind > .29f) { foreach (var (a, b, r, oa, ob) in _caps) { var pa = _gp[a] + Vector3.Transform(oa, _g[a]); var pb = _gp[b] + Vector3.Transform(ob, _g[b]); var ab = pb - pa; float t = Math.Clamp(Vector3.Dot(next - pa, ab) / Math.Max(ab.LengthSquared(), 1e-6f), 0, 1); var q = pa + ab * t; var d = next - q; float l = d.Length(), R = r + c.Radius; if (l < R && l > 1e-5f) { next = q + d * (R / l); next = pos + Vector3.Normalize(next - pos) * c.Len[i]; } } if (next.Y < .03f) { next.Y = .03f; next = pos + Vector3.Normalize(next - pos) * c.Len[i]; } }
                    c.Prev[i] = cur; c.Tail[i] = next; if (i > 0 && !tail) c.Prev[i - 1] += (next - free) * .82f; // follow-the-leader velocity correction: keeps long hair from gaining energy (it would also pull a curled tail straight)
                    var dir = Vector3.Normalize(next - pos); var gq = Quaternion.Normalize(FromTo(rest, dir) * pq); pq = gq; pos = next;
                }
            }
        }
        foreach (var c in Chains) { var pq = c.J[0] == _tail ? _g[X.B[c.J[0]].Parent] * _own[_tail] : _g[X.B[c.J[0]].Parent]; var pos = _gp[c.J[0]]; for (int i = 0; i < c.Tail.Length; i++) { if (c.J[0] == _tail) pq *= Curve(i, c.Tail.Length); var rest = Vector3.Transform(c.Rest[i], pq); var dir = Vector3.Normalize(c.Tail[i] - pos); var gq = Quaternion.Normalize(FromTo(rest, dir) * pq); _g[c.J[i]] = gq; _gp[c.J[i]] = pos; pos += dir * c.Len[i]; pq = gq; } _g[c.J[^1]] = pq; _gp[c.J[^1]] = pos; }
        for (int i = 0; i < Skin.Length; i++) { var m = Matrix4x4.CreateFromQuaternion(_g[i]); m.Translation = _gp[i]; G[i] = m; m.Translation = _gp[i] - Vector3.Transform(X.B[i].Pos, _g[i]); Skin[i] = m; }
    }
    /// <summary>A cat's tail is never still: a wave runs from root to tip, and a sad tail hangs low with only the tip curling.</summary>
    Quaternion Curve(int i, int n) { float t = i / (n - 1f); return Quaternion.CreateFromYawPitchRoll(TailAmp * (.35f + .85f * t) * MathF.Sin((float)TailPh - i * .62f), TailLow * (i < 3 ? -.13f : -.085f) + .035f * MathF.Sin((float)TailPh * .5f - i * .4f), 0); }
    public static Quaternion FromTo(Vector3 a, Vector3 b) { float d = Vector3.Dot(a, b); if (d > .999999f) return Quaternion.Identity; if (d < -.9999f) return Quaternion.CreateFromAxisAngle(Vector3.Normalize(Math.Abs(a.X) < .9f ? Vector3.Cross(a, Vector3.UnitX) : Vector3.Cross(a, Vector3.UnitY)), MathF.PI); var c = Vector3.Cross(a, b); return Quaternion.Normalize(new Quaternion(c, 1 + d)); }

    // ---- face
    public void Face(string name, float w) { _want[name] = Math.Max(_want.GetValueOrDefault(name), w); }
    public void ApplyFace() {
        MorphDirty = false; foreach (var (k, w) in _want) if (X.MorphIx.TryGetValue(k, out int i) && Math.Abs(MorphW[i] - w) > .002f) { MorphW[i] = w; MorphDirty = true; } for (int i = 0; i < MorphW.Length; i++) if (MorphW[i] != 0 && !(_want.TryGetValue(X.Mo[i].Name, out var w) && w > 0)) { MorphW[i] = 0; MorphDirty = true; } _want.Clear(); if (!MorphDirty) return;
        foreach (int v in _touch) { MorphPos[v] = X.V[v].P; _touched[v] = false; } _touch.Clear(); for (int i = 0; i < MorphW.Length; i++) if (MorphW[i] > .001f) Add(i, MorphW[i]);
    }
    void Add(int i, float w) { var m = X.Mo[i]; if (m.Type == 1) for (int k = 0; k < m.Idx.Length; k++) { int v = m.Idx[k]; if (!_touched[v]) { _touched[v] = true; _touch.Add(v); } MorphPos[v] += m.Off[k] * w; } else if (m.Type == 0) foreach (var (g, gw) in m.Group) if (g != i) Add(g, w * gw); }
}
