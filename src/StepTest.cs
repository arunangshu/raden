using System.Numerics;
using Raden.Actor;
namespace Raden;

/// <summary>Counts how often her feet move and her body lands on something, for every style and tempo: tells whether a style looks as fast as the song.</summary>
static class StepTest {
    static readonly Vector3 Thigh = new(0, -.40f, 0), Shin = new(0, -.38f, 0);
    static Vector3 Foot(Pose p, int s) { int b = 13 + s * 4; var h = p.Q[0]; var g = h * p.Q[b]; return p.Root + Vector3.Transform(new Vector3(s == 0 ? .075f : -.075f, 0, 0), h) + Vector3.Transform(Thigh, g) + Vector3.Transform(Shin, g * p.Q[b + 1]); }
    static Vector3 Hand(Pose p, int s) { int b = 5 + s * 4; var g = p.Q[0] * p.Q[1] * p.Q[2] * p.Q[b] * p.Q[b + 1]; float m = s == 0 ? 1 : -1; return Vector3.Transform(new Vector3(m * .17f, -.17f, 0), g) + Vector3.Transform(new Vector3(m * .16f, -.16f, 0), g * p.Q[b + 2]); }
    public static int Run(string styles, string assets) {
        Log.Echo = true; var x = new Pmx(); foreach (var name in styles.Split(',')) foreach (double bpm in new[] { 75.0, 90, 100, 110, 120, 130, 140, 150 }) {
            var st = Enum.Parse<Style>(name, true); bool posed = Stage.Posed(st); double per = 60 / bpm; var p = new Pose(); Performer pf = null; Dance d = null; if (posed) { pf = new Performer(x); pf.Enter(st); } else d = new Dance(Path.Combine(assets, "motion/dance.bin"), Path.Combine(assets, "motion/moves.bin")); var fam = st == Style.Groove ? Family.Groove : st == Style.Lyric ? Family.Lyric : Family.Idol;
            int div = st is Style.Ballad or Style.Tender && per < .57 || st == Style.Rock && per < .33 ? 2 : 1; int steps = 0, moves = 0; int slide = 0; double foot = 0, hand = 0, sec = 0; Vector3 f0 = default, f1 = default, h0 = default, h1 = default; bool a0 = false, a1 = false, m0 = false; long lb = -1; float sm = 0; const float DT = 1 / 60f;
            for (int i = 0; i < 60 * 180; i++) { float t = i * DT; double beat = t / per; long bar = (long)(beat / 4); if (posed) pf.Eval(DT, t, beat / div, (float)per * div, 4, .55f + .2f * MathF.Sin(t * .07f), .5f, false, p); else d.Eval(beat, per, .6f + .2f * MathF.Sin(t * .07f), fam, 0, bar != lb, p); lb = bar;
                var n0 = Foot(p, 0); var n1 = Foot(p, 1); var k0 = Hand(p, 0); var k1 = Hand(p, 1); if (i > 120) { float s0 = Vector3.Distance(n0, f0) / DT, s1 = Vector3.Distance(n1, f1) / DT, sh = (Vector3.Distance(k0, h0) + Vector3.Distance(k1, h1)) * .5f / DT; var l0 = n0.Y < n1.Y ? n0 : n1; var l1 = n0.Y < n1.Y ? f0 : f1; if (Math.Min(s0, s1) > .7f && new Vector2(l0.X - l1.X, l0.Z - l1.Z).Length() / DT > .7f) slide++; foot += (s0 + s1) * .5; hand += sh; sec += DT; sm += (sh - sm) * .3f; if (!a0 && s0 > .40f) { a0 = true; steps++; } else if (s0 < .16f) a0 = false; if (!a1 && s1 > .40f) { a1 = true; steps++; } else if (s1 < .16f) a1 = false; if (!m0 && sm > .75f) { m0 = true; moves++; } else if (sm < .45f) m0 = false; } f0 = n0; f1 = n1; h0 = k0; h1 = k1; }
            double beats = sec / per; Log.Write($"{st,-7} {bpm,3} bpm: steps {steps / beats:0.00} a beat, {steps / sec:0.00} a second; arm moves {moves / beats:0.00} a beat; feet {foot / (sec * 60):0.00} m/s, hands {hand / (sec * 60):0.00} m/s; both feet gliding {100.0 * slide / (sec * 60):0.0}%"); }
        return 0;
    }
}
