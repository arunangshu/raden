using System.Numerics;
using Raden.Audio;
using Raden.Gfx;
using Raden.Net;
using Vortice.Direct2D1;
using Color4 = Vortice.Mathematics.Color4;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

/// <summary>The menu: one line for each thing, and everything one click away. What can only be on or off is one button; of the many scenes and moves one is shown, with an arrow on both sides.</summary>
public sealed partial class Hud {
    float _menuH = 334, _newsK; static readonly (int i, string t)[] MoveNames = { (1, "Dance"), (7, "Groove"), (5, "Rock"), (2, "Ballad"), (6, "Lyric"), (3, "Tender"), (4, "Waltz"), (8, "Royal"), (9, "Haunted") };

    void Controls(HudModel m, float right, float y, float a) {
        const float PW = 446, LX = 98, BH = 30, ROW = 38, GAP = 6; float x = right - PW, top = y + 34, end = right - 22, yy = top + 20, bx = 0; bool mic = m.P == null && m.Source == Source.Mic; float W_(string t) => Wide(t, 15) + BH * .92f;
        _menuH = 20 + ROW * (8 + (mic ? 1 : 0)) + 8 + 22; var box = new Rect(x, top, PW, _menuH); var hang = Hang("panel", box, m.Dt); CatPanel(box, 40, 104, 76, 46, a, .48f); _hit.Add((box, "panel"));
        void Row(string label) { Say(label, x + 24, yy, BH, 15, Gold, a, 700); bx = x + LX; } void Next() => yy += ROW;
        void B(string id, string t, bool on, string hint = "") { float w = W_(t); Chip(id, t, bx, yy, BH, a, on, 15); if (hint != "") Hint(new(bx, yy, w, BH), hint); bx += w + GAP; }
        void Pic(string id, string g, bool on, string hint) { Icon(id, g, bx, yy, BH, a, Pale, 13.5f, on); Hint(new(bx, yy, BH, BH), hint); bx += BH + GAP; }
        // a button with a colour of its own, because it ends something
        void Special(string id, string g, Color4 c, float rest, Color4 sign, Color4 lit, string hint) { var q = new Rect(bx, yy, BH, BH); bool hv = Over(q) && _act > .35f; PebbleFill(q, BH / 2, g[0] & 63, Br(c, a * (hv ? .98f : rest))); if (hv || rest > .5f) Gloss(q, a * .8f); _dc.DrawText(g, _ic(13.5f), q, Br(hv ? lit : sign, a), DrawTextOptions.None); _hit.Add((q, id)); Hint(q, hint); bx += BH + GAP; }
        // ‹ name › : one of many. While the music chooses, the name has a ring that pulses, and a click on it keeps this one
        void OneOf(string before, string after, string keep, string name, int marble, bool mine, string what) {
            void Arrow(string id, float at, float d, string hint) { var q = new Rect(at, yy, BH, BH); bool h = Over(q) && _act > .35f; PebbleFill(q, BH / 2, d < 0 ? 21 : 34, Br(White, a * (h ? .26f : .09f))); var c = new Vector2(at + BH / 2 + d * (h ? 1.6f : .6f), yy + BH / 2); Ln(c.X - 2.5f * d, c.Y - 5, c.X + 2.5f * d, c.Y, Pale, a, 2.2f); Ln(c.X + 2.5f * d, c.Y, c.X - 2.5f * d, c.Y + 5, Pale, a, 2.2f); _hit.Add((q, id)); Hint(q, hint); }
            Arrow(before, bx, -1, "The " + what + " before"); Arrow(after, end - BH, 1, "The next " + what); var r = new Rect(bx + BH + 5, yy, end - bx - 2 * BH - 10, BH); bool hv = !mine && Over(r) && _act > .35f;
            PebbleFill(r, BH / 2, name.Length + 5, Br(mine ? Gold : White, a * (mine ? .92f : hv ? .24f : .09f))); if (mine) Gloss(r, a * .8f); else PebbleRim(r, BH / 2, name.Length + 5, Gold, a * (.35f + .5f * _pulse), 1.6f);
            float nw = Wide(name, 15), mw = marble >= 0 ? 27 : 0, nx = r.Left + (r.Width - nw - mw) / 2; if (marble >= 0) Marble(marble, new(nx + 9, yy + BH / 2), 9, a); Say(name, nx + mw, yy, BH, 15, mine ? Mix(Deep, Ink, .5f) : Pale, a, 700); if (!mine) { _hit.Add((r, keep)); Hint(r, $"Keep this {what}"); } }

        string dev = m.Device + (m.Bluetooth ? " (Bluetooth delay added)" : ""); Row("Listen to"); bool sys = m.P == null && m.Source == Source.System, both = m.P == null && m.Source == Source.Both; B("src1", "Computer", sys, sys ? dev : "What the computer plays (S)"); B("src2", "Mic", mic, mic ? m.Device + ". Shown ahead, because the screen is late" : "What plays in the room (S)"); B("src3", "Both", both, both ? dev : "Computer and microphone (S)"); bx += 4; Pic("upload", "\uE8E5", m.P != null, "Play a song or a video of your own (U)"); Pic("link", "\uE71B", false, "Get a song by its link or its name (Ctrl + V)"); bx = end - BH; Special("exit", "\uE7E8", Pink, .92f, Mix(Deep, Ink, .5f), Ink, "Quit Raden (Alt + F4)"); Next();
        if (mic) { Row("Songs"); B(m.Names ? "name0" : "name1", "Find their names", m.Names, "Shazam tells the names of the songs"); if (m.Names) B("nagain", "Ask again", false); Next(); }

        { int n = Stage.Worlds.Length, w = m.WorldLock >= 0 ? m.WorldLock : m.World; Row("Scene"); B("w-1", "Auto", m.WorldLock < 0, "The scene follows the mood (0)"); OneOf("w" + (w + n - 1) % n, "w" + (w + 1) % n, "w" + w, Stage.Worlds[w].En, w, m.WorldLock >= 0, "scene"); Next(); }
        { int n = MoveNames.Length, k = Math.Max(0, Array.FindIndex(MoveNames, q => m.Moves > 0 ? q.i == m.Moves : q.t == m.Move)); Row("Moves"); B("m0", "Auto", m.Moves == 0, "The moves follow the music"); OneOf("m" + MoveNames[(k + n - 1) % n].i, "m" + MoveNames[(k + 1) % n].i, "m" + MoveNames[k].i, MoveNames[k].t, -1, m.Moves != 0, "dance"); Next(); }
        Row("Show"); B(m.Trio ? "solo" : "trio", "Echoes", m.Trio, "Two dancers of light beside her (T)"); B(m.Cats ? "cats0" : "cats1", "Cats", m.Cats, "The cats on the stage (C)"); B(m.Pinned ? "pin0" : "pin1", "Readout", m.Pinned, "Keep the song and its data in view (I)"); Next();
        Row("View"); B("full", "Full screen", m.Full, "F11"); B(m.FreeCam ? "cam0" : "cam1", "Free camera", m.FreeCam, m.FreeCam ? "Give the camera back to the director" : "Look around by yourself"); B("shot", "Next shot", false, "Another view (V)"); Next();
        Row("Quality"); void Ql(int i, string t) => B("q" + i, t, m.Quality == i, (i < 0 ? $"As the graphics card allows, now {m.Tier.ToLowerInvariant()}. " : "") + m.Picture); Ql(-1, "Auto"); Ql(0, "Low"); Ql(1, "Medium"); Ql(2, "High"); Next();
        Row("Timing"); B("off-", "–", false, "Earlier (←)"); B("off0", (m.OffsetMs > 0 ? "+" : m.OffsetMs < 0 ? "−" : "") + Math.Abs(m.OffsetMs) + " ms", false, "Back to the usual value"); B("off+", "+", false, "Later (→)"); if (mic) B("offm", "Measure", false, "Raden measures how late the microphone is"); Next();
        Row("Settings"); B("keep", m.Keep is { Whole: > 0 } kb ? "Storage: " + Bytes(kb.Whole) : "Storage", false, "Remembered songs, splits, and your downloads"); Pic("help", "\uE897", false, "All keys, and the thanks (H)"); UpIcon(m, new Rect(bx, yy, BH, BH), a); bx = Math.Max(bx + BH + GAP, end - BH); Special("bye", "\uE74D", new Color4(.863f, .078f, .235f, 1), .13f, new Color4(.96f, .27f, .40f, 1), White, "Uninstall Raden from this computer. It asks before"); Next(); { string by = $"Raden v{Updater.Mine} from Arunangshu"; float bw = Wide(by, 13.5f, 500) + 20, lx = x + (PW - bw) / 2; Paw(new(lx + 6, yy + 7), 5.6f, Pink, a); Say(by, lx + 20, yy - 5, 24, 13.5f, Pale, a * .8f, 500); } End(hang);
    }

    /// <summary>Asks for a new version. When there is one, it hops and glows until it is clicked; during the download it turns, with the progress around it.</summary>
    void UpIcon(HudModel m, Rect r, float a) {
        var u = m.Up; bool news = u?.Newest != null, busy = news && u.State is UpState.Loading or UpState.Checking || u?.Looking == true, hop = news && !busy; _newsK = Ap(_newsK, hop ? 1 : 0, m.Dt * 5); _hit.Add((r, "upd")); Hint(r, news ? UpLabel(u) : busy ? "Asking for a new version" : $"Raden {Updater.Mine}. Look for a new version");
        float t = m.Time % 1.7f / .34f, k = t < 1 ? 1 : t < 1.8f ? .8f : t < 2.4f ? .6f : 0, q = t < 1 ? t : t < 1.8f ? (t - 1) / .8f : t < 2.4f ? (t - 1.8f) / .6f : 0, up = 11 * k * k * 4 * q * (1 - q) * _newsK, flat = k > 0 ? MathF.Exp(-q * 9) * .16f * k * _newsK : 0, d = r.Width; var c = new Vector2(r.Left + d / 2, r.Top + d / 2); bool hv = Over(r) && _act > .35f;
        if (_newsK > .01f) for (int i = 0; i < 2; i++) { float g = (m.Time * .75f + i * .5f) % 1, e = d / 2 + 13 * g; _dc.DrawEllipse(new Ellipse(c, e, e), Br(Gold, a * _newsK * .75f * (1 - g) * (1 - g)), 2.4f); }
        var was = _dc.Transform; _dc.Transform = Matrix3x2.CreateScale(1 + flat, 1 - flat, new Vector2(c.X, r.Top + d)) * Matrix3x2.CreateTranslation(0, -up) * was; PebbleFill(r, d / 2, 21, Br(White, a * (hv ? .26f : .09f))); if (_newsK > .01f) { PebbleFill(r, d / 2, 21, Br(Gold, a * .94f * _newsK)); Gloss(r, a * .8f * _newsK); }
        if (busy) _dc.Transform = Matrix3x2.CreateRotation(m.Time * 2.6f, c) * _dc.Transform; _dc.DrawText("\uE895", _ic(14), r, Br(hop ? Mix(Deep, Ink, .5f) : Pale, a), DrawTextOptions.None); _dc.Transform = was;
        if (news && u.State == UpState.Loading) { float p = Math.Clamp(u.Got / (float)u.Newest.Size, .01f, .999f), e = d / 2 - 1; using var g = _f.CreatePathGeometry(); using (var s = g.Open()) { s.BeginFigure(new(c.X, c.Y - e), FigureBegin.Hollow); s.AddArc(new ArcSegment { Point = new(c.X + e * MathF.Sin(MathF.Tau * p), c.Y - e * MathF.Cos(MathF.Tau * p)), Size = new(e, e), SweepDirection = SweepDirection.Clockwise, ArcSize = p > .5f ? ArcSize.Large : ArcSize.Small }); s.EndFigure(FigureEnd.Open); s.Close(); } _dc.DrawGeometry(g, Br(Gold, a), 2.6f, Soft); }
    }
}
