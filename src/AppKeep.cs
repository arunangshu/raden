using System.Diagnostics;
using Raden.Audio;
namespace Raden;

/// <summary>The box that shows what Raden keeps on the disk.</summary>
public sealed class KeepBox {
    public bool Open, Busy; public List<Kept> All = new(); public long Loose, Free = -1; public string[] Dirs = Array.Empty<string>(); public float Scroll; /// <summary>The button that was pressed once and asks whether it is meant.</summary>
    public string Sure = ""; public double Until; public long Total => All.Sum(k => k.Size) + Loose; public long Parts => All.Sum(k => k.Parts) + Loose; public int Rows => All.Count + (Loose > 0 ? 1 : 0);
}

/// <summary>The window's part for the library: what is kept of which song, and how to be rid of it.</summary>
public sealed partial class App {
    readonly KeepBox Kb = new(); double _scanAt = -1; bool _packWas;
    void OpenKeep() { Kb.Open = true; Kb.Scroll = 0; Kb.Sure = ""; M.Help = false; Wake(); Scan(); }
    /// <summary>Looks through the folders without holding up the picture.</summary>
    void Scan() { if (Kb.Busy) { _scanAt = _t + .5; return; } Kb.Busy = true; _ = Task.Run(() => { var a = Library.All(); var (size, dirs) = PartSet.Loose(); long free = Library.Free; _ui.Enqueue(() => { Kb.All = a; Kb.Loose = size; Kb.Dirs = dirs; Kb.Free = free; Kb.Busy = false; }); }); }
    void KeepTick() { M.Keep = Kb; if (Kb.Sure != "" && _t > Kb.Until) Kb.Sure = ""; bool pack = PartSet.Packing; if (_packWas && !pack) _scanAt = _t + .2; _packWas = pack; if (_scanAt > 0 && _t > _scanAt) { _scanAt = -1; Scan(); } }
    /// <summary>True when the button has been pressed a second time.</summary>
    bool Meant(string id) { if (Kb.Sure == id) { Kb.Sure = ""; return true; } Kb.Sure = id; Kb.Until = _t + 3.5; return false; }

    bool KeepDo(string id) {
        if (id == "keep") { OpenKeep(); return true; } if (!Kb.Open) return false; if (id is "kbox" or "kout" or "kclose") { if (id != "kbox") Kb.Open = false; return true; }
        if (id == "kfolder") { try { Directory.CreateDirectory(Library.Root); using var p = Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { Library.Root }, UseShellExecute = false }); } catch (Exception e) { Log.Write("folder: " + e.Message); } return true; }
        if (id == "kparts") { if (Kb.Parts > 0 && Meant(id)) Drop(Kb.All.Where(k => k.Parts > 0).ToArray(), true, true); return true; } if (id == "kall") { if (Kb.Rows > 0 && Meant(id)) Drop(Kb.All.ToArray(), false, true); return true; } if (id == "kxloose") { if (Meant(id)) Drop(Array.Empty<Kept>(), true, true); return true; }
        if (id.StartsWith("kx") && int.TryParse(id[2..], out int x)) { if (x < Kb.All.Count && Meant(id)) Drop(new[] { Kb.All[x] }, false, false); return true; }
        if (id.StartsWith("kr") && int.TryParse(id[2..], out int r)) { if (r < Kb.All.Count) { var k = Kb.All[r]; if (k.Playable) { Kb.Open = false; OpenFile(k.File); } else Toast("The song file is no longer where it was"); } return true; } return false;
    }
    /// <summary>Deletes what is kept of some songs, or only their split instruments. The files of the songs are somewhere else and stay.</summary>
    void Drop(Kept[] ks, bool onlyParts, bool loose) {
        if (Bb.Saving != null || PartSet.Packing) { Toast("One moment, instruments are being saved"); return; } var set = Bb.Set; bool mine = set != null && (loose || ks.Any(k => k.Key == P?.Key)); if (mine && set.State == PartState.Working) { Toast("Raden is splitting this song at the moment"); return; } if (mine) LeaveBand();
        var dirs = loose ? Kb.Dirs : Array.Empty<string>(); long was = Kb.Total; Kb.Busy = true; _ = Task.Run(() => { int left = 0; Thread.Sleep(120); foreach (var k in ks) if (!Library.Remove(k, onlyParts)) left++; foreach (var d in dirs) try { if (Path.GetDirectoryName(Path.GetFullPath(d)) == Path.GetFullPath(Library.Work)) Directory.Delete(d, true); } catch (Exception e) { left++; Log.Write("storage: " + e.Message); } var a = Library.All(); var (size, ds) = PartSet.Loose(); long free = Library.Free; _ui.Enqueue(() => { Kb.All = a; Kb.Loose = size; Kb.Dirs = ds; Kb.Free = free; Kb.Busy = false; Toast(left > 0 ? "Some files are in use and could not be deleted" : $"{Hud.Bytes(Math.Max(0, was - Kb.Total))} freed"); M.ToastT = 3; Log.Write($"storage: {was - Kb.Total} bytes freed"); }); });
    }
    bool KeepKey(Keys k) { if (k == Keys.Escape) { Kb.Open = false; return true; } if (k is Keys.Down or Keys.Up) { Kb.Scroll += k == Keys.Down ? 1 : -1; return true; } return k != Keys.F11 && (k & Keys.Modifiers) == 0; }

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
