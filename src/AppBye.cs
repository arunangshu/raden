using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;
using Raden.Audio;
namespace Raden;

public enum ByeState { Ask, Wave, Asking, Gone, Stayed, Failed }

/// <summary>Removing Raden: finds the uninstaller that belongs to this copy and starts it. Until the uninstaller says that it waits, everything can still be taken back.</summary>
public sealed class Farewell {
    [System.Runtime.InteropServices.DllImport("user32")] static extern bool AllowSetForegroundWindow(int id);
    public bool Open; /// <summary>The button has been pressed once.</summary>
    public bool Sure; public double SureAt, At; /// <summary>The settings go as well.</summary>
    public bool Wipe; /// <summary>This copy came from the installer. Own: it is there for this user only, so Windows asks nothing.</summary>
    public bool Found, Own; public long Size; public string Where = "", Error = ""; public ByeState State => _state; volatile ByeState _state; /// <summary>Windows is asking at this moment.</summary>
    public volatile bool Asks; string _exe;
    static readonly string[] _args = Environment.GetCommandLineArgs(); static string Arg(string n) { int i = Array.IndexOf(_args, n); return i >= 0 && i + 1 < _args.Length ? _args[i + 1] : null; }
    /// <summary>For tests. --play-bye yes, no or own plays everything without starting anything; --app-id is the number of a test copy, whose data lie in a folder of their own.</summary>
    static readonly string _play = Arg("--play-bye"), _id = Arg("--app-id") ?? "{8C0B7C56-6C1E-4B0E-9C62-5D1F0E7A3B92}"; static string Dir => Arg("--app-id") != null ? Path.Combine(Log.Dir, "bye-test", "Raden") : Log.Dir; static string Signal => Path.Combine(Dir, "raden-bye.txt");

    public void Turn(ByeState s, double t) { if (_state != s) Log.Write("goodbye: " + s); _state = s; At = t; Sure = false; }
    /// <summary>Is there an uninstaller for the copy that is running? It has to lie in the same folder.</summary>
    public void Look() {
        Found = false; Where = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Program.Base)); if (_play != null) { Found = _play != "none"; Own = _play == "own"; Size = 1_050_000_000; return; }
        foreach (bool own in new[] { true, false }) try {
            using var hive = RegistryKey.OpenBaseKey(own ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, RegistryView.Registry64); using var k = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + _id + "_is1"); if (k?.GetValue("InstallLocation") is not string at || k.GetValue("UninstallString") is not string un) continue;
            string exe = Path.GetFullPath(un.Trim().Trim('"')); bool Same(string a) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)).Equals(Where, StringComparison.OrdinalIgnoreCase); if (!Same(at) || !Same(Path.GetDirectoryName(exe)) || !File.Exists(exe)) continue;
            Found = true; Own = own; _exe = exe; Size = k.GetValue("EstimatedSize") is int kb ? kb * 1024L : 0; return;
        } catch (Exception e) { Log.Write("goodbye: " + e.Message); }
    }
    /// <summary>Starts the uninstaller. Windows may ask for permission first, which only comes back with the answer, so a thread of its own waits for it.</summary>
    public void Begin(double t) {
        if (State == ByeState.Asking) return; Asks = false; Turn(ByeState.Asking, t); AllowSetForegroundWindow(-1); bool own = Own, wipe = Wipe; string exe = _exe;
        if (_play != null) { Task.Run(async () => { await Task.Delay(1200); Asks = !own; await Task.Delay(own ? 300 : 3600); Asks = false; await Task.Delay(300); Turn(_play == "no" ? ByeState.Stayed : ByeState.Gone, -1); }); return; }
        new Thread(() => {
            try {
                Directory.CreateDirectory(Dir); File.Delete(Signal); string args = $"/SILENT /RADEN=\"{Dir}\"" + (wipe ? " /SETTINGS" : "");
                using var p = Process.Start(own ? new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() } : new ProcessStartInfo(exe, args) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetTempPath() });
                for (int i = 0; i < 360; i++) { if (File.Exists(Signal)) { try { File.Delete(Signal); } catch { } Turn(ByeState.Gone, -1); return; } Thread.Sleep(250); } Error = "The uninstaller did not begin."; Turn(ByeState.Failed, -1);
            } catch (Win32Exception e) when (e.NativeErrorCode == 1223) { Turn(ByeState.Stayed, -1); } // a No to Windows
            catch (Exception e) { Log.Write("goodbye: " + e.Message); Error = "The uninstaller could not be started."; Turn(ByeState.Failed, -1); }
        }) { IsBackground = true, Name = "goodbye" }.Start();
        if (!own) Task.Run(async () => { while (State == ByeState.Asking) { var ask = Process.GetProcessesByName("consent"); foreach (var q in ask) q.Dispose(); Asks = ask.Length > 0; await Task.Delay(250); } });
    }
}

/// <summary>The window's part for saying goodbye.</summary>
public sealed partial class App {
    /// <summary>How long the goodbye can be taken back before the uninstaller begins, and how long it stays after that.</summary>
    public const double ByeWait = 5, ByeLast = 3.2; readonly Farewell Fa = new();
    /// <summary>What would be lost, in words for the box.</summary>
    string ByeWhy => Rec is { State: not RecState.Idle } ? "Please save or discard your recording first." : Bb.Saving != null ? "The instruments are still being saved." : _keeping >= 0 ? "The changed song is still being saved." : EditWhy;
    void OpenBye() { if (Up.Open || Fa.Open) return; Fa.Look(); Fa.Wipe = false; Fa.Open = true; Fa.Turn(ByeState.Ask, _t); M.Help = false; Wake(); }
    void ByeTick() {
        M.Bye = Fa; M.ByeWait = ByeWhy; if (_byeBack && !Kb.Open) { _byeBack = false; OpenBye(); } if (!Fa.Open) { St.Grief = 0; return; } if (Fa.At < 0) Fa.At = _t; double t = _t - Fa.At; St.Grief = Fa.State switch { ByeState.Ask => Fa.Sure ? 2 : 1, ByeState.Stayed => 0, ByeState.Failed => 1, _ => 2 }; if (Fa.Sure && _t - Fa.SureAt > 7) Fa.Sure = false;
        if (Fa.State == ByeState.Wave) { if (ByeWhy != null) Fa.Turn(ByeState.Ask, _t); else if (t > ByeWait) Fa.Begin(_t); }
        if (Fa.State == ByeState.Stayed && !_cheered) { _cheered = true; St.Cheer(); } if (Fa.State != ByeState.Stayed) _cheered = false; if (Fa.State == ByeState.Stayed && t > 9) Fa.Open = false;
        if (Fa.State == ByeState.Gone && t > ByeLast) { Log.Write("closing for the uninstaller"); _forceClose = true; Close(); }
    }
    bool _cheered, _byeBack; /* the storage was opened from here, and closing it leads back */
    bool ByeDo(string id) {
        if (id == "bye") { OpenBye(); return true; } if (!Fa.Open) return false; var s = Fa.State;
        switch (id) {
            case "byeout": if (s is ByeState.Ask or ByeState.Stayed or ByeState.Failed) Fa.Open = false; return true; // beside the box is the same as No
            case "byeno": if (s == ByeState.Wave) { Fa.Turn(ByeState.Stayed, _t); return true; } if (s is ByeState.Ask or ByeState.Stayed or ByeState.Failed) { Fa.Open = false; if (s == ByeState.Ask) { St.Grief = 0; St.Cheer(); } } return true;
            case "byekeep": if (s == ByeState.Ask) { Fa.Open = false; _byeBack = true; OpenKeep(); } return true; // what lies there can only be deleted in its own box
            case "byewipe": Fa.Wipe = !Fa.Wipe; return true;
            case "byeyes": if (s != ByeState.Ask || !Fa.Found || ByeWhy != null) return true; if (!Fa.Sure) { Fa.Sure = true; Fa.SureAt = _t; } else if (_t - Fa.SureAt > .7) Fa.Turn(ByeState.Wave, _t); /* the second half of a double click is no answer */ return true;
            case "byedir" or "byeapps": try { using var p = Process.Start(id == "byedir" ? new ProcessStartInfo("explorer.exe") { ArgumentList = { Fa.Where }, UseShellExecute = false } : new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true }); } catch (Exception e) { Log.Write("goodbye: " + e.Message); } return true;
            case "byebox": return true;
        }
        return false;
    }
    /// <summary>Escape and Enter both mean: stay.</summary>
    bool ByeKey(Keys k) { if (k is Keys.F11 or (Keys.Alt | Keys.F4)) return false; if (k is Keys.Escape or Keys.Enter) Do("byeno"); return true; }
}
