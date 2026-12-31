namespace Raden;

/// <summary>Fits the picture to the graphics card. The monitor keeps its own mode. The 3D scene is drawn with as many lines as the card can manage and enlarged, and the finished picture has a size limit per tier, because filling a 4K screen is work too.
/// It aims for 60 pictures a second, since that is what makes dancing look right, and trims detail before it lets the picture get soft. A card that cannot hold 60 at about 720 lines gets an even 30 and more lines instead.</summary>
public sealed class Tuner {
    public static readonly string[] Names = { "Low", "Medium", "High" };
    /// <summary>What a tier costs compared with High (measured on Intel Iris Xe), the fewest lines worth keeping before the next tier down looks better, and the most lines of the finished picture.</summary>
    static readonly float[] Cost = { .46f, .66f, 1 }; static readonly int[] Floor = { 640, 900, 1200 }, Cap = { 1080, 1440, 9999 };
    public int Tier = 2, Fixed = -1, Window = 1080; public float Lines = 4320; public bool Half; double _since, _slow, _fast, _blockUntil, _back, _raised = -99, _holdUntil; float _wasMs, _wasLines; int _n;

    int OutOf(int tier) => Math.Min(Window, Cap[tier]);
    /// <summary>Lines of the finished picture, and the part of them that the 3D scene is drawn with.</summary>
    public int Out => OutOf(Tier);
    /// <summary>The scene lies behind frosted glass: 240 lines and little detail are enough there, and the finished picture keeps its size.</summary>
    public bool Veil; public int Detail => Veil ? 0 : Tier;
    public float Scale => Veil ? Math.Clamp(240f / Out, .05f, 1) : Math.Clamp(Lines / Out, .1f, 1);
    float Now => Math.Min(Lines, Out);

    /// <summary>First guess, before anything has been measured.</summary>
    public void Guess(long vram) { if (vram < 1L << 30) { Tier = 0; Lines = 720; } else if (vram < 3L << 30) { Tier = 1; Lines = 1080; } }
    /// <summary>Forget old failures, for example after the user chose another setting.</summary>
    public void Unblock() { _blockUntil = _holdUntil = 0; _wasLines = 0; _raised = -99; }
    /// <summary>Another job of Raden uses the card for a while: the times measured now say nothing about the picture.</summary>
    public bool Calm;
    public void Reset() { _since = _slow = _fast = _back = 0; _n = 0; }
    static float Fit(float lines, float ms, float aim) => lines * MathF.Pow(aim / ms, .60f); // part of the work does not depend on the number of lines
    /// <summary>The window changed size. When everything fitted before, start from what the card has shown it can do.</summary>
    public void Resize(int window, float ms) { if (Lines >= Out && window > Window && ms > 0) Lines = Fit(Out, ms, 12.5f); Window = window; Reset(); }

    /// <summary>Call once per drawn picture with the time it took. Returns true when tier, lines or rate changed.</summary>
    public bool Step(float ms, float dt, double t) {
        if (Calm || Veil) return false;
        _since += dt; _n++; if (_n < 8 || _since < .45 || ms <= 0) return false; float full = Half ? 33.3f : 16.7f; int top = Fixed >= 0 ? Fixed : 2, low = Fixed >= 0 ? Fixed : 0;
        if (ms > full * .88f) { _slow += dt; _fast = 0; } else if (ms < full * .56f) { _fast += dt; _slow = 0; } else _slow = _fast = 0;
        if (_slow > (ms > full * 1.6f ? .12 : .9) && t > _holdUntil) {
            // fewer lines did not help, so something else is the limit (heat, power, another program): take the sharper picture back and wait
            if (_wasLines > 0) { float l0 = _wasLines; bool futile = ms > _wasMs * .93f; _wasLines = 0; if (futile) { _holdUntil = t + 45; return Set(Tier, l0); } }
            float was = Now; int wasTier = Tier; bool wasHalf = Half; void Note() { if (Tier == wasTier && Half == wasHalf) { _wasLines = was; _wasMs = ms; } }
            if (t - _raised < 20) _blockUntil = t + 600; // the last step up was one too many: leave it alone for a while
            for (int k = Tier; k >= low && !Half; k--) { float l = Fit(Now, ms * Cost[k] / Cost[Tier], 16.7f * .76f); if (l >= Math.Min(k == Fixed ? 640 : Floor[k], OutOf(k) * .95f)) { Set(k, l); Note(); return true; } }
            float lines = Math.Max(480, Fit(Now, ms * Cost[low] / Cost[Tier], 33.3f * .76f)); if (Half && Tier == low && lines >= Now) { _slow = 0; return false; } Half = true; Set(low, lines); Note(); return true;
        }
        float back = Half ? Fit(Now, ms, 16.7f * .70f) : 0; _back = Half && back >= Math.Min(760, Out) ? _back + dt : 0; if (_back > 10 && t > _blockUntil) { Half = false; _raised = t; return Set(Tier, back); } // 60 is within reach again
        if (_fast > 8 && t > _blockUntil) {
            if (Now < Out) { _raised = t; return Set(Tier, Math.Min(Now * 1.3f, Fit(Now, ms, full * .72f))); }
            if (Tier < top && ms * Cost[Tier + 1] / Cost[Tier] < full * .70f) { _raised = t; return Set(Tier + 1, Now); } _fast = 0;
        }
        return false;
    }
    bool Set(int tier, float lines) { Tier = tier; lines = Math.Min(lines, Out); if (Out - lines < Out * .04f) lines = Out; Lines = lines; Reset(); return true; }
}
