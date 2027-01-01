using System.Globalization;
using System.Text;
using Raden.Audio;
namespace Raden;

/// <summary>The box for choosing a song: what lies in the folder of the downloads, and songs from other folders that have been played before.</summary>
public sealed class PickBox {
    /// <summary>After the kinds of files: what lies in other folders.</summary>
    public const int Elsewhere = 7; public bool Open; public readonly GetBox Q = new(); /* the words that are looked for */ public int Kind = -1, Pick; public float Scroll; public Thing[] Rows = Array.Empty<Thing>(); public int[] Of = new int[8]; public int All; int _seen = -1, _kind = -1; string _text = "";
    static string Plain(string s) { var b = new StringBuilder(); foreach (char c in s.Normalize(NormalizationForm.FormD)) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c)); return b.ToString(); }
    static int Sort(Thing t) => t.Away ? Elsewhere : (int)t.Kind;
    /// <summary>Called for every picture; it only works when the folder, the chosen kind or the words have changed.</summary>
    public void Refill() {
        if (_seen == Shelf.Version && _kind == Kind && _text == Q.Text) return; bool other = _kind != Kind || _text != Q.Text; var was = Pick < Rows.Length && !other ? Rows[Pick] : null; _seen = Shelf.Version; _kind = Kind; _text = Q.Text; var all = Shelf.All.Where(t => t.Plays).ToArray(); All = all.Length; Of = new int[8]; foreach (var t in all) Of[Sort(t)]++; if (Kind >= 0 && Of[Kind] == 0) _kind = Kind = -1;
        var words = Plain(Q.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries); Rows = all.Where(t => Kind < 0 || Sort(t) == Kind).Where(t => words.Length == 0 || Plain($"{t.Name} {t.Title} {t.Artist} {t.Where}") is var s && words.All(s.Contains)).ToArray(); if (other) { Pick = 0; Scroll = 0; } else Pick = was == null ? 0 : Math.Max(0, Array.FindIndex(Rows, t => t.File == was.File));
    }
}

/// <summary>The window's part for choosing a song.</summary>
public sealed partial class App {
    readonly PickBox Ob = new();
    /// <summary>The songs Raden knows, or the dialog of Windows when there are none yet.</summary>
    void OpenPick() {
        if (_dlg) return; if (Ob.Open) { Browse(); return; } Shelf.Look(); if (!Shelf.All.Any(t => t.Plays) && (_shelfSeen || !Shelf.Busy)) { Browse(); return; } if (Gb.Open) CloseBox(); Kb.Open = Sa.Open = M.Help = false; Ob.Q.Set("", false); Ob.Q.Focus = true; Ob.Q.Typed = _t; Ob.Kind = -1; Ob.Scroll = 0; Ob.Pick = 0; Ob.Open = true; M.Pick = Ob; Wake();
    }
    bool _shelfSeen => Shelf.Version > 0;
    bool PickDo(string id) {
        if (!Ob.Open) return false; if (id is "oout" or "oclose") { Ob.Open = false; return true; } if (id is "obox" or "ofield") return true; if (id == "obrowse") { Browse(); return true; }
        if (id == "oweb") { string s = Ob.Q.Text; OpenBox(); if (s.Trim() != "") { Gb.Set(s, false); Look(); } return true; } if (id == "oclear") { Ob.Q.Set("", false); return true; } if (id.StartsWith("okind") && int.TryParse(id[5..], out int k)) { Ob.Kind = Ob.Kind == k ? -1 : k; return true; }
        if (id.StartsWith("or") && int.TryParse(id[2..], out int r)) { Take(r); return true; } if (id.StartsWith("ow") && int.TryParse(id[2..], out int w)) { if (w < Ob.Rows.Length) ShowFile(Ob.Rows[w]); return true; } if (id.StartsWith("otype=")) { Ob.Q.Set(id[6..], false); return true; } /* for tests */ return false;
    }
    void Take(int i) { if (i < 0 || i >= Ob.Rows.Length) return; var t = Ob.Rows[i]; if (File.Exists(t.File)) Ob.Open = false; PlayThing(t); }
    /// <summary>Keys while the box is open. False: a letter for the field.</summary>
    bool PickKey(Keys k) {
        var b = k & Keys.KeyCode; bool ct = (k & Keys.Control) != 0; Ob.Q.Typed = _t; int n = Ob.Rows.Length; void To(int i) { Ob.Pick = Math.Clamp(i, 0, Math.Max(0, n - 1)); Ob.Scroll = Math.Clamp(Ob.Scroll, Ob.Pick - Hud.PickSeen + 1, Ob.Pick); }
        switch (b) { case Keys.Escape: if (Ob.Q.Text != "") Ob.Q.Set("", false); else Ob.Open = false; return true; case Keys.F11: SetFull(!_full); return true; case Keys.Return: Take(Ob.Pick); return true; case Keys.Down: To(Ob.Pick + 1); return true; case Keys.Up: To(Ob.Pick - 1); return true; case Keys.PageDown: To(Ob.Pick + Hud.PickSeen); return true; case Keys.PageUp: To(Ob.Pick - Hud.PickSeen); return true; case Keys.O when ct: Browse(); return true; case Keys.Tab: { var ks = new[] { -1 }.Concat(Enumerable.Range(0, 8).Where(i => Ob.Of[i] > 0)).ToArray(); int at = Array.IndexOf(ks, Ob.Kind), step = (k & Keys.Shift) != 0 ? ks.Length - 1 : 1; Ob.Kind = ks[(Math.Max(0, at) + step) % ks.Length]; return true; } }
        return Edit(Ob.Q, k);
    }
}
