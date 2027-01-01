using System.Numerics;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Color4 = Vortice.Mathematics.Color4;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

public sealed partial class HudModel { public Farewell Bye; /// <summary>Why Raden cannot be removed yet.</summary>
    public string ByeWait; }

/// <summary>The box for removing Raden, with a cat from the stage that would rather keep you.</summary>
public sealed partial class Hud {
    float _bye, _byeK = 1; int _byeWish; ByeState _byeS; float _cSad, _cWeep, _cGlad, _cWave, _pool;

    /// <summary>A line in the middle; what stands between two pairs of stars has the colour of the scene.</summary>
    void Mid(string t, float cx, float y, float h, float size, float a) { var p = t.Split("**"); float x = cx - p.Sum(q => Wide(q, size)) / 2; for (int i = 0; i < p.Length; i++) { Say(p[i], x, y, h, size, i % 2 == 1 ? Gold : Pale, a); x += Wide(p[i], size); } }
    /// <summary>A paragraph in the middle. Returns its height.</summary>
    float MidPar(string t, float cx, float y, float w, float size, float a) { var l = Par(t, size, w); l.TextAlignment = TextAlignment.Center; _dc.DrawTextLayout(new Vector2(cx - w / 2, y), l, Br(Pale, a), DrawTextOptions.None); return l.Metrics.Height; }

    void ByePanel(HudModel m, float w, float h) {
        var f = m.Bye; _bye = Ap(_bye, f is { Open: true } ? 1 : 0, m.Dt * 9); if (f == null || _bye < .01f) { _byeWish = 0; _byeS = ByeState.Ask; _byeK = 1; _cSad = .4f; _cWeep = _cGlad = _cWave = _pool = 0; return; }
        const float PW = 660, PH = 470, TX = 88, Foot = 78, BH = 42; float a = _bye, x = (w - PW) / 2, y = Math.Max(52, (h - PH) / 2 - 6 + 16 * (1 - a)), cx = x + PW / 2; _hit.Add((new Rect(0, 0, w, h), "byeout")); var box = new Rect(x, y, PW, PH); var hang = Hang("byebox", box, m.Dt); CatPanel(box, 42, 124, 88, 54, a, .66f); _hit.Add((box, "byebox"));
        // one page fades out before the next one comes
        bool turn = _byeS != f.State; _byeK = Math.Clamp(_byeK + m.Dt * (turn ? -6 : 5), 0, 1); if (turn && _byeK <= 0) _byeS = f.State; var s = _byeS; float t = a * _byeK;
        bool calm = s == ByeState.Stayed || s == ByeState.Ask && _byeWish > 0, cry = s is ByeState.Wave or ByeState.Asking or ByeState.Gone || s == ByeState.Ask && (f.Sure && _byeWish <= 0 || _byeWish < 0), big = s is not ByeState.Ask;
        float k = m.Dt * 6; _cGlad = Ap(_cGlad, calm ? 1 : 0, k); _cSad = Ap(_cSad, calm ? 0 : cry ? 1 : .7f, k); _cWeep = Ap(_cWeep, cry ? 1 : 0, k * .7f); _cWave = Ap(_cWave, s is ByeState.Wave or ByeState.Asking or ByeState.Gone ? 1 : 0, k); _pool = Math.Clamp(_pool + m.Dt * (_cWeep > .5f ? .16f : -.5f), 0, 1); _bigK = Ap(_bigK, big ? 1 : 0, k); _byeWish = 0;
        Mourner(new(cx, y + 104 + 24 * _bigK), 62 + 16 * _bigK, a, m.Time);

        float fy = y + PH - Foot + 12, right = x + PW - 34; void Button(string id, string b, bool on, int wish, Color4? hue = null) { float cw = Wide(b, 17) + BH * .92f; right -= cw; var r = new Rect(right, fy, cw, BH); if (Over(r) && a > .6f) _byeWish = wish; if (id == "") { Chip("", b, right, fy, BH, t * .4f, false, 17); _hit.Add((r, "no")); } else Chip(id, b, right, fy, BH, t, on, 17, 0, null, hue); right -= 10; }
        void Lone(string id, string b) { float cw = Wide(b, 17) + BH * .92f; right = cx + cw / 2; Button(id, b, true, 1); }
        void Fact(string q, float ty) { var l = Par(q, 16, PW - TX - 60); Paw(new(x + 66, ty + 12), 6.2f, Pink, t * .95f); _dc.DrawTextLayout(new Vector2(x + TX, ty), l, Br(Pale, t * .95f), DrawTextOptions.None); }
        switch (s) {
            case ByeState.Ask when !f.Found:
                Mid("Remove Raden?", cx, y + 176, 40, 28, t); MidPar("This copy did not come from the installer, so there is nothing to uninstall. Close Raden, delete its folder, and it is gone.", cx, y + 234, PW - 150, 17, t * .92f); Button("byeno", "Keep Raden", true, 1); Button("byedir", "Open its folder", false, 0); break;
            case ByeState.Ask: {
                Mid("Remove Raden from this computer?", cx, y + 174, 40, 27, t); MidPar(m.ByeWait ?? (f.Sure ? "Are you sure? One more click, and the cats say goodbye." : "Nothing has happened yet. If you were only curious, just keep it."), cx, y + 219, PW - 110, 16.5f, t * .86f);
                Fact("**Goes:** Raden and everything it needs" + (f.Size > 0 ? ", about " + Bytes(f.Size) : ""), y + 262); var kb = m.Keep; bool any = kb is { Whole: > 0 }; Fact(any ? $"**Stays:** everything in Downloads\\Raden, {Bytes(kb.Whole)}" : "**Stays:** everything in Downloads\\Raden", y + 292); Say(any ? $"Songs and recordings {Bytes(kb.Down)}, remembered songs {Bytes(kb.Total)}" : "Nothing is in there yet", x + TX, y + 313, 24, 14, Pale, t * .74f, 500);
                if (any) { float cw = Wide("Manage storage", 14.5f) + 31 * .92f; Chip("byekeep", "Manage storage", x + PW - 40 - cw, y + 296, 31, t, false, 14.5f); }
                bool on = f.Wipe; Chip("byewipe", "Delete my settings too", x + 54, y + 346, 31, t, false, 14.5f, 24, c => { var r = new Rect(c.X - 8, c.Y - 8, 16, 16); PebbleFill(r, 5, 12, Br(on ? Gold : White, t * (on ? .95f : .10f))); PebbleRim(r, 5, 12, on ? Gold : White, t * .6f, 1.3f); if (on) { Ln(c.X - 4, c.Y + .3f, c.X - 1.2f, c.Y + 3.2f, Ink, t, 2.2f); Ln(c.X - 1.2f, c.Y + 3.2f, c.X + 4.4f, c.Y - 3.6f, Ink, t, 2.2f); } });
                Button("byeno", "Keep Raden", true, 1); Button(m.ByeWait != null ? "" : "byeyes", f.Sure ? "Yes, remove it" : "Remove Raden", f.Sure, -1, f.Sure ? Red : null); break; }
            case ByeState.Wave: {
                Mid("Sorry to see you go", cx, y + 222, 50, 35, t); MidPar("Thank you for every song we heard together.", cx, y + 281, PW - 110, 18, t * .9f); float p = f.At < 0 ? 0 : (float)((_byeAt += m.Dt) / App.ByeWait); Steps(cx, y + 334, t, i => Math.Clamp(p * 10 - i, 0, 1)); Lone("byeno", "Wait, I'll stay"); break; }
            case ByeState.Asking:
                if (f.Own) { Mid("Sorry to see you go", cx, y + 222, 50, 35, t); MidPar("One moment.", cx, y + 281, PW - 110, 18, t * .9f); }
                else { Mid("Say **Yes** when Windows asks", cx, y + 222, 50, 33, t); MidPar(f.Asks ? "Windows is asking now. If you say No, Raden stays as it is. If you can't see the question, click the blinking shield in the taskbar." : "If you say No there, Raden stays as it is.", cx, y + 281, PW - 130, 17, t * .9f); }
                Steps(cx, y + 372, t, i => MathF.Exp(-MathF.Pow((i - (m.Time * 4.2f) % 12 + .5f) * .8f, 2))); break;
            case ByeState.Gone: Mid("Goodbye", cx, y + 222, 50, 38, t); MidPar("You are welcome back at any time. Your songs stay in Downloads\\Raden.", cx, y + 283, PW - 150, 18, t * .9f); break;
            case ByeState.Stayed: Mid("You stay!", cx, y + 222, 50, 36, t); MidPar("Nothing was removed, and the cats are happy.", cx, y + 282, PW - 110, 18, t * .9f); Lone("byeno", "Back to the music"); break;
            case ByeState.Failed: Mid("That did not work", cx, y + 222, 50, 30, t); MidPar(f.Error + " You can also remove Raden in the settings of Windows, under Apps.", cx, y + 278, PW - 150, 17, t * .9f); Button("byeno", "Close", true, 0); Button("byeapps", "Open these settings", false, 0); break;
        }
        if (s != ByeState.Wave) _byeAt = 0; End(hang);
    }
    float _bigK; double _byeAt;
    /// <summary>A trail of nine paws, each as bright as it is told.</summary>
    void Steps(float cx, float y, float a, Func<int, float> lit) { for (int i = 0; i < 9; i++) { float k = lit(i); Paw(new(cx + (i - 4) * 34, y + (i % 2 == 0 ? -5 : 5)), 7.5f * (1 + .2f * k), Mix(i % 2 == 0 ? Gold : C(_sec), White, .25f * k), a * (.18f + .78f * k), k, 1.571f + (i % 2 == 0 ? -.12f : .12f)); } }

    ID2D1RadialGradientBrush _fur;
    /// <summary>A large cat in the manner of those on the stage: round, with a band, a bell and shining eyes. How sad it is, how much it cries, whether it is glad and whether it waves change without a jump.</summary>
    void Mourner(Vector2 at, float size, float a, float time) {
        float sad = _cSad, weep = _cWeep, glad = _cGlad, wave = _cWave; var ink = new Color4(.10f, .08f, .12f, 1); var fur = new Color4(1f, .985f, .97f, 1); var sky = new Color4(.60f, .83f, 1f, 1);
        float sob = weep * MathF.Pow(Math.Max(0, MathF.Sin(time * 3.1f)), 10), hop = glad * MathF.Abs(MathF.Sin(time * 5.2f)) * .13f, breath = .012f * MathF.Sin(time * 2.1f), sq = breath - .05f * sob + .06f * glad * MathF.Cos(time * 10.4f) * .5f, lean = .035f * MathF.Sin(time * 1.3f) * (1 - glad) + .06f * glad * MathF.Sin(time * 5.2f) + .05f * wave * MathF.Sin(time * 2.6f);
        var was = _dc.Transform; var place = Matrix3x2.CreateScale(size) * Matrix3x2.CreateTranslation(at) * was; _dc.Transform = place; _dc.FillEllipse(new Ellipse(new(0, .93f), 1.0f - .25f * hop, .12f), Br(Ink, a * .30f)); // its shadow, and the tears on the floor
        if (_pool > .01f) { _dc.FillEllipse(new Ellipse(new(0, .95f), .55f + .85f * _pool, .07f + .07f * _pool), Br(sky, a * .34f * Math.Min(1, _pool * 3))); _dc.FillEllipse(new Ellipse(new(-.3f, .93f), .3f * _pool, .03f), Br(White, a * .4f * _pool)); }
        _dc.Transform = Matrix3x2.CreateTranslation(0, -.9f) * Matrix3x2.CreateScale(1 - sq * .8f, 1 + sq) * Matrix3x2.CreateRotation(lean) * Matrix3x2.CreateTranslation(0, .9f - hop) * place;

        void Shape(Color4 c, float al, Vector2 from, params Vector2[] b) { using var g = _f.CreatePathGeometry(); using (var k = g.Open()) { k.BeginFigure(from, FigureBegin.Filled); for (int i = 0; i + 2 < b.Length; i += 3) k.AddBezier(new BezierSegment { Point1 = b[i], Point2 = b[i + 1], Point3 = b[i + 2] }); k.EndFigure(FigureEnd.Closed); k.Close(); } _dc.FillGeometry(g, Br(c, al)); }
        void Bow(Vector2 p, Vector2 q, Vector2 e, float wd, Color4 c, float al) { if (al < .01f) return; using var g = _f.CreatePathGeometry(); using (var k = g.Open()) { k.BeginFigure(p, FigureBegin.Hollow); k.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = q, Point2 = e }); k.EndFigure(FigureEnd.Open); k.Close(); } _dc.DrawGeometry(g, Br(c, al), wd, Soft); }
        void El(float x, float y, float rx, float ry, Color4 c, float al) => _dc.FillEllipse(new Ellipse(new(x, y), rx, ry), Br(c, al)); void Limb(float x, float y, float rx, float ry) { El(x, y, rx + .03f, ry + .03f, ink, a); El(x, y, rx, ry, fur, a); El(x - rx * .25f, y - ry * .3f, rx * .4f, ry * .28f, White, a * .8f); }

        // ears: they hang when it is sad
        for (int i = -1; i <= 1; i += 2) { var o = _dc.Transform; float tilt = i * (.30f + .72f * sad - .12f * glad + .10f * sob + .03f * MathF.Sin(time * 2.3f + i)); _dc.Transform = Matrix3x2.CreateRotation(tilt) * Matrix3x2.CreateTranslation(i * (.56f + .06f * sad), -.58f + .05f * sad) * o;
            Shape(ink, a, new(-.285f, .16f), new(-.24f, -.14f), new(-.12f, -.46f), new(0, -.60f), new(.12f, -.46f), new(.24f, -.14f), new(.285f, .16f), new(.1f, .2f), new(-.1f, .2f), new(-.285f, .16f)); Shape(fur, a, new(-.25f, .16f), new(-.21f, -.12f), new(-.10f, -.42f), new(0, -.545f), new(.10f, -.42f), new(.21f, -.12f), new(.25f, .16f), new(.1f, .2f), new(-.1f, .2f), new(-.25f, .16f)); Shape(Pink, a * .9f, new(-.155f, .12f), new(-.13f, -.08f), new(-.06f, -.30f), new(0, -.39f), new(.06f, -.30f), new(.13f, -.08f), new(.155f, .12f), new(.05f, .15f), new(-.05f, .15f), new(-.155f, .12f)); _dc.Transform = o; }
        // the arm that waves lies behind the body
        float w1 = time * 5.0f, th = .62f + .34f * MathF.Sin(w1); var sh = new Vector2(.80f, .10f); var hand = sh + new Vector2(MathF.Sin(th), -MathF.Cos(th)) * (.28f + .46f * wave);
        if (wave > .02f) { _dc.DrawLine(sh, hand, Br(ink, a * wave), .36f, Soft); _dc.DrawLine(sh, hand, Br(fur, a * wave), .30f, Soft); Cloth(hand, w1, a * wave); }

        // the body, like a drop that stands on its broad side
        using (var g = _f.CreatePathGeometry()) {
            using (var k = g.Open()) { void B(float x1, float y1, float x2, float y2, float x3, float y3) => k.AddBezier(new BezierSegment { Point1 = new(x1, y1), Point2 = new(x2, y2), Point3 = new(x3, y3) }); k.BeginFigure(new(0, -.88f), FigureBegin.Filled); B(.46f, -.88f, 1, -.36f, 1, .12f); B(1, .48f, .60f, .88f, .30f, .89f); B(.1f, .90f, -.1f, .90f, -.30f, .89f); B(-.60f, .88f, -1, .48f, -1, .12f); B(-1, -.36f, -.46f, -.88f, 0, -.88f); k.EndFigure(FigureEnd.Closed); k.Close(); }
            if (_fur == null) { using var st = _dc.CreateGradientStopCollection(new[] { new GradientStop(0, new Color4(1, 1, 1, 1)), new GradientStop(.55f, new Color4(.975f, .965f, .975f, 1)), new GradientStop(1, new Color4(.76f, .77f, .87f, 1)) }); _fur = _dc.CreateRadialGradientBrush(new RadialGradientBrushProperties { Center = new(-.28f, -.38f), RadiusX = 1.62f, RadiusY = 1.62f }, st); }
            _fur.Opacity = Math.Clamp(a, 0, 1); _dc.DrawGeometry(g, Br(ink, a), .075f, Soft); _dc.FillGeometry(g, _fur); _dc.DrawGeometry(g, Br(Gold, a * .22f), .05f, Soft);
        }
        var oval = _dc.Transform; _dc.Transform = Matrix3x2.CreateRotation(-.6f) * Matrix3x2.CreateTranslation(-.50f, -.46f) * oval; El(0, 0, .20f, .11f, White, a * .85f); _dc.Transform = oval;
        Shape(new(1f, .40f, .12f, 1), a, new(-.995f, .17f), new(-.60f, .40f), new(.60f, .40f), new(.995f, .17f), new(.992f, .21f), new(.985f, .25f), new(.965f, .30f), new(.58f, .53f), new(-.58f, .53f), new(-.965f, .30f), new(-.985f, .25f), new(-.992f, .21f), new(-.995f, .17f)); float bell = .10f * sob + .12f * glad * MathF.Sin(time * 10.4f); El(bell, .47f, .165f, .165f, ink, a); El(bell, .47f, .14f, .14f, new(.95f, .80f, .42f, 1), a); El(bell - .05f, .42f, .05f, .035f, White, a * .8f); El(bell, .51f, .028f, .028f, ink, a * .8f); _dc.DrawLine(new(bell, .52f), new(bell, .60f), Br(ink, a * .8f), .028f);

        // feet, and the paws that it holds together while it still hopes
        Limb(-.34f, .90f, .20f, .125f); Limb(.34f, .90f, .20f, .125f); float beg = (1 - glad) * .03f * MathF.Sin(time * 6); Limb(-.19f - .12f * glad, .66f + beg, .125f, .105f); if (wave < .5f) Limb(.19f + .12f * glad, .66f + beg, .125f * (1 - wave), .105f * (1 - wave));

        // the face
        El(-.66f, .06f, .15f, .085f, Pink, a * (.40f + .35f * glad)); El(.66f, .06f, .15f, .085f, Pink, a * (.40f + .35f * glad)); float open = Math.Clamp(1 - 2 * glad, 0, 1), arc = Math.Clamp(2 * glad - 1, 0, 1), lid = time % 3.9f < .14f && weep < .3f ? .12f : 1 - .18f * sob;
        for (int i = -1; i <= 1; i += 2) {
            float ex = i * .41f, ey = -.17f; Bow(new(ex - .16f, ey + .05f), new(ex, ey - .25f), new(ex + .16f, ey + .05f), .06f, ink, a * arc);
            if (open > .01f) {
                float rx = .165f, ry = .225f * (.25f + .75f * open) * lid; float Lid(float dx) => -ry * (1 - .34f * sad) + .62f * sad * dx * i; var eye = new List<Vector2>(); var wet = new List<Vector2>(); float well = Math.Clamp(sad * .5f + weep * .5f, 0, 1), line = ry * (1 - .62f * well) + .012f * MathF.Sin(time * 5 + i);
                for (int n = 0; n < 32; n++) { float an = n / 32f * MathF.Tau, dx = rx * MathF.Cos(an), dy = Math.Max(ry * MathF.Sin(an), Lid(dx)); eye.Add(new(ex + dx, ey + dy)); wet.Add(new(ex + dx * .90f, ey + Math.Max(Math.Max(ry * .92f * MathF.Sin(an), Lid(dx) + .02f), line + .010f * MathF.Sin(dx * 30 + time * 4)))); }
                using (var g = Smooth(eye)) _dc.FillGeometry(g, Br(ink, a)); if (well > .05f) using (var g = Smooth(wet)) _dc.FillGeometry(g, Br(new(.40f, .58f, .86f, 1), a * .80f * well)); if (lid > .5f) { float sx = .008f * MathF.Sin(time * 9), low = ry * .30f * sad; El(ex - .05f + sx, ey - ry * .28f + low, .058f, .066f, White, a); El(ex + .065f - sx, ey + ry * .18f + low * .6f, .032f, .036f, White, a); El(ex - .02f, ey + ry * .68f, .075f, .024f, White, a * .55f * well); }
                float br = a * open * sad; Bow(new(ex - i * .15f, ey - .36f - .03f * sob), new(ex + i * .03f, ey - .37f), new(ex + i * .19f, ey - .225f), .045f, ink, br);
            }
        }
        El(0, .045f, .048f, .034f, Pink, a); float shy = .012f * MathF.Sin(time * 11) * sad, mg = a * arc, mw = a * open * Math.Clamp(weep * 2 - 1, 0, 1), ms = a * open * Math.Clamp(1 - weep * 2, 0, 1);
        Bow(new(-.17f, .09f), new(-.09f, .23f), new(0, .09f), .042f, ink, mg); Bow(new(.17f, .09f), new(.09f, .23f), new(0, .09f), .042f, ink, mg); Bow(new(-.10f, .165f + shy), new(0, .055f - shy), new(.10f, .165f - shy), .042f, ink, ms);
        if (mw > .01f) { float q = .03f * sob + shy; Shape(ink, mw, new(-.165f, .215f + q), new(-.13f, .06f), new(.13f, .06f), new(.165f, .215f + q), new(.08f, .17f + q), new(-.08f, .17f + q), new(-.165f, .215f + q)); Shape(new(.93f, .42f, .50f, 1), mw, new(-.09f, .168f + q * .6f), new(-.06f, .115f), new(.06f, .115f), new(.09f, .168f + q * .6f), new(.05f, .150f + q), new(-.05f, .150f + q), new(-.09f, .168f + q * .6f)); }

        // tears: they grow in the corner of the eye, run over the cheek and fall
        if (weep > .02f) for (int i = -1; i <= 1; i += 2) for (int n = 0; n < 2; n++) { float p = (time * .62f + n * .5f + (i > 0 ? .27f : 0)) % 1, grow = Math.Clamp(p / .28f, 0, 1), fall = Math.Clamp((p - .28f) / .72f, 0, 1); fall *= fall; Tear(new(i * (.50f + .22f * MathF.Sin(fall * 2.2f)), .075f + .84f * fall), .085f * grow * (1 - .25f * fall), a * weep * Math.Clamp((1 - fall) * 9, 0, 1)); if (p < .16f && _pool > .1f) { float e = p / .16f; _dc.DrawEllipse(new Ellipse(new(i * .70f, .95f), .05f + .20f * e, (.05f + .20f * e) * .28f), Br(White, a * weep * .6f * (1 - e)), .018f); } }
        // and hearts when everything is well
        if (glad > .05f) for (int n = 0; n < 5; n++) { float p = (time * .42f + n * .2f) % 1, side = n % 2 == 0 ? 1 : -1; Heart(new(side * (.95f + .18f * n % .5f + .10f * MathF.Sin(time * 2 + n)), .1f - 1.05f * p), .055f + .05f * ((n * 7) % 3) / 2, a * glad * MathF.Sin(p * MathF.PI)); }
        _dc.Transform = was;

        void Tear(Vector2 p, float r, float al) { if (r < .004f || al < .01f) return; Vector2 V(float x, float y) => p + new Vector2(x, y) * r; Shape(new(.30f, .55f, .88f, 1), al, V(0, -1.95f), V(.35f, -1.0f), V(1.18f, -.3f), V(1.18f, .25f), V(1.18f, .95f), V(.6f, 1.25f), V(0, 1.25f), V(-.6f, 1.25f), V(-1.18f, .95f), V(-1.18f, .25f), V(-1.18f, -.3f), V(-.35f, -1.0f), V(0, -1.95f)); Shape(sky, al, V(0, -1.6f), V(.3f, -.85f), V(.95f, -.25f), V(.95f, .25f), V(.95f, .8f), V(.5f, 1.02f), V(0, 1.02f), V(-.5f, 1.02f), V(-.95f, .8f), V(-.95f, .25f), V(-.95f, -.25f), V(-.3f, -.85f), V(0, -1.6f)); El(p.X - r * .35f, p.Y + r * .15f, r * .26f, r * .36f, White, al * .95f); }
        // a handkerchief with a paw on it; it trails behind the hand
        void Cloth(Vector2 h, float ph, float al) {
            float lag = .55f * MathF.Cos(ph - .9f); var dir = new Vector2(MathF.Cos(-.55f - lag * .5f), MathF.Sin(-.55f - lag * .5f)); var nor = new Vector2(-dir.Y, dir.X); var up = new List<Vector2>(); var dn = new List<Vector2>(); const int N = 7; Vector2 mid = h; for (int i = 0; i <= N; i++) { float u = i / (float)N; var c = h + dir * (.04f + .78f * u) + nor * (.11f * u * MathF.Sin(ph * 1.25f - u * 4.2f)); float wd = .05f + .30f * MathF.Pow(u, .7f); up.Add(c - nor * wd); dn.Add(c + nor * wd); if (i == 5) mid = c; }
            dn.Reverse(); up.AddRange(dn); using (var g = Smooth(up)) { _dc.DrawGeometry(g, Br(ink, al), .06f, Soft); _dc.FillGeometry(g, Br(new(1f, .93f, .95f, 1), al)); _dc.DrawGeometry(g, Br(Pink, al * .85f), .022f, Soft); } Paw(mid, .13f, Pink, al * .9f, 0, -.35f - lag * .4f); El(h.X, h.Y, .19f, .18f, ink, al); El(h.X, h.Y, .16f, .15f, fur, al); El(h.X + .01f, h.Y + .02f, .07f, .055f, Pink, al * .85f);
        }
    }
}
