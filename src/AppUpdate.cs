using Raden.Audio;
using Raden.Net;
namespace Raden;

/// <summary>The window's part for new versions: the box at the start, the button in the menu, and making way for the installer.</summary>
public sealed partial class App {
    readonly Updater Up = new(); bool _upSeen, _upGet; double _goT, _newsT = -1;
    /// <summary>What the update would cut off or lose, in words for the box; null when it can begin.</summary>
    string UpWhy => Rec is { State: not RecState.Idle } ? "Please save or discard your recording first." : Bb.Saving != null ? "The instruments are still being saved." : _keeping >= 0 ? "The changed song is still being saved." : EditWhy != null ? EditWhy : Bb.Set is { State: PartState.Working } ? "Raden is still taking a song apart. You can install after that." : _jobs.Any(j => j.State is JobState.Waiting or JobState.Working) ? "A song is still downloading. You can install after that." : null;
    bool UpBlocked => UpWhy != null;
    void UpdateTick() {
        M.Up = Up; M.UpWait = UpWhy; if (!_ready || Up.News == null) return;
        // the box comes by itself at the start and when the download is complete, but it does not push in front of something else
        if (_newsT < 0) _newsT = _t; bool free = !Gb.Open && !Kb.Open && !Ob.Open && !Fa.Open && !Ed.Open && !Bb.Open && !M.Help && !M.AskName && !_dlg && _grab == null && !UpBlocked;
        if (!_upSeen) { if (_t - _newsT > 60) _upSeen = true; else if (free) { _upSeen = true; ShowUpdate(); } }
        if (_upGet && Up.State == UpState.Ready) { if (free && !Up.Open) ShowUpdate(); if (Up.Open) _upGet = false; else if (!_upTold) { _upTold = true; Toast($"Raden {Up.Newest.V} is ready to install"); M.ToastT = 4; } }
        if (_upGet && Up.State == UpState.Failed) { _upGet = false; if (!Up.Open) { Toast(Up.Error); M.ToastT = 5; } }
        if (Up.State == UpState.Asking && _t > _goT) { _goT = _t + .2; if (Up.Go()) { Log.Write("closing for the update"); _forceClose = true; Close(); } }
    }
    bool _upTold; void ShowUpdate() { Up.Open = true; Up.Scroll = 0; Up.OpenT = _t; M.Help = false; }
    bool UpdateDo(string id) {
        switch (id) { case "upd": Wake(); if (Up.News != null) ShowUpdate(); else Up.Look(r => _ui.Enqueue(() => { if (r == true) { _upSeen = true; if (!Gb.Open && !Kb.Open && !Ob.Open && !Fa.Open && !Ed.Open && !_dlg) ShowUpdate(); } else { Toast(r == false ? $"You have the newest version, {Updater.Mine}" : "No answer from GitHub. Please try again later"); M.ToastT = 4; } })); return true; case "upyes": if (Up.Busy) return true; if (Up.Have) { if (!UpBlocked) Up.Install(); } else { _upGet = true; _upTold = false; Up.Open = false; Up.Load(); } return true; case "upno": if (Up.State != UpState.Asking) Up.Open = false; return true; case "upstop": Up.Stop(); _upGet = false; if (!Up.Open) Toast("Update stopped"); return true; case "upbox" or "upout": return true; } return false;
    }
    bool UpdateKey(Keys k) { if (k is Keys.F11 or (Keys.Alt | Keys.F4)) return false; if (k == Keys.Escape) Do("upno"); else if (k == Keys.Enter && _t - Up.OpenT > 1.5) Do(Up.Busy ? "upno" : "upyes"); else if (k is Keys.Down or Keys.Up) Up.Scroll += k == Keys.Down ? 50 : -50; return true; }
}
