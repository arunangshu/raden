using System.Numerics;
using Raden.Audio;
using Vortice.DirectWrite;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

/// <summary>The question before something is saved while the song is played higher, lower, faster or slower, or without some of its instruments.</summary>
public sealed class SaveAsk { public bool Open; public string What = "", From = "", To = ""; public double Speed = 1; public int Semi, Pick; /// <summary>What can be saved, when there is a choice.</summary>
    public readonly List<(string t, string more)> Ways = new(); /// <summary>The part that is marked, such as "0:42–1:10", or nothing; and whether the whole song is wanted all the same.</summary>
    public string Part = "", Mix = ""; public bool Whole, /* what is left out */ NoSpeed, NoSemi, NoMix; }
public sealed partial class HudModel { public SaveAsk Ask; /// <summary>How much of the changed song is saved, or -1.</summary>
    public float Keeping = -1; }

public sealed partial class Hud {
    float _sav, _turnedK, _quiet;
    /// <summary>The button that saves the song as it is heard now. Returns its left edge.</summary>
    float SaveChip(HudModel m, float right, float y, float a) {
        bool busy = m.Keeping >= 0; var (pa, pb) = m.P.Marks; bool part = pb >= 0; string t = busy ? $"{m.Keeping * 100:0} %" : part ? "Save part" : "Save"; float w = Wide(busy ? "100 %" : t, 14.5f) + 30 * .92f + 19, x = right - w; var r = new Rect(x, y, w, 30); var ink = Mix(Deep, Ink, .5f);
        Chip(busy ? "" : "psave", t, x, y, 30, a, true, 14.5f, 19 + (busy ? (w - 30 * .92f - 19 - Wide(t, 14.5f)) / 2 : 0), c => ArrowDown(c + new Vector2(-1, -1), .9f, ink, a), Pink); Hint(r, busy ? "Saving the song" : (part ? $"Save only this part, {Clock(pa)} to {Clock(pb)}" : "Save the song as you hear it") + string.Concat(new[] { m.P.Mix is { Mixed: true } mx ? mx.Told : "", Changed(m.P.Semi, m.P.Speed, true) }.Where(s => s != "").Select((s, i) => (i > 0 || part ? ", " : ": ") + s))); return x;
    }
    /// <summary>"+3, 0.90×"</summary>
    public static string Changed(int semi, double speed, bool nice) => string.Join(", ", new[] { semi != 0 ? semi.ToString(nice ? "+0;−0" : "+0;-0", En) : null, speed != 1 ? speed.ToString("0.00", En) + (nice ? "×" : "x") : null }.Where(s => s != null));

    void SavePanel(HudModel m, float w, float h) {
        var q = m.Ask; _sav = Ap(_sav, q is { Open: true } ? 1 : 0, m.Dt * 11); if (q == null || _sav < .01f) return; bool sp = q.Speed != 1, sc = q.Semi != 0, turned = sp || sc; bool mx = q.Mix != ""; int n = (sp ? 1 : 0) + (sc ? 1 : 0) + (mx ? 1 : 0), ways = q.Ways.Count > 1 ? q.Ways.Count : 0; float PW = 590, PH = 144 + n * 42 + (n > 0 ? 6 : 0) + (turned ? 62 : 0) + (ways > 0 ? ways * 42 + 8 : 0) + (q.Part != "" ? 52 : 0), a = _sav, x = (w - PW) / 2, y = Math.Max(58, (h - PH) / 2 - 10 + 14 * (1 - a)); _hit.Add((new Rect(0, 0, w, h), "sout")); var box = new Rect(x, y, PW, PH); var hang = Hang("sbox", box, m.Dt); CatPanel(box, 40, 118, 84, 52, a, .60f); _hit.Add((box, "sbox"));
        Kitten(new(x + 52, y + 42), 14, a, true, true); Say(Cut(q.What, 21, PW - 150), x + 80, y + 24, 34, 21, Gold, a); Icon("sclose", "\uE711", x + PW - 54, y + 22, 32, a, Pale, 12); float ty = y + 74;
        // ---- what
        for (int i = 0; i < ways; i++) { var (t, more) = q.Ways[i]; bool on = q.Pick == i; var r = new Rect(x + 32, ty, PW - 64, 38); bool hv = Over(r); PebbleFill(r, 19, 40 + i, Br(on ? Gold : White, a * (on ? .22f : hv ? .16f : .06f))); if (on) PebbleRim(r, 19, 40 + i, Gold, a * .85f, 1.4f); var c = new Vector2(x + 54, ty + 19); if (on) Paw(c + new Vector2(0, 1), 8.2f, Pink, a); else { _dc.DrawEllipse(new Vortice.Direct2D1.Ellipse(c, 6.5f, 6.5f), Br(Pale, a * .6f), 1.5f); } Say(t, x + 74, ty, 37, 17, Pale, a); Say(Cut(more, 14.5f, PW - 150 - Wide(t, 17)), x + 86 + Wide(t, 17), ty + .5f, 37, 14.5f, Pale, a * .8f, 500); _hit.Add((r, "sw" + i)); ty += 42; } if (ways > 0) ty += 8;
        // ---- how much
        if (q.Part != "") { float half = (PW - 64 - 10) / 2; void Side(string id, string t, string more, float sx, bool on, int seed) { var r = new Rect(sx, ty, half, 38); bool hv = Over(r); PebbleFill(r, 19, seed, Br(on ? Gold : White, a * (on ? .22f : hv ? .16f : .06f))); if (on) PebbleRim(r, 19, seed, Gold, a * .85f, 1.4f); var c = new Vector2(sx + 22, ty + 19); if (on) Paw(c + new Vector2(0, 1), 8.2f, Pink, a); else _dc.DrawEllipse(new Vortice.Direct2D1.Ellipse(c, 6.5f, 6.5f), Br(Pale, a * .6f), 1.5f); Say(t, sx + 42, ty, 37, 17, Pale, a); if (more != "") Say(Cut(more, 14.5f, half - 62 - Wide(t, 17)), sx + 52 + Wide(t, 17), ty + .5f, 37, 14.5f, Pale, a * .8f, 500); _hit.Add((r, id)); } Side("spart", "Only the part", q.Part, x + 32, !q.Whole, 51); Side("swhole", "The whole song", "", x + 42 + half, q.Whole, 52); ty += 52; }
        // ---- how
        void Tick(string id, int seed, bool on, string t, string more, string off) { var r = new Rect(x + 32, ty, PW - 64, 38); bool hv = Over(r); PebbleFill(r, 19, seed, Br(on ? Gold : White, a * (on ? hv ? .28f : .20f : hv ? .16f : .06f))); var c = new Vector2(x + 54, ty + 19); if (on) Paw(c + new Vector2(0, 1), 8.2f, Pink, a); else _dc.DrawEllipse(new Vortice.Direct2D1.Ellipse(c, 6.5f, 6.5f), Br(Pale, a * .6f), 1.5f); string s = Cut(on ? t : off, 17, PW - 200); Say(s, x + 74, ty, 37, 17, Pale, a * (on ? 1 : .8f)); if (on && more != "") { var b = new Rect(x + 86 + Wide(s, 17), ty + 6.5f, Wide(more, 15) + 20, 25); PebbleFill(b, 12.5f, 33, Br(Gold, a * .92f)); SayMid(more, new Rect(b.Left, b.Top - .5f, b.Width, b.Height), 15, Mix(Deep, Ink, .5f), a); } _hit.Add((r, id)); Hint(r, on ? "Click to leave this out" : "Click to keep this change"); ty += 42; }
        if (mx) Tick("sxmix", 61, !q.NoMix, char.ToUpperInvariant(q.Mix[0]) + q.Mix[1..], "", "All instruments, as in the song"); if (sp) Tick("sxspeed", 62, !q.NoSpeed, $"Speed is changed to {q.Speed.ToString("0.00", En)}×", "", "Speed of the song, 1.00×"); if (sc) Tick("sxscale", 63, !q.NoSemi, q.From != "" ? $"Scale is changed from {q.From} to {q.To}" : "The song is moved by half tones", q.Semi.ToString("+0;−0", En), q.From != "" ? $"Scale of the song, {q.From}" : "Scale of the song");
        if (turned) { string both = sp && sc ? "speed and scale" : sp ? "speed" : "scale"; ty += 6; Say("Changed", x + 42, ty, 26, 14.5f, Gold, a); Say("saves it with the changes marked with a paw.", x + 50 + Wide("Changed", 14.5f), ty, 26, 14.5f, Pale, a * .85f, 500); ty += 24; Say("Original", x + 42, ty, 26, 14.5f, Gold, a); Say($"saves it with the {both} of the song.", x + 50 + Wide("Original", 14.5f), ty, 26, 14.5f, Pale, a * .85f, 500); }
        string yes = turned ? "Changed" : "Save"; float cw = Wide(yes, 16.5f) + 38 * .92f, ow = Wide("Original", 16.5f) + 38 * .92f, by = y + PH - 60; Chip("schanged", yes, x + PW - 32 - cw, by, 38, a, true, 16.5f); if (turned) Chip("soriginal", "Original", x + PW - 42 - cw - ow, by, 38, a, false, 16.5f); End(hang);
    }
    string Cut(string t, float size, float room) { if (Wide(t, size) <= room) return t; while (t.Length > 1 && Wide(t + "…", size) > room) t = t[..^1]; return t.TrimEnd(' ', ',') + "…"; }
}
