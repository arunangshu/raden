using System.Diagnostics;
using Raden.Audio;
namespace Raden;

/// <summary>The box that shows what lies on the disk: the songs Raden remembers, and the folder of the downloads.</summary>
public sealed class KeepBox {
    public bool Open, Busy; public List<Kept> All = new(); public long Loose, Free = -1; public string[] Dirs = Array.Empty<string>(); public float Scroll; /// <summary>The button that was pressed once and asks whether it is meant.</summary>
    public string Sure = ""; public double Until; public long Total => All.Sum(k => k.Size) + Loose; /// <summary>Everything in the folder of the downloads, ticked or not, and that together with what Raden remembers.</summary>
    public long Down; int _down = -1; public long Whole => Total + Down; public void Weigh() { if (_down == Shelf.Version) return; _down = Shelf.Version; Down = Shelf.All.Where(t => !t.Away).Sum(t => t.Size); } public long Parts => All.Sum(k => k.Parts) + Loose; public int Rows => Files_ ? Files.Length : All.Count + (Loose > 0 ? 1 : 0);
    /// <summary>The second page: the folder of the downloads, which kinds are ticked there, and what is shown.</summary>
    public bool Files_; public int Hide, Seen = -1, HideSeen; public Thing[] Files = Array.Empty<Thing>(); public int[] Of = new int[7]; public long FilesSize; public bool Ticked(Stuff k) => (Hide >> (int)k & 1) == 0;
    readonly Dictionary<string, Thing> _faces = new(); static readonly Thing _loose = new() { Kind = Stuff.Parts, Folder = true };
    /// <summary>What the cover of a remembered song is taken from: its file. Null when that is not there any more.</summary>
    public Thing Face(Kept k) { if (k == null) return _loose; if (!k.Playable) return null; if (!_faces.TryGetValue(k.File, out var t)) _faces[k.File] = t = new Thing { File = k.File, Kind = Player.VideoExt.Contains(Path.GetExtension(k.File).TrimStart('.').ToLowerInvariant()) ? Stuff.Video : Stuff.Song }; return t; }
    /// <summary>A list that changes must not turn the second press of a button against another file.</summary>
    public void Refill() { if (Seen == Shelf.Version && HideSeen == Hide) return; Seen = Shelf.Version; HideSeen = Hide; var all = Shelf.All.Where(t => !t.Away).ToArray(); var was = Files; Of = new int[7]; foreach (var t in all) Of[(int)t.Kind]++; Files = all.Where(t => Ticked(t.Kind)).ToArray(); FilesSize = Files.Sum(t => t.Size); if (!was.Select(t => t.File).SequenceEqual(Files.Select(t => t.File))) Sure = ""; }
}

/// <summary>The window's part for the library: what is kept of which song, and how to be rid of it.</summary>
public sealed partial class App {
    readonly KeepBox Kb = new(); double _scanAt = -1; bool _packWas;
    void OpenKeep() { Kb.Open = true; Kb.Scroll = 0; Kb.Sure = ""; Kb.Files_ = _set.KeepFiles; Kb.Hide = _set.KeepHide; M.Help = false; Ob.Open = false; Wake(); Scan(); Shelf.Look(); }
    /// <summary>Looks through the folders without holding up the picture.</summary>
    void Scan() { if (Kb.Busy) { _scanAt = _t + .5; return; } Kb.Busy = true; _ = Task.Run(() => { var a = Library.All(); var (size, dirs) = PartSet.Loose(); long free = Library.Free; _ui.Enqueue(() => { Kb.All = a; Kb.Loose = size; Kb.Dirs = dirs; Kb.Free = free; Kb.Busy = false; if (!Kb.Files_) Kb.Sure = ""; }); }); }
    void KeepTick() { M.Keep = Kb; Kb.Weigh(); if (Kb.Open) Kb.Refill(); if (Kb.Sure != "" && _t > Kb.Until) Kb.Sure = ""; bool pack = PartSet.Packing; if (_packWas && !pack) _scanAt = _t + .2; _packWas = pack; if (_scanAt > 0 && _t > _scanAt) { _scanAt = -1; Scan(); } }
    /// <summary>True when the button has been pressed a second time.</summary>
    bool Meant(string id) { if (Kb.Sure == id) { if (_t < Kb.Until - 3.15) return false; /* the second half of a double click is no answer */ Kb.Sure = ""; return true; } Kb.Sure = id; Kb.Until = _t + 3.5; return false; }

    bool KeepDo(string id) {
        if (id == "keep") { OpenKeep(); return true; } if (!Kb.Open) return false; if (id.StartsWith("kr") || id.StartsWith("ky")) _byeBack = false; /* a song begins */ if (id is "kbox" or "kout" or "kclose") { if (id != "kbox") Kb.Open = false; return true; }
        if (id == "kfolder") { string at = Kb.Files_ ? Folders.Raden : Library.Root; try { Directory.CreateDirectory(at); using var p = Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { at }, UseShellExecute = false }); } catch (Exception e) { Log.Write("folder: " + e.Message); } return true; }
        if (id == "kparts") { if (Kb.Parts > 0 && Meant(id)) Drop(Kb.All.Where(k => k.Parts > 0).ToArray(), true, true); return true; } if (id == "kall") { if (Kb.Rows > 0 && Meant(id)) Drop(Kb.All.ToArray(), false, true); return true; } if (id == "kxloose") { if (Meant(id)) Drop(Array.Empty<Kept>(), true, true); return true; }
        if (id is "ktab0" or "ktab1") { Kb.Files_ = _set.KeepFiles = id == "ktab1"; Kb.Scroll = 0; Kb.Sure = ""; return true; } if (id.StartsWith("ktick") && int.TryParse(id[5..], out int k0)) { Kb.Hide = _set.KeepHide = Kb.Hide ^ 1 << k0; Kb.Scroll = 0; Kb.Sure = ""; return true; }
        if (id == "kzall") { if (Kb.Files.Length > 0 && Meant(id)) Bin(Kb.Files); return true; } if (id.StartsWith("kz") && int.TryParse(id[2..], out int z)) { if (z < Kb.Files.Length && Meant(id)) Bin(new[] { Kb.Files[z] }); return true; } if (id.StartsWith("kw") && int.TryParse(id[2..], out int w)) { if (w < Kb.Files.Length) ShowFile(Kb.Files[w]); return true; }
        if (id.StartsWith("ky") && int.TryParse(id[2..], out int y)) { if (y < Kb.Files.Length) { var t = Kb.Files[y]; if (t.Plays) { Kb.Open = false; PlayThing(t); } else ShowFile(t); } return true; }
        if (id.StartsWith("kx") && int.TryParse(id[2..], out int x)) { if (x < Kb.All.Count && Meant(id)) Drop(new[] { Kb.All[x] }, false, false); return true; }
        if (id.StartsWith("kr") && int.TryParse(id[2..], out int r)) { if (r < Kb.All.Count) { var k = Kb.All[r]; if (k.Playable) { Kb.Open = false; OpenFile(k.File); } else Toast("The file of this song is missing"); } return true; } return false;
    }
    /// <summary>Deletes what is kept of some songs, or only their split instruments. The files of the songs are somewhere else and stay.</summary>
    void Drop(Kept[] ks, bool onlyParts, bool loose) {
        if (Bb.Saving != null || PartSet.Packing) { Toast("One moment, instruments are being saved"); return; } var set = Bb.Set; bool mine = set != null && (loose || ks.Any(k => k.Key == P?.Key)); if (mine && set.State == PartState.Working) { Toast("Raden is splitting this song at the moment"); return; } if (mine) LeaveBand();
        var dirs = loose ? Kb.Dirs : Array.Empty<string>(); long was = Kb.Total; Kb.Busy = true; _ = Task.Run(() => { int left = 0; Thread.Sleep(120); foreach (var k in ks) if (!Library.Remove(k, onlyParts)) left++; foreach (var d in dirs) try { if (Path.GetDirectoryName(Path.GetFullPath(d)) == Path.GetFullPath(Library.Work)) Directory.Delete(d, true); } catch (Exception e) { left++; Log.Write("storage: " + e.Message); } var a = Library.All(); var (size, ds) = PartSet.Loose(); long free = Library.Free; _ui.Enqueue(() => { Kb.All = a; Kb.Loose = size; Kb.Dirs = ds; Kb.Free = free; Kb.Busy = false; Toast(left > 0 ? "Some files are in use and could not be deleted" : $"{Hud.Bytes(Math.Max(0, was - Kb.Total))} freed"); M.ToastT = 3; Log.Write($"storage: {was - Kb.Total} bytes freed"); }); });
    }
    // ---- the folder of the downloads
    void PlayThing(Thing t) { if (File.Exists(t.File)) OpenFile(t.File); else { Toast("This file is no longer there"); Shelf.Look(); } }
    /// <summary>Shows a file in its folder, or opens a folder of instruments.</summary>
    void ShowFile(Thing t) { try { bool there = t.Folder ? Directory.Exists(t.File) : File.Exists(t.File); if (!there) { Toast("This is no longer there"); Shelf.Look(); return; } using var p = Process.Start(new ProcessStartInfo("explorer.exe", t.Folder ? $"\"{t.File}\"" : $"/select,\"{t.File}\"") { UseShellExecute = false }); } catch (Exception e) { Log.Write("folder: " + e.Message); } }
    /// <summary>Moves files to the recycle bin. A song that is open is closed first.</summary>
    void Bin(Thing[] ts) {
        if (Bb.Saving != null || _keeping >= 0 || Rec.State == RecState.Saving) { Toast("One moment, something is being saved there"); return; } if (P != null && ts.Any(t => !t.Folder && Shelf.Same(t.File, P.File))) CloseFile(); var wnd = Handle;
        var th = new Thread(() => { int left = 0; try { left = Shelf.Bin(ts, wnd); } catch (Exception e) { left = ts.Length; Log.Write("recycle bin: " + e); } long size = ts.Where(t => !(t.Folder ? Directory.Exists(t.File) : File.Exists(t.File))).Sum(t => t.Size); Shelf.Look(); _ui.Enqueue(() => { string one = ts.Length == 1 ? "" : left == 0 ? $"{ts.Length} things, " : $"{ts.Length - left} of {ts.Length} things, "; Toast(left == ts.Length ? "Not deleted. It may be open in another program" : $"In the recycle bin: {one}{Hud.Bytes(size)}"); M.ToastT = 3.5f; Log.Write($"recycle bin: {ts.Length - left} of {ts.Length}"); }); }) { IsBackground = true, Name = "recycle bin" }; th.SetApartmentState(ApartmentState.STA); th.Start();
    }
    bool KeepKey(Keys k) { if (k == Keys.Escape) { Kb.Open = false; return true; } if (k is Keys.Tab or Keys.Left or Keys.Right) { KeepDo(Kb.Files_ ? "ktab0" : "ktab1"); return true; } if (k is Keys.Down or Keys.Up) { Kb.Scroll += k == Keys.Down ? 1 : -1; return true; } return k != Keys.F11 && (k & Keys.Modifiers) == 0; }

    // ---- timing with a microphone
    /// <summary>With the sound of the computer a television delays picture and music alike. Through a microphone the music arrives late and the picture still later, so the beat has to be shown ahead; how much depends on the screen.</summary>
    bool MicOnly => P == null && _set.Source == Source.Mic; string _screen = ""; bool _tv, _measuring; string TimeKey => MicOnly ? $"microphone, {_screen}" : DevName; int MicLead => _tv ? -200 : -60;
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)] struct Display { public int Size; [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 128)] public string What; public int Flags; [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 128)] public string Id; [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 128)] public string Reg; }
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string dev, uint i, ref Display d, uint flags);
    /// <summary>Which screen the window is on, and whether it is a television: those are wide, and work on every picture for a while before they show it.</summary>
    void LookAtScreen() {
        try { var d = new Display { Size = System.Runtime.InteropServices.Marshal.SizeOf<Display>() }; if (!EnumDisplayDevicesW(Screen.FromControl(this).DeviceName, 0, ref d, 1)) return; var q = d.Id.Split('#'); if (q.Length < 3 || q[1] == _screen) return; using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{q[1]}\{q[2]}\Device Parameters"); var e = k?.GetValue("EDID") as byte[]; _screen = q[1]; _tv = e is { Length: > 22 } && e[21] >= 88; Log.Write($"screen {_screen}, {(e is { Length: > 22 } ? $"{e[21]} x {e[22]} cm" : "size unknown")}{(_tv ? ", a television" : "")}"); } catch (Exception e) { Log.Write("screen: " + e.Message); }
    }
    void MeasureMic() {
        if (_measuring || !MicOnly) return; _measuring = true; Toast("Raden plays six short sounds and listens"); M.ToastT = 5; int own = _set.Offset.GetValueOrDefault(DevName) + (Cap.Bluetooth ? 170 : 0); _ = Task.Run(() => { double? ms = Echo.Measure(); _ui.Enqueue(() => { _measuring = false; if (!MicOnly) return; if (ms is double v) { OffsetMs = own - (int)Math.Round(v); Toast($"Measured: {OffsetMs} ms"); } else Toast("The microphone did not hear the loudspeakers clearly. Turn them up a little and try again."); M.ToastT = 4; }); });
    }
}
