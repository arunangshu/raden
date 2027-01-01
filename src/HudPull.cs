using System.Numerics;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.DCommon;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

/// <summary>Every box with cat ears can be pulled: take it anywhere where there is no button and it stays under the hand, swinging and stretching with the speed of the mouse. When it is let go it bounces back to its place.</summary>
public sealed partial class Hud {
    sealed class Spring { public Vector2 Off, Vel, Base, To, Grip, Axis = Vector2.UnitX; public bool Held; public float Tilt, TiltV, Long, LongV; public int Seen; public Matrix3x2 Map = Matrix3x2.Identity; }
    readonly record struct Hung(string Id, int Hits, Matrix3x2 Was, Vector2 Mouse, Vector2 Off, Matrix3x2 Back);
    readonly Dictionary<string, Spring> _springs = new(); Vector2 _off; Matrix3x2 _back = Matrix3x2.Identity; /* from the screen back into the box */ int _drawn;

    /// <summary>Is this the empty part of a box, where a click does nothing?</summary>
    public static bool Empty(string id) => id is "panel" or "player" or "gbox" or "gout" or "bpanel" or "bstage" or "kbox" or "kout" or "nbox" or "nout" or "upbox" or "upout" or "sbox" or "sout" or "help" or "hbox" or "uprun" || id.StartsWith("runner");
    /// <summary>The box that is pulled at this place, or null when nothing there can be.</summary>
    public string Pulls(string id) { if (id == null || !Empty(id) || id is "gout" or "kout" or "nout" or "upout" or "sout" or "help") return null; if (id == "bstage") id = "bpanel"; return id == "bpanel" && _maxK > .01f ? null : id; }
    public string Hold(string id) {
        id = Pulls(id); if (id == null) return null; if (!_springs.TryGetValue(id, out var s)) _springs[id] = s = new() { Seen = _drawn };
        // the place under the hand is where the box hangs from now on, also when it is caught while it still swings
        s.Grip = Matrix3x2.Invert(s.Map, out var inv) ? Vector2.Transform(_mouse, inv) : _mouse; s.Base = s.To = s.Off = _mouse - s.Grip; s.Held = true; s.Vel = Vector2.Zero; _twL = _twR = 1; return id;
    }
    /// <summary>How far the mouse has gone since then, in pixels of the picture. The box goes exactly as far.</summary>
    public void Drag(string id, float dx, float dy) { if (_springs.TryGetValue(id, out var s)) s.To = s.Base + new Vector2(dx, dy) / _s; }
    public void LetGo() { foreach (var s in _springs.Values) if (s.Held) { s.Held = false; _twL = _twR = 1; } }

    /// <summary>Call before a box is drawn, and End after it: what lies between moves with the box, also the places that can be clicked.</summary>
    Hung Hang(string id, Rect box, float dt) {
        var was = new Hung(id, _hit.Count, _dc.Transform, _mouse, _off, _back); if (!_springs.TryGetValue(id, out var s)) return was; s.Seen = _drawn; dt = Math.Clamp(dt, .001f, .056f);
        if (s.Held) { var v = (s.To - s.Off) / dt; s.Off = s.To; s.Vel += (v - s.Vel) * (1 - MathF.Exp(-dt * 34)); }
        // what is not under the hand lags behind: the box turns around the hand, grows longer in the direction of the movement, and swings on when the hand stops
        int n = Math.Clamp((int)MathF.Ceiling(dt / .004f), 1, 14); float h = dt / n; var c = new Vector2(box.Left + box.Width / 2, box.Top + box.Height / 2); var arm = (c - s.Grip) / Math.Max(box.Width, box.Height) * 2;
        for (int i = 0; i < n; i++) {
            if (!s.Held) { s.Vel += (s.Off * -185 - s.Vel * 8.6f) * h; s.Off += s.Vel * h; } float sp = s.Vel.Length(); if (sp > 60) { var d = s.Vel / sp; if (Vector2.Dot(d, s.Axis) < 0) d = -d; s.Axis = Vector2.Normalize(s.Axis + (d - s.Axis) * Math.Min(1, h * 22)); }
            float lean = .19f * MathF.Tanh((arm.Y * s.Vel.X - arm.X * s.Vel.Y + .22f * s.Vel.X) / 1500), far = .085f * MathF.Tanh(sp / 1900); s.TiltV += ((lean - s.Tilt) * 300 - s.TiltV * 9.5f) * h; s.Tilt += s.TiltV * h; s.LongV += ((far - s.Long) * 480 - s.LongV * 12) * h; s.Long += s.LongV * h;
        }
        if (!s.Held && s.Off.Length() < .12f && s.Vel.Length() < 3 && Math.Abs(s.Tilt) < .0004f && Math.Abs(s.Long) < .0005f) { _springs.Remove(id); return was; }
        float an = MathF.Atan2(s.Axis.Y, s.Axis.X); _off += s.Off; _mouse -= s.Off;
        s.Map = Matrix3x2.CreateTranslation(-s.Grip) * Matrix3x2.CreateRotation(-an) * Matrix3x2.CreateScale(1 + s.Long, 1 - s.Long * .75f) * Matrix3x2.CreateRotation(an + s.Tilt) * Matrix3x2.CreateTranslation(s.Grip + s.Off); _dc.Transform = s.Map * was.Was; if (Matrix3x2.Invert(s.Map, out var inv)) _back = inv; return was;
    }
    void End(Hung w) { var d = _off - w.Off; if (d != Vector2.Zero) for (int i = w.Hits; i < _hit.Count; i++) { var (r, id) = _hit[i]; _hit[i] = (new Rect(r.Left + d.X, r.Top + d.Y, r.Width, r.Height), id); } _dc.Transform = w.Was; _mouse = w.Mouse; _off = w.Off; _back = w.Back; }
    /// <summary>A box that is no longer shown forgets where it was.</summary>
    void Springs() { _drawn++; if (_springs.Count > 0) foreach (var k in _springs.Where(q => _drawn - q.Value.Seen > 2).Select(q => q.Key).ToArray()) _springs.Remove(k); }

    // ---- the hand that holds a box is part of the picture: the pointer of Windows is ahead of every picture, and the box would seem to trail behind it
    ID2D1Bitmap1 _fist; float _fistD;
    /// <summary>The picture of the closed paw, and its size in pixels of the picture.</summary>
    public void SetFist(byte[] bgra, int d, float size) { _fistD = size; _fist?.Dispose(); unsafe { fixed (byte* p = bgra) _fist = _dc.CreateBitmap(new Vortice.Mathematics.SizeI(d, d), (nint)p, (uint)d * 4, new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied))); } }
    void Fist() { if (_fist == null) return; foreach (var s in _springs.Values) if (s.Held) { float d = _fistD / _s; var c = s.Grip + s.Off; _dc.DrawBitmap(_fist, new Vortice.RawRectF(c.X - d / 2, c.Y - d / 2, c.X + d / 2, c.Y + d / 2), 1, BitmapInterpolationMode.Linear, null); } }
}
