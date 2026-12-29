using System.Numerics;
using System.Runtime.InteropServices;
namespace Raden.Actor;

/// <summary>Procedural accessories and companions: cat ears and tail for the lead (as in the original project's mascot), and the bean cats.</summary>
public static class Neko {
    public const string Ear = "@NekoEar", EarIn = "@NekoEarIn", Tail = "@NekoTail";
    public static void Attach(Pmx x) {
        var V = x.V.ToList(); var I = x.I.ToList(); var M = x.M.ToList(); var B = x.B.ToList(); int head = x.BoneIx["頭"], hips = x.BoneIx["下半身"];
        var hair = x.M.First(m => m.Name.Contains("Hair")); float top = 0; for (int i = hair.Start; i < hair.Start + hair.Count; i++) { var p = x.V[x.I[i]].P; if (Math.Abs(Math.Abs(p.X) - .062f) < .016f && Math.Abs(p.Z) < .05f) top = Math.Max(top, p.Y); }
        Vtx Vx(Vector3 p, Vector3 n, int bone, float v, float edge = 1) => new() { P = p, N = Vector3.Normalize(n), UV = new(.5f, v), Edge = edge, B0 = bone, W0 = 1 };
        void Grid(int nu, int nv, Func<float, float, Vector3> f, Func<Vector3, float, (int, int, float)> skin, string name, Vector4 col, Func<int, int, bool> keep, bool flip) {
            int st = I.Count, b = V.Count; for (int j = 0; j <= nv; j++) for (int i = 0; i <= nu; i++) { float u = i / (float)nu, v = j / (float)nv, e = .004f; var p = f(u, v); var du = f(u + e, v) - f(u - e, v); var dv = f(u, Math.Min(1, v + e)) - f(u, Math.Max(0, v - e)); var n = Vector3.Cross(dv, du); if (n.LengthSquared() < 1e-14f) n = Vector3.UnitY * 1e-3f; if (flip) n = -n; var q = Vx(p, n, 0, v); (q.B0, q.B1, q.W1) = skin(p, v); q.W0 = 1 - q.W1; V.Add(q); }
            for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++) { if (!keep(i, j)) continue; uint a = (uint)(b + j * (nu + 1) + i), c = a + 1, d = a + (uint)nu + 1, g = d + 1; if (flip) { I.AddRange(new[] { a, c, d, c, g, d }); } else I.AddRange(new[] { a, d, c, c, d, g }); }
            M.Add(new Mat { Name = name, Diffuse = col, Tex = -1, Flags = 0x10, EdgeSize = 1, Start = st, Count = I.Count - st });
        }
        foreach (int s in new[] { 1, -1 }) {
            var basis = new Vector3(s * .064f, top - .018f, .004f); var up = Vector3.Normalize(new Vector3(s * .34f, 1, -.05f)); var side = Vector3.Normalize(new Vector3(1, -s * .34f, -s * .28f)); var fwd = Vector3.Normalize(Vector3.Cross(side, up));
            Vector3 F(float u, float v) { float a = u * MathF.Tau, r = MathF.Pow(1 - v, .72f) * (1 + .22f * MathF.Sin(v * 3.1f)); float cx = MathF.Cos(a) * .046f * r, cz = MathF.Sin(a) * .026f * r; if (cz > 0) cz *= -.30f + .55f * MathF.Pow(Math.Abs(MathF.Cos(a)), 3); return basis + side * (cx + s * .012f * v * v) + up * (v * .118f) + fwd * (cz + .010f * v); }
            const int nu = 28, nv = 12; bool Inner(int i, int j) { float a = (i + .5f) / nu * MathF.Tau; return MathF.Sin(a) > 0 && Math.Abs(MathF.Cos(a)) < .74f && j < nv - 2; }
            Grid(nu, nv, F, (_, _) => (head, 0, 0), Ear, new(.93f, .95f, .97f, 1), (i, j) => !Inner(i, j), false); Grid(nu, nv, F, (_, _) => (head, 0, 0), EarIn, new(1f, .52f, .60f, 1), Inner, false);
        }
        // tail: ten spring joints in an S-curve
        const int T = 11; int b0 = B.Count; var hp = x.B[hips].Pos; var pts = new Vector3[T]; var at = new Vector3(0, hp.Y - .085f, -.105f); for (int k = 0; k < T; k++) { pts[k] = at; float th = (-38 + 62 * (k / (T - 1f)) + 96 * MathF.Pow(k / (T - 1f), 2.4f)) * MathF.PI / 180; at += new Vector3(0, MathF.Sin(th), -MathF.Cos(th)) * .062f; B.Add(new Bone { Name = $"尾-{k + 1:00}", Pos = pts[k], Parent = k == 0 ? hips : b0 + k - 1, Flags = 0 }); }
        Vector3 Cr(float t) { float f = Math.Clamp(t, 0, 1) * (T - 1); int i = Math.Min((int)f, T - 2); float u = f - i; Vector3 P(int q) => pts[Math.Clamp(q, 0, T - 1)]; return new Vector3(Hm(P(i - 1).X, P(i).X, P(i + 1).X, P(i + 2).X, u), Hm(P(i - 1).Y, P(i).Y, P(i + 1).Y, P(i + 2).Y, u), Hm(P(i - 1).Z, P(i).Z, P(i + 1).Z, P(i + 2).Z, u)); } static float Hm(float a, float b, float c, float d, float t) => .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
        Vector3 Tf(float u, float v) { float vv = Math.Clamp(v, 0, 1); var c = Cr(vv); var d = Vector3.Normalize(Cr(vv + .01f) - Cr(vv - .01f)); var sx = Vector3.UnitX; var sy = Vector3.Cross(d, sx); float r = (.0125f + .009f * vv) * MathF.Sqrt(Math.Max(0, 1 - MathF.Pow(vv, 14))); float a = u * MathF.Tau; return c + (sx * MathF.Cos(a) + sy * MathF.Sin(a)) * r; }
        (int, int, float) Ts(Vector3 p, float v) { float f = v * (T - 1); int i = Math.Min((int)f, T - 2); return (b0 + Math.Max(0, i - 1) , b0 + i, f - i); }
        Grid(12, 44, Tf, Ts, Tail, new(.16f, .62f, .62f, 1), (_, j) => j < 34, true); Grid(12, 44, Tf, Ts, Ear, new(.95f, .97f, 1f, 1), (_, j) => j >= 34, true);
        x.V = V.ToArray(); x.I = I.ToArray(); x.M = M.ToArray(); x.B = B.ToArray(); for (int k = 0; k < T; k++) x.BoneIx[$"尾-{k + 1:00}"] = b0 + k;
    }

    [StructLayout(LayoutKind.Sequential)] public struct CV { public Vector3 P, N; public float Part; }
    /// <summary>Bean cat: gourd body (0), ears (1 inner, 2), tail (3). Origin at the feet, face toward +Z.</summary>
    public static CV[] Bean() {
        var o = new List<CV>(); void Surf(int nu, int nv, Func<float, float, Vector3> f, Func<int, int, float> part, bool flip) { for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++) { CV P(int a, int b) { float u = a / (float)nu, v = b / (float)nv, e = .003f; var p = f(u, v); var n = Vector3.Cross(f(u, Math.Min(1, v + e)) - f(u, Math.Max(0, v - e)), f(u + e, v) - f(u - e, v)); if (n.LengthSquared() < 1e-13f) n = v < .5f ? -Vector3.UnitY : Vector3.UnitY; if (flip) n = -n; return new CV { P = p, N = Vector3.Normalize(n), Part = part(i, j) }; } var A = P(i, j); var B = P(i + 1, j); var C = P(i, j + 1); var D = P(i + 1, j + 1); if (flip) o.AddRange(new[] { A, B, C, B, D, C }); else o.AddRange(new[] { A, C, B, B, C, D }); } }
        Surf(40, 26, (u, v) => { float a = u * MathF.Tau, r = MathF.Pow(Math.Max(0, MathF.Sin(MathF.PI * (.035f + .965f * v))), .50f); if (v <= 0) r *= .5f; float w = r * (.158f - .012f * MathF.Cos(v * 6.2f)); return new Vector3(MathF.Cos(a) * w, v * .315f, MathF.Sin(a) * w * .90f); }, (_, _) => 0, false);
        foreach (int s in new[] { 1, -1 }) { Vector3 E(float u, float v) { float a = u * MathF.Tau, r = MathF.Pow(1 - v, .8f); float z = MathF.Sin(a) * .024f * r; if (z > 0) z *= .15f; return new Vector3(s * .088f + MathF.Cos(a) * .043f * r + s * .018f * v, .268f + v * .098f, z); } Surf(16, 6, E, (i, j) => { float a = (i + .5f) / 16 * MathF.Tau; return MathF.Sin(a) > 0 && Math.Abs(MathF.Cos(a)) < .7f && j < 4 ? 1 : 2; }, false); Surf(12, 8, (u, v) => { float a = u * MathF.Tau, p = v * MathF.PI; return new Vector3(s * .062f + MathF.Cos(a) * MathF.Sin(p) * .034f, .022f - MathF.Cos(p) * .022f, .112f + MathF.Sin(a) * MathF.Sin(p) * .036f); }, (_, _) => 2, false); }
        Surf(10, 14, (u, v) => { float a = u * MathF.Tau, r = .016f * MathF.Sqrt(Math.Max(0, 1 - MathF.Pow(v, 8))); var c = new Vector3(.05f * MathF.Sin(v * 3), .05f + .22f * v * v, -.12f - .10f * MathF.Sin(v * 2.4f)); return c + new Vector3(MathF.Cos(a) * r, MathF.Sin(a) * r * .4f, MathF.Sin(a) * r); }, (_, _) => 3, true);
        return o.ToArray();
    }
}
