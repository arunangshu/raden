using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace Raden;

/// <summary>The forms of the mouse. Fall and Rise are the two slanting arrows, None is no pointer at all.</summary>
public enum Tip { Arrow, Hand, Press, Open, Shut, Text, Wide, Tall, Fall, Rise, Move, Wait, No, None }

/// <summary>
/// The mouse pointers of Raden, all of the same cat: white fur with a dark line around it, so that they can be seen on every scene, and pink beans.
/// The light around them is part of the pointer and not of the picture, so it never trails behind the hand. There are some steps of it, drawn when they are first needed.
/// </summary>
static class Paws {
    [DllImport("user32.dll")] static extern bool GetIconInfo(nint icon, out Info i); [DllImport("user32.dll")] static extern nint CreateIconIndirect(in Info i); [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon); [DllImport("gdi32.dll")] static extern bool DeleteObject(nint o);
    [DllImport("user32.dll")] static extern nint SetCursor(nint c); [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p); [DllImport("user32.dll")] static extern nint WindowFromPoint(Point p);
    public static void Show(nint h) => SetCursor(h); /// <summary>Is the mouse over this window, and not over another one in front of it?</summary>
    public static bool Over(nint window) => GetCursorPos(out var p) && WindowFromPoint(p) == window;
    [StructLayout(LayoutKind.Sequential)] struct Info { public int Icon, X, Y; public nint Mask, Color; }
    /// <summary>A pointer as Windows wants it, and the same as a picture (premultiplied) with its hot spot.</summary>
    public sealed class One { public nint H; public byte[] Px; public int D; public PointF Hot; internal int Ver; }

    // a pointer is drawn on a field of 105 units with room for the light around it
    const float Field = 105, Room = 24, Whole = Field + 2 * Room; public const int Steps = 8, Turns = 6;
    static readonly object _lk = new(); static readonly Dictionary<(Tip, int, int), One> _have = new(); static readonly Queue<nint> _old = new(); static int _base, _d, _ver; static Color _hue = Color.FromArgb(255, 214, 150);

    /// <summary>The pointers are as large as the text beside them: <paramref name="text"/> is the scale of everything Raden writes, 1 on a screen of 1080 lines. The size that was chosen in the settings of Windows makes them larger or smaller, and on a fine screen they never get too small to see.</summary>
    public static void For(float text, int dpi, bool again = false) {
        lock (_lk) { if (_base == 0 || again) { _base = 32; try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors"); if (k?.GetValue("CursorBaseSize") is int v) _base = Math.Clamp(v, 24, 256); } catch { } } int d = (int)MathF.Round(Math.Clamp(Math.Max(38 * text, 12.5f * dpi / 96) * _base / 32, 18, 188) / Field * Whole) / 2 * 2; if (d != _d) { _d = d; _ver++; } }
    }
    /// <summary>The colour of the light: that of the scene. Small changes are not worth new pointers.</summary>
    public static void Light(Color c) { lock (_lk) { if (Math.Abs(c.R - _hue.R) + Math.Abs(c.G - _hue.G) + Math.Abs(c.B - _hue.B) < 20) return; _hue = c; _ver++; } }

    /// <summary>A pointer with a light from 0 to 1. <paramref name="turn"/> is the picture of the waiting one. A new one takes some thousandths of a second, so it is drawn on another thread, and until then the one that is most like it has to do.</summary>
    public static One Get(Tip t, float lit, int turn = 0) {
        if (t == Tip.None || _d == 0) return null; var key = (t, Math.Clamp((int)MathF.Round(lit * (Steps - 1)), 0, Steps - 1), t == Tip.Wait ? turn % Turns : 0); One like = null; lock (_lk) { if (_have.TryGetValue(key, out var o) && o.Ver == _ver) return o; like = o; for (int i = 1; i < Steps && like == null; i++) foreach (int k in new[] { key.Item2 - i, key.Item2 + i }) if (_have.TryGetValue((t, k, key.Item3), out var q)) like = q; if (like != null) { if (!_want.Contains(key)) _want.Add(key); if (!_busy) { _busy = true; Task.Run(Work); } return like; } }
        return New(key);
    }
    static readonly List<(Tip, int, int)> _want = new(); static bool _busy;
    static void Work() { for (; ; ) { (Tip, int, int) key; lock (_lk) { if (_want.Count == 0) { _busy = false; return; } key = _want[0]; _want.RemoveAt(0); } try { New(key); } catch (Exception e) { Log.Write("pointer: " + e.Message); } } }
    static One New((Tip t, int step, int turn) key) {
        int d, ver; Color hue; lock (_lk) { d = _d; ver = _ver; hue = _hue; } using var b = Draw(key.t, key.step / (Steps - 1f), key.turn, hue, d); var hot = Hot(key.t); float k = d / Whole; var o = new One { D = d, Hot = new((hot.X + Room) * k, (hot.Y + Room) * k), Ver = ver }; o.H = Make(b, (int)MathF.Round(o.Hot.X), (int)MathF.Round(o.Hot.Y)); var l = b.LockBits(new(0, 0, d, d), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb); o.Px = new byte[d * d * 4]; for (int y = 0; y < d; y++) Marshal.Copy(l.Scan0 + y * l.Stride, o.Px, y * d * 4, d * 4); b.UnlockBits(l);
        lock (_lk) { if (_have.TryGetValue(key, out var old)) { _old.Enqueue(old.H); if (_old.Count > 90) DestroyIcon(_old.Dequeue()); } /* not at once: it may be the one that is seen */ _have[key] = o; } return o;
    }
    static nint Make(Bitmap b, int x, int y) { nint h = b.GetHicon(); try { GetIconInfo(h, out var i); i.Icon = 0; i.X = x; i.Y = y; nint c = CreateIconIndirect(i); DeleteObject(i.Mask); DeleteObject(i.Color); return c; } finally { DestroyIcon(h); } }
    /// <summary>From the hot spot to the middle of what is seen, in pixels of the screen: there the light in the picture is at home.</summary>
    public static PointF Middle(Tip t) { var h = Hot(t); var c = t == Tip.Arrow ? new PointF(38, 42) : t is Tip.Hand or Tip.Press ? new PointF(50, 62) : new PointF(52.5f, 52.5f); float k = _d / Whole; return new((c.X - h.X) * k, (c.Y - h.Y) * k); }
    /// <summary>Half the width of a pointer, in pixels of the screen.</summary>
    public static float Radius => _d / Whole * 46;
    static PointF Hot(Tip t) { if (t is not (Tip.Hand or Tip.Press)) return t == Tip.Arrow ? new(7.5f, 4.5f) : new(52.5f, 52.5f); var p = new[] { new PointF(24.9f, 6) }; using var m = Lean(); m.TransformPoints(p); return new(p[0].X + 2.5f, p[0].Y + 2.5f); }
    static Matrix Lean() { var m = new Matrix(); m.Translate(55, 55); m.Rotate(-14); m.Translate(-50, -61); return m; }

    // ---- drawing
    static readonly Color Ink = Color.FromArgb(255, 58, 38, 52), Pink = Color.FromArgb(255, 246, 150, 172), Hot_ = Color.FromArgb(255, 255, 96, 150), Red = Color.FromArgb(255, 232, 74, 98);
    static Color Mix(Color a, Color b, float k) => Color.FromArgb((int)(a.A + (b.A - a.A) * k), (int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
    static Color Thin(Color c, float a) => Color.FromArgb((int)Math.Clamp(a * 255, 0, 255), c);

    /// <summary>One pointer, <paramref name="d"/> pixels wide with the room for its light.</summary>
    public static Bitmap Draw(Tip t, float lit, int turn, Color hue, int d) {
        var b = new Bitmap(d, d, PixelFormat.Format32bppArgb); using var g = Graphics.FromImage(b); g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.ScaleTransform(d / Whole, d / Whole); g.TranslateTransform(Room + 2.5f, Room + 2.5f);
        using var fur = new GraphicsPath(FillMode.Winding); var beans = new List<(float x, float y, float rx, float ry, float turn, int nr)>(); var more = new List<Action>(); PointF[] pad = null; float glow = lit;
        // ---- what the forms are made of
        void Oval(float x, float y, float rx, float ry, float a) { using var p = new GraphicsPath(); p.AddEllipse(-rx, -ry, 2 * rx, 2 * ry); using var m = new Matrix(); m.Translate(x, y); m.Rotate(a); p.Transform(m); fur.AddPath(p, false); }
        void Toe(float x, float y, float rx, float ry, float a, int nr, bool bean = true) { Oval(x, y, rx, ry, a); if (bean) beans.Add((x, y + 1, rx * .56f, ry * .56f, a, nr)); }
        void Plump(PointF[] q, float w, Matrix m = null) { using var p = new GraphicsPath(FillMode.Winding); p.AddPolygon(q); using var wide = (GraphicsPath)p.Clone(); using var pen = new Pen(Ink, w) { LineJoin = LineJoin.Round }; wide.Widen(pen, null, .1f); if (m != null) { p.Transform(m); wide.Transform(m); } fur.AddPath(p, false); fur.AddPath(wide, false); }
        void Stroke(GraphicsPath p, float w, Matrix m = null) { using var pen = new Pen(Ink, w) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }; p.Widen(pen, null, .1f); if (m != null) p.Transform(m); fur.AddPath(p, false); }
        void Print(float x, float y, float s, float a, Color c) { var o = g.Save(); g.TranslateTransform(x, y); g.RotateTransform(a); g.ScaleTransform(s, s); using var br = new SolidBrush(c); using (var p = new GraphicsPath()) { p.AddClosedCurve(new PointF[] { new(0, -.18f), new(.50f, .14f), new(.70f, .58f), new(.34f, .80f), new(0, .68f), new(-.34f, .80f), new(-.70f, .58f), new(-.50f, .14f) }, .5f); g.FillPath(br, p); } foreach (var (px, py, r) in new[] { (-.84f, -.22f, -28f), (-.32f, -.70f, -8f), (.32f, -.70f, 8f), (.84f, -.22f, 28f) }) { var q = g.Save(); g.TranslateTransform(px, py); g.RotateTransform(r); g.FillEllipse(br, -.24f, -.33f, .48f, .66f); g.Restore(q); } g.Restore(o); }
        Color Warm(float k) => Mix(Pink, Hot_, k); var bean = Warm(lit * .9f);
        // ---- an ear of the cat as the head of an arrow, pointing to the left from the middle
        void Ear(float tip, float root, float half, Matrix m) { Plump(new PointF[] { new(tip, 0), new(root, -half), new(root + 1.5f, 0), new(root, half) }, 9, m); var pts = new PointF[] { new(tip + 7.5f, 0), new(root - 1.5f, -half * .50f), new(root - 1.5f, half * .50f) }; m.TransformPoints(pts); more.Add(() => { using var p = new GraphicsPath(); p.AddPolygon(pts); using var br = new SolidBrush(bean); using var pen = new Pen(bean, 4) { LineJoin = LineJoin.Round }; g.FillPath(br, p); g.DrawPath(pen, p); }); }
        void Arrows(float[] turns, float tip, float root, float half, float disc, float print) { foreach (float a in turns) { using var m = new Matrix(); m.Translate(50, 50); m.Rotate(a); Ear(tip, root, half, m); using var bar = new GraphicsPath(); bar.AddLine(root - 2, 0, 0, 0); Stroke(bar, 12, m); } Oval(50, 50, disc, disc, 0); more.Add(() => Print(50, 49, print, 0, bean)); }

        switch (t) {
            case Tip.Arrow: { // the head of an arrow with a paw print on it, and a tail instead of a shaft
                const float An = 62 * MathF.PI / 180; var dir = new PointF(MathF.Cos(An), MathF.Sin(An)); var side = new PointF(-dir.Y, dir.X); PointF At(float l, float s) => new(10.5f + dir.X * l + side.X * s, 11 + dir.Y * l + side.Y * s);
                using (var tail = new GraphicsPath()) { tail.AddBezier(At(44, 0), At(60, 1), At(81, 3), At(77, -16)); tail.AddBezier(At(77, -16), At(75, -24), At(68, -24), At(66, -19)); Stroke(tail, 10.5f); } Plump(new[] { At(0, 0), At(56, -24.5f), At(46, 0), At(56, 24.5f) }, 10); var c = At(37, 0); more.Add(() => Print(c.X, c.Y, 11.5f, 62 - 90, bean)); break; }
            case Tip.Hand: case Tip.Press: { // the outermost toe points, and the whole paw leans with it
                bool down = t == Tip.Press; float u = down ? -6 : 0; if (down) glow = Math.Min(1, lit + .45f); bean = Warm(Math.Min(1, glow)); using (var lean = Lean()) g.MultiplyTransform(lean); Toe(50.5f, 45 + u, 11, 14.5f, 2, 1); Toe(70, 49 + u, 11, 14, 12, 2); Toe(86, 65 + u, 10, 13, 30, 3); Oval(28, down ? 32 : 35, 11.4f, down ? 24 : 27, -7); beans.Add((26, 19, 6.2f, 8.6f, -7, 0)); using (var palm = new GraphicsPath()) { palm.AddClosedCurve(Down(new PointF[] { new(50, 54), new(69, 61), new(79, 77), new(69, 93), new(49, 91), new(30, 92), new(20, 76), new(28, 60) }, u), .5f); fur.AddPath(palm, false); } pad = Down(new PointF[] { new(49, 63), new(61, 70), new(66, 79), new(59, 85), new(49, 81), new(39, 85), new(32, 79), new(37, 70) }, u); break; }
            case Tip.Open: case Tip.Wait: {
                Toe(17, 42, 11, 15, -26, 0); Toe(38, 22, 11.5f, 16, -8, 1); Toe(62, 22, 11.5f, 16, 8, 2); Toe(83, 42, 11, 15, 26, 3); using (var palm = new GraphicsPath()) { palm.AddClosedCurve(new PointF[] { new(50, 42), new(70, 51), new(81, 69), new(71, 86), new(50, 84), new(29, 86), new(19, 69), new(30, 51) }, .5f); fur.AddPath(palm, false); } pad = new PointF[] { new(50, 54), new(62, 61), new(68, 71), new(61, 77), new(50, 73), new(39, 77), new(32, 71), new(38, 61) }; break; }
            case Tip.Shut: {
                Toe(24, 47, 12, 13, -14, 0, false); Toe(41, 37, 12, 13, -4, 1, false); Toe(59, 37, 12, 13, 4, 2, false); Toe(76, 47, 12, 13, 14, 3, false); using (var palm = new GraphicsPath()) { palm.AddClosedCurve(new PointF[] { new(50, 36), new(78, 44), new(83, 64), new(69, 82), new(50, 85), new(31, 82), new(17, 64), new(22, 44) }, .5f); fur.AddPath(palm, false); }
                more.Add(() => { using var thin = new Pen(Ink, 4.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawLine(thin, 32.5f, 42, 33.5f, 55); g.DrawLine(thin, 50, 37, 50, 52); g.DrawLine(thin, 67.5f, 42, 66.5f, 55); }); break; }
            case Tip.Text: { // a beam with two ears at each end, and a small paw that holds it
                using (var p = new GraphicsPath()) { p.AddLine(50, 15, 50, 85); Stroke(p, 7.5f); } foreach (var (y, s) in new[] { (15f, -1f), (85f, 1f) }) using (var p = new GraphicsPath()) { p.AddBezier(34, y + 7 * s, 43, y + 5 * s, 49, y + 2 * s, 50, y - 7 * s); p.AddBezier(50, y - 7 * s, 51, y + 2 * s, 57, y + 5 * s, 66, y + 7 * s); Stroke(p, 7.5f); }
                const float K = .40f; foreach (var (x, y, rx, ry, a) in new[] { (17f, 42f, 12f, 15f, -26f), (38f, 22f, 12.5f, 16f, -8f), (62f, 22f, 12.5f, 16f, 8f), (83f, 42f, 12f, 15f, 26f) }) Oval(56 + (x - 20) * K, 50 + (y - 16) * K, rx * K * 1.12f, ry * K * 1.12f, a); Oval(56 + 30 * K, 50 + 50 * K, 29 * K, 22 * K, 0); more.Add(() => Print(56 + 30 * K, 50 + 35 * K, 27 * K, 0, bean)); break; }
            case Tip.Wide: Arrows(new[] { 0f, 180 }, -45, -23, 18, 21, 13.5f); break; case Tip.Tall: Arrows(new[] { 90f, 270 }, -45, -23, 18, 21, 13.5f); break; case Tip.Fall: Arrows(new[] { 45f, 225 }, -47, -25, 18, 21, 13.5f); break; case Tip.Rise: Arrows(new[] { 135f, 315 }, -47, -25, 18, 21, 13.5f); break;
            case Tip.Move: Arrows(new[] { 0f, 90, 180, 270 }, -45, -29, 13.5f, 20, 13); break;
            case Tip.No: Oval(50, 50, 41, 41, 0); more.Add(() => { Print(50, 51, 24, 0, Mix(Pink, Color.White, .30f)); using var red = new Pen(Red, 10.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawEllipse(red, 50 - 34, 50 - 34, 68, 68); g.DrawLine(red, 27, 27, 73, 73); }); hue = Mix(hue, Red, .8f); break;
        }
        // ---- the light: soft rings that lie on each other, and a fine bright edge
        var far = Mix(Bright(hue), Color.White, .10f); if (glow > .01f) { int n = Math.Clamp((int)(d * .13f), 8, 26); float top = .94f * MathF.Pow(glow, .7f), reach = 18.5f * (.62f + .38f * glow), was = 0; for (int i = n; i > 0; i--) { float x = i / (float)n, want = top * MathF.Pow(1 - x, 1.7f) + .006f, al = 1 - (1 - want) / (1 - was); was = want; using var pen = new Pen(Thin(far, al), 11 + 2 * reach * x) { LineJoin = LineJoin.Round }; g.DrawPath(pen, fur); } using var edge = new Pen(Thin(Mix(far, Color.White, .45f), .85f * glow), 14.5f) { LineJoin = LineJoin.Round }; g.DrawPath(edge, fur); }
        using (var line = new Pen(Ink, 11) { LineJoin = LineJoin.Round }) g.DrawPath(line, fur); using (var white = new LinearGradientBrush(new PointF(0, -6), new PointF(0, 106), Color.White, Mix(Color.FromArgb(255, 255, 238, 242), Mix(far, Color.White, .55f), glow * .8f))) g.FillPath(white, fur);
        // ---- the beans; of the waiting paw one after another is lit
        Color Of(int nr) { if (t != Tip.Wait) return bean; float k = turn == Turns - 1 ? 1 : nr == turn ? 1 : nr < turn ? .45f : 0; return Mix(Color.FromArgb(255, 240, 214, 222), Hot_, k); }
        foreach (var (x, y, rx, ry, a, nr) in beans) { var o = g.Save(); g.TranslateTransform(x, y); g.RotateTransform(a); using var br = new SolidBrush(Of(nr)); g.FillEllipse(br, -rx, -ry, 2 * rx, 2 * ry); if (glow > .3f && t != Tip.Wait) { using var hl = new SolidBrush(Thin(Color.White, .62f * (glow - .3f))); g.FillEllipse(hl, -rx * .55f, -ry * .62f, rx * .9f, ry * .7f); } g.Restore(o); }
        if (pad != null) { using var p = new GraphicsPath(); p.AddClosedCurve(pad, .55f); using var br = new SolidBrush(Of(4)); g.FillPath(br, p); } foreach (var a in more) a(); return b;
    }
    static PointF[] Down(PointF[] p, float y) { for (int i = 0; i < p.Length; i++) p[i].Y += y; return p; }
    /// <summary>The same colour as a light: as bright as it can be.</summary>
    static Color Bright(Color c) { int m = Math.Max(1, Math.Max((int)c.R, Math.Max((int)c.G, (int)c.B))); return Color.FromArgb(c.R * 255 / m, c.G * 255 / m, c.B * 255 / m); }

    /// <summary>Raden --paw-test folder: every form on sheets, at four sizes, on dark and light grounds, and all steps of the light. Tells how long one takes.</summary>
    public static int Test(string dir) {
        Directory.CreateDirectory(dir); var all = Enum.GetValues<Tip>().Where(x => x != Tip.None).ToArray(); var hues = new[] { Color.FromArgb(255, 190, 90), Color.FromArgb(80, 220, 210), Color.FromArgb(240, 130, 180) }; var w = System.Diagnostics.Stopwatch.StartNew(); int n = 0; Bitmap D(Tip t, float l, int f, Color h, int d) { n++; return Draw(t, l, f, h, d); }
        using (var s = new Bitmap(all.Length * 250, 4 * 250)) { using (var g = Graphics.FromImage(s)) { for (int r = 0; r < 4; r++) { using var bg = new SolidBrush(new[] { Color.FromArgb(24, 20, 34), Color.FromArgb(238, 236, 240), Color.FromArgb(96, 120, 150), Color.FromArgb(70, 30, 46) }[r]); g.FillRectangle(bg, 0, r * 250, s.Width, 250); for (int i = 0; i < all.Length; i++) { using var b = D(all[i], new[] { 1f, 1, .5f, 0 }[r], i % Turns, hues[r % 3], 250); g.DrawImageUnscaled(b, i * 250, r * 250); } } } s.Save(Path.Combine(dir, "forms.png")); }
        using (var s = new Bitmap(all.Length * 130, 52 + 70 + 118 + 130)) { using (var g = Graphics.FromImage(s)) { int y = 0; foreach (int d in new[] { 52, 70, 118, 130 }) { for (int i = 0; i < all.Length; i++) { using var bg = new SolidBrush(i % 2 == 0 ? Color.FromArgb(30, 26, 40) : Color.FromArgb(226, 222, 228)); g.FillRectangle(bg, i * 130, y, 130, d); using var b = D(all[i], .6f, i % Turns, hues[1], d); g.DrawImageUnscaled(b, i * 130 + 4, y); } y += d; } } s.Save(Path.Combine(dir, "sizes.png")); }
        using (var s = new Bitmap(Steps * 180, 4 * 180)) { using (var g = Graphics.FromImage(s)) { g.Clear(Color.FromArgb(24, 20, 34)); for (int i = 0; i < Steps; i++) for (int r = 0; r < 4; r++) { using var b = D(new[] { Tip.Arrow, Tip.Hand, Tip.Open, Tip.Wait }[r], i / (Steps - 1f), i % Turns, hues[r % 3], 180); g.DrawImageUnscaled(b, i * 180, r * 180); } } s.Save(Path.Combine(dir, "light.png")); }
        Console.WriteLine($"{n} drawn, {w.Elapsed.TotalMilliseconds / n:0.00} ms each with the sheets"); For(2, 216); w.Restart(); foreach (var t in all) Get(t, .5f); Console.WriteLine($"{w.Elapsed.TotalMilliseconds / all.Length:0.00} ms for a pointer of {_d} pixels"); foreach (var t in all) { var o = Get(t, .5f); Console.WriteLine($"{t,-6} hot spot {o.Hot.X:0.0} {o.Hot.Y:0.0}, there {(o.Px[((int)o.Hot.Y * o.D + (int)o.Hot.X) * 4 + 3])} of 255 covered"); } return 0;
    }
}
