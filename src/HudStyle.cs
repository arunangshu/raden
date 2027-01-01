using System.Numerics;
using Raden.Audio;
using Raden.Gfx;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

/// <summary>The look of the overlay: frosted glass that takes its light from the scene behind it, colours that follow the scene, and shapes borrowed from Miku and the cats.</summary>
public sealed partial class Hud {
    // ---- colours: they glide with the scene
    static readonly Vector3 Teal = new(.24f, .84f, .80f); Vector3 _acc = Teal, _sec = new(1, .5f, .7f), _deep = new(.06f, .09f, .12f); bool _themed; Color4 Gold = new(.24f, .84f, .80f, 1); static readonly Color4 Pink = new(1f, .58f, .70f, 1), White = new(1, 1, 1, 1); Color4 Deep => C(_deep); float _pulse, _twL, _twR, _twT = 4, _calm; readonly Random _rnd = new();
    static Color4 C(Vector3 v, float a = 1) => new(v.X, v.Y, v.Z, a); static Color4 Mix(Color4 a, Color4 b, float k) => new(a.R + (b.R - a.R) * k, a.G + (b.G - a.G) * k, a.B + (b.B - a.B) * k, 1);
    static Vector3 Disp(Vector3 v) { float m = Math.Max(v.X, Math.Max(v.Y, Math.Max(v.Z, 1e-4f))); return new(MathF.Pow(Math.Max(0, v.X / m), .4545f), MathF.Pow(Math.Max(0, v.Y / m), .4545f), MathF.Pow(Math.Max(0, v.Z / m), .4545f)); }
    /// <summary>The colours that go with a scene: the main one, a second one, and a dark one for the glass.</summary>
    public static (Vector3 acc, Vector3 sec, Vector3 deep) Palette(int world) { var w = Stage.Worlds[world]; bool warm = w.A.X > w.A.Z; return (Vector3.Lerp(Vector3.Lerp(Disp(w.A), warm ? w.Id == 5 ? new(1, .80f, .42f) : new(1, .52f, .50f) : Teal, warm ? .60f : .35f), Vector3.One, .08f), Vector3.Lerp(Disp(w.B), new(1, .55f, .72f), .5f), Disp(w.Hor) * .155f + new Vector3(.012f, .014f, .020f)); }
    void Theme(HudModel m) {
        var (a, b, d) = Palette(m.World); float k = _themed ? 1 - MathF.Exp(-m.Dt * 2.2f) : 1; _themed = true; _acc = Vector3.Lerp(_acc, a, k); _sec = Vector3.Lerp(_sec, b, k); _deep = Vector3.Lerp(_deep, d, k); Gold = C(_acc);
        // the glass breathes with the music: slow and faint in a calm song, wide and bright in a strong one
        _en += (Math.Clamp(m.Energy, 0, 1) - _en) * (1 - MathF.Exp(-m.Dt * (m.Energy > _en ? 2.6f : 1.1f))); _drift += m.Dt * (.55f + 3.2f * _en * _en); _wob = 2.0f + 3.0f * _en; _time = m.Time; _beat = (float)(m.Beat % 1024);
        // the ears twitch with the beat, now and then one of them alone
        float ph = (float)(m.Beat - Math.Floor(m.Beat)); bool on = m.Locked && !m.Silent; _pulse = on ? MathF.Exp(-ph * 4.5f) : _pulse * MathF.Exp(-m.Dt * 5); _twT -= m.Dt; if (_twT < 0) { _twT = 3 + 5 * (float)_rnd.NextDouble(); if (_rnd.Next(2) == 0) _twL = 1; else _twR = 1; } _twL *= MathF.Exp(-m.Dt * 6); _twR *= MathF.Exp(-m.Dt * 6);
    }

    // ---- type
    IDWriteFontCollection1 _round; string _iconFont = "Segoe MDL2 Assets"; readonly Dictionary<string, IDWriteTextLayout> _lay = new();
    void Fonts() {
        try { using var f5 = _dw.QueryInterface<IDWriteFactory5>(); using var b = f5.CreateFontSetBuilder(); foreach (var f in Directory.GetFiles(Path.Combine(Program.Base, "assets", "fonts"), "*.ttf")) { using var ff = _dw.CreateFontFileReference(f, null); b.AddFontFile(ff); } using var set = b.CreateFontSet(); _round = f5.CreateFontCollectionFromFontSet(set); } catch (Exception e) { Log.Write("fonts: " + e.Message); }
        try { using var sys = _dw.GetSystemFontCollection(false); if (sys.FindFamilyName("Segoe Fluent Icons", out _)) _iconFont = "Segoe Fluent Icons"; } catch { }
    }
    IDWriteTextFormat Make(float size, int weight) => _round != null ? _dw.CreateTextFormat("Zen Maru Gothic", _round, (FontWeight)(weight >= 600 ? 700 : 500), Vortice.DirectWrite.FontStyle.Normal, FontStretch.Normal, size, "ja-JP") : _dw.CreateTextFormat("Yu Gothic UI", null, (FontWeight)weight, Vortice.DirectWrite.FontStyle.Normal, FontStretch.Normal, size, "ja-JP");
    /// <summary>A line of text that knows its width; sharps and flats come from a font where they stand close to the letter.</summary>
    IDWriteTextLayout Lay(string t, float size, int weight = 700) { string k = $"{size}|{weight}|{t}"; if (_lay.TryGetValue(k, out var l)) return l; if (_lay.Count > 400) { foreach (var o in _lay.Values) o.Dispose(); _lay.Clear(); } l = _dw.CreateTextLayout(t, F(false, size, weight, TextAlignment.Leading), 2000, size * 2); l.SetTrimming(new Trimming(), null); for (int i = 0; i < t.Length; i++) if (t[i] is '♯' or '♭') { var r = new TextRange((uint)i, 1); l.SetFontCollection(null, r); l.SetFontFamilyName("Segoe UI Symbol", r); } return _lay[k] = l; }
    float Wide(string t, float size, int weight = 700) => Lay(t, size, weight).Metrics.WidthIncludingTrailingWhitespace;
    void Say(string t, float x, float y, float h, float size, Color4 c, float a, int weight = 700, bool shadow = false) { if (string.IsNullOrEmpty(t) || a < .01f) return; var l = Lay(t, size, weight); float top = y + h / 2 - size; if (shadow) _dc.DrawTextLayout(new Vector2(x + 1.2f, top + 1.4f), l, Br(Ink, a * .7f), DrawTextOptions.None); _dc.DrawTextLayout(new Vector2(x, top), l, Br(c, a), DrawTextOptions.None); }
    void SayMid(string t, Rect r, float size, Color4 c, float a, int weight = 700) => Say(t, r.Left + (r.Width - Wide(t, size, weight)) / 2, r.Top, r.Height, size, c, a, weight);

    // ---- glass
    public bool NeedsGlass(HudModel m) => m.Active > 0 || _act > .01f || m.Help || _help > .01f || m.Get is { Open: true } || _get > .01f || m.Keep is { Open: true } || _keep > .01f || m.Pick is { Open: true } || _pickK > .01f || m.AskName || _ask > .01f || m.Ask is { Open: true } || _sav > .01f || m.Up is { Open: true } || _upd > .01f || m.Bye is { Open: true } || _bye > .01f || m.Edit is { Open: true } || _ed > .01f || _urun > .01f || m.Jobs is { Count: > 0 } || _run.Count > 0 || m.P != null || (m.Rec?.State ?? RecState.Idle) != RecState.Idle || m.Pinned; Tex _glassOf; ID2D1Bitmap1 _gb; ID2D1BitmapBrush1 _gbr; ID2D1LinearGradientBrush _sheen, _rim, _band; ID2D1BitmapBrush1 _artBr;
    /// <summary>A small, blurred copy of the scene.</summary>
    public void Behind(Tex t) { if (_glassOf == t) return; _glassOf = t; _gbr?.Dispose(); _gb?.Dispose(); _gb = null; _gbr = null; if (t == null) return; using var sf = t.T.QueryInterface<IDXGISurface>(); _gb = _dc.CreateBitmapFromDxgiSurface(sf, new BitmapProperties1(new PixelFormat(Format.R16G16B16A16_Float, Vortice.DCommon.AlphaMode.Ignore), 96, 96, BitmapOptions.None)); _gbr = _dc.CreateBitmapBrush(_gb, new BitmapBrushProperties1 { ExtendModeX = ExtendMode.Mirror, ExtendModeY = ExtendMode.Mirror, InterpolationMode = Vortice.Direct2D1.InterpolationMode.Linear }, null); }
    ID2D1LinearGradientBrush Grad(params (float at, Color4 c)[] s) => _dc.CreateLinearGradientBrush(new LinearGradientBrushProperties { StartPoint = Vector2.Zero, EndPoint = new(0, 1) }, _dc.CreateGradientStopCollection(s.Select(q => new GradientStop(q.at, q.c)).ToArray()));
    /// <summary>The soft shadow and the glow around a box. Both are so soft that a picture with a pixel for every 4 units is enough; wide outlines at full size would take longer than all the rest of the overlay.</summary>
    void Halo(ID2D1Geometry g, Rect r, float a) {
        const float Q = 4; int lw = (int)MathF.Ceiling(W / _s / Q), lh = (int)MathF.Ceiling(H / _s / Q); if (_haloN == _halos.Count) _halos.Add(_dc.CreateBitmap(new SizeI(lw, lh), IntPtr.Zero, 0, new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.Target))); var b = _halos[_haloN++]; _dh ??= _dev.CreateDeviceContext(DeviceContextOptions.None); _hb ??= _dh.CreateSolidColorBrush(Pale); ID2D1Brush B(Color4 c, float k) { _hb.Color = new Color4(c.R, c.G, c.B, Math.Clamp(k, 0, 1)); return _hb; }
        var o = _dc.Transform; _dh.Target = b; _dh.BeginDraw(); _dh.Clear(new Color4(0, 0, 0, 0)); _dh.Transform = o * Matrix3x2.CreateScale(1 / (_s * Q)); for (int i = 0; i < 5; i++) _dh.DrawGeometry(g, B(Ink, a * .050f), 5 + i * 6.5f);
        float glow = .035f + .030f * MathF.Sin(_time * .9f) * (1 - _en) + .13f * _en * (.55f + .45f * _pulse); for (int i = 0; i < 6; i++) _dh.DrawGeometry(g, B(Mix(Gold, C(_sec), i / 6f), a * glow * (1 - i * .10f)), 3 + i * (3.5f + 5.5f * _en)); _dh.EndDraw(); _dh.Target = null;
        // only the part of it where the box is
        Vector2 lo = new(1e9f), hi = new(-1e9f); foreach (var c in new[] { new Vector2(r.Left, r.Top), new Vector2(r.Right, r.Top), new Vector2(r.Left, r.Bottom), new Vector2(r.Right, r.Bottom) }) { var t = Vector2.Transform(c, o) / (_s * Q); lo = Vector2.Min(lo, t); hi = Vector2.Max(hi, t); } const float G = 9; float x0 = MathF.Floor(Math.Clamp(lo.X - G, 0, lw)), y0 = MathF.Floor(Math.Clamp(lo.Y - G, 0, lh)), x1 = MathF.Ceiling(Math.Clamp(hi.X + G, 0, lw)), y1 = MathF.Ceiling(Math.Clamp(hi.Y + G, 0, lh)); if (x1 - x0 < 1 || y1 - y0 < 1) return;
        float z = _s * Q; _dc.Transform = Matrix3x2.Identity; _dc.DrawBitmap(b, new Vortice.RawRectF(x0 * z, y0 * z, x1 * z, y1 * z), 1, Vortice.Direct2D1.InterpolationMode.Cubic, new Vortice.RawRectF(x0, y0, x1, y1), null); _dc.Transform = o;
    }
    readonly List<ID2D1Bitmap1> _halos = new(); int _haloN; ID2D1DeviceContext _dh; ID2D1SolidColorBrush _hb; void DropHalos() { foreach (var b in _halos) b.Dispose(); _halos.Clear(); _haloN = 0; }
    /// <summary>Fills a shape with frosted glass: shadow, blurred scene, a tint of the scene's own dark colour, light from above, a bright rim.</summary>
    void Glass(ID2D1Geometry g, Rect r, float a, float tint = .50f) {
        Halo(g, r, a); if (_gbr != null) { _gbr.Transform = Matrix3x2.CreateScale(W / _s / _glassOf.W, H / _s / _glassOf.H) * _back; _gbr.Opacity = a; _dc.FillGeometry(g, _gbr); } _dc.FillGeometry(g, Br(Deep, a * (_gbr != null ? tint : .86f)));
        _sheen ??= Grad((0, new Color4(1, 1, 1, .17f)), (.28f, new Color4(1, 1, 1, .055f)), (1, new Color4(1, 1, 1, .015f))); _sheen.Transform = Matrix3x2.CreateScale(1, r.Height) * Matrix3x2.CreateTranslation(0, r.Top); _sheen.Opacity = a; _dc.FillGeometry(g, _sheen);
        _band ??= Grad((0, new Color4(1, 1, 1, 0)), (.42f, new Color4(.75f, 1, .96f, 0)), (.50f, new Color4(1, .90f, .97f, .11f)), (.58f, new Color4(.80f, .88f, 1, 0)), (1, new Color4(1, 1, 1, 0))); float sw = (_time * .055f + r.Left * .0004f) % 1; _band.Transform = Matrix3x2.CreateScale(1, r.Width * .9f) * Matrix3x2.CreateRotation(-1.1f) * Matrix3x2.CreateTranslation(r.Left - r.Width * .75f + sw * r.Width * 2.2f, r.Top); _band.Opacity = a; _dc.FillGeometry(g, _band); // a slow gleam, like mother-of-pearl
        _rim ??= Grad((0, new Color4(1, 1, 1, .62f)), (.35f, new Color4(1, 1, 1, .20f)), (1, new Color4(1, 1, 1, .26f))); _rim.Transform = _sheen.Transform; _rim.Opacity = a; _dc.DrawGeometry(g, _rim, 1.3f);
    }
    float _time, _en, _drift, _wob = 2.5f;
    static Vector2 Turn(Vector2 v, float a) => Vector2.Transform(v, Matrix3x2.CreateRotation(a));

    // ---- shapes as if cut by hand: no straight edges, no corners, none quite like the other
    static float Rnd(int seed, int k) { float x = MathF.Sin(seed * 12.9898f + k * 78.233f) * 43758.547f; return x - MathF.Floor(x); }
    /// <summary>A smooth closed curve through the points.</summary>
    ID2D1PathGeometry1 Smooth(List<Vector2> p) { var g = _f.CreatePathGeometry(); using var s = g.Open(); int n = p.Count; s.BeginFigure(p[0], FigureBegin.Filled); for (int i = 0; i < n; i++) { Vector2 a = p[(i + n - 1) % n], b = p[i], c = p[(i + 1) % n], d = p[(i + 2) % n]; s.AddBezier(new BezierSegment { Point1 = b + (c - a) / 6, Point2 = c - (d - b) / 6, Point3 = c }); } s.EndFigure(FigureEnd.Closed); s.Close(); return g; }
    /// <summary>The points of a rounded box whose corners differ a little and whose sides swell and sink. <paramref name="ears"/> grow out of the upper side.</summary>
    List<Vector2> Outline(Rect r, float k, int seed, float wob, float drift = 0, params (float x, float w, float h, float tilt)[] ears) {
        var o = new List<Vector2>(); float hw = Math.Min(r.Width, r.Height) / 2; float K(int c) => Math.Min(hw, k * (.84f + .34f * Rnd(seed, c))); float k0 = K(1), k1 = K(2), k2 = K(3), k3 = K(4), len = 2 * (r.Width + r.Height), at = 0, st = Math.Clamp(k * .55f, 5.5f, 24); float p1 = Rnd(seed, 5) * 6.28f, p2 = Rnd(seed, 6) * 6.28f, p3 = Rnd(seed, 7) * 6.28f;
        int waves = Math.Max(3, (int)MathF.Round(len / 170)); float rip = drift == 0 ? 0 : Math.Min(1.5f + .45f * wob, Math.Min(r.Width, r.Height) * .030f);
        float Wob() { float t = at / len * MathF.Tau; return rip * (.62f * MathF.Sin(waves * t - _time * 1.05f + p1) + .38f * MathF.Sin((waves + 2) * t + _time * .74f + p2)) + wob * (.62f * MathF.Sin(2 * t + p1 + drift * .31f) + .50f * MathF.Sin(3 * t + p2 - drift * .23f) + .30f * MathF.Sin(5 * t + p3 + drift * .17f)); } void Put(Vector2 q, Vector2 n) => o.Add(q + n * Wob());
        void Side(Vector2 a, Vector2 b, Vector2 n) { if (Vector2.Dot(b - a, new(-n.Y, n.X)) < 2) return; float l = Vector2.Distance(a, b); int c = Math.Max(1, (int)(l / (st * 1.5f))); for (int i = 0; i < c; i++) { Put(Vector2.Lerp(a, b, (i + .5f) / c), n); at += l / c; } } void Turn4(Vector2 c, float kk, float from) { int m = Math.Max(3, (int)(kk * 1.57f / st)); for (int i = 0; i <= m; i++) { float an = from + MathF.PI / 2 * i / m; var n = new Vector2(MathF.Cos(an), MathF.Sin(an)); Put(c + n * kk, n); at += kk * 1.57f / m; } }
        Turn4(new(r.Left + k0, r.Top + k0), k0, MathF.PI); float x = r.Left + k0; foreach (var e in ears) { Side(new(x, r.Top), new(e.x - e.w * .70f, r.Top), new(0, -1)); float yb = r.Top - Wob(); foreach (var (ex, ey) in new[] { (-.56f, .02f), (-.43f, .20f), (-.30f, .56f), (-.155f, .91f), (0f, 1.02f), (.155f, .91f), (.30f, .56f), (.43f, .20f), (.56f, .02f) }) o.Add(new Vector2(e.x, yb) + Turn(new Vector2(ex * e.w, -ey * e.h), e.tilt * ey)); at += e.w; x = e.x + e.w * .70f; }
        Side(new(x, r.Top), new(r.Right - k1, r.Top), new(0, -1)); Turn4(new(r.Right - k1, r.Top + k1), k1, -MathF.PI / 2); Side(new(r.Right, r.Top + k1), new(r.Right, r.Bottom - k2), new(1, 0)); Turn4(new(r.Right - k2, r.Bottom - k2), k2, 0); Side(new(r.Right - k2, r.Bottom), new(r.Left + k3, r.Bottom), new(0, 1)); Turn4(new(r.Left + k3, r.Bottom - k3), k3, MathF.PI / 2); Side(new(r.Left, r.Bottom - k3), new(r.Left, r.Top + k0), new(-1, 0)); return o;
    }
    readonly Dictionary<(int, int, int), (ID2D1PathGeometry1 g, float t)> _pebbles = new();
    /// <summary>A small pebble-like shape for a button, a picture or a mark; the same one every time for the same seed, with an edge that moves a little, like something that breathes.</summary>
    ID2D1PathGeometry1 Pebble(float w, float h, float k, int seed) { var key = ((int)(w * 2), (int)(h * 2), seed * 97 + (int)k); if (_pebbles.TryGetValue(key, out var g) && MathF.Abs(_time - g.t) < .030f) return g.g; if (g.g != null) g.g.Dispose(); else if (_pebbles.Count > 300) { foreach (var q in _pebbles.Values) q.g.Dispose(); _pebbles.Clear(); } var n = Smooth(Outline(new Rect(0, 0, w, h), k, seed, Math.Clamp(h * .032f, .7f, 2.4f), _drift + .001f)); _pebbles[key] = (n, _time); return n; }
    void At(float x, float y, Action draw) { var o = _dc.Transform; _dc.Transform = Matrix3x2.CreateTranslation(x, y) * o; draw(); _dc.Transform = o; }
    void PebbleFill(Rect r, float k, int seed, ID2D1Brush b) { var g = Pebble(r.Width, r.Height, k, seed); At(r.Left, r.Top, () => _dc.FillGeometry(g, b)); } void PebbleRim(Rect r, float k, int seed, Color4 c, float a, float w = 1.2f) { var g = Pebble(r.Width, r.Height, k, seed); At(r.Left, r.Top, () => _dc.DrawGeometry(g, Br(c, a), w)); }

    /// <summary>A panel of glass with cat ears on its upper edge.</summary>
    void CatPanel(Rect r, float k, float inset, float ew, float eh, float a, float tint = .50f) {
        float tl = -.10f - .10f * _pulse - .30f * _twL * MathF.Sin(_time * 38), tr = .10f + .10f * _pulse + .30f * _twR * MathF.Sin(_time * 38); eh *= 1 + .05f * _pulse; using var g = Smooth(Outline(r, k, (int)r.Width, _wob * 1.15f, _drift, (r.Left + inset, ew, eh, tl), (r.Right - inset * 1.12f, ew * .96f, eh * 1.03f, tr)));
        Glass(g, new Rect(r.Left, r.Top - eh, r.Width, r.Height + eh), a, tint); EarAt(new(r.Left + inset, r.Top + 1), ew * .60f, eh * .66f, tl, Pink, a * .58f); EarAt(new(r.Right - inset * 1.12f, r.Top + 1), ew * .58f, eh * .68f, tr, Pink, a * .58f);
    }
    static readonly Vector2[] EarPts = { new(-.50f, 0), new(-.40f, .30f), new(-.27f, .62f), new(-.13f, .92f), new(0, 1.0f), new(.13f, .92f), new(.27f, .62f), new(.40f, .30f), new(.50f, 0), new(.26f, -.07f), new(-.26f, -.07f) };
    void EarAt(Vector2 b, float w, float h, float tilt, Color4 c, float a) { var p = new List<Vector2>(); foreach (var e in EarPts) p.Add(b + Turn(new Vector2(e.X * w, -e.Y * h), tilt)); using var g = Smooth(p); _dc.FillGeometry(g, Br(c, a)); }
    void Panel(float x, float y, float w, float h, float a) { var r = new Rect(x, y, w, h); using var g = Smooth(Outline(r, Math.Min(32, h / 2), (int)(w + h), Math.Min(_wob, h * .035f), _drift)); Glass(g, r, Math.Min(1, a)); }

    // ---- small things
    void Gloss(Rect r, float a) => Round(new Rect(r.Left + r.Height * .28f, r.Top + 2, Math.Max(2, r.Width - r.Height * .56f), r.Height * .34f), r.Height * .17f, White, a * .20f);
    /// <summary>A round button like a sweet: clear when it is off, in the colour of the scene when it is on. Returns the right edge.</summary>
    float Chip(string id, string t, float x, float y, float h, float a, bool on = false, float size = 15.5f, float lead = 0, Action<Vector2> dot = null, Color4? hue = null) {
        float w = Wide(t, size) + h * .92f + lead; var r = new Rect(x, y, w, h); bool hv = Over(r) && _act > .35f && id != ""; var c = hue ?? Gold; int seed = 0; foreach (char q in id) seed = seed * 31 + q; seed &= 1023; if (on) { PebbleFill(r, h / 2, seed, Br(c, a * .94f)); Gloss(r, a); } else { PebbleFill(r, h / 2, seed, Br(White, a * (hv ? .24f : .10f))); PebbleRim(r, h / 2, seed, White, a * (hv ? .42f : .15f), 1.1f); } dot?.Invoke(new Vector2(x + h * .46f + lead / 2 - 3, y + h / 2)); Say(t, x + h * .46f + lead, y - .5f, h, size, on ? Mix(Deep, Ink, .5f) : Pale, a * (on || hv ? 1 : .93f)); if (id != "") _hit.Add((r, id)); return x + w;
    }
    /// <summary>A paw: one big pad and four toes, which spread when the mouse is on it.</summary>
    void Paw(Vector2 c, float s, Color4 col, float a, float spread = 0, float turn = 0) { void E(float x, float y, float rx, float ry, float rot) { var p = c + Turn(new Vector2(x, y) * s, turn); var o = _dc.Transform; _dc.Transform = Matrix3x2.CreateRotation(rot + turn) * Matrix3x2.CreateTranslation(p) * o; _dc.FillEllipse(new Ellipse(Vector2.Zero, rx * s, ry * s), Br(col, a)); _dc.Transform = o; } float q = 1 + .14f * spread; E(0, .30f, .74f, .62f, 0); E(-.80f * q, -.30f * q, .25f, .33f, -.45f); E(-.31f * q, -.72f * q, .26f, .35f, -.12f); E(.31f * q, -.72f * q, .26f, .35f, .12f); E(.80f * q, -.30f * q, .25f, .33f, .45f); }
    float _blinkT = 3;
    /// <summary>One of the cats from the stage, small: it hops with the beat, looks happy while it is carried, and sleeps in the breaks.</summary>
    void Kitten(Vector2 c, float s, float a, bool awake, bool glad, float mouth = 0) {
        float hop = awake ? MathF.Abs(MathF.Sin(MathF.PI * _beat)) : 0, sq = awake ? .10f * _pulse : .10f + .03f * MathF.Sin(_time * 1.8f); c.Y -= hop * s * .34f; float rx = s * (1 + sq * .7f), ry = s * (.90f - sq); var body = new Color4(1f, .985f, .97f, 1); _dc.FillEllipse(new Ellipse(c + new Vector2(0, s * .16f), rx * 1.12f, ry * 1.10f), Br(Ink, a * .22f)); var eb = c + new Vector2(0, -ry * .52f); EarAt(eb + new Vector2(-rx * .52f, 0), s * .82f, s * .92f, -.32f - .15f * _pulse, body, a); EarAt(eb + new Vector2(rx * .52f, 0), s * .82f, s * .92f, .32f + .15f * _pulse, body, a); EarAt(eb + new Vector2(-rx * .54f, -s * .06f), s * .42f, s * .54f, -.32f, Pink, a); EarAt(eb + new Vector2(rx * .54f, -s * .06f), s * .42f, s * .54f, .32f, Pink, a);
        _dc.FillEllipse(new Ellipse(c, rx, ry), Br(body, a)); _dc.FillEllipse(new Ellipse(c + new Vector2(-rx * .62f, ry * .22f), s * .17f, s * .11f), Br(Pink, a * .85f)); _dc.FillEllipse(new Ellipse(c + new Vector2(rx * .62f, ry * .22f), s * .17f, s * .11f), Br(Pink, a * .85f)); var ink = new Color4(.10f, .08f, .12f, 1); _blinkT -= .016f; if (_blinkT < -.13f) _blinkT = 2 + 3 * (float)_rnd.NextDouble();
        void Bow(Vector2 p, float w, float h) { using var g = _f.CreatePathGeometry(); using (var k = g.Open()) { k.BeginFigure(p + new Vector2(-w, 0), FigureBegin.Hollow); k.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = p + new Vector2(0, h), Point2 = p + new Vector2(w, 0) }); k.EndFigure(FigureEnd.Open); k.Close(); } _dc.DrawGeometry(g, Br(ink, a), Math.Max(1.1f, s * .11f)); }
        for (int i = -1; i <= 1; i += 2) { var e = c + new Vector2(i * rx * .36f, -ry * .06f); if (glad) Bow(e + new Vector2(0, s * .05f), s * .15f, -s * .26f); else if (!awake || _blinkT < 0) Bow(e, s * .15f, s * .16f); else _dc.FillEllipse(new Ellipse(e, s * .115f, s * .165f), Br(ink, a)); if (mouth < .05f) Bow(c + new Vector2(i * s * .11f, ry * .26f), s * .11f, s * .17f); } if (mouth >= .05f) { var q = c + new Vector2(0, ry * .40f); float mr = s * (.10f + .07f * mouth), mh = s * (.07f + .17f * mouth); _dc.FillEllipse(new Ellipse(q, mr, mh), Br(new(.55f, .16f, .24f, 1), a)); _dc.FillEllipse(new Ellipse(q + new Vector2(0, mh * .45f), mr * .62f, mh * .42f), Br(Pink, a)); }
        if (!awake) for (int i = 0; i < 2; i++) { float k = (_time * .35f + i * .5f) % 1; Say("z", c.X + s * (.9f + .7f * k), c.Y - s * (1.2f + 1.5f * k) - 12, 24, 11 + 4 * i, Pale, a * MathF.Sin(k * MathF.PI)); }
    }
    float _beat;
    /// <summary>The colours of a scene as a little marble.</summary>
    void Marble(int w, Vector2 c, float r, float a) { var o = Stage.Worlds[w]; _dc.FillEllipse(new Ellipse(c, r, r), Br(C(Vector3.Lerp(Disp(o.Hor) * .62f, Disp(o.A), .35f)), a)); _dc.FillEllipse(new Ellipse(c + new Vector2(r * .18f, r * .30f), r * .62f, r * .56f), Br(C(Disp(o.A)), a * .85f)); _dc.FillEllipse(new Ellipse(c + new Vector2(r * .34f, r * .46f), r * .30f, r * .26f), Br(C(Disp(o.B)), a * .9f)); _dc.FillEllipse(new Ellipse(c + new Vector2(-r * .34f, -r * .38f), r * .24f, r * .18f), Br(White, a * .85f)); }
    /// <summary>The cover with round corners.</summary>
    void Cover(Rect r, float k, float a) { if (_art == null) return; _artBr ??= _dc.CreateBitmapBrush(_art, new BitmapBrushProperties1 { ExtendModeX = ExtendMode.Clamp, ExtendModeY = ExtendMode.Clamp, InterpolationMode = Vortice.Direct2D1.InterpolationMode.HighQualityCubic }, null); _artBr.Transform = Matrix3x2.CreateScale(r.Width / _art.PixelSize.Width, r.Height / _art.PixelSize.Height) * Matrix3x2.CreateTranslation(r.Left, r.Top); _artBr.Opacity = a; Pour(r, k, 7, _artBr, a); }
    /// <summary>The cover, or a note where the song has none.</summary>
    void Thumb(Rect r, float k, float a) { if (_art != null) { Cover(r, k, a); return; } PebbleFill(r, k, 7, Br(Gold, a * .22f)); PebbleRim(r, k, 7, White, a * .4f, 1.6f); SayMid("♪", new Rect(r.Left, r.Top - r.Height * .02f, r.Width, r.Height), r.Height * .49f, Gold, a); }
    /// <summary>Fills a pebble with a picture whose brush is placed in the coordinates of the page.</summary>
    void Pour(Rect r, float k, int seed, ID2D1BitmapBrush1 b, float a) { var g = Pebble(r.Width, r.Height, k, seed); b.Transform = b.Transform * Matrix3x2.CreateTranslation(-r.Left, -r.Top); At(r.Left, r.Top, () => { _dc.FillGeometry(g, b); _dc.DrawGeometry(g, Br(White, a * .55f), 2); }); }
}
