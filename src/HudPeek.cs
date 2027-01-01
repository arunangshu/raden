using System.Numerics;
using Raden.Net;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

/// <summary>A search result that is heard before it is downloaded: its row opens, the cat walks along a line that shows which parts are played again most, and the picture follows.</summary>
public sealed partial class Hud {
    const float RowX = 40; readonly Dictionary<int, float> _gro = new(); Findings _groF; float _groH; Rect _peekR; readonly Dictionary<(Peek, int), (ID2D1Bitmap1 b, ID2D1BitmapBrush1 br)> _sheet = new(); Peek _stK; int _stRow = -1; (int page, int w, int h, int col, int row) _stN, _stO; float _stT = 9, _stA;
    public float PeekAt(float px) => Math.Clamp((px / _s - _peekR.Left) / Math.Max(1, _peekR.Width), 0, 1);
    float Grown(int i) => _gro.TryGetValue(i, out float v) ? v * v * (3 - 2 * v) : 0;
    /// <summary>How much lower a row lies because rows above it are open.</summary>
    float Lower(int i) { float o = 0; foreach (var j in _gro.Keys) if (j < i) o += Grown(j) * RowX * Math.Clamp(j - _rowS + 1, 0, 1); return o; }
    /// <summary>Opens the row that is heard and closes the others. Returns how much higher the list is for it.</summary>
    float Grow(GetBox g, int seen, float dt) {
        if (!ReferenceEquals(_groF, g.F)) { _groF = g.F; _gro.Clear(); _stRow = -1; _stA = 0; } if (g.Heard >= 0 && !_gro.ContainsKey(g.Heard)) _gro[g.Heard] = 0; float o = 0; foreach (var j in _gro.Keys.ToArray()) { float to = j == g.Heard ? 1 : 0, v = _gro[j]; v = to > v ? Math.Min(1, v + dt * 4.2f) : to < v ? Math.Max(0, v - dt * 4.2f) : v; if (v <= 0 && to == 0) { _gro.Remove(j); continue; } _gro[j] = v; o += Grown(j) * RowX * Math.Clamp(j - _rowS + 1, 0, 1) * Math.Clamp(_rowS + seen - j, 0, 1); } return o;
    }
    void DropSheets() { foreach (var q in _sheet.Values) { q.br.Dispose(); q.b.Dispose(); } _sheet.Clear(); _stK = null; _stRow = -1; _stA = 0; }

    /// <summary>The still of the place that is heard, over the picture of the row. Before somebody presses play there is only that picture.</summary>
    void Stills(GetBox g, int i, Rect tr, float a, float dt) {
        bool on = g.Heard == i && g.Voice is { Begun: true } && g.Now != null; if (on) { if (!ReferenceEquals(_stK, g.Now)) { DropSheets(); _stK = g.Now; } _stRow = i; if (g.Now.Still(g.PeekScrub >= 0 ? g.PeekScrub : g.Voice.Position, g.Ff, default) is { } s) { var now = (s.page, s.w, s.h, s.col, s.row); if (!_sheet.ContainsKey((_stK, s.page))) { ID2D1Bitmap1 b; unsafe { fixed (byte* q = s.px) b = _dc.CreateBitmap(new SizeI(s.w, s.h), (nint)q, (uint)s.w * 4, new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Ignore), 96, 96, BitmapOptions.None)); } _sheet[(_stK, s.page)] = (b, _dc.CreateBitmapBrush(b, new BitmapBrushProperties1 { ExtendModeX = ExtendMode.Clamp, ExtendModeY = ExtendMode.Clamp, InterpolationMode = Vortice.Direct2D1.InterpolationMode.HighQualityCubic }, null)); } if (now != _stN) { _stO = _stA > .01f ? _stN : now; _stN = now; _stT = 0; } } else on = _stA > .01f; }
        if (i != _stRow || _stK == null) return; _stA = Ap(_stA, on ? 1 : 0, dt * 9); _stT += dt; if (_stA < .01f) return; float f = Math.Clamp(_stT / (g.PeekScrub >= 0 ? .08f : .35f), 0, 1); if (f < 1) Tile(_stO, tr, i, a * _stA); Tile(_stN, tr, i, a * _stA * (_stO == _stN ? 1 : f)); PebbleRim(tr, 13, 50 + i % 9, White, a * _stA * .55f, 2);
    }
    void Tile((int page, int w, int h, int col, int row) t, Rect r, int i, float a) { if (a < .01f || t.w == 0 || !_sheet.TryGetValue((_stK, t.page), out var q)) return; float tw = t.w / (float)_stK.Cols, th = _stK.TileH, k = Math.Max(r.Width / tw, r.Height / th) * 1.07f; q.br.Transform = Matrix3x2.CreateScale(k) * Matrix3x2.CreateTranslation(r.Width / 2 - (t.col + .5f) * tw * k, r.Height / 2 - (t.row + .5f) * th * k); q.br.Opacity = a; PebbleFill(r, 13, 50 + i % 9, q.br); }

    /// <summary>The button on the picture of a row. It shows itself when the mouse comes near; while the sound is on its way, a ring of dots turns around it.</summary>
    void PeekButton(GetBox g, int i, Rect tr, bool near, float a) {
        bool mine = g.Heard == i && g.PeekError == null, on = mine && g.Voice is { Waiting: false }, wait = mine && !on, over = near && Over(tr); float al = a * (wait || over ? 1 : near && !mine ? .88f : 0); if (al < .01f) return; var c = new Vector2(tr.Left + tr.Width / 2, tr.Top + tr.Height / 2); float d = 31 + 5 * Grown(i); var r = new Rect(c.X - d / 2, c.Y - d / 2, d, d); _dc.FillEllipse(new Ellipse(c + new Vector2(0, 1.5f), d / 2 + 3, d / 2 + 3), Br(Ink, al * .30f)); PebbleFill(r, d / 2, 33, Br(over ? Mix(Pink, White, .18f) : Mix(Deep, Ink, .35f), al * (over ? .97f : .80f))); if (over) Gloss(r, al * .9f);
        var col = over ? PawInk : White; if (mine) { Round(new Rect(c.X - 5.6f, c.Y - 6.2f, 4.1f, 12.4f), 2, col, al); Round(new Rect(c.X + 1.5f, c.Y - 6.2f, 4.1f, 12.4f), 2, col, al); } else { using var t = Tri(c + new Vector2(0, 0), .92f, 1); _dc.FillGeometry(t, Br(col, al)); }
        if (wait) for (int q = 0; q < 10; q++) { float an = q / 10f * MathF.Tau, age = ((_time * 1.1f - q / 10f) % 1 + 1) % 1; var e = new Ellipse(c + new Vector2(MathF.Cos(an), MathF.Sin(an)) * (d / 2 + 5.5f), 3.4f, 3.4f); _dc.FillEllipse(e, Br(Ink, al * .40f)); e.RadiusX = e.RadiusY = 2.5f; _dc.FillEllipse(e, Br(Mix(Gold, White, .45f), al * (.25f + .75f * MathF.Exp(-age * 2.6f)))); }
    }
    void Heart(Vector2 c, float k, float a) { Vector2 V(float x, float y) => c + new Vector2(x, y) * k; using var g = _f.CreatePathGeometry(); using (var s = g.Open()) { void B(Vector2 p, Vector2 q, Vector2 e) => s.AddBezier(new BezierSegment { Point1 = p, Point2 = q, Point3 = e }); s.BeginFigure(V(0, .86f), FigureBegin.Filled); B(V(-.42f, .56f), V(-1, .18f), V(-1, -.34f)); B(V(-1, -.92f), V(-.28f, -1), V(0, -.44f)); B(V(.28f, -1), V(1, -.92f), V(1, -.34f)); B(V(1, .18f), V(.42f, .56f), V(0, .86f)); s.EndFigure(FigureEnd.Closed); s.Close(); } _soft ??= _f.CreateStrokeStyle(new StrokeStyleProperties { StartCap = CapStyle.Round, EndCap = CapStyle.Round, LineJoin = LineJoin.Round }); _dc.DrawGeometry(g, Br(Ink, a * .45f), k * .95f, _soft); _dc.FillGeometry(g, Br(Pink, a)); _dc.DrawGeometry(g, Br(Pink, a), k * .36f, _soft); }

    /// <summary>The third line of the open row, from x to right: the way of the cat, what happens at the moment, or what went wrong.</summary>
    void PeekLine(GetBox g, int i, float x, float right, float ty, float a, bool near) {
        float k = Grown(i), al = a * Math.Clamp(k * 1.6f - .6f, 0, 1); if (al < .01f || g.Heard != i) return; float mid = ty + 80;
        if (g.PeekError is { } e) { bool auth = e.Kind == "auth"; string t = auth ? Cookies.Has ? "Renew the sign-in" : "Add a sign-in" : "Try again"; float w = Wide(t, 14) + 28 * .92f; Line(e.Message, x, mid - 14, right - w - x - 12, 28, 14, Pale, al, 500); Chip(auth ? "gpsign" : "gp" + i, t, right - w, mid - 14, 28, al, true, 14); return; }
        if (g.Voice is not { } v || g.Now is not { } q) { string t = g.PeekP > 0 ? $"{g.PeekSays}  {g.PeekP * 100:0} %" : g.PeekSays + new string('.', 1 + (int)(_time * 2.2f) % 3); Line(t, x, mid - 14, right - x, 28, 14, Pale, al * .9f, 500); return; }
        double len = Math.Max(1, q.Length), pos = g.PeekScrub >= 0 ? g.PeekScrub : v.Position; float wt = Wide(len >= 3600 ? "0:00:00" : len >= 600 ? "00:00" : "0:00", 15.5f), w0 = right - wt - 18 - x; _peekR = new Rect(x + 4, mid - 15, w0 - 4, 30); x = _peekR.Left; w0 = _peekR.Width; float head = (float)Math.Clamp(pos / len, 0, 1) * w0; bool ov = near && Over(_peekR) && g.PeekScrub < 0; int n = Math.Max(20, (int)(w0 / 5.4f)); float dx = w0 / n;
        for (int b = 0; b < n; b++) { float bx = (b + .5f) * dx, h = 2.4f + .9f * Rnd(b, 3); if (q.Replay is { } rp) { float at = (b + .5f) / n * rp.Length - .5f; int i0 = Math.Clamp((int)at, 0, rp.Length - 1), i1 = Math.Min(rp.Length - 1, i0 + 1); float y = rp[i0] + (rp[i1] - rp[i0]) * Math.Clamp(at - i0, 0, 1); h = 1.6f + 9.6f * Math.Clamp(y, 0, 1) * (.93f + .1f * Rnd(b, 3)); } float done = Math.Clamp((head - bx) / 4 + .5f, 0, 1), by = MathF.Exp(-MathF.Pow((head - bx) / 11, 2)); h *= 1 - .5f * by; Round(new Rect(x + bx - 1.45f, mid - h, 2.9f, h * 2), 1.45f, Mix(Pale, Mix(Gold, C(_sec), bx / w0), done), al * (done + (1 - done) * (ov ? .58f : .42f))); }
        if (q.Hot >= 0) { float hx = x + (float)(q.Hot / len) * w0; var hr = new Rect(hx - 10, mid - 27, 20, 17); bool hh = near && Over(hr); Heart(new(hx, mid - 18), (hh ? 6.4f : 5.2f) * (1 + .10f * _pulse), al); _hit.Add((new Rect(x - 6, mid - 14, w0 + 12, 29), "gline")); _hit.Add((hr, "gheart")); } else _hit.Add((new Rect(x - 6, mid - 16, w0 + 12, 32), "gline"));
        double say = pos; if (ov) { say = Math.Clamp((_mouse.X - x) / w0, 0, 1) * len; Round(new Rect(_mouse.X - 1, mid - 13, 2, 26), 1, White, al * .8f); } Kitten(new(x + head, mid + .5f), 9.5f, al, !v.Waiting, g.PeekScrub >= 0); string s = Clock(say); Say(s, right - Wide(s, 15.5f), mid - 14, 28, 15.5f, ov || g.PeekScrub >= 0 ? Gold : Pale, al);
    }
}
