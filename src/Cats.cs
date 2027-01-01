using System.Numerics;
using System.Runtime.InteropServices;
using Raden.Actor;
using Raden.Audio;
namespace Raden;

/// <summary>One cat for the shader: place, movement and coat, and then its face.</summary>
[StructLayout(LayoutKind.Sequential)] public struct CatGpu {
    public Vector4 Pos, St, Col;
    /// <summary>Eye: how far open, closed arc (1 = ^ ^, -1 = asleep), slant (-1 sad, 1 fierce), brow. Gaze: x, y, mouth open, smile (-1..1).</summary>
    public Vector4 Eye, Gaze;
    /// <summary>Charm: star eyes, heart eyes, tear, blush. Ear: spread, folded back, fright, wink (-1 or 1). Body: nod, fang, flick of the left and of the right ear.</summary>
    public Vector4 Charm, Ear, Body;
}

/// <summary>The choir of cats: every cat hears one band, hops with it, and shows on its face what the song feels like.</summary>
public sealed partial class Stage {
    enum Look { Soft, Smile, Joy, Wink, Wow, Star, Love, Dreamy, Asleep, Sad, Weep, Fierce, Proud, Scared, Peek, Cosy }
    /// <summary>open, arc, slant, brow | mouth, smile, star, heart | tear, blush, ears apart, ears back | fright, nod, fang, gaze: 0 the audience, 1 Miku, 2 up, 3 down, 4 aside</summary>
    static readonly float[][] Faces = {
        new[] { 1.00f, 0, 0, 0,        0, .6f, 0, 0,        0, .40f, .05f, 0,        0, 0, 0, 0 },      // Soft
        new[] { 1.05f, 0, 0, 0,        .30f, 1, 0, 0,       0, .75f, 0, 0,           0, 0, 0, 1 },      // Smile
        new[] { 1f, 1, 0, 0,           .75f, 1, 0, 0,       0, 1, .10f, 0,           0, -.05f, 0, 0 },  // Joy
        new[] { 1.05f, 0, 0, 0,        .45f, 1, 0, 0,       0, .85f, 0, 0,           0, 0, 0, 0 },      // Wink
        new[] { 1.25f, 0, 0, .55f,     .80f, -.05f, 0, 0,   0, .45f, -.12f, 0,       0, -.08f, 0, 1 },  // Wow
        new[] { 1f, 0, 0, 0,           .85f, 1, 1, 0,       0, .90f, -.05f, 0,       0, -.06f, 0, 1 },  // Star
        new[] { 1f, 0, 0, 0,           .35f, 1, 0, 1,       0, 1, .12f, 0,           0, 0, 0, 1 },      // Love
        new[] { .52f, 0, -.12f, 0,     0, .75f, 0, 0,       0, .55f, .18f, 0,        0, -.07f, 0, 2 },  // Dreamy
        new[] { 1f, -1, 0, 0,          0, .55f, 0, 0,       0, .50f, .34f, 0,        0, .10f, 0, 3 },   // Asleep
        new[] { 1.05f, 0, -1, 1,       0, -.8f, 0, 0,       0, .15f, .70f, .15f,     0, .07f, 0, 3 },   // Sad
        new[] { .92f, 0, -1, 1,        .16f, -1, 0, 0,      1, .35f, .95f, .20f,     0, .10f, 0, 1 },   // Weep
        new[] { .92f, 0, 1, 1,         .55f, .7f, 0, 0,     0, .12f, .22f, .42f,     0, .05f, 1, 0 },   // Fierce
        new[] { .60f, 0, .30f, 0,      0, 1, 0, 0,          0, .45f, 0, 0,           0, -.10f, 0, 0 },  // Proud
        new[] { 1f, 0, -.35f, .8f,     .36f, -.7f, 0, 0,    0, 0, 1.0f, .55f,        1, .03f, 0, 4 },   // Scared
        new[] { .80f, 0, .12f, .5f,    0, -.25f, 0, 0,      0, .10f, .30f, .25f,     0, .04f, 0, 4 },   // Peek
        new[] { 1f, -1, 0, 0,          0, 1, 0, 0,          0, .85f, .16f, 0,        0, -.03f, 0, 0 },  // Cosy: eyes closed, listening
    };
    /// <summary>What each of them is fond of; the coats and the bands belong to the same cats.</summary>
    static readonly Look[][] Fond = { new[] { Look.Proud, Look.Peek }, new[] { Look.Fierce, Look.Joy }, new[] { Look.Smile, Look.Love }, new[] { Look.Star, Look.Cosy }, new[] { Look.Asleep, Look.Joy }, new[] { Look.Wink, Look.Fierce }, new[] { Look.Weep, Look.Dreamy }, new[] { Look.Wow, Look.Scared } };
    /// <summary>Somebody thinks of removing Raden: 1 makes the cats sad, 2 makes them cry.</summary>
    public int Grief; public void Cheer() { Grief = 0; AllCats(i => i % 2 == 0 ? Look.Love : Look.Joy, .35f, 5); }
    sealed class Cat { public Look Look = Look.Asleep; public float Left, Rate = 6, Side = 1, Blink, NextBlink = 2, FlickL, FlickR, Gx, Gy, Air, Sing, Wk; public readonly float[] V = (float[])Faces[(int)Look.Asleep].Clone(); public Look? Next; public float Wait; }
    readonly Cat[] _cat = Enumerable.Range(0, 8).Select(i => new Cat { Left = .4f + .35f * i }).ToArray(); float _spookV, _royalV, _quiet = 9, _sung, _mawL; int _choir; long _catBeat; public string CatLooks => string.Join(' ', _cat.Select(c => c.Look));

    /// <summary>For checking the faces: the cats stand in a row and show eight of them, from this one on.</summary>
    public int FaceTest = -1;

    /// <summary>Chooses the next face from what the song feels like now, how strong it is, and what the cat is fond of.</summary>
    Look Pick(int i, bool live) {
        float s = _sadV, r = _rockV, h = _spookV, y = _royalV, c = _calmV, en = Math.Clamp(_energy * .8f + Math.Max(0, _aro) * .3f, 0, 1), own = 1 - .85f * Math.Max(Math.Max(s, h), Math.Max(r * .8f, y * .7f)), j = Math.Clamp(.55f + _val * .7f, 0, 1.1f) * (1 - s) * (1 - h);
        if (!live) return R() < .72f ? Look.Asleep : R() < .5f ? Look.Dreamy : Look.Soft;
        Span<float> w = stackalloc float[16]; w[(int)Look.Soft] = .45f * own; w[(int)Look.Smile] = 1.1f * j * own; w[(int)Look.Joy] = j * (.4f + 1.1f * en) * own + .5f * y * j; w[(int)Look.Wink] = .40f * j * own * (1 - .6f * c); w[(int)Look.Wow] = .40f * en * own + .5f * y; w[(int)Look.Star] = j * en * (1 - c) * .55f * own + .3f * y;
        w[(int)Look.Love] = (.10f + (Move == Style.Tender ? 1.1f : 0) + .4f * c) * Math.Max(0, _val + .15f) * 1.4f * (1 - s) * (1 - h); w[(int)Look.Dreamy] = c * 1.1f * (1 - .6f * s) * (1 - h); w[(int)Look.Cosy] = c * .9f * (1 - .5f * s) * (1 - h) + .12f * j * own; w[(int)Look.Asleep] = c * .30f * (1 - h) * (1 - s) * (1 - en);
        w[(int)Look.Sad] = 2.2f * s; w[(int)Look.Weep] = 1.0f * s; w[(int)Look.Fierce] = 2.6f * r * (1 - .5f * s); w[(int)Look.Proud] = 2.2f * y + .30f * r + .12f * en * own; w[(int)Look.Scared] = 1.7f * h; w[(int)Look.Peek] = 1.5f * h;
        foreach (var f in Fond[i]) w[(int)f] *= 2.1f; w[(int)_cat[i].Look] *= .25f; float sum = 0; foreach (var v in w) sum += v; float q = R() * sum; for (int k = 0; k < w.Length; k++) if ((q -= w[k]) < 0) return (Look)k; return Look.Soft;
    }
    /// <summary>All of them together, one shortly after the other, as at a drop.</summary>
    void AllCats(Func<int, Look> f, float spread, float stay) { if (Grief > 0) return; for (int i = 0; i < 8; i++) { _cat[i].Next = f(i); _cat[i].Wait = spread * R(); _cat[i].Left = stay * R(.8f, 1.3f); } }

    /// <summary>With an orchestra every cat listens to one player (0..1, below zero: not known yet), and the one with the voice sings.</summary>
    public float[] Band; public int Singer = -1;
    void CatsStep(float dt, AudioFrame f, float live, float time, bool newBeat, bool drop, bool sec, bool snare) {
        _spookV = Ap(_spookV, Move == Style.Haunted ? 1 : 0, dt * 1.2f); _royalV = Ap(_royalV, Move == Style.Royal ? 1 : 0, dt * 1.2f); bool on = live > .35f; if (on && _quiet > 2.5f) AllCats(_ => R() < .6f ? Look.Wow : Look.Smile, .5f, 1.6f); _quiet = on ? 0 : _quiet + dt; bool soft = _sadV > .5f || _spookV > .5f || _calmV > .6f;
        if (drop && !soft) AllCats(i => _rockV > .5f ? Look.Fierce : R() < .45f ? Look.Star : R() < .5f ? Look.Joy : Look.Wow, .22f, 3.2f); else if (sec && on) AllCats(i => Pick(i, true), .8f, 5); long bt = (long)Math.Floor(_fb); bool step = bt != _catBeat; _catBeat = bt; if (step && bt % 8 == 0) _choir = _r.Next(8);
        // the choir opens its mouths only while somebody sings: three of them in the verse, everybody when the song is at its fullest
        float maw = (f.Vowel[0] + .55f * f.Vowel[1] + .45f * f.Vowel[2] + .75f * f.Vowel[3] + .85f * f.Vowel[4]) * Math.Clamp((f.Vocal - .25f) * 2, 0, 1) * live; _mawL = Ap(_mawL, Math.Clamp(maw * 1.3f, 0, 1), dt * 20); _sung = Ap(_sung, f.Vocal > .4f ? 1 : 0, dt * 4); bool full = _ld > _ldA * 1.06f && _energy > .45f;
        for (int i = 0; i < 8; i++) {
            var c = _cat[i]; bool seat = Band is { } bd && bd[i] >= 0; float lv = (seat ? Band[i] : f.Lv[i]) * live; _cAvg[i] = Ap(_cAvg[i], lv, dt * 1.6f); float rise = lv - _cAvg[i], a = CatAng[i] * MathF.PI / 180, rd = 1.95f + .16f * (i / 2); var p = new Vector3(MathF.Sin(a) * rd, 0, MathF.Cos(a) * rd * .9f) + new Vector3(_heroF.X, 0, _heroF.Z) * .6f; if (FaceTest >= 0) { p = new((i - 3.5f) * .36f, 0, 2.6f); c.Next = null; c.Left = 9; if (c.Look != (Look)(FaceTest + i)) Turn(c, (Look)(FaceTest + i), 6); } bool gr = _cy[i] <= 0, asleep = c.Look == Look.Asleep;
            // hopping, and the squash of the landing
            if (gr && !asleep && rise > .16f + 2 * Slow && _cw[i] <= 0) { _cv[i] = (1.15f + 1.5f * Math.Min(1, lv)) * (1 - .35f * _spookV); _cw[i] = .13f; _csv[i] = -3.2f; } _cw[i] -= dt; _cv[i] -= 9.8f * dt; _cy[i] += _cv[i] * dt; if (_cy[i] <= 0) { if (_cv[i] < -.6f) { _csv[i] = 3.8f; Drops.Add(new Drop { P = new(p.X, p.Z), R = .20f, A = .028f }); } _cy[i] = 0; _cv[i] = 0; }
            _csv[i] += (-_cs[i] * 260 - _csv[i] * 13) * dt; _cs[i] = Math.Clamp(_cs[i] + _csv[i] * dt, -.28f, .34f); _cGlow[i] = Ap(_cGlow[i], lv, dt * (lv > _cGlow[i] ? 22 : 7));
            // the next face comes on a beat; a reaction comes at once
            if (Grief > 0) { var g = Grief > 1 ? Look.Weep : i % 3 == 1 ? Look.Scared : Look.Sad; c.Left = 1 + .4f * i; if (c.Look != g && c.Next != g) { c.Next = g; c.Wait = .6f * R(); } }
            c.Left -= dt; if (c.Next is { } nx && (c.Wait -= dt) <= 0) { Turn(c, nx, 13); c.Next = null; } else if (c.Next == null && c.Left <= 0 && (step || !on)) { Turn(c, Pick(i, on || _quiet < 2 + .5f * i), 6 - 2.5f * _calmV); c.Left = R(2.4f, 6.5f) * (1 + .8f * _calmV); }
            var t = Faces[(int)c.Look]; for (int k = 0; k < 15; k++) c.V[k] = Ap(c.V[k], t[k], dt * c.Rate); c.Air = Ap(c.Air, _cy[i] > .03f ? 1 : 0, dt * 18); float glad = c.Look is Look.Soft or Look.Smile or Look.Joy or Look.Wink or Look.Star or Look.Love or Look.Proud or Look.Cosy ? 1 : 0;
            // blinking, small movements of the eyes, a twitching ear
            c.NextBlink -= dt; if (c.NextBlink < 0) { c.Blink = 1; c.NextBlink = R() < .18f ? .22f : R(1.6f, 6); } c.Blink = Math.Max(0, c.Blink - dt * 7); float lid = 1 - MathF.Sin(Math.Min(1, c.Blink) * MathF.PI); if (snare && !soft && R() < .10f || R() < dt * .10f) { if (R() < .5f) c.FlickL = 1; else c.FlickR = 1; } c.FlickL = Math.Max(0, c.FlickL - dt * 5); c.FlickR = Math.Max(0, c.FlickR - dt * 5);
            float face = MathF.Atan2(_eye.X - p.X, _eye.Z - p.Z) * .75f, to = Wrap(MathF.Atan2(_heroF.X - p.X, _heroF.Z - p.Z) - face), gx = 0, gy = 0; switch ((int)t[15]) { case 1: gx = Math.Clamp(MathF.Sin(to) * 1.4f, -1, 1); gy = .65f; break; case 2: gx = .5f * c.Side; gy = .9f; break; case 3: gx = .25f * c.Side; gy = -.75f; break; case 4: gx = MathF.Sin(time * .9f + i * 2.1f) > 0 ? 1 : -1; gy = .1f; break; default: gx = .35f * MathF.Sin(MathF.Floor(time * .55f + i * .37f) * 2.4f + i); gy = .1f; break; }
            c.Gx = Ap(c.Gx, gx, dt * 14); c.Gy = Ap(c.Gy, gy, dt * 14); c.Wk = Ap(c.Wk, c.Look == Look.Wink ? c.Side : 0, dt * 14); bool sings = on && c.Look is not (Look.Asleep or Look.Scared or Look.Peek or Look.Proud) && (full || (i - _choir & 7) % 3 == 0); if (seat && Singer >= 0) sings = i == Singer && c.Look != Look.Asleep; c.Sing = Ap(c.Sing, sings ? _sung : 0, dt * 5);
            float air = c.Air * glad, mouth = Math.Max(c.V[4] * (1 - .8f * c.Sing) * (glad > 0 && on ? .65f + .35f * MathF.Exp(-(float)(_fb - Math.Floor(_fb)) * 2) : 1), Math.Max(c.Sing * _mawL * (.75f + .2f * MathF.Sin(i * 1.7f)), air * .7f)), arc = c.V[1] >= 0 ? Math.Max(c.V[1], air * (1 - Math.Max(c.V[6], c.V[7]))) : c.V[1] + 2 * air * -c.V[1];
            // body: the sway, sad ones lean on each other, frightened ones shiver, a nod with the beat for rock and for the court
            float sway = MathF.Sin((float)Beat * MathF.PI + i) * .10f * live, cs = MathF.Sin((float)(Meter == 3 ? _fb / 6 % 1 : _fb / 4 % 1) * MathF.Tau - .25f * (i / 2)); sway += (cs * .17f * live - sway) * Slow; sway += _sadV * .09f * (i % 4 < 2 ? 1 : -1); float fear = c.V[12], sh = fear * .0035f * MathF.Sin(time * 71 + i), nod = c.V[13] + .20f * _rockV * live * MathF.Exp(-(float)(Beat - Math.Floor(Beat)) * 4) * (asleep ? 0 : 1) + (asleep ? .03f * MathF.Sin(time * 1.7f + i) : 0), breath = MathF.Sin(time * (asleep ? 1.7f : 2) + i) * (asleep ? .022f : .012f);
            Cats[i] = new CatGpu {
                Pos = new(p.X + sh, _cy[i] + .004f, p.Z, 1), St = new(_cs[i] + breath + .05f * fear + .025f * _sadV, face, MathF.Sin((float)Beat * MathF.PI + i * .7f) * (1 - Slow) + cs * Slow, sway), Col = V(CatCol[i], _cGlow[i] * .85f),
                Eye = new(c.V[0] * (Math.Abs(arc) > .5f ? 1 : lid), arc, c.V[2], c.V[3]), Gaze = new(c.Gx, c.Gy, Math.Clamp(mouth, 0, 1), c.V[5]), Charm = new(c.V[6], c.V[7], c.V[8], c.V[9]), Ear = new(c.V[10], c.V[11], fear, c.Wk), Body = new(nod, c.V[14], MathF.Sin(c.FlickL * 9.4f) * c.FlickL, MathF.Sin(c.FlickR * 9.4f) * c.FlickR)
            };
        }
        void Turn(Cat c, Look l, float rate) { c.Look = l; c.Rate = rate; c.Side = R() < .5f ? -1 : 1; if (l is not (Look.Asleep or Look.Cosy)) c.Blink = 1; }
    }
}
