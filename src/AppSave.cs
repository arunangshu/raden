using Raden.Audio;
namespace Raden;

/// <summary>Saving a song that is played higher or lower, faster or slower, or without some of its instruments.</summary>
public sealed partial class App {
    readonly SaveAsk Sa = new(); readonly List<Action<bool>> _ways = new(); Player _saveOf; volatile float _keeping = -1;
    bool Turned_ => P != null && (P.Semi != 0 || P.Speed != 1); bool Mixed_ => P?.Mix is { Mixed: true };
    string SongFile => Folders.Clean(P.Artist != "" ? P.Artist + " - " + P.Title : P.Title);
    void SaveTick() { M.Ask = Sa; M.Keeping = _keeping; if (Sa.Open && (P == null || P != _saveOf || Bb.Set is not { State: PartState.Done })) Sa.Open = false; }
    /// <summary>Instruments: as they are heard now, or as they are in the song?</summary>
    void AskSave(Part one) {
        if (P == null || Bb.Set is not { State: PartState.Done } set || Bb.Saving != null) return; var here = set.All.Where(p => p.Here).ToArray(); if (here.Length == 0) return; Sa.Ways.Clear(); _ways.Clear(); void Way(string t, string more, Action<bool> go) { Sa.Ways.Add((t, more)); _ways.Add(go); } string n = here.Any(p => p.Written) ? ", and the notes" : "";
        if (one != null) Way("", "", c => SaveParts(new[] { one }, false, c)); else { if (set.Mixed && set.Told != "silence") Way("As you hear it", "one file, " + set.Told, SaveSong); var some = here.Where(p => p.Solo).ToArray(); if (set.AnySolo && some.Length > 1) Way("The chosen ones", $"{some.Length} files{n}", c => SaveParts(some, true, c)); Way("Every instrument", $"{here.Length} files{n}", c => SaveParts(here, true, c)); }
        Ask(one != null ? "Save: " + one.Name : Sa.Ways.Count > 1 ? "What do you want to save?" : "Save every instrument");
    }
    /// <summary>Shows the box when there is something to choose, else goes on at once.</summary>
    void Ask(string what) { if (!Turned_ && _ways.Count == 1) { _ways[0](false); return; } Sa.What = what; Sa.Pick = 0; Sa.Speed = P.Speed; Sa.Semi = P.Semi; (Sa.From, Sa.To) = P.Map is { Key: >= 0 } k ? (KeyOf(k, 0), KeyOf(k, P.Semi)) : ("", ""); _saveOf = P; Sa.Open = true; Wake(); }
    static string KeyOf(SongMap m, int semi) => NoteTracker.Names[((m.Key + semi) % 12 + 12) % 12] + (m.Minor ? " minor" : " major");
    bool SaveDo(string id) {
        switch (id) { case "psave": KeepIt(); return true; case "sclose" or "sout": Sa.Open = false; return true; case "sbox": return true; case "schanged" or "soriginal": if (Sa.Open) { Sa.Open = false; _ways[Sa.Pick](Turned_ && id == "schanged"); } return true; }
        if (id.Length == 3 && id.StartsWith("sw")) { Sa.Pick = Math.Clamp(id[2] - '0', 0, Math.Max(0, Sa.Ways.Count - 1)); return true; }
        if (id.StartsWith("psaveto=")) { KeepSong(id[8..].TrimStart('!').Replace('~', ':'), id[8] != '!'); return true; } return false; // for tests
    }
    /// <summary>The button of the player: the song as it is heard now. With another mix and another pitch or speed, both questions are open.</summary>
    void KeepIt() {
        if (P is not { Decoded: true } || _keeping >= 0) return; if (P.Mix is { State: PartState.Working, Changed: true }) { Toast("Please wait until the song is split"); return; } if (!Mixed_) { SaveSong(true); return; } string told = P.Mix.Told; if (told == "silence") { Toast("All instruments are switched off"); return; } Sa.Ways.Clear(); _ways.Clear(); Sa.Ways.Add(("", "")); _ways.Add(SaveSong); Ask(told == "own mix" ? "Save your mix of the song" : "Save the song " + (told.StartsWith("only") ? "with " : "") + told);
    }
    string Told(bool changed, bool nice) => string.Join(", ", new[] { Mixed_ ? P.Mix.Told : "", changed ? Hud.Changed(P.Semi, P.Speed, nice) : "" }.Where(s => s != ""));
    /// <summary>changed: with the pitch and the speed of this moment, else as they are in the song. The instruments are always those that are heard.</summary>
    void SaveSong(bool changed) {
        if (P is not { Decoded: true } || _keeping >= 0) return; string how = Told(changed, false); if (how == "") return; string name = $"{SongFile} ({how})";
        Dialog(o => { using var d = new SaveFileDialog { Title = "Save the song as you hear it", Filter = Recorder.Filter, FilterIndex = 1, DefaultExt = "mp3", AddExtension = true, InitialDirectory = Folders.Raden, FileName = name, OverwritePrompt = true }; if (d.ShowDialog(o) != DialogResult.OK) return; string path = d.FileName, ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant(); if (!Recorder.Formats.Any(f => f.Ext == ext)) path += "." + Recorder.Formats[Math.Clamp(d.FilterIndex - 1, 0, Recorder.Formats.Length - 1)].Ext; _ui.Enqueue(() => KeepSong(path, changed)); });
    }
    /// <summary>The whole song, as it sounds at this moment.</summary>
    void KeepSong(string path, bool changed) {
        if (P == null || _keeping >= 0) return; if (Path.GetFullPath(path).Equals(Path.GetFullPath(P.File), StringComparison.OrdinalIgnoreCase)) { Toast("This is the song itself. Please choose another name"); return; } int semi = changed ? P.Semi : 0; double speed = changed ? P.Speed : 1; string how = Told(changed, true); var tags = new SongTags(how != "" ? $"{P.Title} ({how})" : P.Title, P.Artist, Cover: P.Art); ISound src; try { src = Mixed_ ? P.Mix.Now_() : new PcmAgain(P.Sound); } catch (Exception e) { Toast("Could not save: " + e.Message); return; } _keeping = 0;
        new Thread(() => { try { using ((IDisposable)src) Recorder.Save(new Turned(src, semi, speed).Fit(v => _keeping = v * .45f), path, tags, v => _keeping = Math.Clamp(.45f + .55f * v, 0, 1)); _ui.Enqueue(() => { Toast("Saved " + Path.GetFileName(path)); M.ToastT = 4; Log.Write("changed song saved"); }); } catch (Exception e) { Log.Write("save song: " + e); _ui.Enqueue(() => { Toast("Could not save: " + e.Message); M.ToastT = 6; }); } finally { _keeping = -1; _ui.Enqueue(() => { if (_closing && Bb.Saving == null && Rec.State == RecState.Idle) { _forceClose = true; Close(); } }); } }) { IsBackground = false, Priority = ThreadPriority.BelowNormal, Name = "save song" }.Start();
    }
}
