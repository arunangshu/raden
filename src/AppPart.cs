using Raden.Audio;
namespace Raden;

/// <summary>A part of the song that repeats: two marks on the wave. They keep to the beats, so that the part goes round in time.</summary>
public sealed partial class App {
    (double a, double b) _partWas; double _partAt; bool _shift;
    /// <summary>The nearest beat, or the place itself where there are none.</summary>
    double OnBeat(double t) {
        t = Math.Clamp(t, 0, P.Seconds); if (P.Map is not { Beats.Length: > 2 } m) return t; var b = m.Beats; int i = Array.BinarySearch(b, t); if (i < 0) i = ~i; if (i == b.Length || i > 0 && t - b[i - 1] < b[i] - t) i--; double gap = i + 1 < b.Length ? b[i + 1] - b[i] : b[i] - b[i - 1]; return Math.Abs(b[i] - t) < .55 * gap ? b[i] : t;
    }
    bool PartDo(string id) {
        if (id.StartsWith("part=")) { var z = id[5..].Split('-'); double D(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture); P.Marks = (D(z[0]), D(z[1])); P.Enter(); return true; } // for tests
        if (id == "shift") { _shift = !_shift; return true; } // as if the key was held, for tests
        var (a, b) = P.Marks; switch (id) { case "part": if (!P.Ready) return true; if (b >= 0) PartOff(); else if (a >= 0) PartEnd(); else PartStart(); return true; case "parta": if (P.Ready) PartStart(); return true; case "partb": if (P.Ready) PartEnd(); return true; case "partx": PartOff(); return true; case "pa" or "pb": return true; } return false;
    }
    void PartOff() { P.Marks = (-1, -1); Toast("The whole song again"); }
    void PartStart() { double t = OnBeat(P.Position), b = P.Marks.b; if (b >= 0 && b - t >= Player.PartMin) { P.Marks = (t, b); P.Enter(); Said(); } else { P.Marks = (t, -1); Toast("The part starts here. Now choose its end"); M.ToastT = 2.5f; } }
    /// <summary>An end without a start: from the beginning of the song. An end before the start: the two change places.</summary>
    void PartEnd() { double t = OnBeat(P.Position), a = Math.Max(0, P.Marks.a); if (Math.Abs(t - a) < Player.PartMin) { Toast("This is too short. Let the song go on a little"); return; } P.Marks = (Math.Min(a, t), Math.Max(a, t)); P.Enter(); Said(); }
    void Said() { var (a, b) = P.Marks; Toast($"Repeats {Hud.Clock(a)} to {Hud.Clock(b)}"); Log.Write($"part {a:0.000} to {b:0.000}"); }

    // ---- on the wave: each mark can be moved, and Shift with a pull along the wave marks a new part
    bool PartGrab(string id, Point at) {
        if (P is not { Ready: true } || id is not ("pa" or "pb" or "seek") || id == "seek" && (ModifierKeys & Keys.Shift) == 0 && !_shift) return false; _partWas = P.Marks; _grabX = PicX(at.X); M.Fine = 1; if (id == "seek") { _grab = "pnew"; _scrub = Math.Clamp(Hd.SeekAt(_grabX), 0, 1) * P.Seconds; _partAt = OnBeat(_scrub); } else { _grab = id; _scrub = id == "pa" ? _partWas.a : _partWas.b; } M.Mark = _grab == "pnew" ? _partAt : _scrub; return true;
    }
    bool PartMove(Point at) {
        if (_grab is not ("pa" or "pb" or "pnew")) return false; if (P == null) { _grab = null; M.Mark = -1; return true; } float x = PicX(at.X), away = Hd.SeekAway(PicX(at.Y)); M.Fine = Finer(away); if (x == _grabX) return true; _scrub = Math.Clamp(_scrub + (Hd.SeekAt(x) - Hd.SeekAt(_grabX)) * P.Seconds * M.Fine, 0, P.Seconds); _grabX = x; double t = M.Fine == 1 ? OnBeat(_scrub) : _scrub; const double Min = Player.PartMin;
        if (_grab == "pnew") { P.Marks = Math.Abs(t - _partAt) < Min ? (_partAt, -1) : (Math.Min(t, _partAt), Math.Max(t, _partAt)); } else if (_grab == "pa") { if (_partWas.b >= 0) t = Math.Clamp(t, 0, _partWas.b - Min); P.Marks = (t, _partWas.b); } else { t = Math.Max(t, _partWas.a + Min); P.Marks = (_partWas.a, t); } M.Mark = t; return true;
    }
    static float Finer(float away) => away < 20 ? 1 : away < 80 ? .25f : away < 180 ? .1f : .04f;
    void PartDrop() { if (_grab is not ("pa" or "pb" or "pnew")) return; M.Mark = -1; if (P == null) return; if (_grab == "pnew" && P.Marks.b < 0) { P.Marks = _partWas; P.Seek(_partAt); return; } P.Enter(); if (P.Marks.b >= 0 && P.Marks != _partWas) Said(); }
    /// <summary>The wheel on a mark: from beat to beat.</summary>
    bool PartWheel(string id, int dir) { if (P == null || id is not ("pa" or "pb")) return false; var (a, b) = P.Marks; double t = id == "pa" ? a : b; if (P.Map is { Beats.Length: > 2 } m) { int i = Array.BinarySearch(m.Beats, t + dir * .02); if (i < 0) i = dir > 0 ? ~i : ~i - 1; t = i < 0 ? 0 : i >= m.Beats.Length ? P.Seconds : m.Beats[i]; } else t = Math.Clamp(t + dir * .1, 0, P.Seconds); if (b >= 0 && (id == "pa" ? b - t : t - a) < Player.PartMin) return true; P.Marks = id == "pa" ? (t, b) : (a, t); P.Enter(); return true; }
}
