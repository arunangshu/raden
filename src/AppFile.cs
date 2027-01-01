using System.Collections.Concurrent;
using Raden.Audio;
using Raden.Gfx;
namespace Raden;

/// <summary>The window's part for files and recordings.</summary>
public sealed partial class App {
    Recorder Rec; Player P; Video V; int _tagV; readonly ConcurrentQueue<Action> _ui = new(); volatile bool _dlg; bool _forceClose, _closing; string _grab; float _grabX, _sureT; double _scrub; bool _toggled; RecState _recWas; int _titleV; bool _asked;
    sealed class Owner(nint h) : IWin32Window { public nint Handle => h; }
    /// <summary>Shows a dialog of Windows on a thread of its own, so that the picture goes on behind it.</summary>
    void Dialog(Action<IWin32Window> show) { if (_dlg) return; _dlg = true; if (!_cursor) { Cursor.Show(); _cursor = true; } _tipH = -1; var o = new Owner(Handle); var t = new Thread(() => { try { show(o); } catch (Exception e) { Log.Write("dialog: " + e); } finally { _dlg = false; _ui.Enqueue(() => { Activate(); Wake(); }); } }) { IsBackground = true, Name = "dialog" }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
    string DevName => P != null ? P.DeviceName : Cap?.SystemName ?? "";

    // ---- files
    /// <summary>The dialog of Windows, for files that lie somewhere else.</summary>
    void Browse() => Dialog(o => { using var d = new OpenFileDialog { Title = "Play a file in Raden", Filter = Player.Filter, InitialDirectory = Folders.Raden, CheckFileExists = true, Multiselect = false }; if (d.ShowDialog(o) == DialogResult.OK) { var f = d.FileName; _ui.Enqueue(() => OpenFile(f)); } });
    void OpenFile(string path) {
        Ob.Open = false;
        if (Rec.State is RecState.Recording or RecState.Paused) { Rec.Stop(); Toast("The recording has been stopped and kept"); } path = Path.GetFullPath(path); var old = P; DropVideo(); Log.Write("open " + Path.GetFileName(path)); P = new Player(path, An.Tracker, An.Chords.Net, An.Mood) { Volume = Math.Clamp(_set.Volume, 0, 1), Loop = _set.Loop, Muted = Environment.GetCommandLineArgs().Contains("--mute"), Wait = true }; _quiet = false; An.Listen(P); Cap.Mode = 0; old?.Dispose(); _tagV = -1; _grab = null; M.Scrub = M.Mark = -1; if (P.IsVideo) V = new Video(G, path);
    }
    bool _quiet; /// <summary>Music from other programs stops just before a file begins, not already while the file is being read.</summary>
    void QuietFirst() { if (_quiet || P is not { Ready: true }) return; _quiet = true; var p = P; Others.Pause().ContinueWith(t => { p.Wait = false; if (t.Result.Names != "") _ui.Enqueue(() => { if (P == p) { Toast("Paused " + t.Result.Names); M.ToastT = 2.5f; } }); }); }
    void DropVideo() { if (V == null) return; Hd.DropPicture(); V.Dispose(); V = null; M.V = null; M.BigVideo = false; }
    void CloseFile() { if (P == null) return; var p = P; P = null; _grab = null; M.Scrub = M.Mark = -1; DropVideo(); Cap.Mode = _set.Source; An.Listen(Cap); p.Dispose(); _songV = -1; ApplyArt(null); M.Title = M.Artist = ""; }
    /// <summary>Whatever belongs to files and recordings in one frame.</summary>
    void FileTick(float dt) {
        while (_ui.TryDequeue(out var a)) a(); _sureT = Math.Max(0, _sureT - dt); M.P = P; M.Rec = Rec; M.V = V; M.Sure = _sureT > 0; if (Rec.Error != null) { Toast(Rec.Error); M.ToastT = 5; Rec.Error = null; }
        if (_recWas == RecState.Saving && Rec.State == RecState.Idle && _closing) { _forceClose = true; Close(); } _recWas = Rec.State;
        QuietFirst(); MediaTick(dt); GetTick(dt); BandTick(dt); KeepTick(); if (P == null && Np.Playing && (_set.Source & Source.System) != 0) Rec.Hears(Np, dt); if (P == null) return; if (P.Error != null) { Toast(P.Error); M.ToastT = 5; CloseFile(); M.P = null; M.V = null; return; } if (P.IsVideo && V == null && !_noVideo) V = new Video(G, P.File); if (P.TagsVersion != _tagV) { _tagV = P.TagsVersion; M.Title = P.Title; M.Artist = P.Artist; ApplyArt(P.Art); M.SongVersion = ++_titleV + 100000; }
        V?.Update(P.Position + (P.Playing ? .025 * P.Pace : 0), P.Playing, _t, P.Pace); if (Held(_grab)) { _holdT += dt; float every = _grab[0] == 't' ? .30f : .10f; for (; _holdT > .45f; _holdT -= every) Turn(_grab); }
    }
    bool Bt => P != null ? P.Bluetooth : Cap.Bluetooth && Cap.Mode != Source.Mic;

    bool FileDo(string id) {
        if (PickDo(id) || KeepDo(id) || BandDo(id) || GetDo(id) || MediaDo(id)) return true;
        switch (id) {
            case "upload": OpenPick(); return true;
            case "rec": if (P != null) return true; if (Rec.State is RecState.Idle or RecState.Paused) Rec.Start(); return true;
            case "recpause": Rec.Pause(); return true; case "recstop": Rec.Stop(); if (Rec.State == RecState.Kept) SaveRecording(); return true; case "recsave": SaveRecording(); return true;
            case "recdrop": if (_sureT > 0) { Rec.Discard(); _sureT = 0; Toast("Recording discarded"); } else _sureT = 3; return true;
            case "fclose": CloseFile(); return true; case "player": return true; }
        if (id.StartsWith("size=")) { var z = id[5..].Split('x'); ClientSize = new Size(int.Parse(z[0]), int.Parse(z[1])); return true; } if (id.StartsWith("recto=")) { Convert_(Path.Combine(Path.GetTempPath(), "raden-rec", id[6..])); return true; } /* for tests */ if (P == null) return false; if (Turn(id) || PartDo(id)) return true; if (id.StartsWith("speed=")) { P.Speed = double.Parse(id[6..], System.Globalization.CultureInfo.InvariantCulture); return true; } if (id.StartsWith("seek=")) { P.Seek(double.Parse(id[5..], System.Globalization.CultureInfo.InvariantCulture)); return true; } switch (id) { case "play": if (P.Ready) P.Toggle(); return true; case "back10": Jump(-10); return true; case "fwd10": Jump(10); return true; case "loop": P.Loop = _set.Loop = !P.Loop; Toast(P.Loop ? "Repeats this file" : "Plays once"); return true; case "mute": P.Muted = !P.Muted; return true; case "vid": M.BigVideo = !M.BigVideo; return true; } return false;
    }
    // ---- pitch and speed: − and + in the readout; holding the button goes on
    float _holdT; static bool Held(string id) => id is "tr-" or "tr+" or "sp-" or "sp+";
    bool Turn(string id, bool say = false) {
        if (P == null) return false; int was = P.Semi; switch (id) { case "tr-": P.Semi--; break; case "tr+": P.Semi++; break; case "tr0": P.Semi = 0; break; case "sp-": P.Speed -= .05; break; case "sp+": P.Speed += .05; break; case "sp0": P.Speed = 1; break; default: return false; } Log.Write($"pitch {P.Semi:+0;-0;0} speed {P.Speed:0.00}");
        if (say) { int n = Math.Abs(P.Semi); Toast(id[0] == 's' ? $"Speed {P.Speed:0.##}×" : n == 0 ? "Original pitch" : $"{n} half tone{(n > 1 ? "s" : "")} {(P.Semi > 0 ? "higher" : "lower")}"); M.ToastT = .9f; } return true;
    }
    void Jump(double s) { if (P is { Ready: true }) P.Seek(Math.Clamp(P.Position + s, 0, P.Seconds)); }
    void Loud(float v) { P.Muted = false; P.Volume = _set.Volume = Math.Clamp(v, 0, 1); Toast($"Volume {P.Volume * 100:0} %"); M.ToastT = .7f; }

    // ---- dragging: along the song (the further from the line, the finer) and the volume
    float PicX(int x) => x * R.OutH / (float)Math.Max(1, ClientSize.Height);
    bool Grab(string id, Point at) { if (EditGrab(id, at) || PartGrab(id, at) || GetGrab(id, at) || BandGrab(id, at) || MediaGrab(id, at)) return true; if (P != null && Held(id)) { _grab = id; _holdT = 0; Turn(id); return true; } if (P == null || id is not ("seek" or "vol" or "lane")) return false; if (id == "lane") { P.Seek(Hd.LaneAt(PicX(at.X))); return true; } _grab = id; _grabX = PicX(at.X); if (id == "vol") { P.Muted = false; P.Volume = _set.Volume = Hd.VolAt(_grabX); } else { _scrub = Math.Clamp(Hd.SeekAt(_grabX), 0, 1) * P.Seconds; M.Scrub = _scrub; M.Fine = 1; } return true; }
    void GrabMove(Point at) { if (Held(_grab) || EditMove(at) || PartMove(at) || PeekMove(at)) return; float x = PicX(at.X); if (_grab.StartsWith("v:")) { if (Seat(_grab) is { } q) q.Vol = Hd.BandVol(q.Kind, x); else _grab = null; return; } if (Field_(_grab) is { } tf) { tf.Move(Hd.FieldAt(x, tf), true); return; } bool media = _grab is "mseek" or "mvol"; if (media ? !MediaOn : P == null) { _grab = null; M.Scrub = -1; return; } if (_grab == "mvol") { SetVolume(Hd.VolAt(x), false); return; } if (_grab == "vol") { P.Volume = _set.Volume = Hd.VolAt(x); return; } double len = media ? Np.Length : P.Seconds; float away = Hd.SeekAway(PicX(at.Y)); M.Fine = Finer(away); if (M.Fine == 1) _scrub = Hd.SeekAt(x) * len; else _scrub += (Hd.SeekAt(x) - Hd.SeekAt(_grabX)) * len * M.Fine; _grabX = x; _scrub = Math.Clamp(_scrub, 0, len); M.Scrub = _scrub; }
    void GrabEnd() { Ed.Drag = false; PartDrop(); PeekDrop(); if (_grab == "seek" && P != null) P.Seek(_scrub); else if (_grab == "mseek" && MediaOn) Np.Seek(_scrub); _grab = null; M.Scrub = -1; M.Fine = 1; }
    bool FileWheel(string id, int delta, bool shift) { if (PartWheel(id, Math.Sign(delta))) return true; if (Fa.Open) return true; if (Ed.Open && !Up.Open) return EditWheel(id, delta); if (Up.Open) { Up.Scroll -= Math.Sign(delta) * 70; return true; } if (Kb.Open) { Kb.Scroll -= Math.Sign(delta); return true; } if (Ob.Open) { Ob.Scroll -= Math.Sign(delta); return true; } if (BandWheel(id, delta) || MediaWheel(id, delta, shift)) return true; if (P == null || id == null) return false; if (id is "tr-" or "tr+" or "tr0" or "sp-" or "sp+" or "sp0") return Turn(id[..2] + (delta > 0 ? "+" : "-")); if (id is "vol" or "mute") { Loud(P.Volume + Math.Sign(delta) * .04f); return true; } if (id is "seek" or "lane") { Jump(Math.Sign(delta) * (shift ? .1 : 1)); return true; } return id is "player" or "play" or "back10" or "fwd10" or "vid" or "no"; }
    bool FileKey(Keys k) {
        switch (k) { case Keys.Control | Keys.V or Keys.Control | Keys.L: AskLink(); return true; case Keys.D when MediaOn || MicOnly && Nm.Song != null: GetPlaying(); return true; case Keys.Control | Keys.O or Keys.U: OpenPick(); return true; case Keys.Control | Keys.R: if (P == null) Do(Rec.State == RecState.Recording ? "recpause" : Rec.State == RecState.Kept ? "recsave" : "rec"); return true; case Keys.Control | Keys.S: if (Rec.State is RecState.Recording or RecState.Paused) Do("recstop"); else if (Rec.State == RecState.Kept) Do("recsave"); return true; }
        if (MediaKey(k)) return true; if (P == null) return false; if (k == Keys.O) { Do("band"); return true; } if (k == Keys.F && Bb.Open) { Do("bmax"); return true; } if (k == Keys.Escape && Bb.Open && !M.Help) { if (Bb.Big) Do("bmax"); else Bb.Open = false; return true; } Keys b = k & Keys.KeyCode; bool sh = (k & Keys.Shift) != 0, ct = (k & Keys.Control) != 0; switch (b) { case Keys.Space: Do("play"); return true; case Keys.Left: if (ct && P.Map != null) P.Seek(P.Map.Bar(P.Position, -1)); else Jump(sh ? -1 : -5); return true; case Keys.Right: if (ct && P.Map != null) P.Seek(P.Map.Bar(P.Position, 1)); else Jump(sh ? 1 : 5); return true; case Keys.Oemplus or Keys.Add: return Turn("tr+", true); case Keys.OemMinus or Keys.Subtract: return Turn("tr-", true); case Keys.OemPeriod: return Turn("sp+", true); case Keys.Oemcomma: return Turn("sp-", true); case Keys.Up: Loud(P.Volume + .05f); return true; case Keys.Down: Loud(P.Volume - .05f); return true; case Keys.L: Do("loop"); return true; case Keys.A when !ct: Do("parta"); return true; case Keys.B when !ct: Do("partb"); return true; case Keys.Home: P.Seek(0); return true; case Keys.MediaPlayPause: Do("play"); return true; } return false;
    }
    protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); e.Effect = _ready && (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText)) ? DragDropEffects.Copy : DragDropEffects.None; }
    protected override void OnDragDrop(DragEventArgs e) { base.OnDragDrop(e); if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f && File.Exists(f[0])) _ui.Enqueue(() => { if (f[0].EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) { Activate(); TakeCookies(f[0]); return; } if (Ed.Open && IsPic(f[0])) { Activate(); if (Ed.Cover) TakePic(f[0]); return; } OpenFile(f[0]); Activate(); Wake(); }); else if (e.Data.GetData(DataFormats.UnicodeText) is string s && Net.Finder.IsLink(s.Trim())) _ui.Enqueue(() => { Activate(); AskLink(s.Trim()); Look(); }); }

    // ---- recordings
    void SaveRecording() { if (Rec.State == RecState.Kept) Dialog(o => { var f = AskName(o); if (f != null) Convert_(f); }); }
    string AskName(IWin32Window o) {
        string n = Folders.Clean(Rec.Title); if (n == "") n = $"Recording {DateTime.Now:yyyy-MM-dd HH-mm}"; string dir = Folders.Raden; if (Recorder.Formats.Any(f => File.Exists(Path.Combine(dir, n + "." + f.Ext)))) for (int i = 2; ; i++) if (!Recorder.Formats.Any(f => File.Exists(Path.Combine(dir, $"{n} ({i}).{f.Ext}")))) { n = $"{n} ({i})"; break; }
        using var d = new SaveFileDialog { Title = "Save the recording", Filter = Recorder.Filter, FilterIndex = 1, DefaultExt = "mp3", AddExtension = true, InitialDirectory = dir, FileName = n, OverwritePrompt = true }; if (d.ShowDialog(o) != DialogResult.OK) return null; string path = d.FileName, ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant(); return Recorder.Formats.Any(f => f.Ext == ext) ? path : path + "." + Recorder.Formats[Math.Clamp(d.FilterIndex - 1, 0, Recorder.Formats.Length - 1)].Ext;
    }
    void Convert_(string path) => new Thread(() => { try { Rec.Save(path); _ui.Enqueue(() => { Toast("Saved " + Path.GetFileName(path)); M.ToastT = 3.5f; Log.Write("recording saved"); }); } catch (Exception e) { Log.Write("save: " + e); _ui.Enqueue(() => { _closing = false; Toast("Could not save: " + e.Message); M.ToastT = 6; }); } }) { IsBackground = false, Name = "save" }.Start();
    /// <summary>True when the window may close; otherwise it asks what becomes of the recording first.</summary>
    bool MayClose() {
        if (_forceClose || Rec == null || _quitAt > 0) return true; if (Rec.State == RecState.Saving) { _closing = true; Toast("Closes when the recording is saved"); return false; } if (Ed.Busy) { _closing = true; Toast("Closes when the song is saved"); return false; } if (Bb.Saving != null || _keeping >= 0) { _closing = true; Toast(_keeping >= 0 ? "Closes when the song is saved" : "Closes when the instruments are saved"); return false; } Rec.Stop(); if (Rec.State != RecState.Kept) return true;
        Dialog(o => { var save = new TaskDialogButton("Save"); var drop = new TaskDialogButton("Discard"); var pg = new TaskDialogPage { Caption = "Raden", Heading = "Save the recording?", Text = $"There is a recording of {Hud.Clock(Rec.Seconds)} that has not been saved.", Icon = TaskDialogIcon.None, AllowCancel = true, Buttons = { save, drop, TaskDialogButton.Cancel }, DefaultButton = save }; var r = TaskDialog.ShowDialog(o.Handle, pg); if (r == drop) { Rec.Discard(); _ui.Enqueue(() => { _forceClose = true; Close(); }); } else if (r == save) { var f = AskName(o); if (f != null) { _closing = true; Convert_(f); } } }); return false;
    }
}
