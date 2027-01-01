using System.Numerics;
using Raden.Audio;
using Rect = Vortice.Mathematics.Rect;
namespace Raden;

public sealed partial class HudModel { public Namer Namer; public bool Names, AskName; }

/// <summary>The names of the songs that the microphone hears.</summary>
public sealed partial class Hud {
    float _ask;
    /// <summary>Before the first name: whose service it is, and what it may be used for.</summary>
    void NamePanel(HudModel m, float w, float h) {
        _ask = Ap(_ask, m.AskName ? 1 : 0, m.Dt * 11); if (_ask < .01f) return; const float PW = 600, PH = 268; float a = _ask, x = (w - PW) / 2, y = Math.Max(58, (h - PH) / 2 - 10 + 14 * (1 - a)); _hit.Add((new Rect(0, 0, w, h), "nout")); var box = new Rect(x, y, PW, PH); var hang = Hang("nbox", box, m.Dt); CatPanel(box, 40, 118, 84, 52, a, .60f); _hit.Add((box, "nbox"));
        Kitten(new(x + 52, y + 42), 14, a, true, true); Say("Which Song is This?", x + 80, y + 24, 34, 21, Gold, a); float ty = y + 74; void L(string t, float size, float al, int weight) { Say(t, x + 40, ty, 26, size, Pale, a * al, weight); ty += size > 15 ? 28 : 24; }
        L("Raden uses Shazam to find the names of songs.", 17, 1, 700); L("It is allowed for personal use only, not for commercial use.", 17, 1, 700); ty += 8; L("Shazam gets a fingerprint of the sound, never the sound itself. From now on", 14, .75f, 500); L("Raden finds the names by itself, until you switch \u201cFind their names\u201d off in the menu.", 14, .75f, 500);
        float cw = Wide("Continue", 16) + 38 * .92f, nw = Wide("Not now", 16) + 38 * .92f, by = y + PH - 62; Chip("nameyes", "Continue", x + PW - 32 - cw, by, 38, a, true, 16); Chip("nameno", "Not now", x + PW - 42 - cw - nw, by, 38, a, false, 16); End(hang);
    }
    /// <param name="x">Where the title begins.</param> <param name="after">Right end of the record button, or -1 while a recording needs that row.</param>
    void NameRow(HudModel m, float x, float y, float after, float by, float a) {
        if (m.Namer is not { } n || m.Source != Source.Mic || a < .01f) return; bool hears = m.Names && n.State == Namer.States.Hearing;
        if (m.Title.Length > 0) {
            float ix = x + Math.Min(Wide(m.Title, 28), 600) + 16; if (hears) Kitten(new(ix + 16, y + 20), 10, a, true, true); else Icon("nagain", "\uE72C", ix, y + 3, 32, a, Pale, 14); GetButton("mget", ix + 40, y + 3, 32, a);
            double at = n.At, len = n.Song?.Length ?? 0; if (at >= 0 && len > 5) { const float BW = 230; float k = (float)Math.Clamp(at / len, 0, 1); Round(new Rect(x, y + 65, BW, 3), 1.5f, White, a * .22f); Round(new Rect(x, y + 65, Math.Max(3, BW * k), 3), 1.5f, Gold, a * .95f); float aw = Wide(m.Artist, 17, 400); if (aw < 520) Say($"{Clock(at)} / {Clock(len)}", x + aw + 16, y + 36.5f, 24, 13.5f, Pale, a * .62f, 500, true); } return; }
        float nx = after >= 0 ? after + 10 : x, ny = after >= 0 ? by : y + 32; const float H = 34;
        if (!m.Names) { const string T = "Which Song is This?"; Backing(nx, ny, Wide(T, 15.5f) + H * .92f + 20, H, a); Chip("name1", T, nx, ny, H, a, false, 15.5f, 20, p => SayMid("♪", new Rect(p.X - 10, p.Y - 13, 20, 24), 18, Gold, a)); return; }
        string t = n.State switch { Namer.States.Hearing => "Listening for the name" + new string('.', 1 + (int)(_time * 2.2f) % 3), Namer.States.Unknown => "Shazam does not know this one", Namer.States.NoAnswer => "Shazam does not answer", _ => "" }; if (t == "") return; bool can = n.State is Namer.States.Unknown or Namer.States.NoAnswer; float w = Wide(hears ? "Listening for the name..." : t, 15.5f, 500);
        Backing(nx, ny, w + 58 + (can ? 34 : 0), H, a); Kitten(new(nx + 24, ny + H / 2 + 1), 9, a, !can, hears); Say(t, nx + 42, ny, H, 15.5f, Pale, a * .92f, 500); if (can) Icon("nagain", "\uE72C", nx + w + 54, ny + 2, 30, a, Pale, 13);
    }
}
