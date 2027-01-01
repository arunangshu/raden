using System.Numerics;
using Raden.Audio;
using Vortice.Direct2D1;
using Vortice.Mathematics;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

/// <summary>What a guitar can do and a piano cannot: tones that are bent or slid draw a line that bends with them, and the more the amplifier distorts, the more jagged and hot the line becomes.</summary>
public sealed partial class Hud {
    static readonly Color4 Hot = new(1f, .42f, .20f, 1);
    /// <summary>How rough a tone looks: below a third of distortion it is clean.</summary>
    static float Teeth(float grit) => Math.Clamp((grit - .30f) / .55f, 0, 1);

    /// <summary>An eye with lashes: open, or closed and at rest.</summary>
    void EyeAt(Vector2 c, float s, bool open, Color4 col, float a, Color4 hue) {
        if (a < .01f) return; using var g = _f.CreatePathGeometry(); using (var k = g.Open()) { k.BeginFigure(c + new Vector2(-s, 0), open ? FigureBegin.Filled : FigureBegin.Hollow); if (open) k.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = c + new Vector2(0, -s * 1.35f), Point2 = c + new Vector2(s, 0) }); k.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = c + new Vector2(0, s * (open ? 1.35f : 1.1f)), Point2 = c + new Vector2(open ? -s : s, 0) }); k.EndFigure(open ? FigureEnd.Closed : FigureEnd.Open); k.Close(); }
        float w = Math.Max(1.4f, s * .17f); if (open) { _dc.FillGeometry(g, Br(White, a * .92f)); _dc.DrawGeometry(g, Br(col, a), w, Soft); _dc.FillEllipse(new Ellipse(c, s * .42f, s * .46f), Br(Mix(col, hue, .25f), a)); _dc.FillEllipse(new Ellipse(c + new Vector2(s * .14f, -s * .16f), s * .14f, s * .14f), Br(White, a)); for (int i = -1; i <= 1; i++) Ln(c.X + i * s * .52f, c.Y - s * (i == 0 ? .74f : .56f), c.X + i * s * .74f, c.Y - s * (i == 0 ? 1.10f : .88f), col, a, w * .85f); }
        else { _dc.DrawGeometry(g, Br(col, a), w, Soft); for (int i = -1; i <= 1; i++) Ln(c.X + i * s * .50f, c.Y + s * (i == 0 ? .58f : .46f), c.X + i * s * .70f, c.Y + s * (i == 0 ? .98f : .82f), col, a, w * .85f); }
    }

    /// <summary>A shape that is only moved from picture to picture is kept on the graphics card: with hundreds of notes in view, drawing them anew would take longer than all the rest.</summary>
    sealed class Kept_ { public ID2D1GeometryRealization A, B; public float G; public double Seen; public void Drop() { A?.Dispose(); B?.Dispose(); } }
    readonly Dictionary<(int, long, int, int, int, int, int, int), Kept_> _kept = new(); ID2D1DeviceContext1 _dc1; bool _dcAsked; double _sweep;
    bool CanKeep { get { if (!_dcAsked) { _dcAsked = true; _dc1 = _dc.QueryInterfaceOrNull<ID2D1DeviceContext1>(); } return _dc1 != null; } }
    void DropKept() { foreach (var k in _kept.Values) k.Drop(); _kept.Clear(); _dc1?.Dispose(); _dc1 = null; }
    void SweepKept() { if (_time < _sweep && _sweep - _time < 3) return; _sweep = _time + 2; foreach (var (k, v) in _kept.Where(k => Math.Abs(_time - k.Value.Seen) > 1.5).ToArray()) { v.Drop(); _kept.Remove(k); } }
    static int Id(Part p, in PNote q) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(p) * 31 + (q.Way == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(q.Way)); ID2D1PathGeometry Path_(List<Vector2> p, Vector2 o, bool fill) { var g = _f.CreatePathGeometry(); using var s = g.Open(); s.BeginFigure(p[0] - o, fill ? FigureBegin.Filled : FigureBegin.Hollow); for (int i = 1; i < p.Count; i++) s.AddLine(p[i] - o); s.EndFigure(fill ? FigureEnd.Closed : FigureEnd.Open); s.Close(); return g; }
    float Fine_ => .22f / Math.Max(.3f, _s);

    /// <summary>The line of a held tone from one place to another. False when it is straight and clean: then the usual dashes say it better.</summary>
    bool Squiggle(Part p, PNote q, float u, float v, float y, double pos, float px, float x0, float half, float tall, Color4 c, float a, float w, bool cur, bool still = true) {
        if (!p.Fretted || v - u < 2 || !CanKeep) return false; float nx = x0 + (float)(q.On - pos) * px, from = still ? u : Math.Min(u, nx); /* one that waits at the edge is a longer line of which the beginning is not seen */ double T(float x) => pos + (x - x0) / px; float g = Teeth(p.Grit(T((from + v) / 2))); bool moves = q.Way is { Most: > .3f }; if (g < .04f && !moves) return false;
        var key = (Id(p, q), (long)(q.On * 1000), q.Pitch, (int)MathF.Round((from - nx) * 2), (int)MathF.Round((v - nx) * 2), (int)MathF.Round(px * 8), (moves ? (int)MathF.Round(half * 8) * 1000 : 0) + (int)MathF.Round(tall * 8), (int)MathF.Round(w * 20) + (p.Knows(q.Off) ? 1000 : 0) + (int)(_s * 50) * 4000); SweepKept();
        if (!_kept.TryGetValue(key, out var z)) {
            const float Step = 3.6f; double dt = Step / px; long k0 = (long)Math.Ceiling(T(from) / dt), k1 = (long)Math.Floor(T(v) / dt); var l = new List<Vector2>(); void Add(float x, int s) { double t = T(x); float b = moves ? Math.Clamp(q.Bend(t), -6, 6) : 0; l.Add(new(x - nx, Teeth(p.Grit(t)) * tall * s - Math.Clamp(b * half, -half * 6, half * 6))); }
            Add(from, 0); for (long k = k0; k <= k1 && k - k0 < 1500; k++) Add(x0 + (float)(k * dt - pos) * px, (k & 1) == 0 ? 1 : -1); Add(v, 0); z = new Kept_ { G = g }; using (var path = Path_(l, default, false)) { z.A = _dc1.CreateStrokedGeometryRealization(path, Fine_, w, Soft); if (g > .3f) z.B = _dc1.CreateStrokedGeometryRealization(path, Fine_, w + tall * 1.5f, Soft); } _kept[key] = z; }
        z.Seen = _time; var was = _dc.Transform; var hot = Mix(c, Hot, .55f * z.G);
        void Show(float l, float r, bool done) { bool clip = l > -1e5f || r < 1e5f; if (clip) _dc.PushAxisAlignedClip(new Vortice.RawRectF(Math.Max(l, -9999), y - 200, Math.Min(r, 99999), y + 200), AntialiasMode.Aliased); _dc.Transform = Matrix3x2.CreateTranslation(nx, y) * was; if (z.B != null) _dc1.DrawGeometryRealization(z.B, Br(Hot, a * (done ? .22f : .15f) * z.G)); _dc1.DrawGeometryRealization(z.A, done ? Br(White, a) : Br(hot, a * (cur ? .9f : .85f))); _dc.Transform = was; if (clip) _dc.PopAxisAlignedClip(); }
        float l0 = still ? -1e6f : u; if (cur && u < x0) { Show(l0, v <= x0 ? 1e6f : x0, true); if (v > x0) Show(x0, 1e6f, false); } else Show(l0, 1e6f, false); return true;
    }
    /// <summary>The note a tied one comes from, or -1.</summary>
    static int Before(PNote[] n, int i) { if (!n[i].Tied) return -1; int b = -1; double near = .09; for (int j = i - 1; j >= 0 && j > i - 24; j--) { int d = Math.Abs(n[j].Pitch - n[i].Pitch); double gap = Math.Abs(n[j].Off - n[i].On); if (d is >= 1 and <= 12 && gap < near && n[j].On < n[i].On - .03) { near = gap; b = j; } } return b; }
    /// <summary>The line that leads from one letter to the next without a new stroke.</summary>
    void Lead(float x1, float y1, float x2, float y2, bool up, Color4 c, float a, float w) {
        if (a < .02f || x2 - x1 < 1) return; using var g = _f.CreatePathGeometry(); using (var s = g.Open()) { s.BeginFigure(new(x1, y1), FigureBegin.Hollow); if (Math.Abs(y2 - y1) < 3) s.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = new((x1 + x2) / 2, y1 + (up ? -9 : 9)), Point2 = new(x2, y2) }); else { float m = (x1 + x2) / 2; s.AddBezier(new BezierSegment { Point1 = new(m, y1), Point2 = new(m, y2), Point3 = new(x2, y2) }); } s.EndFigure(FigureEnd.Open); s.Close(); } _dc.DrawGeometry(g, Br(c, a), w, Soft);
    }

    readonly Dictionary<Part, (int v, int n)> _need = new();
    /// <summary>How many tones this part usually strikes at once: so many lines its notes need.</summary>
    int Need(Part p) {
        if (_need.TryGetValue(p, out var h) && (h.v == p.Version || p.Version - h.v < 40 && h.n > 1)) return h.n; var c = new int[12]; int all = 0; lock (p.Notes) { var n = p.Notes; for (int i = 0; i < n.Count;) { double on = n[i].On; int g = 0; while (i < n.Count && n[i].On - on < .04) { g++; i++; } c[Math.Min(11, g)]++; all++; } } int k = 11, over = 0; while (k > 1 && (over += c[k]) < all * .06) k--; if (_need.Count > 60) _need.Clear(); k = Math.Clamp(k, 2, 7); _need[p] = (p.Version, k); return k;
    }

    // ---- on the neck of the guitar
    /// <summary>A note on its way that leans towards where its tone goes, with an edge as rough as the sound.</summary>
    void Ribbon(Part p, PNote q, float top, float bottom, float y0, double pos, float px, Func<float, float> at, float wide, Color4 c, float a) {
        if (bottom - top < 2 || a < .01f) return; float ny = y0 - (float)(q.On - pos) * px, end = top; bool keep = CanKeep && end < ny - 2; (int, long, int, int, int, int, int, int) key = default; if (keep) { key = (Id(p, q) ^ 0x5a5a, (long)(q.On * 1000), q.Pitch, 0, q.Way == null ? 0 : (int)MathF.Round(at(2) - at(0)), (int)MathF.Round(px * 8), (int)MathF.Round(wide * 2), (int)(_s * 50) * 2 + (p.Knows(q.Off) ? 1 : 0)); SweepKept(); if (!_kept.TryGetValue(key, out var z) && p.Knows(q.Off)) { z = Whole(); if (z != null) _kept[key] = z; } if (z != null) { z.Seen = _time; _dc.PushAxisAlignedClip(new Vortice.RawRectF(-2000, top, 9000, bottom), AntialiasMode.PerPrimitive); var was = _dc.Transform; _dc.Transform = Matrix3x2.CreateTranslation(at(0), ny) * was; var h0 = Mix(c, Hot, .42f * z.G); _dc1.DrawGeometryRealization(z.A, Shade(-(float)(q.Off - q.On) * px, (float)(q.Off - q.On) * px, Mix(h0, White, .10f), Mix(h0, White, .34f), a)); _dc1.DrawGeometryRealization(z.B, Br(Mix(White, Hot, .35f * z.G), a * .5f)); _dc.Transform = was; _dc.PopAxisAlignedClip(); return; } }
        Kept_ Whole() { var l = new List<Vector2>(); var r = new List<Vector2>(); float peak = 0, len = (float)(q.Off - q.On) * px - 2; if (len < 2) return null; float mid = at(0); void Add(double t, int s) { float g = Teeth(p.Grit(t)), x = (q.Way == null ? 0 : at(q.Bend(t)) - mid) + g * Math.Min(3.4f, wide * .15f) * s, h = wide / 2 - g * Math.Min(2, wide * .09f), yy = -(float)(t - q.On) * px; peak = Math.Max(peak, g); l.Add(new(x - h, yy)); r.Add(new(x + h, yy)); } double dt = 5 / px, to = q.On + len / px; Add(q.On, 0); for (long k = (long)Math.Ceiling(q.On / dt), k0 = k; k * dt < to && k - k0 < 900; k++) Add(k * dt, (k & 1) == 0 ? 1 : -1); Add(to, 0); r.Reverse(); l.AddRange(r); using var g0 = Path_(l, default, true); return new() { G = peak, A = _dc1.CreateFilledGeometryRealization(g0, Fine_), B = _dc1.CreateStrokedGeometryRealization(g0, Fine_, 1, Soft) }; }
        var l = new List<Vector2>(); var r = new List<Vector2>(); const float Step = 5; double dt = Step / px; double T(float y) => pos + (y0 - y) / px; float peak = 0; void Add(float y, int s) { double t = T(y); float g = Teeth(p.Grit(t)), x = at(q.Bend(t)) + g * Math.Min(3.4f, wide * .15f) * s, h = wide / 2 - g * Math.Min(2, wide * .09f); peak = Math.Max(peak, g); l.Add(new(x - h, y)); r.Add(new(x + h, y)); }
        Add(bottom, 0); long k0 = (long)Math.Ceiling(T(bottom) / dt), k1 = (long)Math.Floor(T(top) / dt); for (long k = k0; k <= k1 && k - k0 < 500; k++) Add(y0 - (float)(k * dt - pos) * px, (k & 1) == 0 ? 1 : -1); Add(top, 0); using var f = _f.CreatePathGeometry(); using (var s = f.Open()) { s.BeginFigure(l[0], FigureBegin.Filled); for (int i = 1; i < l.Count; i++) s.AddLine(l[i]); for (int i = r.Count - 1; i >= 0; i--) s.AddLine(r[i]); s.EndFigure(FigureEnd.Closed); s.Close(); }
        var hot = Mix(c, Hot, .42f * peak); _dc.FillGeometry(f, Shade(top, bottom - top, Mix(hot, White, .10f), Mix(hot, White, .34f), a)); _dc.DrawGeometry(f, Br(Mix(White, Hot, .35f * peak), a * .5f), 1, Soft);
    }
}
