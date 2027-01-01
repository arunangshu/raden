using System.Numerics;
using Raden.Net;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

public sealed partial class HudModel { public Updater Up; /// <summary>Why the update cannot begin yet, for example because of a recording.</summary>
    public string UpWait; }

/// <summary>The box that tells about a new version.</summary>
public sealed partial class Hud {
    float _upd, _updS, _updH = 320, _urun, _urunT, _yes; readonly Dictionary<string, IDWriteTextLayout> _par = new();
    /// <summary>A paragraph that wraps; what stands between two pairs of stars is bold.</summary>
    IDWriteTextLayout Par(string t, float size, float width) {
        string k = $"{size}|{width}|{t}"; if (_par.TryGetValue(k, out var l)) return l; if (_par.Count > 200) { foreach (var o in _par.Values) o.Dispose(); _par.Clear(); } var parts = t.Split("**"); l = _dw.CreateTextLayout(string.Concat(parts), F(false, size, 500, TextAlignment.Leading, true), width, 4000); l.ParagraphAlignment = ParagraphAlignment.Near; uint at = 0; for (int i = 0; i < parts.Length; i++) { if (i % 2 == 1 && parts[i].Length > 0) l.SetFontWeight(FontWeight.Bold, new TextRange(at, (uint)parts[i].Length)); at += (uint)parts[i].Length; } return _par[k] = l;
    }
    static string Left(Updater u) => u.Speed > 1000 && u.Got > 0 ? (u.Newest.Size - u.Got) / u.Speed is var s && s < 55 ? $"{Math.Max(5, Math.Ceiling(s / 5) * 5):0} seconds left" : $"{Math.Ceiling(s / 60):0} {(s <= 60 ? "minute" : "minutes")} left" : "";
    /// <summary>What the button in the menu says.</summary>
    static string UpLabel(Updater u) => u.State switch { UpState.Loading => $"Downloading {u.Newest.V}: {100.0 * u.Got / u.Newest.Size:0} %", UpState.Checking => $"Checking {u.Newest.V}", _ => (u.Have ? "Install " : "Update to ") + u.Newest.V };
    /// <summary>The download in the background: a small kitten that is there for some seconds and then only comes with the mouse. Returns the height it takes.</summary>
    float UpRunner(HudModel m, float cx, float bottom) {
        var u = m.Up; bool go = u?.News != null && u.State is UpState.Loading or UpState.Checking; _urunT = go ? _urunT + m.Dt : 0; _urun = Ap(_urun, go && !u.Open && _upd < .3f && (_act > .3f || _urunT < 7) ? 1 : 0, m.Dt * 7); if (_urun < .01f) return 0; const float RW = 430, RH = 62; float a = _urun, x = cx - RW / 2, y = bottom - RH + 16 * (1 - a), p = Math.Clamp(u.Got / (float)u.Newest.Size, 0, 1); bool load = u.State == UpState.Loading;
        var r = new Rect(x, y, RW, RH); var hang = Hang("uprun", r, m.Dt); CatPanel(r, 27, 74, 46, 27, a, .52f); if (go && a > .5f) _hit.Add((r, "uprun")); string s = load ? $"{p * 100:0} %" : ""; float sw = Wide(s, 14); Line($"Update to Raden {u.Newest.V}", x + 22, y + 7, RW - 88 - sw, 24, 14.5f, Pale, a); Say(s, x + RW - 56 - sw, y + 7, 24, 14, Gold, a); float bx = x + 24, bw = RW - 84, by = y + 45, at = load ? p : .5f - .5f * MathF.Cos(m.Time * 1.2f); Round(new Rect(bx, by - 2.5f, bw, 5), 2.5f, White, a * .18f); if (load) Round(new Rect(bx, by - 2.5f, Math.Max(5, bw * p), 5), 2.5f, Gold, a);
        float keep = _beat; _beat = m.Time * 2.6f; Kitten(new(bx + bw * at, by - 3), 9.5f, a, true, false); _beat = keep; if (load && a > .5f) Icon("upstop", "\uE711", x + RW - 44, y + 15, 30, a, Pale, 11); string l = Left(u), st = load ? "Downloading in the background" + (l != "" ? ", " + l : "") : "Checking the file"; Say(st, cx - Wide(st, 13, 500) / 2, y + RH + 1, 20, 13, Pale, a * .8f, 500); End(hang); return (RH + 40) * a;
    }
    void UpdatePanel(HudModel m, float w, float h) {
        var u = m.Up; _upd = Ap(_upd, u is { Open: true } ? 1 : 0, m.Dt * 9); if (u?.News == null || _upd < .01f) return; const float PW = 660, TX = 74, Foot = 88; float a = _upd, tw = PW - TX - 54, size = 16; var news = u.News; bool many = news.Length > 1;
        float all = 0; foreach (var r in news) { if (many) all += 34; foreach (var c in r.Changes) all += Par(c, size, tw).Metrics.Height + 9; if (r.Changes.Length == 0) all += 30; all += many ? 10 : 0; } float most = Math.Min(430, h - 340), seen = Math.Min(all, most); bool go = u.State == UpState.Asking; _yes = _upd < .05f ? go ? 1 : 0 : Ap(_yes, go ? 1 : 0, m.Dt * 9); if (_yes < .002f) _yes = 0; _updH = 106 + seen + Foot; _updH += (330 - _updH) * _yes; float x = (w - PW) / 2, y = Math.Max(58, (h - _updH) / 2 - 10 + 16 * (1 - a)); _hit.Add((new Rect(0, 0, w, h), "upout")); var box = new Rect(x, y, PW, _updH); var hang = Hang("upbox", box, m.Dt); CatPanel(box, 42, 124, 88, 54, a, .62f); _hit.Add((box, "upbox")); if (_yes > .5f) { Asking(m, u, x, y, PW, a * Math.Clamp(_yes * 2 - 1, 0, 1)); End(hang); return; } a *= 1 - 2 * _yes;
        Kitten(new(x + 54, y + 45), 15, a, true, true); Say($"Raden {news[0].V} is {(u.Have ? "ready" : "here")}", x + 84, y + 24, 38, 24, Gold, a); Say($"You have {Updater.Mine}. This is new since then:", x + 40, y + 66, 26, 15.5f, Pale, a * .82f, 500);
        float top = y + 102; u.Scroll = Math.Clamp(u.Scroll, 0, Math.Max(0, all - seen)); _updS = Ap(_updS, u.Scroll, m.Dt * 16); _dc.PushAxisAlignedClip(new Vortice.RawRectF(x, top, x + PW, top + seen + 2), Vortice.Direct2D1.AntialiasMode.PerPrimitive); float ty = top - _updS;
        foreach (var r in news) {
            if (many) { Say(r.V.ToString(), x + 40, ty, 30, 18, Gold, a); Round(new Rect(x + 52 + Wide(r.V.ToString(), 18), ty + 15, PW - 104 - Wide(r.V.ToString(), 18), 1.5f), .7f, White, a * .14f); ty += 34; }
            if (r.Changes.Length == 0) { Say("Small improvements", x + TX, ty, 26, size, Pale, a * .9f, 500); ty += 30; } foreach (var c in r.Changes) { var l = Par(c, size, tw); float ch = l.Metrics.Height; if (ty + ch > top && ty < top + seen) { Paw(new(x + 53, ty + 13), 6.2f, Pink, a * .95f); _dc.DrawTextLayout(new Vector2(x + TX, ty), l, Br(Pale, a * .95f), DrawTextOptions.None); } ty += ch + 9; } if (many) ty += 10;
        }
        _dc.PopAxisAlignedClip(); if (all > seen + 1) { float bh = seen * seen / all, by = top + (seen - bh) * _updS / (all - seen); Round(new Rect(x + PW - 20, top, 4, seen), 2, White, a * .10f); Round(new Rect(x + PW - 20, by, 4, bh), 2, Gold, a * .7f); }
        // below: the two buttons, or how far the download is
        float fy = y + _updH - Foot + 22, right = x + PW - 34; const float BH = 42; void Button(string id, string t, bool on) { float cw = Wide(t, 17) + BH * .92f; right -= cw; Chip(id, t, right, fy, BH, a, on, 17); right -= 10; }
        void Note(string t, float al = .8f) { var l = Par(t, 14.5f, right - x - 56); _dc.DrawTextLayout(new Vector2(x + 40, fy + BH / 2 - l.Metrics.Height / 2), l, Br(Pale, a * al), DrawTextOptions.None); }
        switch (u.State) {
            case UpState.Loading: {
                Button("upno", "Hide", true); Button("upstop", "Cancel", false); float bw = right - 16 - x - 46, k = Math.Clamp(u.Got / (float)news[0].Size, 0, 1), bx = x + 46; string left = Left(u);
                Round(new Rect(bx, fy + 14, bw, 6), 3, White, a * .18f); Round(new Rect(bx, fy + 14, Math.Max(6, bw * k), 6), 3, Gold, a * .95f); Kitten(new(bx + Math.Clamp(bw * k, 8, bw - 4), fy + 7), 12, a, true, true); Say($"{u.Got / 1e6:0} of {news[0].Size / 1e6:0} MB{(left != "" ? ", " + left : "")}", bx, fy + 25, 24, 14, Pale, a * .8f, 500); break; }
            case UpState.Checking: { // the virus scanner of Windows reads a new installer once, which takes longer than the checksum
                Button("upno", "Hide", true); float bw = right - 16 - x - 46, bx = x + 46, t = Environment.TickCount64 % 4000 / 2000f, k = t < 1 ? t : 2 - t; k = k * k * (3 - 2 * k); Round(new Rect(bx, fy + 14, bw, 6), 3, White, a * .18f); Round(new Rect(bx + (bw - 90) * k, fy + 14, 90, 6), 3, Gold, a * .95f); Kitten(new(bx + 45 + (bw - 90) * k, fy + 7), 12, a, true, true); Say("Checking the file, which can take a minute", bx, fy + 25, 24, 14, Pale, a * .8f, 500); break; }
            case UpState.Asking: break;
            default: Button("upyes", u.State == UpState.Failed ? "Try again" : u.Have ? "Install now" : "Update", true); Button("upno", "Not now", false); Note(u.Have && m.UpWait != null ? m.UpWait : u.State == UpState.Failed ? u.Error : u.Have ? "It is downloaded. Raden closes, installs it and comes back." : u.Part > 0 ? $"{Math.Max(1, (news[0].Size - u.Part) / 1e6):0} of {news[0].Size / 1e6:0} MB left to download" : $"Download: {news[0].Size / 1e6:0} MB, in the background", u.State == UpState.Offer ? .62f : .95f); break;
        }
        End(hang);
    }
    /// <summary>After the press on "Install now": nothing is left to read but what to do next.</summary>
    void Asking(HudModel m, Updater u, float x, float y, float w, float a) {
        int step = u.Own && u.Step == 0 ? 2 : u.Step; string big = step == 2 ? "One moment" : "Say **Yes** when Windows asks", small = step switch { 0 => "Windows looks through the installer first. That can take a minute.", 1 => "Windows is asking now. If you can't see the question, click the blinking shield in the taskbar.", _ => u.Own ? "Raden closes, and comes back by itself when it is up to date." : "After your Yes, Raden closes and comes back by itself when it is up to date." };
        float keep = _beat; _beat = m.Time * (step == 2 ? 2.6f : 1.7f); float cx = x + w / 2; Kitten(new(cx, y + 88), 34, a, true, step > 0); _beat = keep;
        var parts = big.Split("**"); const float S = 35; float tw = parts.Sum(t => Wide(t, S)), tx = cx - tw / 2; for (int i = 0; i < parts.Length; i++) { Say(parts[i], tx, y + 142, 50, S, i == 1 ? Gold : Pale, a); tx += Wide(parts[i], S); }
        var l = Par(small, 18, w - 110); l.TextAlignment = TextAlignment.Center; _dc.DrawTextLayout(new Vector2(cx - (w - 110) / 2, y + 203), l, Br(Pale, a * .88f), DrawTextOptions.None);
        // paws that walk while something is going on
        const int N = 9; for (int i = 0; i < N; i++) { float at = (m.Time * 4.2f) % (N + 3), k = MathF.Exp(-MathF.Pow((i - at + .5f) * .8f, 2)); Paw(new(cx + (i - (N - 1) / 2f) * 34, y + 281 + (i % 2 == 0 ? -5 : 5)), 7.5f * (1 + .25f * k), Mix(i % 2 == 0 ? Gold : C(_sec), White, .25f * k), a * (.20f + .78f * k), k, 1.571f + (i % 2 == 0 ? -.12f : .12f)); }
    }
}
