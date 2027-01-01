using Raden.Audio;
namespace Raden;

/// <summary>The window's part for the orchestra: splitting the song, the mixer, and saving the parts.</summary>
public sealed partial class App {
    readonly BandBox Bb = new(); Player _bandOf; bool _bandWas, _keepWas; double _bandT; readonly List<PartSet> _olds = new();
    static double Guess(double rate, double len, double start) => start + rate * len;
    void OpenBand() {
        if (P is not { Ready: true } || !P.Decoded || P.Key == null) { Toast("Wait a moment, Raden is still listening to the song"); return; } if (Bb.Open) { Bb.Open = false; return; } if (P.Seconds < 4) { Toast("This is too short for an orchestra"); return; }
        if (Bb.Set == null || _bandOf != P) { LeaveBand(); Bb.Set = new PartSet(P.Sound, P.Seconds, P.Key, P.Title, P.Artist); _bandOf = P; P.Mix = Bb.Set; Bb.Stage.Clear(); } bool gpu = PartSet.Card.mem >= 3500L << 20; Bb.QuickSec = Guess(_set.SplitQuick > 0 ? _set.SplitQuick : gpu ? .4 : 1.2, P.Seconds, gpu ? 5 : 3); Bb.FineSec = Guess(_set.SplitFine > 0 ? _set.SplitFine : 1.5, P.Seconds, 12); Bb.Staff = _set.Staff; Bb.Big = _set.BandBig; Bb.Px = Math.Clamp(_set.NoteWide, 40, 320); Bb.Open = true; Wake();
    }
    /// <summary>The parts of a song that is no longer played; while they are being saved they stay a little longer.</summary>
    void LeaveBand() { if (Bb.Set == null) return; if (Bb.Saving != null) _olds.Add(Bb.Set); else Bb.Set.Dispose(); Bb.Set = null; _bandOf = null; Bb.Open = false; Bb.Stage.Clear(); }
    void BandTick(float dt) {
        bool keep = Bb.Saving != null; if (!keep && _olds.Count > 0) { foreach (var o in _olds) o.Dispose(); _olds.Clear(); } if (_keepWas && !keep && _closing && _keeping < 0 && Rec.State == RecState.Idle) { _forceClose = true; Close(); } _keepWas = keep; if (Bb.Set != null && _bandOf != P) LeaveBand(); M.Band = Bb; var set = Bb.Set; bool work = set is { State: PartState.Working }; if (work && !_bandWas) { _bandT = _t; _before = (Tn.Fixed, Tn.Tier, Tn.Lines, Tn.Half); Tn.Calm = true; G.Hold(true); } if (!work && _bandWas) G.Hold(false); if (work && set.OnCard && !Tn.Veil && Math.Min(Tn.Lines, Tn.Out) > 1080) { Tn.Lines = 1080; Tune(); } if (!work && _bandWas) Sharp();
        if (_bandWas && set is { State: PartState.Done }) { double r = (_t - _bandT) / Math.Max(20, set.Seconds); if (set.Fine) _set.SplitFine = Math.Round(r, 3); else _set.SplitQuick = Math.Round(r, 3); if (!Bb.Open) Toast("The orchestra is ready"); } if (_bandWas && set is { State: PartState.Failed }) { Toast(set.Error ?? "The song could not be split"); M.ToastT = 5; Wake(); } _bandWas = work;
        // behind the large orchestra the scene is only a soft light
        bool veil = Bb.Open && Bb.Big && Hd.Covers; if (veil != Tn.Veil) { Tn.Veil = veil; Tn.Reset(); _late = 0; _wall = 16; Tune(); Log.Write($"scene {(veil ? "behind glass" : "in view")}, drawn at {R.W}x{R.H}"); }
        // Miku makes room, and every cat plays an instrument
        St.Aside = Bb.Open ? Math.Clamp((M.Pinned ? (380 + 744) / 744f : 1) * Hd.BandLeft - 1, -.74f, 0) : 0; var ps = set?.All.Where(p => p.Here && p.Written).ToArray(); if (ps is { Length: > 1 } && P != null) { double t = P.Position; var b = St.Band ??= new float[8]; St.Singer = -1; for (int i = 0; i < 8; i++) { var p = ps[i % ps.Length]; b[i] = t > set.Ready ? -1 : Math.Clamp((p.Level(t) * 70.8f - 70 - (p.Peak() - 22)) / 22, 0, 1) * (set.Share(p) > .001f ? 1 : 0); if (p.Kind == "vocals" && St.Singer < 0) St.Singer = i; } } else St.Band = null;
    }
    /// <summary>While a song is split the graphics card has less time for the picture; afterwards the picture is again what it was.</summary>
    (int f, int tier, float lines, bool half)? _before; void Sharp() { if (_before is not { } b) return; _before = null; Tn.Calm = false; if (Tn.Fixed != b.f || Tn.Tier == b.tier && Tn.Lines >= b.lines && Tn.Half == b.half) return; Tn.Tier = b.tier; Tn.Lines = b.lines; Tn.Half = b.half; Tn.Reset(); Tn.Unblock(); Tune(); Log.Write("picture as before the split"); }
    Part Seat(string id) => Bb.Set?.All.FirstOrDefault(p => p.Kind == id[2..]);
    bool BandDo(string id) {
        switch (id) {
            case "band": OpenBand(); return true; case "bclose": Bb.Open = false; return true; case "bmax": if (Bb.Set != null) Bb.Big = _set.BandBig = !Bb.Big; return true; case "bpanel" or "blane" or "bstage": return true; case "bquick" or "bfine": Bb.Set?.Start(id == "bfine"); return true; case "bstop" or "bagain": Bb.Set?.Stop(); return true; case "ball": Bb.Set?.Everyone(); Bb.Stage.Clear(); return true; case "blet" or "bstaff": Bb.Staff = _set.Staff = id == "bstaff"; return true; case "bsave": AskSave(null); return true; }
        if (id.StartsWith("bsaveto=")) { if (Bb.Set != null) KeepParts(id[8..].TrimStart('!').Replace('~', ':'), Bb.Set.All.Where(p => p.Here).ToArray(), true, Turned_ && id[8] != '!'); return true; } if (id.StartsWith("bsavesome=")) { if (Bb.Set != null) KeepParts(id[10..].TrimStart('!').Replace('~', ':'), Bb.Set.All.Where(p => p.Here && p.Solo).ToArray(), true, Turned_ && id[10] != '!'); return true; } if (id.StartsWith("bsaveone=")) { var z = id[9..].Split('=', 2); if (Seat("d:" + z[0]) is { } k) KeepParts(z[1].Replace('~', ':'), new[] { k }, false, Turned_); return true; } /* for tests */ if (id.Length < 4 || id[1] != ':' || Seat(id) is not { } q) return false;
        switch (id[0]) { case 's': q.Solo = !q.Solo; Bb.Show(q.Kind, q.Solo); return true; case 'f': Bb.Show(q.Kind, !Bb.Stage.Contains(q.Kind)); return true; case 'd': AskSave(q); return true; } return false;
    }
    bool BandGrab(string id, Point at) { if (id == "blane" && P != null) { P.Seek(Math.Clamp(Hd.BandTime(PicX(at.X)), 0, P.Seconds)); return true; } if (id.StartsWith("v:") && Seat(id) is { } q) { _grab = id; q.Vol = Hd.BandVol(q.Kind, PicX(at.X)); return true; } return false; }
    bool BandWheel(string id, int delta) { if (id == null || !Bb.Open) return false; if (id.StartsWith("v:") && Seat(id) is { } q) { q.Vol = Math.Clamp(q.Vol + Math.Sign(delta) * .05f, 0, 1); return true; } if (id is "blane" or "bstage") { Bb.Px = Math.Clamp(Bb.Px * MathF.Pow(1.12f, delta / 120f), 40, 320); _set.NoteWide = Bb.Px; return true; } return id is "bpanel" || id.Length > 2 && id[1] == ':'; }

    // ---- saving
    static readonly string Midi = "Notes as MIDI (*.mid)|*.mid";
    /// <summary>changed: with the pitch and the speed of this moment, else as they are in the song.</summary>
    void SaveParts(Part[] ps, bool many, bool changed) {
        var set = Bb.Set; if (set is not { State: PartState.Done } || Bb.Saving != null || ps.Length == 0) return; var one = many ? null : ps[0]; string song = SongFile + (changed ? $" ({Hud.Changed(P.Semi, P.Speed, false)})" : "");
        Dialog(o => { bool notes = ps.Any(p => p.Written); using var d = new SaveFileDialog { Title = one != null ? $"Save {one.Name.ToLowerInvariant()}" : ps.Length < set.All.Count(p => p.Here) ? "Save the chosen instruments" : "Save every instrument", Filter = Recorder.Filter + (notes ? "|" + Midi : ""), FilterIndex = 1, DefaultExt = "mp3", AddExtension = true, InitialDirectory = Folders.Raden, FileName = one != null ? $"{song} ({one.Name})" : song + " (parts)", OverwritePrompt = true }; if (d.ShowDialog(o) != DialogResult.OK) return; string path = d.FileName, ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant(); if (ext != "mid" && !Recorder.Formats.Any(f => f.Ext == ext)) path += "." + (d.FilterIndex > Recorder.Formats.Length ? "mid" : Recorder.Formats[Math.Clamp(d.FilterIndex - 1, 0, Recorder.Formats.Length - 1)].Ext); _ui.Enqueue(() => KeepParts(path, ps, many, changed)); });
    }
    /// <summary>Several instruments become several files: the name with the instrument behind it, in a folder of that name.</summary>
    void KeepParts(string path, Part[] ps, bool many, bool changed) {
        var set = Bb.Set; if (set == null || P == null) return; int semi = changed ? P.Semi : 0; double speed = changed ? P.Speed : 1; ISound Sound(Part p) => changed ? new Turned(set.Only(p), semi, speed) : set.Only(p); string ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant(), title = P.Title + (changed ? $" ({Hud.Changed(semi, speed, true)})" : ""), artist = P.Artist; byte[] art = P.Art; var map = P.Map; Bb.Saving = ps.Length == 1 ? ps[0].Name.ToLowerInvariant() : "parts"; Bb.Saved = 0;
        new Thread(() => { try {
            string said; if (ext == "mid") { MidiFile.Write(path, ps.Where(p => p.Written).ToArray(), map, semi, title, speed); said = "Saved " + Path.GetFileName(path); }
            else if (!many) { Recorder.Save(Sound(ps[0]), path, new SongTags($"{title} ({ps[0].Name})", artist, Cover: art), v => Bb.Saved = v); said = "Saved " + Path.GetFileName(path); }
            else { string b = Path.GetFileNameWithoutExtension(path), dir = Path.Combine(Path.GetDirectoryName(path), b); if (b.EndsWith(" (parts)")) b = b[..^8]; { string d0 = dir; for (int i = 2; Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any(); i++) dir = $"{d0} {i}"; } Directory.CreateDirectory(dir); for (int i = 0; i < ps.Length; i++) { int k = i; Bb.Saving = ps[i].Name.ToLowerInvariant(); Recorder.Save(Sound(ps[i]), Path.Combine(dir, Folders.Clean($"{b} ({ps[i].Name})") + "." + ext), new SongTags($"{title} ({ps[i].Name})", artist, title, artist, i + 1, "", art), v => Bb.Saved = (k + v) / ps.Length); } MidiFile.Write(Path.Combine(dir, Folders.Clean(b + " (notes)") + ".mid"), ps.Where(p => p.Written).ToArray(), map, semi, title, speed); said = $"Saved {ps.Length} instruments and the notes in {Path.GetFileName(dir)}"; }
            _ui.Enqueue(() => { Toast(said); M.ToastT = 4; Log.Write("parts saved"); });
        } catch (Exception e) { Log.Write("save parts: " + e); _ui.Enqueue(() => { Toast("Could not save: " + e.Message); M.ToastT = 6; }); } finally { Bb.Saving = null; } }) { IsBackground = false, Name = "save parts" }.Start();
    }
}
