using Raden.Audio;
namespace Raden;

/// <summary>Saving a song that is played higher or lower, faster or slower, or without some of its instruments, and saving only a part of it.</summary>
public sealed partial class App {
    readonly SaveAsk Sa = new(); readonly List<Action<bool>> _ways = new(); Player _saveOf; volatile float _keeping = -1; bool _saveSet; (double a, double b) _cut = (-1, -1); string _to; // the part that is marked, and for tests the file instead of the question for it
    /// <summary>What goes into the file: pitch, speed, the mix of the instruments, and the part of the song, or (-1, -1) for all of it.</summary>
    readonly record struct Want(int Semi, double Speed, bool Mix, (double a, double b) Cut) { public bool Turned => Semi != 0 || Speed != 1; }
    /// <summary>With the changes that are ticked in the box, or as it is in the song.</summary>
    Want As(bool changed) => new(changed && !Sa.NoSemi ? P.Semi : 0, changed && !Sa.NoSpeed ? P.Speed : 1, Mixed_ && !Sa.NoMix, Sa.Whole ? (-1, -1) : _cut); Want Exactly(bool changed) => new(changed ? P.Semi : 0, changed ? P.Speed : 1, Mixed_, Marked);
    bool Turned_ => P != null && (P.Semi != 0 || P.Speed != 1); bool Mixed_ => P?.Mix is { Mixed: true };
    string SongFile => Folders.Clean(P.Artist != "" ? P.Artist + " - " + P.Title : P.Title);
    void SaveTick() { M.Ask = Sa; M.Keeping = _keeping; if (Sa.Open && (P == null || P != _saveOf || _saveSet && Bb.Set is not { State: PartState.Done })) Sa.Open = false; }
    (double a, double b) Marked => P?.Marks is { b: >= 0 } m ? m : (-1, -1);
    /// <summary>"0:42–1:10", or "0.42-1.10" for the name of a file.</summary>
    static string Span_((double a, double b) c, bool nice) { if (c.b < 0) return ""; bool fine = c.b - c.a < 10; string s = Hud.Clock(c.a, fine) + "–" + Hud.Clock(c.b, fine); return nice ? s : s.Replace(':', '.').Replace('–', '-'); }
    /// <summary>Instruments: as they are heard now, or as they are in the song?</summary>
    void AskSave(Part one) {
        if (P == null || Bb.Set is not { State: PartState.Done } set || Bb.Saving != null) return; var here = set.All.Where(p => p.Here).ToArray(); if (here.Length == 0) return; Sa.Ways.Clear(); _ways.Clear(); void Way(string t, string more, Action<bool> go) { Sa.Ways.Add((t, more)); _ways.Add(go); } string n = here.Any(p => p.Written) ? ", and the notes" : "";
        if (one != null) Way("", "", c => SaveParts(new[] { one }, false, c)); else { if (set.Mixed && set.Told != "silence") Way("As you hear it", "one file, " + set.Told, SaveSong); var some = here.Where(p => p.Solo).ToArray(); if (set.AnySolo && some.Length > 1) Way("The chosen ones", $"{some.Length} files{n}", c => SaveParts(some, true, c)); Way("Every instrument", $"{here.Length} files{n}", c => SaveParts(here, true, c)); }
        Ask(one != null ? "Save: " + one.Name : Sa.Ways.Count > 1 ? "What do you want to save?" : "Save every instrument", true, !Turned_ && Sa.Ways.Count == 1 && Marked.b < 0);
    }
    /// <summary>Shows the box when there is something to choose, else goes on at once.</summary>
    void Ask(string what, bool set, bool clear, string mix = "") { _cut = Marked; Sa.Part = Span_(_cut, true); Sa.Mix = mix; Sa.Whole = Sa.NoSpeed = Sa.NoSemi = Sa.NoMix = false; _saveSet = set; if (clear) { _ways[0](true); return; } Sa.What = what; Sa.Pick = 0; Sa.Speed = P.Speed; Sa.Semi = P.Semi; (Sa.From, Sa.To) = P.Map is { Key: >= 0 } k ? (KeyOf(k, 0), KeyOf(k, P.Semi)) : ("", ""); _saveOf = P; Sa.Open = true; Wake(); }
    static string KeyOf(SongMap m, int semi) => NoteTracker.Names[((m.Key + semi) % 12 + 12) % 12] + (m.Minor ? " minor" : " major");
    bool SaveDo(string id) {
        switch (id) { case "psave": KeepIt(); return true; case "sclose" or "sout": Sa.Open = false; return true; case "sbox": return true; case "spart": Sa.Whole = false; return true; case "swhole": Sa.Whole = true; return true; case "schanged" or "soriginal": if (Sa.Open) { Sa.Open = false; _ways[Sa.Pick](id == "schanged"); } return true; case "sxspeed": Sa.NoSpeed = !Sa.NoSpeed; return true; case "sxscale": Sa.NoSemi = !Sa.NoSemi; return true; case "sxmix": Sa.NoMix = !Sa.NoMix; return true; }
        if (id.Length == 3 && id.StartsWith("sw")) { Sa.Pick = Math.Clamp(id[2] - '0', 0, Math.Max(0, Sa.Ways.Count - 1)); return true; }
        if (id.StartsWith("psaveto=")) { KeepSong(id[8..].TrimStart('!').Replace('~', ':'), Exactly(id[8] != '!')); return true; } if (id.StartsWith("sto=")) { _to = id[4..].Replace('~', ':'); return true; } return false; // for tests
    }
    /// <summary>The button of the player: the song as it is heard now. When more than one thing differs from the song, a box lets each of them be left out.</summary>
    void KeepIt() {
        if (P is not { Decoded: true } || _keeping >= 0) return; if (P.Mix is { State: PartState.Working, Changed: true }) { Toast("Please wait until the song is split"); return; } string told = Mixed_ ? P.Mix.Told : ""; if (told == "silence") { Toast("All instruments are switched off"); return; }
        int n = (P.Speed != 1 ? 1 : 0) + (P.Semi != 0 ? 1 : 0) + (told != "" ? 1 : 0) + (Marked.b >= 0 ? 1 : 0); if (n == 0) return; Sa.Ways.Clear(); _ways.Clear(); Sa.Ways.Add(("", "")); _ways.Add(SaveSong); Ask("What do you want to save?", told != "", n == 1, told);
    }
    string Told(Want w, bool nice) => string.Join(", ", new[] { w.Mix ? P.Mix.Told : "", Hud.Changed(w.Semi, w.Speed, nice), Span_(w.Cut, nice) }.Where(s => s != ""));
    /// <summary>changed: with the pitch and the speed that are ticked, else as they are in the song.</summary>
    void SaveSong(bool changed) {
        if (P is not { Decoded: true } || _keeping >= 0) return; var (w, p) = (As(changed), P); if (_to is { } f) { _to = null; KeepSong(f, w); return; } string how = Told(w, false), name = how == "" ? SongFile : $"{SongFile} ({how})";
        Dialog(o => { using var d = new SaveFileDialog { Title = w.Cut.b < 0 ? "Save the song" : "Save this part of the song", Filter = Recorder.Filter, FilterIndex = 1, DefaultExt = "mp3", AddExtension = true, InitialDirectory = Folders.Raden, FileName = name, OverwritePrompt = true }; if (d.ShowDialog(o) != DialogResult.OK) return; string path = d.FileName, ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant(); if (!Recorder.Formats.Any(f => f.Ext == ext)) path += "." + Recorder.Formats[Math.Clamp(d.FilterIndex - 1, 0, Recorder.Formats.Length - 1)].Ext; _ui.Enqueue(() => { if (P != p) Toast("Another song is open now. Nothing was saved"); else KeepSong(path, w); }); });
    }
    /// <summary>The whole song or the chosen part, with the instruments as they are heard at this moment.</summary>
    void KeepSong(string path, Want w) {
        if (P == null || _keeping >= 0) return; if (Path.GetFullPath(path).Equals(Path.GetFullPath(P.File), StringComparison.OrdinalIgnoreCase)) { Toast("This is the song itself. Please choose another name"); return; } w = w with { Mix = w.Mix && Mixed_ }; bool same = !w.Turned && !w.Mix; string how = Told(w, true); var tags = new SongTags(how != "" ? $"{P.Title} ({how})" : P.Title, P.Artist, Cover: P.Art); ISound src; try { src = w.Mix ? P.Mix.Now_() : new PcmAgain(P.Sound); } catch (Exception e) { Toast("Could not save: " + e.Message); return; } _keeping = 0;
        new Thread(() => { try { using ((IDisposable)src) { var s = w.Cut.b < 0 ? src : new Piece(src, w.Cut.a, w.Cut.b); Recorder.Save(same ? s : new Turned(s, w.Semi, w.Speed).Fit(v => _keeping = v * .45f), path, tags, v => _keeping = Math.Clamp(same ? v : .45f + .55f * v, 0, 1)); } _ui.Enqueue(() => { Toast("Saved " + Path.GetFileName(path)); M.ToastT = 4; Log.Write("changed song saved"); }); } catch (Exception e) { Log.Write("save song: " + e); _ui.Enqueue(() => { Toast("Could not save: " + e.Message); M.ToastT = 6; }); } finally { _keeping = -1; _ui.Enqueue(() => { if (_closing && Bb.Saving == null && Rec.State == RecState.Idle) { _forceClose = true; Close(); } }); } }) { IsBackground = false, Priority = ThreadPriority.BelowNormal, Name = "save song" }.Start();
    }
}
