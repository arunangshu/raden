using System.Numerics;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;
namespace Raden;

/// <summary>The light of the mouse pointer in the picture: a soft glow in the colour of the scene, a ring that runs outwards on the beat, and some sparks when the music is strong. The pointer itself belongs to Windows.</summary>
public sealed partial class Hud {
    struct Spark { public Vector2 At, V; public float Age, Life, Turn, Size; public int Kind; }
    Vector2 _tipAt, _tipMid; float _lit, _lamp, _lampOver = 1, _tipR = 24, _ringT = 9, _ringK; bool _tipOn; Vector2 _ringAt; readonly List<Spark> _sparks = new(); ID2D1RadialGradientBrush _lampBr; Color4 _lampC; ID2D1Bitmap1 _hand; byte[] _handOf; float _handK = 1; System.Drawing.PointF _handHot; bool _handAlways;
    /// <summary>Pixels of the picture for one unit.</summary>
    public float Scale => _s;
    /// <summary>The colour of the scene, for the light of the pointer.</summary>
    public System.Drawing.Color Tint => System.Drawing.Color.FromArgb((int)(Math.Clamp(_acc.X, 0, 1) * 255), (int)(Math.Clamp(_acc.Y, 0, 1) * 255), (int)(Math.Clamp(_acc.Z, 0, 1) * 255));
    /// <summary>Where the pointer is, in pixels of the picture, how far its middle lies from there, and how brightly it glows.</summary>
    public void Point(float x, float y, float mx, float my, float r, float lit, bool on) { _tipR = Math.Clamp(r / _s, 10, 90); _tipAt = new Vector2(x, y) / _s; _tipMid = new Vector2(mx, my) / _s; _lit = lit; _tipOn = on; }
    /// <summary>A beat has come; k is its strength.</summary>
    public void Beat_(float k) {
        if (!_tipOn || k < .10f) return; _ringT = 0; _ringK = k; _ringAt = _tipAt + _tipMid; if (k < .42f || _sparks.Count > 40) return; int n = 2 + (int)(4 * (k - .42f)); for (int i = 0; i < n; i++) { float an = -MathF.PI / 2 + ((float)_rnd.NextDouble() - .5f) * 4.6f; _sparks.Add(new Spark { At = _ringAt + new Vector2(MathF.Cos(an), MathF.Sin(an)) * _tipR * .9f, V = new Vector2(MathF.Cos(an), MathF.Sin(an)) * _tipR * (2.2f + 2.6f * (float)_rnd.NextDouble()), Life = .55f + .45f * (float)_rnd.NextDouble(), Turn = ((float)_rnd.NextDouble() - .5f) * 1.2f, Size = _tipR * (.11f + .07f * (float)_rnd.NextDouble()), Kind = _rnd.Next(3) }); }
    }
    void Lamp(HudModel m) {
        _lamp = Ap(_lamp, _tipOn ? 1 : 0, m.Dt * 9); _ringT += m.Dt; if (_lamp < .01f) { _sparks.Clear(); return; } var c = _tipAt + _tipMid; bool over = false; for (int i = _hit.Count - 1; i >= 0 && !over; i--) { var (r, id) = _hit[i]; over = id is not ("oout" or "kout" or "gout" or "upout" or "sout" or "nout") && _tipAt.X >= r.Left && _tipAt.X <= r.Right && _tipAt.Y >= r.Top && _tipAt.Y <= r.Bottom; } _lampOver = Ap(_lampOver, over ? .55f : 1, m.Dt * 9); // what stands on a button must stay easy to read
        float a = _lamp * _lampOver, size = _tipR * (2.0f + 1.5f * _lit); var glow = Mix(Gold, White, .22f); if (_lampBr == null || Math.Abs(_lampC.R - Gold.R) + Math.Abs(_lampC.G - Gold.G) + Math.Abs(_lampC.B - Gold.B) > .008f) { _lampBr?.Dispose(); _lampC = Gold; Color4 G(float k) => new(glow.R, glow.G, glow.B, k); using var st = _dc.CreateGradientStopCollection(new[] { new GradientStop(0, G(.78f)), new GradientStop(.30f, G(.66f)), new GradientStop(.50f, G(.34f)), new GradientStop(.74f, G(.09f)), new GradientStop(1, G(0)) }); _lampBr = _dc.CreateRadialGradientBrush(new RadialGradientBrushProperties { Center = Vector2.Zero, RadiusX = 1, RadiusY = 1 }, st); }
        _lampBr.Transform = Matrix3x2.CreateScale(size) * Matrix3x2.CreateTranslation(c); _lampBr.Opacity = Math.Clamp(a * (.14f + 1.0f * _lit), 0, 1); _dc.FillEllipse(new Ellipse(c, size, size), _lampBr);
        if (_ringT < .62f) { float k = _ringT / .62f, e = 1 - (1 - k) * (1 - k); _dc.DrawEllipse(new Ellipse(Vector2.Lerp(_ringAt, c, .7f), _tipR * (.9f + 2.0f * e * (.6f + .4f * _ringK)), _tipR * (.9f + 2.0f * e * (.6f + .4f * _ringK))), Br(Mix(Gold, White, .5f), a * .80f * _ringK * (1 - k) * (1 - k)), _tipR * (.03f + .09f * (1 - k))); }
        for (int i = _sparks.Count - 1; i >= 0; i--) { var p = _sparks[i]; p.Age += m.Dt; if (p.Age > p.Life) { _sparks.RemoveAt(i); continue; } p.V *= MathF.Exp(-m.Dt * 2.6f); p.V.Y -= 14 * m.Dt; p.At += p.V * m.Dt; _sparks[i] = p; float k = p.Age / p.Life, pa = a * Math.Min(1, k * 8) * (1 - k); var col = Mix(p.Kind == 1 ? Pink : p.Kind == 2 ? C(_sec) : Gold, White, .45f); if (p.Kind == 1) Paw(p.At, p.Size * 1.5f, col, pa, 0, p.Turn); else Glint(p.At, p.Size * 1.9f, col, pa, p.Turn + k); }
    }
    /// <summary>A small star with four soft points.</summary>
    void Glint(Vector2 c, float s, Color4 col, float a, float turn) { using var g = _f.CreatePathGeometry(); using (var k = g.Open()) { Vector2 P(int i, float r) => c + Turn(new Vector2(0, -r * s), turn + i * MathF.PI / 4); k.BeginFigure(P(0, 1), FigureBegin.Filled); for (int i = 1; i <= 4; i++) k.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = P(i * 2 - 1, .16f), Point2 = P(i * 2, 1) }); k.EndFigure(FigureEnd.Closed); k.Close(); } _dc.FillGeometry(g, Br(col, a)); }

    /// <summary>The picture of the paw that holds a box: the pointer of Windows is ahead of every picture, and the box would seem to trail behind it. <paramref name="scale"/>: pixels of the picture for one of the screen.</summary>
    public void SetHand(object hand, float scale, bool always) {
        _handAlways = always; if (hand is not Paws.One o) { _handOf = null; return; } _handK = scale; _handHot = o.Hot; if (_handOf == o.Px) return; if (_hand != null && _hand.PixelSize.Width != o.D) { _hand.Dispose(); _hand = null; }
        unsafe { fixed (byte* p = o.Px) { if (_hand == null) _hand = _dc.CreateBitmap(new SizeI(o.D, o.D), (nint)p, (uint)o.D * 4, new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied))); else _hand.CopyFromMemory((nint)p, (uint)o.D * 4); } } _handOf = o.Px;
    }
    void Fist() {
        if (_hand == null || _handOf == null) return; void At(Vector2 c) { float k = _handK / _s, d = _hand.PixelSize.Width * k; var o = c - new Vector2(_handHot.X, _handHot.Y) * k; _dc.DrawBitmap(_hand, new Vortice.RawRectF(o.X, o.Y, o.X + d, o.Y + d), 1, BitmapInterpolationMode.Linear, null); }
        foreach (var s in _springs.Values) if (s.Held) { At(s.Grip + s.Off); return; } if (_handAlways) At(_tipAt);
    }
}
