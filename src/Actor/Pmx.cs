using System.Numerics;
using System.Text;
namespace Raden.Actor;

public struct Vtx { public Vector3 P; public Vector3 N; public Vector2 UV; public float Edge; public int B0, B1, B2, B3; public float W0, W1, W2, W3; /// <summary>How open this place is to light from all around, 0..1.</summary>
    public float Open; }
public sealed class Mat { public string Name; public Vector4 Diffuse; public Vector3 Ambient; public int Flags, Tex, Toon; public Vector4 EdgeCol; public float EdgeSize; public int Start, Count; }
public sealed class Bone { public string Name; public Vector3 Pos; public int Parent, Layer, Flags, AppendTo = -1; public float AppendRatio; }
public sealed class Morph { public string Name; public int Type; public int[] Idx; public Vector3[] Off; public (int m, float w)[] Group; public (int bone, Vector3 t, Quaternion r)[] Bones; public (int mat, int op, Vector4 dif)[] Mats; }

/// <summary>Minimal PMX 2.0 reader. Converts to metres, right-handed, facing +Z.</summary>
public sealed class Pmx {
    public const float U = .08f; public Vtx[] V; public uint[] I; public string[] Tex; public Mat[] M; public Bone[] B; public List<Morph> Mo = new(); public Dictionary<string, int> BoneIx = new(), MorphIx = new();
    public Pmx() : this(ModelFiles.Open("miku.pmx")) { }
    public Pmx(Stream file) {
        using var r = new BinaryReader(file); if (r.ReadUInt32() != 0x20584D50) throw new Exception("not a PMX file"); r.ReadSingle(); int n = r.ReadByte(); var g = r.ReadBytes(n); var enc = g[0] == 0 ? Encoding.Unicode : Encoding.UTF8;
        string T() => enc.GetString(r.ReadBytes(r.ReadInt32())); int Ix(int s, bool u = false) => s == 1 ? (u ? r.ReadByte() : r.ReadSByte()) : s == 2 ? (u ? r.ReadUInt16() : r.ReadInt16()) : r.ReadInt32(); Vector3 V3() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); Vector4 V4() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); Vector3 Flip(Vector3 v, float s = U) => new(v.X * s, v.Y * s, -v.Z * s);
        T(); T(); T(); T(); V = new Vtx[r.ReadInt32()];
        for (int i = 0; i < V.Length; i++) { ref var v = ref V[i]; v.P = Flip(V3()); v.N = Flip(V3(), 1); v.UV = new(r.ReadSingle(), r.ReadSingle()); r.ReadBytes(16 * g[1]); int t = r.ReadByte(); if (t == 0) { v.B0 = Ix(g[5]); v.W0 = 1; } else if (t == 1 || t == 3) { v.B0 = Ix(g[5]); v.B1 = Ix(g[5]); v.W0 = r.ReadSingle(); v.W1 = 1 - v.W0; if (t == 3) r.ReadBytes(36); } else { v.B0 = Ix(g[5]); v.B1 = Ix(g[5]); v.B2 = Ix(g[5]); v.B3 = Ix(g[5]); v.W0 = r.ReadSingle(); v.W1 = r.ReadSingle(); v.W2 = r.ReadSingle(); v.W3 = r.ReadSingle(); } if (v.B1 < 0) v.B1 = 0; if (v.B2 < 0) v.B2 = 0; if (v.B3 < 0) v.B3 = 0; v.Edge = r.ReadSingle(); }
        I = new uint[r.ReadInt32()]; for (int i = 0; i < I.Length; i++) I[i] = (uint)Ix(g[2], true); for (int i = 0; i < I.Length; i += 3) (I[i + 1], I[i + 2]) = (I[i + 2], I[i + 1]); // mirrored space: restore winding
        for (int i = 0; i < I.Length; i += 3) { var fn = Vector3.Cross(V[I[i + 1]].P - V[I[i]].P, V[I[i + 2]].P - V[I[i]].P); if (i == 0) _ = fn; }
        Tex = new string[r.ReadInt32()]; for (int i = 0; i < Tex.Length; i++) Tex[i] = T(); M = new Mat[r.ReadInt32()]; int st = 0;
        for (int i = 0; i < M.Length; i++) { var m = M[i] = new Mat { Name = T() }; T(); m.Diffuse = V4(); V3(); r.ReadSingle(); m.Ambient = V3(); m.Flags = r.ReadByte(); m.EdgeCol = V4(); m.EdgeSize = r.ReadSingle(); m.Tex = Ix(g[3]); Ix(g[3]); r.ReadByte(); int tf = r.ReadByte(); m.Toon = tf == 0 ? Ix(g[3]) : -1 - r.ReadByte(); T(); m.Start = st; m.Count = r.ReadInt32(); st += m.Count; }
        B = new Bone[r.ReadInt32()];
        for (int i = 0; i < B.Length; i++) { var b = B[i] = new Bone { Name = T() }; T(); b.Pos = Flip(V3()); b.Parent = Ix(g[5]); b.Layer = r.ReadInt32(); b.Flags = r.ReadUInt16(); if ((b.Flags & 1) != 0) Ix(g[5]); else V3(); if ((b.Flags & 0x300) != 0) { b.AppendTo = Ix(g[5]); b.AppendRatio = r.ReadSingle(); } if ((b.Flags & 0x400) != 0) V3(); if ((b.Flags & 0x800) != 0) { V3(); V3(); } if ((b.Flags & 0x2000) != 0) r.ReadInt32(); if ((b.Flags & 0x20) != 0) { Ix(g[5]); r.ReadInt32(); r.ReadSingle(); int c = r.ReadInt32(); for (int k = 0; k < c; k++) { Ix(g[5]); if (r.ReadByte() != 0) { V3(); V3(); } } } BoneIx[b.Name] = i; }
        int nm = r.ReadInt32(); for (int i = 0; i < nm; i++) {
            var m = new Morph { Name = T() }; T(); r.ReadByte(); m.Type = r.ReadByte(); int c = r.ReadInt32();
            switch (m.Type) { case 0: m.Group = new (int, float)[c]; for (int k = 0; k < c; k++) m.Group[k] = (Ix(g[6]), r.ReadSingle()); break; case 1: m.Idx = new int[c]; m.Off = new Vector3[c]; for (int k = 0; k < c; k++) { m.Idx[k] = Ix(g[2], true); m.Off[k] = Flip(V3()); } break; case 2: m.Bones = new (int, Vector3, Quaternion)[c]; for (int k = 0; k < c; k++) { int b = Ix(g[5]); var t = Flip(V3()); var q = V4(); m.Bones[k] = (b, t, new Quaternion(-q.X, -q.Y, q.Z, q.W)); } break; case 8: m.Mats = new (int, int, Vector4)[c]; for (int k = 0; k < c; k++) { int a = Ix(g[4]), op = r.ReadByte(); var d = V4(); r.ReadBytes(96); m.Mats[k] = (a, op, d); } break; default: for (int k = 0; k < c; k++) { Ix(g[2], true); V4(); } break; }
            MorphIx[m.Name] = i; Mo.Add(m);
        }
    }
}
