using Raden.Audio;
namespace Raden;

/// <summary>The window's part for the mouse pointer: which form it has at this place, and how brightly it glows with the music.</summary>
public sealed partial class App {
    Tip _tip = Tip.Arrow; nint _tipH = -1; int _edge = 1; /* the part of the window under the mouse, 1 for the picture */ double _pressAt = -9; long _tipBeat = -1; float _tipEn, _tipPulse, _tipLit; readonly bool _showTip = Environment.GetCommandLineArgs().Contains("--pointer"); /* for tests: the pointer is drawn into the picture */

    /// <summary>The form that fits what the mouse would do here.</summary>
    Tip Form_() {
        if (_edge != 1) return _edge switch { 10 or 11 => Tip.Wide, 12 or 15 => Tip.Tall, 13 or 17 => Tip.Fall, 14 or 16 => Tip.Rise, _ => Tip.Arrow }; if (_pull != null) return _pullN >= 4 ? Tip.None : Tip.Shut; // by then the paw in the picture has reached the screen
        if (_grab == "edpic") return Tip.Move; if (_grab != null) return Field_(_grab) != null ? Tip.Text : Held(_grab) ? Tip.Press : Tip.Wide; if (_drag) return _moved ? Tip.Move : Tip.Arrow; var s = Hit(_last); if (s == null) return Tip.Arrow; if (Up.Open && Up.State == Net.UpState.Asking || Fa.Open && Fa.State is ByeState.Asking or ByeState.Gone) return Hd.Pulls(s) != null ? Tip.Wait : Tip.Arrow;
        if (s == "no") return Tip.No; if (s == "edpic" && Ed.Page == EditPage.Crop) return Tip.Move; if (Ed.Open && Ed.Busy && s.StartsWith("ed")) return Tip.Wait; if (Field_(s) != null) return Tip.Text; if (s is "pa" or "pb" || s == "seek" && P is { Ready: true } && (_shift || (ModifierKeys & Keys.Shift) != 0)) return Tip.Wide; if (Hd.Pulls(s) != null) return Tip.Open; if (Hud.Empty(s)) return Tip.Arrow; return _t - _pressAt < .13 || MouseButtons == MouseButtons.Left && _t - _pressAt < 60 && !_byHand ? Tip.Press : Tip.Hand;
    }
    /// <summary>Just before the picture is drawn: form and light of the pointer, and the box that is pulled goes to where the mouse is at this moment.</summary>
    void PointTick(float dt) {
        if (!_ready) return; Paws.For(TextScale, DeviceDpi); Paws.Light(Hd.Tint); if (_pull != null && !Capture && !_byHand) { _pull = null; Hd.LetGo(); }
        // quiet music lets it breathe, strong music lets it flash with every beat, most of all on the first of the bar
        bool on = M.Locked && !M.Silent; float ph = (float)(M.Beat - Math.Floor(M.Beat)); long beat = (long)Math.Floor(M.Beat); float first = ((beat % Math.Max(2, M.Meter)) + M.Meter) % Math.Max(2, M.Meter) == 0 ? 1 : .78f; _tipEn += (Math.Clamp(M.Energy, 0, 1) - _tipEn) * (1 - MathF.Exp(-dt * (M.Energy > _tipEn ? 3 : 1.2f))); _tipPulse = on ? MathF.Exp(-ph * 3.6f) * first : _tipPulse * MathF.Exp(-dt * 5);
        _tipLit = Math.Clamp(M.Silent ? .13f + .07f * MathF.Sin((float)_t * 1.5f) : .16f + .30f * _tipEn + _tipPulse * (.26f + .74f * _tipEn), 0, 1); _litLo = Math.Min(_litLo, _tipLit); _litHi = Math.Max(_litHi, _tipLit); if (on && beat != _tipBeat) { if (_tipBeat >= 0) Hd.Beat_(first * _tipEn); _tipBeat = beat; }
        var at = _last; bool here = true; if (!_byHand) { var q = Cursor.Position; here = Capture || Paws.Over(Handle); at = PointToClient(q); if (here && !ClientRectangle.Contains(at)) { if (_edge == 1 && !Capture) _edge = 2; } else _edge = 1; }
        _tip = Form_(); var one = Paws.Get(_tip, _tipLit, (int)(_t * 5)); nint h = one?.H ?? 0; if (here && !_dlg && !_byHand && h != _tipH) { _tipH = h; Paws.Show(h); } if (!here) _tipH = -1;
        var mid = Paws.Middle(_tip == Tip.None ? Tip.Shut : _tip); Hd.Point(PicX(at.X), PicX(at.Y), PicX(1000) / 1000 * mid.X, PicX(1000) / 1000 * mid.Y, PicX(1000) / 1000 * Paws.Radius, _tip == Tip.Press ? Math.Min(1, _tipLit + .25f) : _tipLit, here && _edge == 1 && _cursor && _idleT < 2.6f);
        if (_pull != null || _showTip) Hd.SetHand(Paws.Get(_pull != null ? Tip.Shut : _tip, _tipLit, (int)(_t * 5)), PicX(1000) / 1000, _showTip); else Hd.SetHand(null, 1, false); if (_pull == null) return;
        if (!_pulled && Math.Abs(at.X - _down.X) + Math.Abs(at.Y - _down.Y) > 4) _pulled = true; Hd.Drag(_pull, PicX(at.X) - PicX(_down.X), PicX(at.Y) - PicX(_down.Y)); _pullN++;
    }
    /// <summary>Pixels of the screen for one unit of what Raden writes.</summary>
    float TextScale => Hd.Scale * ClientSize.Height / Math.Max(1f, R.OutH); int _pullN; float _litLo = 1, _litHi; string LitRange() { var s = $"{_litLo:0.00}..{_litHi:0.00} energy {_tipEn:0.00}"; _litLo = 1; _litHi = 0; return s; }
    /// <summary>For tests: at=XxY puts the mouse there, move=XxY moves it, down and up press and let go.</summary>
    bool Mouse_(string id) {
        if (id is "down" or "up") { var e = new MouseEventArgs(MouseButtons.Left, 1, _last.X, _last.Y, 0); if (id == "down") OnMouseDown(e); else OnMouseUp(e); return true; } if (id.StartsWith("edge=")) { _edge = int.Parse(id[5..]); return true; }
        if (!id.StartsWith("at=") && !id.StartsWith("move=")) return false; var z = id[(id.IndexOf('=') + 1)..].Split('x'); var p = new Point(int.Parse(z[0]), int.Parse(z[1])); if (id[0] == 'a') _last = p; else OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, p.X, p.Y, 0)); return true;
    }
    /// <summary>Windows asks for the pointer whenever the mouse moves over the window or its frame.</summary>
    protected override void WndProc(ref Message m) { if (m.Msg == 0x20 && _ready && !_dlg) { _edge = unchecked((short)(long)m.LParam); var o = Paws.Get(_edge == 1 ? _tip : Form_(), _tipLit, (int)(_t * 5)); Paws.Show(_tipH = o?.H ?? 0); m.Result = 1; return; } base.WndProc(ref m); }
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (_ready) Paws.For(TextScale, DeviceDpi, true); } // the size may have been changed in the settings of Windows
}
