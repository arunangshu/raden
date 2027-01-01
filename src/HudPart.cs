using System.Numerics;
using Raden.Audio;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

public sealed partial class HudModel { /// <summary>The mark that is being moved along the wave, in seconds, or -1.</summary>
    public double Mark = -1; }

/// <summary>The part of a song that repeats: a box with cat ears around a piece of the wave.</summary>
public sealed partial class Hud {
    float _partK; (float a, float b) _partX;
    /// <summary>A, then B, then off.</summary>
    void PartButton(HudModel m, float x, float y, float a) {
        var (pa, pb) = m.P.Marks; bool on = pb >= 0, wait = pa >= 0 && !on; var r = new Rect(x, y, 32, 32); bool hv = Over(r) && _act > .35f; float beat = .5f + .5f * MathF.Cos(_time * 5); PebbleFill(r, 16, 27, Br(on || wait ? Gold : White, a * (on ? .92f : wait ? .20f + .25f * beat : hv ? .26f : .09f))); if (on) Gloss(r, a * .8f); if (wait) PebbleRim(r, 16, 27, Gold, a * .9f, 1.5f); SayMid(wait ? "A…" : "A–B", new Rect(x, y - .5f, 32, 32), 12, on ? Mix(Deep, Ink, .5f) : Pale, a);
        _hit.Add((r, "part")); Hint(r, on ? "Play the whole song again" : wait ? "Click again where the part ends" : "Repeat a part: click where it starts, then where it ends");
    }
    /// <summary>What lies behind the wave. Tells which stretch of it is bright.</summary>
    (float a, float b) PartBack(Player p, double len, float head, float x, float sy, float w, float sh, float a) {
        var (pa, pb) = p.Marks; bool on = pb >= 0; _partK = Ap(_partK, pa >= 0 ? 1 : 0, .016f * 10); if (pa >= 0) { float q = (float)(pa / len) * w, z = on ? (float)(pb / len) * w : head; _partX = (Math.Min(q, z), Math.Max(q, z)); } if (_partK < .02f) return (-1, -1);
        float xa = x + _partX.a, xb = x + _partX.b, k = a * _partK, wide = xb - xa, top = sy - 5, high = sh + 10, glow = on ? .24f + .06f * _pulse : .18f + .07f * MathF.Cos(_time * 5); if (wide > 1) Round(new Rect(xa, top, wide, high), Math.Min(11, wide / 2), Gold, k * glow);
        // the ears: inside where there is room, else they lean outwards
        float inn = Math.Clamp(wide / 2 - 9, -3, 9), tl = .10f + .10f * _pulse; EarAt(new(xa + inn, top + 2), 15, 13, -tl, Gold, k * .95f); EarAt(new(xa + inn, top + 2), 8, 8, -tl, Pink, k * .9f); if (on) { EarAt(new(xb - inn, top + 2), 15, 13, tl, Gold, k * .95f); EarAt(new(xb - inn, top + 2), 8, 8, tl, Pink, k * .9f); } return on ? (_partX.a, _partX.b) : (-1, -1);
    }
    /// <summary>The two marks, which can be moved with the mouse.</summary>
    void PartMarks(HudModel m, double len, float x, float sy, float w, float sh, float a) {
        var (pa, pb) = m.P.Marks; void One(string id, double t, int side) { if (t < 0) return; float q = x + (float)(t / len) * w; var z = new Rect(side < 0 ? q - 14 : q - 4, sy - 16, 18, sh + 22); bool hv = Over(z) && _act > .35f || m.Mark >= 0 && Math.Abs(m.Mark - t) < 1e-6; float b = hv ? 2.6f : 1.6f; Round(new Rect(q - b, sy - 5, 2 * b, sh + 10), b, hv ? White : Gold, a); _hit.Add((z, id)); } One("pa", pa, -1); One("pb", pb, 1);
    }
    /// <summary>The small sign above the wave: the place under the mouse, or the one that is being moved.</summary>
    void WaveTip(HudModel m, double pos, double len, float x, float sy, float w, float sh, float a) {
        var p = m.P; string Nm(double t) => p.Map?.ChordAt(t).Up(p.Semi).Name ?? ""; string Fine(double t) => m.Fine < .95f ? $"fine ×{1 / m.Fine:0}" : Nm(t); float X(double t) => x + (float)(t / len) * w; var (pa, pb) = p.Marks; if (m.Mark >= 0) { Tip(X(m.Mark), m.Mark, Fine(m.Mark), x, sy - 10, a, w); return; } if (m.Scrub >= 0) { Tip(x + (float)Math.Clamp(pos / len, 0, 1) * w, pos, Fine(pos), x, sy, a, w); return; } if (_act < .35f) return;
        if (Hover is "pa" or "pb") { double t = Hover == "pa" ? pa : pb; if (t >= 0) Tip(X(t), t, Hover == "pa" ? "start" : "end", x, sy - 10, a, w); return; } if (!Over(_seekR)) return; float q = _mouse.X - x; Round(new Rect(x + q - 1, sy - 2, 2, sh + 4), 1, White, a * .8f); Tip(_mouse.X, q / w * len, Nm(q / w * len), x, sy, a, w);
    }
}
