using System.Numerics;
using Raden.Audio;
using Vortice.DirectWrite;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

/// <summary>The question before something is saved while the song is played higher, lower, faster or slower, or without some of its instruments.</summary>
public sealed class SaveAsk { public bool Open; public string What = "", From = "", To = ""; public double Speed = 1; public int Semi, Pick; /// <summary>What can be saved, when there is a choice.</summary>
    public readonly List<(string t, string more)> Ways = new(); }
public sealed partial class HudModel { public SaveAsk Ask; /// <summary>How much of the changed song is saved, or -1.</summary>
    public float Keeping = -1; }

public sealed partial class Hud {
    float _sav, _turnedK, _quiet;
    /// <summary>The button that saves the song as it is heard now. Returns its left edge.</summary>
    float SaveChip(HudModel m, float right, float y, float a) {
        bool busy = m.Keeping >= 0; string t = busy ? $"{m.Keeping * 100:0} %" : "Save"; float w = Wide(busy ? "100 %" : t, 14.5f) + 30 * .92f + 19, x = right - w; var r = new Rect(x, y, w, 30); var ink = Mix(Deep, Ink, .5f);
        Chip(busy ? "" : "psave", t, x, y, 30, a, true, 14.5f, 19 + (busy ? (w - 30 * .92f - 19 - Wide(t, 14.5f)) / 2 : 0), c => ArrowDown(c + new Vector2(-1, -1), .9f, ink, a), Pink); Hint(r, busy ? "Saving the song" : "Save the song as you hear it: " + string.Join(", ", new[] { m.P.Mix?.Told ?? "", Changed(m.P.Semi, m.P.Speed, true) }.Where(s => s != ""))); return x;
    }
    /// <summary>"+3, 0.90×"</summary>
    public static string Changed(int semi, double speed, bool nice) => string.Join(", ", new[] { semi != 0 ? semi.ToString(nice ? "+0;−0" : "+0;-0", En) : null, speed != 1 ? speed.ToString("0.00", En) + (nice ? "×" : "x") : null }.Where(s => s != null));

    void SavePanel(HudModel m, float w, float h) {
        var q = m.Ask; _sav = Ap(_sav, q is { Open: true } ? 1 : 0, m.Dt * 11); if (q == null || _sav < .01f) return; bool sp = q.Speed != 1, sc = q.Semi != 0, turned = sp || sc; int n = (sp ? 1 : 0) + (sc ? 1 : 0), ways = q.Ways.Count > 1 ? q.Ways.Count : 0; float PW = 590, PH = 144 + (turned ? 78 + n * 34 : 0) + (ways > 0 ? ways * 42 + 8 : 0), a = _sav, x = (w - PW) / 2, y = Math.Max(58, (h - PH) / 2 - 10 + 14 * (1 - a)); _hit.Add((new Rect(0, 0, w, h), "sout")); var box = new Rect(x, y, PW, PH); var hang = Hang("sbox", box, m.Dt); CatPanel(box, 40, 118, 84, 52, a, .60f); _hit.Add((box, "sbox"));
        Kitten(new(x + 52, y + 42), 14, a, true, true); Say(Cut(q.What, 21, PW - 150), x + 80, y + 24, 34, 21, Gold, a); Icon("sclose", "\uE711", x + PW - 54, y + 22, 32, a, Pale, 12); float ty = y + 74;
        // ---- what
        for (int i = 0; i < ways; i++) { var (t, more) = q.Ways[i]; bool on = q.Pick == i; var r = new Rect(x + 32, ty, PW - 64, 38); bool hv = Over(r); PebbleFill(r, 19, 40 + i, Br(on ? Gold : White, a * (on ? .22f : hv ? .16f : .06f))); if (on) PebbleRim(r, 19, 40 + i, Gold, a * .85f, 1.4f); var c = new Vector2(x + 54, ty + 19); if (on) Paw(c + new Vector2(0, 1), 8.2f, Pink, a); else { _dc.DrawEllipse(new Vortice.Direct2D1.Ellipse(c, 6.5f, 6.5f), Br(Pale, a * .6f), 1.5f); } Say(t, x + 74, ty, 37, 17, Pale, a); Say(Cut(more, 14.5f, PW - 150 - Wide(t, 17)), x + 86 + Wide(t, 17), ty + .5f, 37, 14.5f, Pale, a * .8f, 500); _hit.Add((r, "sw" + i)); ty += 42; } if (ways > 0) ty += 8;
        // ---- how
        void Fact(string t, string more) { Paw(new(x + 52, ty + 14), 6.2f, Pink, a); Say(t, x + 74, ty, 28, 17.5f, Pale, a); if (more != "") { float tw = Wide(t, 17.5f); var r = new Rect(x + 86 + tw, ty + 2, Wide(more, 15) + 20, 25); PebbleFill(r, 12.5f, 33, Br(Gold, a * .92f)); SayMid(more, new Rect(r.Left, r.Top - .5f, r.Width, r.Height), 15, Mix(Deep, Ink, .5f), a); } ty += 34; }
        if (sp) Fact($"Speed is changed to {q.Speed.ToString("0.00", En)}×", ""); if (sc) Fact(q.From != "" ? $"Scale is changed from {q.From} to {q.To}" : "The song is moved by half tones", q.Semi.ToString("+0;−0", En));
        if (turned) { string both = sp && sc ? "speed and scale" : sp ? "speed" : "scale"; ty += 8; Say("Changed", x + 42, ty, 26, 14.5f, Gold, a); Say($"saves it with this {both}.", x + 50 + Wide("Changed", 14.5f), ty, 26, 14.5f, Pale, a * .85f, 500); ty += 24; Say("Original", x + 42, ty, 26, 14.5f, Gold, a); Say($"saves it with the {both} of the song.", x + 50 + Wide("Original", 14.5f), ty, 26, 14.5f, Pale, a * .85f, 500); }
        string yes = turned ? "Changed" : "Save"; float cw = Wide(yes, 16.5f) + 38 * .92f, ow = Wide("Original", 16.5f) + 38 * .92f, by = y + PH - 60; Chip("schanged", yes, x + PW - 32 - cw, by, 38, a, true, 16.5f); if (turned) Chip("soriginal", "Original", x + PW - 42 - cw - ow, by, 38, a, false, 16.5f); End(hang);
    }
    string Cut(string t, float size, float room) { if (Wide(t, size) <= room) return t; while (t.Length > 1 && Wide(t + "…", size) > room) t = t[..^1]; return t.TrimEnd(' ', ',') + "…"; }
}
