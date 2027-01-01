using System.Numerics;
using Raden.Audio;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

/// <summary>Bottom left while Raden listens to the computer: the song of the program that plays it, which opens into its remote control when the mouse moves.</summary>
public sealed partial class Hud {
    float _open; ID2D1Bitmap1 _icon; int _iconV = -1; static readonly Color4 PawInk = new(.46f, .17f, .20f, 1);
    /// <summary>The two bars or the soft triangle on the big paw.</summary>
    void PlaySign(Vector2 c, bool playing, float a) { if (playing) { Round(new Rect(c.X - 5.5f, c.Y - 6.5f, 4, 13), 2, PawInk, a); Round(new Rect(c.X + 1.5f, c.Y - 6.5f, 4, 13), 2, PawInk, a); } else { using var g = Tri(c, 1, 1); _dc.FillGeometry(g, Br(PawInk, a)); } }
    ID2D1PathGeometry Tri(Vector2 c, float k, int dir) => Smooth(new() { c + new Vector2(-4.2f * dir, -6.6f) * k, c + new Vector2(2 * dir, -3.6f) * k, c + new Vector2(7 * dir, 0) * k, c + new Vector2(2 * dir, 3.6f) * k, c + new Vector2(-4.2f * dir, 6.6f) * k, c + new Vector2(-5 * dir, 0) * k });
    /// <summary>The big pink paw that plays and pauses.</summary>
    void PlayPaw(string id, Vector2 pc, bool playing, bool live, float a, float dt) { var pr = new Rect(pc.X - 27, pc.Y - 25, 54, 50); _pawT = Ap(_pawT, Over(pr) && _act > .35f && live ? 1 : 0, dt * 14); float ps = 23 * (1 + .05f * _pawT + .04f * _pulse); Paw(pc + new Vector2(0, 1.5f), ps, Ink, a * .28f, _pawT); Paw(pc, ps, Mix(Pink, White, .10f + .30f * _pawT), a, _pawT); PlaySign(pc + new Vector2(0, ps * .30f), playing, a); if (live) _hit.Add((pr, id)); }
    /// <summary>A pebble with a soft arrow and a stroke: the song before or after.</summary>
    void Skip(string id, float x, float y, float d, int dir, bool can, float a) { var r = new Rect(x, y, d, d); bool hv = can && Over(r) && _act > .35f; PebbleFill(r, d / 2, dir + 9, Br(White, a * (hv ? .26f : .09f))); float fa = a * (can ? 1 : .3f), n = hv ? 1.2f * dir : 0; var c = new Vector2(x + d / 2 - 1.5f * dir + n, y + d / 2); using (var g = Tri(c, .84f, dir)) _dc.FillGeometry(g, Br(Pale, fa)); Round(new Rect(c.X + 6.6f * dir - 1.4f, c.Y - 5.6f, 2.8f, 11.2f), 1.4f, Pale, fa); _hit.Add((r, can ? id : "no")); }
    /// <summary>The shape of a song: what lies behind the cat has the colours of the scene. Parts that nobody has heard yet are only dots.</summary>
    void WaveBars(float[] v, float x, float mid, float w, float sh, float head, bool over, float a, (float a, float b)? part = null) { float dx = w / Bars; var (pa, pb) = part ?? (-1, -1); for (int i = 0; i < Bars; i++) { float cx = x + (i + .5f) * dx, k = Math.Clamp((head - (i + .5f) * dx) / 4 + .5f, 0, 1), near = MathF.Exp(-MathF.Pow((head - (i + .5f) * dx) / 16, 2)); float h = Math.Max(1.6f, v[i] * sh / 2) * (.90f + .16f * Rnd(i, 3) + (k > 0 ? .10f * _pulse : 0)) * (1 - .55f * near), up = .92f + .16f * Rnd(i, 9); var c = Mix(Pale, Mix(Gold, C(_sec), i / (float)Bars), k); float dim = pb > 0 && ((i + .5f) * dx < pa || (i + .5f) * dx > pb) ? .48f : 1; Round(new Rect(cx - 1.6f, mid - h * up, 3.2f, h * 2), 1.6f, c, a * dim * (k + (1 - k) * (over ? .50f : .36f))); } }

    /// <summary>Everything except the cover and the recorder, which travel between the small and the large form.</summary>
    void MediaCard(HudModel m, float x, float y, float a) {
        const float W0 = CardW, PH = 190; var n = m.Np; if (a < .01f || n == null) return; var box = new Rect(x - 22, y - 18, W0 + 44, PH + 36); CatPanel(box, 40, 112, 82, 50, a, .48f); _hit.Add((box, "player")); double len = n.Length, pos = m.Scrub >= 0 ? m.Scrub : n.Position; float tx = x + 114;
        // ---- the program: a click goes on to the next one that has something to play
        if (_iconV != n.IconVersion) { _iconV = n.IconVersion; _icon?.Dispose(); _icon = null; if (n.Icon is { } px) unsafe { fixed (byte* p = px) _icon = _dc.CreateBitmap(new SizeI(NowPlaying.IconSize, NowPlaying.IconSize), (nint)p, NowPlaying.IconSize * 4, new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.None)); } }
        bool many = n.Apps > 1; string app = n.App.Length > 18 ? n.App[..17] + "…" : n.App; float aw = Wide(app, 14.5f, 600) + (_icon != null ? 27 : 0) + (many ? 20 : 0) + 24, ax = x + W0 - aw; var ar = new Rect(ax, y - 5, aw, 31); bool ah = many && Over(ar) && _act > .35f; PebbleFill(ar, 15.5f, 21, Br(White, a * (ah ? .24f : .10f))); float ix = ax + 12; if (_icon != null) { _dc.DrawBitmap(_icon, new Vortice.RawRectF(ix, y, ix + 21, y + 21), a, Vortice.Direct2D1.InterpolationMode.HighQualityCubic, null, null); ix += 27; } Say(app, ix, y - 5, 31, 14.5f, Pale, a * .95f, 600); if (many) { _dc.DrawText("\uE8AB", _ic(11), new Rect(ax + aw - 28, y - 5, 18, 31), Br(Gold, a), DrawTextOptions.None); _hit.Add((ar, "mapp")); }
        bool can = m.Title.Length > 0; if (can) GetButton("mget", ax - 39, y - 5, 31, a, m.Have); float tw = W0 - 114 - aw - 16 - (can ? 39 : 0); Text(m.Title.Length > 0 ? m.Title : app, tx, y - 5, tw, 38, F(false, 24, 700), Pale, a); Text(m.Artist + (n.Album.Length > 0 && n.Album != m.Title ? (m.Artist.Length > 0 ? "  ·  " : "") + n.Album : ""), tx, y + 29, W0 - 114, 25, F(false, 15.5f), Pale, a * .82f);
        // ---- the buttons; what the program does not offer is left out or stays pale
        float ty = y + 60, bx = tx; if (n.CanShuffle) { Icon("mshuf", "\uE8B1", bx, ty + 2, 32, a, Pale, 14, n.Shuffle); bx += 40; } Skip("mprev", bx, ty + 2, 32, -1, n.CanPrev, a); bx += 38; PlayPaw("mplay", new(bx + 25, ty + 18), n.Playing, n.CanToggle, a, m.Dt); bx += 56; Skip("mnext", bx, ty + 2, 32, 1, n.CanNext, a); bx += 40; if (n.CanRepeat) { Icon("mrep", n.Repeat == 2 ? "\uE8ED" : "\uE8EE", bx, ty + 2, 32, a, Pale, 14, n.Repeat > 0); bx += 40; } bx += 8;
        if (len > 0) { string now = Clock(pos); Say(now, bx, ty, 36, 20, Pale, a); Say(Clock(len), bx + 10 + Wide(now, 20), ty + 1.5f, 36, 14.5f, Pale, a * .7f, 500); } else Say("live", bx, ty, 36, 16, Gold, a * .9f, 600);
        if (m.Vol >= 0) { float vx = x + W0 - 98, v = m.VolMute ? 0 : m.Vol; _volR = new Rect(vx, ty + 4, 92, 28); Icon("mmute", v < .005f ? "\uE74F" : v < .34f ? "\uE993" : v < .67f ? "\uE994" : "\uE767", vx - 42, ty + 2, 32, a, Pale, 14); Leek(vx, ty + 18, 92, v, a); _hit.Add((new Rect(vx - 6, ty + 3, 110, 30), "mvol")); }
        // ---- the song so far: the cat draws its shape while it listens
        const float SH = 44; float sy = y + 105, mid = sy + SH / 2; if (len > 0 && m.Wave != null) {
            _seekR = new Rect(x, sy, W0, SH); float head = (float)Math.Clamp(pos / len, 0, 1) * W0; bool ov = n.CanSeek && Over(_seekR) && _act > .35f || m.Scrub >= 0; WaveBars(m.Wave, x, mid, W0, SH, head, ov, a); Kitten(new(x + head, mid + 1), 15, a, n.Playing || m.Scrub >= 0, m.Scrub >= 0); if (n.CanSeek) _hit.Add((new Rect(x - 6, sy - 6, W0 + 12, SH + 12), "mseek"));
            if (n.CanSeek) { if (m.Scrub >= 0) Tip(x + head, pos, m.Fine < .95f ? $"fine ×{1 / m.Fine:0}" : "", x, sy, a); else if (_act > .35f && Over(_seekR)) { float q = _mouse.X - x; Round(new Rect(x + q - 1, sy - 2, 2, SH + 4), 1, White, a * .8f); Tip(_mouse.X, q / W0 * len, "", x, sy, a); } }
        } else if (m.Spec != null) { for (int i = 0; i < Bars; i++) _hi[i] = Math.Clamp(m.Spec[i] * .9f, 0, 1); _shapeOf = null; WaveBars(_hi, x, mid, W0, SH, n.Playing ? W0 : 0, false, a); }
    }
    void Tip(float cx, double t, string more, float x, float sy, float a, float w0 = CardW) { string s = Clock(t, true); float wa = Wide(s, 15), w = 28 + wa + (more != "" ? 12 + Wide(more, 15) : 0); cx = Math.Clamp(cx - w / 2, x - 16, x + w0 + 16 - w); var r = new Rect(cx, sy - 42, w, 29); PebbleFill(r, 14, 3, Br(Mix(Deep, Ink, .3f), a * .95f)); PebbleRim(r, 14, 3, Gold, a * .8f); Say(s, cx + 14, r.Top, 29, 15, Pale, a); if (more != "") Say(more, cx + 26 + wa, r.Top, 29, 15, Gold, a); }
}
