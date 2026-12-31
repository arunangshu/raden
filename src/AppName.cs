using Raden.Audio;
namespace Raden;

/// <summary>The window's part for the names of the songs that the microphone hears.</summary>
public sealed partial class App {
    Namer Nm; int _nameV = -1, _answers;
    /// <summary>Only runs while the microphone is all that Raden listens to.</summary>
    void NameTick(float dt) {
        M.Namer = Nm; M.Names = _set.Names; int v = Nm.Version; if (v != _nameV) { bool first = _nameV < 0; _nameV = v; var s = Nm.Song; if (!first || s != null) { M.Title = s?.Title ?? ""; M.Artist = s?.Artist ?? ""; ApplyArt(Nm.Cover); M.SongVersion = ++_titleV; } }
        if (Nm.Song is { } h && Nm.State != Namer.States.Quiet) Rec.Hears(h.Title, h.Artist, h.Album, "", 0, Nm.Cover, Nm.At is > 0 and < 40 ? Nm.At : 5, dt);
        if (Nm.Asked != _answers) { _answers = Nm.Asked; Toast(Nm.State == Namer.States.Known && Nm.Song != null ? Nm.Song.Title : Nm.State == Namer.States.Unknown ? "Shazam does not know this one" : "Shazam does not answer"); }
    }
    bool NameDo(string id) {
        switch (id) {
            case "name1": if (_set.Names) return true; if (_set.NamesAgreed) { _set.Names = true; Toast("Raden names the songs"); } else { M.AskName = true; M.Help = false; Wake(); } return true; case "name0": _set.Names = false; Toast("Songs stay without names"); return true;
            case "nameyes": M.AskName = false; _set.NamesAgreed = _set.Names = true; return true; case "nameno" or "nout": M.AskName = false; return true; case "nbox": return true;
            case "nagain": if (!MicOnly || !_set.Names) return true; if (St.Silent) Toast("Nothing is playing"); else { Nm.Again(); Toast("Which song is this?"); } return true; } return false;
    }
}
