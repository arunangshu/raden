using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace Raden;

/// <summary>The mouse over a box: an open paw where it can be taken, and a closed one that holds it.</summary>
static class Paws {
    [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int i, uint dpi); [DllImport("user32.dll")] static extern bool GetIconInfo(nint icon, out Info i); [DllImport("user32.dll")] static extern nint CreateIconIndirect(in Info i); [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon); [DllImport("gdi32.dll")] static extern bool DeleteObject(nint o);
    [StructLayout(LayoutKind.Sequential)] struct Info { public int Icon, X, Y; public nint Mask, Color; }
    static int _dpi; public static Cursor Open { get; private set; } public static Cursor Shut { get; private set; } public static Cursor None { get; private set; } public static int Size { get; private set; } = 32; public static byte[] ShutPixels { get; private set; }

    /// <summary>Draws them in the size for this screen. True when they are new.</summary>
    public static bool For(int dpi) {
        if (_dpi == dpi) return false; _dpi = dpi; Size = (int)MathF.Round(Math.Clamp(GetSystemMetricsForDpi(13, (uint)dpi), 24, 128) * 1.12f) / 2 * 2; using var open = Draw(false, Size); using var shut = Draw(true, Size); using var none = new Bitmap(32, 32, PixelFormat.Format32bppArgb); Open = Make(open); Shut = Make(shut); None = Make(none);
        var d = shut.LockBits(new(0, 0, Size, Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb); var b = new byte[Size * Size * 4]; for (int y = 0; y < Size; y++) Marshal.Copy(d.Scan0 + y * d.Stride, b, y * Size * 4, Size * 4); shut.UnlockBits(d); ShutPixels = b; return true;
    }
    static Cursor Make(Bitmap b) { nint h = b.GetHicon(); try { GetIconInfo(h, out var i); i.Icon = 0; i.X = b.Width / 2; i.Y = b.Height / 2; nint c = CreateIconIndirect(i); DeleteObject(i.Mask); DeleteObject(i.Color); return new Cursor(c); } finally { DestroyIcon(h); } }

    /// <summary>White fur with a dark line around it, so that it can be seen on every scene.</summary>
    public static Bitmap Draw(bool shut, int d) {
        var b = new Bitmap(d, d, PixelFormat.Format32bppArgb); using var g = Graphics.FromImage(b); g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.ScaleTransform(d / 105f, d / 105f); g.TranslateTransform(2.5f, 2.5f); var line = Color.FromArgb(255, 58, 38, 52); var pink = Color.FromArgb(255, 246, 150, 172);
        // x, y, half width, half height, turn
        var toes = shut ? new[] { (24f, 47f, 12f, 13f, -14f), (41f, 37f, 12f, 13f, -4f), (59f, 37f, 12f, 13f, 4f), (76f, 47f, 12f, 13f, 14f) } : new[] { (17f, 42f, 11f, 15f, -26f), (38f, 22f, 11.5f, 16f, -8f), (62f, 22f, 11.5f, 16f, 8f), (83f, 42f, 11f, 15f, 26f) };
        void Oval(Brush f, float x, float y, float rx, float ry, float turn, float more = 0) { var s = g.Save(); g.TranslateTransform(x, y); g.RotateTransform(turn); g.FillEllipse(f, -rx - more, -ry - more, 2 * (rx + more), 2 * (ry + more)); g.Restore(s); }
        using var palm = new GraphicsPath(); if (shut) palm.AddClosedCurve(new PointF[] { new(50, 36), new(78, 44), new(83, 64), new(69, 82), new(50, 85), new(31, 82), new(17, 64), new(22, 44) }, .5f); else palm.AddClosedCurve(new PointF[] { new(50, 42), new(70, 51), new(81, 69), new(71, 86), new(50, 84), new(29, 86), new(19, 69), new(30, 51) }, .5f);
        using var dark = new SolidBrush(line); using var fur = new SolidBrush(Color.White); using var pen = new Pen(line, 11) { LineJoin = LineJoin.Round }; using var bean = new SolidBrush(pink);
        g.DrawPath(pen, palm); foreach (var (x, y, rx, ry, t) in toes) Oval(dark, x, y, rx, ry, t, 5.5f); g.FillPath(fur, palm); foreach (var (x, y, rx, ry, t) in toes) Oval(fur, x, y, rx, ry, t);
        if (shut) { using var thin = new Pen(line, 4.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawLine(thin, 32.5f, 42, 33.5f, 55); g.DrawLine(thin, 50, 37, 50, 52); g.DrawLine(thin, 67.5f, 42, 66.5f, 55); }
        else { foreach (var (x, y, rx, ry, t) in toes) Oval(bean, x, y + 1, rx * .56f, ry * .56f, t); using var pad = new GraphicsPath(); pad.AddClosedCurve(new PointF[] { new(50, 54), new(62, 61), new(68, 71), new(61, 77), new(50, 73), new(39, 77), new(32, 71), new(38, 61) }, .55f); g.FillPath(bean, pad); }
        return b;
    }
}
