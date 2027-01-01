using System.Collections.Concurrent;
using Raden.Net;
namespace Raden;

/// <summary>The box for links and searches: what is typed, what was found, what is chosen.</summary>
public sealed class GetBox {
    public enum Phases { Ask, Looking, Choose, Error, Sign } public bool Open, Video, FromPlayer; public Phases Phase; public string Text = "", Step = ""; public float StepP = -1, Scroll; public int Caret, Anchor, Pick, Most = 600; public string Nl = " "; /* what a new line becomes */ public double Typed; public Findings F, Back; public Song Want; public NetError Error; public bool Focus = true; /// <summary>The way to a sign-in: why it is needed, how the check went (0 nothing yet, 1 asking, 2 good, 3 not good), and what to do with it afterwards.</summary>
    public string Why = "", SignSays = ""; public int SignState; public Phases Before; public Action After;
    public readonly ConcurrentDictionary<string, (byte[] px, int w, int h)> Thumbs = new(); public int Version;
    /// <summary>The result that is heard or asked for, or -1; its sound, what is known about it, and what went wrong.</summary>
    public int Heard = -1; public PeekSound Voice; public Peek Now; public string PeekSays = "", Ff; public float PeekP = -1; public NetError PeekError; public double PeekScrub = -1; public readonly ConcurrentDictionary<string, Peek> Peeks = new();
    /// <summary>What lies on the disk already and fits the song that is asked for, and which results are there too.</summary>
    public List<(Audio.Thing t, double like)> Own = new(); public volatile HashSet<int> Has = new(); /// <summary>The chosen result has been downloaded before in this form, and the file it became when that is not shown above.</summary>
    public bool Twice; public Audio.Thing Mine;
    public bool Selected => Caret != Anchor; public int From => Math.Min(Caret, Anchor); public int To => Math.Max(Caret, Anchor); public string Marked => Text[From..To];
    public void Set(string t, bool all) { Text = t.Replace('\n', ' ').Replace("\r", "").Trim(); if (Text.Length > Most) Text = Text[..Most]; Caret = Text.Length; Anchor = all ? 0 : Caret; }
    public void Put(string t) { t = t.Replace("\r", "").Replace("\n", Nl).Replace('\t', ' '); int f = From; Text = Text[..f] + t + Text[To..]; if (Text.Length > Most) Text = Text[..Most]; Caret = Anchor = Math.Min(Text.Length, f + t.Length); }
    public void Move(int to, bool mark) { Caret = Math.Clamp(to, 0, Text.Length); if (!mark) Anchor = Caret; }
    public int Word(int dir) { int i = Caret; if (dir < 0) { while (i > 0 && !char.IsLetterOrDigit(Text[i - 1])) i--; while (i > 0 && char.IsLetterOrDigit(Text[i - 1])) i--; } else { while (i < Text.Length && char.IsLetterOrDigit(Text[i])) i++; while (i < Text.Length && !char.IsLetterOrDigit(Text[i])) i++; } return i; }
}

/// <summary>The window's part for bringing in songs from the internet.</summary>
public sealed partial class App {
    readonly GetBox Gb = new(); readonly List<Job> _jobs = new(); CancellationTokenSource _look; string _lastLink = "";
    /// <summary>The song that another program plays, looked up on YouTube with everything Windows knows about it.</summary>
    void GetPlaying() {
        var s = PlayerSong(); if (s == null) return; OpenBox(); Gb.FromPlayer = true; Gb.Want = s; Gb.Set(s.Words, true); Search(s);
    }
    Song PlayerSong() {
        Song s; if (MicOnly && Nm.Song is { } h) s = new Song(h.Title, h.Artist, h.Album, h.Length, Nm.Cover, ""); else if (!MediaOn || Np.Title == "") return null; else s = new Song(Np.Title, Np.Artist, Np.Album, Np.Length, Np.Art, "", Np.AlbumArtist, Np.Track); if (!MicOnly && Np.Album == "") { var n = Finder.Names(Np.Title, Np.Artist, Np.Length); s = s with { Title = n.Title, Artist = n.Artist, AlbumArtist = "" }; } return s;
    }
    void OpenBox() { Stop(); HushAll(); Gb.Own.Clear(); Gb.Mine = null; Gb.Twice = false; _ownKey = null; Audio.Shelf.Look(); Gb.Peeks.Clear(); Ob.Open = false; Gb.Open = true; Gb.Phase = GetBox.Phases.Ask; Gb.F = Gb.Back = null; Gb.Want = null; Gb.Error = null; Gb.FromPlayer = false; Gb.After = null; Gb.Video = _set.GetVideo; Gb.Thumbs.Clear(); Gb.Version++; Gb.Focus = true; Gb.Set("", false); M.Help = false; Wake(); _ = Task.Run(async () => { try { await Tools.YtDlp(null, default); } catch { } }); }
    void AskLink(string link = null) { OpenBox(); if (link == null) try { var c = Clipboard.ContainsText() ? Clipboard.GetText() : ""; if (c.Length < 600 && Finder.IsLink(c) && c.Trim() != _lastLink) link = c; } catch { } if (link != null) Gb.Set(link, true); }
    void CloseBox() { Stop(); HushAll(); Gb.Open = false; Gb.F = Gb.Back = null; } void Stop() { _look?.Cancel(); _look = null; }

    void Begin(Func<Action<string, float>, CancellationToken, Task<Findings>> what) {
        Stop(); HushAll(); var me = _look = new CancellationTokenSource(); Gb.Phase = GetBox.Phases.Looking; Gb.Step = "Looking"; Gb.StepP = -1; Gb.Error = null; _ = Task.Run(async () => {
            try { var f = await what((s, p) => { if (_look == me) { Gb.Step = s; Gb.StepP = p; } }, me.Token); _ui.Enqueue(() => { if (_look == me && Gb.Open) Show(f); }); } catch (OperationCanceledException) when (me.IsCancellationRequested) { } catch (Exception e) { if (e is not NetError) Log.Write("look: " + e); _ui.Enqueue(() => { if (_look != me) return; Gb.Error = e as NetError ?? new("other", "That did not work."); Gb.Phase = GetBox.Phases.Error; }); } });
    }
    void Search(Song s) => Begin((t, c) => Finder.Search(s, t, c));
    /// <summary>What Enter does: a link is read, words are searched. Words that were changed still mean the song of the player.</summary>
    void Look() { string q = Gb.Text.Trim(); if (q == "") return; if (Finder.IsLink(q)) { _lastLink = q; Gb.Want = null; Gb.FromPlayer = false; } var w = Gb.Want; Gb.Back = null; if (w != null && q == w.Words) { Search(w); return; } if (w != null) { Begin(async (t, c) => (await Finder.Search(new Song(q, "", "", w.Length), t, c)) with { Want = w }); return; } Begin((t, c) => Finder.Look(q, t, c)); }
    void Show(Findings f) { Gb.F = f; Gb.Pick = 0; Gb.Scroll = 0; Gb.Phase = GetBox.Phases.Choose; Gb.Focus = false; Thumbs(f); }
    void Thumbs(Findings f) { var ct = _look?.Token ?? default; foreach (var u in f.Hits.Select(h => h.Thumb).Where(u => u != null && u.StartsWith("http")).Distinct().Take(60).Where(u => !Gb.Thumbs.ContainsKey(u))) _ = Task.Run(async () => { try { var b = await Tools.Http.GetByteArrayAsync(u, ct); using var im = Image.FromStream(new MemoryStream(b)); int w = 208, h = 117; using var bm = new Bitmap(w, h); using (var g = Graphics.FromImage(bm)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; double k = Math.Max(w / (double)im.Width, h / (double)im.Height); float dw = (float)(im.Width * k), dh = (float)(im.Height * k); g.DrawImage(im, (w - dw) / 2, (h - dh) / 2, dw, dh); } var px = Gfx.Gpu.Pixels(bm); for (int i = 0; i < px.Length; i += 4) { (px[i], px[i + 2]) = (px[i + 2], px[i]); px[i + 3] = 255; } Gb.Thumbs[u] = (px, w, h); } catch { } }); }

    void Fetch() {
        if (Gb.Phase != GetBox.Phases.Choose || Gb.F == null || Gb.Pick >= Gb.F.Hits.Count) return; var h = Gb.F.Hits[Gb.Pick]; if (h.Of != null) { Gb.Back = Gb.F; Gb.Want = h.Of; Gb.Set(h.Of.Words, true); Search(h.Of); return; }
        if (_jobs.Any(q => q.State is JobState.Waiting or JobState.Working && q.What.Url == h.Url && q.Video == Gb.Video)) { Toast("This one is on its way already"); return; } var s = Gb.F.Want ?? Finder.Names(h.Title, h.Channel, h.Length); if (Rec.State == Audio.RecState.Saving) { Toast("One moment, the recording is being saved"); return; } Hush(); var j = new Job(h, s, Gb.Video, null); Task<string> soon = null; if (h.Info == null && _ask is { } q && q.Url == h.Url && !q.Failed) { bool pic = Gb.Video; soon = q.Work.ContinueWith(async t => t.IsCompletedSuccessfully && (!t.Result.Quick || t.Result.Good && !pic) && DateTime.UtcNow - t.Result.Asked < TimeSpan.FromHours(3) ? t.Result.Info : pic ? await Finder.Info(h.Url, default) : null).Unwrap(); _ask = null; /* the download takes the answer over */ } j.Warm(soon);
        Dialog(o => { string to = AskPlace(o, s, j.Video); if (to == null) { j.Stop(); return; } j.To = to; _ui.Enqueue(() => { CloseBox(); _jobs.Add(j); j.Start(); Log.Write($"download '{h.Title}' as {(j.Video ? "mp4" : "mp3")}"); }); });
    }
    string AskPlace(IWin32Window o, Song s, bool video) {
        string ext = video ? "mp4" : "mp3", n = Audio.Folders.Clean(s.Artist != "" ? s.Artist + " - " + s.Title : s.Title), dir = Audio.Folders.Raden; if (n == "") n = "Song"; string b = n; for (int i = 2; File.Exists(Path.Combine(dir, n + "." + ext)); i++) n = $"{b} ({i})"; if (_testDir != null) return Path.Combine(_testDir, n + "." + ext);
        using var d = new SaveFileDialog { Title = video ? "Save the video" : "Save the song", Filter = video ? "MP4 video|*.mp4" : "MP3 sound|*.mp3", DefaultExt = ext, AddExtension = true, InitialDirectory = dir, FileName = n, OverwritePrompt = true }; if (d.ShowDialog(o) != DialogResult.OK) return null; return Path.GetExtension(d.FileName).Equals("." + ext, StringComparison.OrdinalIgnoreCase) ? d.FileName : d.FileName + "." + ext;
    }
    string _testDir; // for tests: no dialog, straight into this folder

    // ---- what is there already
    string _ownKey, _hasKey, _haveKey; int _ownPick;
    /// <summary>Compares the song that is asked for with the files on the disk: the words while they are typed, then the result that is chosen.</summary>
    void OwnTick() {
        int v = Audio.Shelf.Version; if (MediaOn || MicOnly) { string k = v + "|" + (MicOnly ? Nm.Song?.Title + "|" + Nm.Song?.Artist : Np.Title + "|" + Np.Artist + "|" + Math.Round(Np.Length)); if (k != _haveKey) { _haveKey = k; M.Have = PlayerSong() is { } q && Audio.Shelf.Find(q) is { Count: > 0 } f && f[0].like >= Audio.Shelf.Sure; } } else { M.Have = false; _haveKey = null; }
        if (!Gb.Open) return; bool list = Gb.Phase == GetBox.Phases.Choose && Gb.F is { Hits.Count: > 0 }; string text = Gb.Text.Trim(), key = $"{v}|{Gb.Phase}|{text}|{Gb.Video}|{(list ? Gb.F.GetHashCode() : 0)}"; var hit = list && Gb.Pick < Gb.F.Hits.Count && Gb.F.Hits[Gb.Pick].Of == null ? Gb.F.Hits[Gb.Pick] : null; bool anew = key != _ownKey; if (!anew && Gb.Pick == _ownPick) return; _ownKey = key; _ownPick = Gb.Pick;
        if (anew) { // the card stays while another result is chosen, so that the rows never move under the mouse
            Song s = null; bool typing = false; string url = null; if (Gb.Phase == GetBox.Phases.Sign || list && Gb.F.Hits[0].Of != null) { } else if (list) { s = Gb.F.Want ?? (Finder.IsLink(text) || text == "" ? Finder.Names(Gb.F.Hits[0].Title, Gb.F.Hits[0].Channel, Gb.F.Hits[0].Length) : Finder.Typed(text)); url = Gb.F.Hits[0].Url; } else if (Gb.Want != null && text == Gb.Want.Words) s = Gb.Want; else if (Finder.IsLink(text)) url = Finder.Clean(text); else if (text != "") { s = Finder.Typed(text); typing = Gb.Phase == GetBox.Phases.Ask; }
            var own = Audio.Shelf.Find(s, url, typing, Gb.Video); if (own.Count > 0 && own[0].like >= Audio.Shelf.Sure) own = own.Where(o => o.like >= Audio.Shelf.Sure || Audio.Shelf.Twins(own[0].t, o.t)).Select(o => (o.t, Math.Max(o.like, Audio.Shelf.Sure))).ToList(); Gb.Own = own.Take(2).ToList(); }
        // the result that is chosen: what the download button would fetch once more
        var mine = hit == null ? new() : Audio.Shelf.Find(Gb.F.Want ?? Finder.Names(hit.Title, hit.Channel, hit.Length), hit.Url, false, Gb.Video).Where(o => o.like >= Audio.Shelf.Sure).Select(o => o.t).ToList(); foreach (var (t, like) in Gb.Own) if (mine.Count > 0 && like >= Audio.Shelf.Sure && !mine.Contains(t) && Audio.Shelf.Twins(mine[0], t)) mine.Add(t); Gb.Twice = mine.Any(t => t.Kind == Audio.Stuff.Video == Gb.Video); Gb.Mine = mine.FirstOrDefault(t => !Gb.Own.Any(o => o.t == t)); if (mine.Any(t => Gb.Own.Any(o => o.t == t))) Gb.Mine = null;
        string hk = list ? v + "|" + Gb.F.GetHashCode() : ""; if (hk == _hasKey) return; _hasKey = hk; Gb.Has = new(); if (!list) return; var fd = Gb.F; _ = Task.Run(() => { var has = new HashSet<int>(); for (int i = 0; i < fd.Hits.Count; i++) { var h = fd.Hits[i]; if (Audio.Shelf.Find(h.Of, h.Of == null ? h.Url : null).Any(x => x.like >= (h.Of == null ? 1 : Audio.Shelf.Sure))) has.Add(i); } _ui.Enqueue(() => { if (Gb.F == fd) Gb.Has = has; }); });
    }

    void GetTick(float dt) {
        M.Get = Gb; M.Jobs = _jobs; PeekTick(dt); OwnTick(); if (Gb.Open) _idleT = Math.Min(_idleT, .1f);
        for (int i = _jobs.Count - 1; i >= 0; i--) { var j = _jobs[i]; if (j.State == JobState.Stopped) { _jobs.RemoveAt(i); Toast("Download stopped"); } else if (j.State == JobState.Done) { _jobs.RemoveAt(i); Toast("Saved " + Path.GetFileName(j.To)); M.ToastT = 3.5f; Audio.Shelf.Look(); if (File.Exists(j.To)) { OpenFile(j.To); } } else if (j.State == JobState.Failed && !j.Told) { j.Told = true; Wake(); } }
    }
    void Retry(Job j) { _jobs.Remove(j); var n = j.Again(); _jobs.Add(n); n.Start(); }
    /// <summary>Shows how to get a sign-in that lasts. YouTube replaces the cookies of a browser that stays open, so they come from a private window that is closed afterwards.</summary>
    void ShowSign(string why, Action after) { Stop(); HushAll(); if (Gb.Phase != GetBox.Phases.Sign) Gb.Before = Gb.Phase; Gb.Phase = GetBox.Phases.Sign; Gb.Why = why; Gb.SignSays = ""; Gb.SignState = 0; Gb.After = after; Gb.Focus = false; }
    void PickCookies() => Dialog(o => { using var d = new OpenFileDialog { Title = "Choose the cookies file with your YouTube sign-in", Filter = "Cookies (*.txt)|*.txt", InitialDirectory = Audio.Folders.Downloads, CheckFileExists = true }; if (d.ShowDialog(o) == DialogResult.OK) { var f = d.FileName; _ui.Enqueue(() => TakeCookies(f)); } });
    void TakeCookies(string file) {
        if (!Gb.Open) OpenBox(); if (Gb.Phase != GetBox.Phases.Sign) ShowSign("", null); var bad = Cookies.Import(file); if (bad != null) { Gb.SignState = 3; Gb.SignSays = bad; return; } Gb.SignState = 1; Gb.SignSays = "Asking YouTube"; int v = Gb.Version;
        _ = Task.Run(async () => { var ok = await Cookies.Works(default); _ui.Enqueue(() => { if (!Gb.Open || Gb.Version != v || Gb.Phase != GetBox.Phases.Sign) return; if (ok == false) { Gb.SignState = 3; Gb.SignSays = "YouTube no longer accepts these cookies. Please save new ones."; return; } Gb.SignState = 2; Gb.SignSays = ok == true ? "It works. Raden uses it only when YouTube insists." : "Stored. YouTube did not answer, so it is not checked yet."; var a = Gb.After; Gb.After = null; if (a != null) a(); }); });
    }

    bool GetDo(string id) {
        switch (id) { case "link": AskLink(); return true; case "mget": GetPlaying(); return true; }
        if (id.StartsWith("job")) { int i = int.Parse(id[4..]); if (i >= _jobs.Count) return true; var j = _jobs[i]; if (id[3] == 'x') { if (j.State == JobState.Failed) _jobs.RemoveAt(i); else j.Stop(); } else if (j.Error?.Kind == "auth") { OpenBox(); ShowSign(j.Error.Message, () => { CloseBox(); Retry(j); }); } else Retry(j); return true; }
        if (id.StartsWith("ask=")) { AskLink(id[4..].Replace('~', ':').Replace('^', ',')); Look(); return true; } if (id.StartsWith("type=")) { if (!Gb.Open) OpenBox(); Gb.Set(id[5..], false); return true; } if (id.StartsWith("cookies=")) { TakeCookies(id[8..].Replace('~', ':')); return true; } if (id.StartsWith("into=")) { _testDir = id[5..].Replace('~', ':'); return true; } /* for tests */ if (!Gb.Open) return false; if (PeekDo(id)) return true;
        if (id.StartsWith("gown") && int.TryParse(id[4..], out int o)) { if (o < Gb.Own.Count) { var t = Gb.Own[o].t; if (File.Exists(t.File)) CloseBox(); PlayThing(t); } return true; } if (id.StartsWith("gowf") && int.TryParse(id[4..], out int d)) { if (d < Gb.Own.Count) ShowFile(Gb.Own[d].t); return true; } if (id == "gowm") { var t = Gb.Mine; if (t != null) { if (File.Exists(t.File)) CloseBox(); PlayThing(t); } return true; }
        if (id.StartsWith("gr") && int.TryParse(id[2..], out int r)) { if (Gb.F != null && r < Gb.F.Hits.Count) { bool twice = r == Gb.Pick && _t - _rowT < .4; Gb.Pick = r; Gb.Focus = false; if (Gb.F.Hits[r].Of != null || twice) Fetch(); _rowT = _t; } return true; }
        switch (id) {
            case "gclose": case "gout": CloseBox(); return true; case "gbox": Gb.Focus = false; return true; case "gfield": Gb.Focus = true; return true; case "gfind": Look(); return true; case "gpaste": try { if (Clipboard.ContainsText()) { Gb.Set(Clipboard.GetText(), false); if (Finder.IsLink(Gb.Text)) Look(); } } catch { } return true;
            case "gsound": Gb.Video = _set.GetVideo = false; return true; case "gvideo": Gb.Video = _set.GetVideo = true; return true; case "gget": Fetch(); return true; case "gback": if (Gb.Back != null) { Stop(); HushAll(); var b = Gb.Back; Gb.Back = null; Gb.Want = null; _look = new(); Show(b); Gb.Set("", false); } return true;
            case "gagain": if (Gb.Want != null && Gb.Text == Gb.Want.Words) Search(Gb.Want); else Look(); return true; case "gsign": if (Gb.Phase == GetBox.Phases.Error) ShowSign(Gb.Error.Message, () => GetDo("gagain")); else ShowSign("Most songs need no sign-in. YouTube asks for one now and then, and always for some videos.", null); return true;
            case "gpick": PickCookies(); return true; case "gstore1": Web("https://chromewebstore.google.com/detail/get-cookiestxt-locally/cclelndahbckbenkjhflpdbgdldlbecc"); return true; case "gstore2": Web("https://addons.mozilla.org/firefox/addon/cookies-txt/"); return true; case "gcopy": try { Clipboard.SetText("https://www.youtube.com/robots.txt"); Toast("Copied: youtube.com/robots.txt"); } catch { } return true; case "gsback": Gb.Phase = Gb.Before == GetBox.Phases.Looking ? GetBox.Phases.Ask : Gb.Before; Gb.After = null; Gb.Focus = Gb.Phase == GetBox.Phases.Ask; return true; case "gforget": Cookies.Forget(); Toast("The sign-in has been deleted"); return true; }
        return false;
    }
    double _rowT; static void Web(string url) { try { using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception e) { Log.Write("web: " + e.Message); } }
    /// <summary>Keys while the box is open. False: the key is a letter for the field.</summary>
    bool GetKey(Keys k) {
        var b = k & Keys.KeyCode; bool sh = (k & Keys.Shift) != 0, ct = (k & Keys.Control) != 0; Gb.Typed = _t; bool list = Gb.Phase == GetBox.Phases.Choose && Gb.F != null; int n = Gb.F?.Hits.Count ?? 0;
        switch (b) {
            case Keys.Escape: CloseBox(); return true; case Keys.F11: SetFull(!_full); return true; case Keys.Return: if (Gb.Phase == GetBox.Phases.Sign) PickCookies(); else if (Gb.Focus || !list) Look(); else Fetch(); return true; case Keys.Tab: Gb.Focus = !Gb.Focus && Gb.Phase != GetBox.Phases.Sign; return true;
            case Keys.Space when list && !Gb.Focus && !ct: Hear(Gb.Heard >= 0 && Gb.PeekError == null ? Gb.Heard : Gb.Pick); return true; case Keys.Left or Keys.Right when Gb.Voice != null && !Gb.Focus && !ct: PeekSeek(Gb.Voice.Position + (b == Keys.Left ? -5 : 5) / (sh ? 5.0 : 1)); return true;
            case Keys.Down when list: if (Gb.Focus) Gb.Focus = false; else Gb.Pick = Math.Min(n - 1, Gb.Pick + 1); Hd.ShowRow(Gb); return true; case Keys.Up when list: Gb.Pick = Math.Max(0, Gb.Pick - 1); Gb.Focus = false; Hd.ShowRow(Gb); return true; }
        if (ct && b == Keys.V && Gb.Phase == GetBox.Phases.Sign) return true; if (ct && b == Keys.V || Gb.Focus) return Edit(Gb, k); return (b is >= Keys.A and <= Keys.Z or >= Keys.D0 and <= Keys.D9 or Keys.Space) || ct;
    }
    /// <summary>The keys of a text field. False: a letter, or nothing the field knows.</summary>
    static bool Edit(GetBox g, Keys k) {
        var b = k & Keys.KeyCode; bool sh = (k & Keys.Shift) != 0, ct = (k & Keys.Control) != 0; void All() { g.Move(0, false); g.Move(g.Text.Length, true); }
        if (ct && b == Keys.V) { try { if (Clipboard.ContainsText()) { if (!g.Focus) { g.Focus = true; All(); } g.Put(Clipboard.GetText().Trim()); } } catch { } return true; }
        switch (b) {
            case Keys.Left: g.Move(ct ? g.Word(-1) : g.Selected && !sh ? g.From : g.Caret - 1, sh); return true; case Keys.Right: g.Move(ct ? g.Word(1) : g.Selected && !sh ? g.To : g.Caret + 1, sh); return true; case Keys.Home: g.Move(0, sh); return true; case Keys.End: g.Move(g.Text.Length, sh); return true;
            case Keys.Back: if (!g.Selected) g.Move(ct ? g.Word(-1) : g.Caret - 1, true); g.Put(""); return true; case Keys.Delete: if (!g.Selected) g.Move(ct ? g.Word(1) : g.Caret + 1, true); g.Put(""); return true; }
        if (ct) { if (b == Keys.A) All(); else if (b is Keys.C or Keys.X && g.Selected) { try { Clipboard.SetText(g.Marked); } catch { } if (b == Keys.X) g.Put(""); } return (k & Keys.Alt) == 0; } return false;
    }
    /// <summary>The text field that takes what is typed, or null.</summary>
    GetBox Typing => Ed.Open ? Ed.Page == EditPage.Info && !Ed.Busy && !Up.Open ? Ed.At : null : Ob.Open ? Ob.Q : Gb.Open && Gb.Focus ? Gb : null; GetBox Field_(string id) => Ed.Open && Ed.Words && !Ed.Busy && id is { Length: > 2 } && id[0] == 'e' && id[1] is 'f' or 'n' && int.TryParse(id[2..], out int ei) && ei < Ed.Rows.Count ? id[1] == 'n' ? Ed.Rows[ei].Name : Ed.Rows[ei].Q : id == "ofield" ? Ob.Q : id == "gfield" ? Gb : null;
    protected override void OnKeyPress(KeyPressEventArgs e) { base.OnKeyPress(e); if (Typing is not { } g || char.IsControl(e.KeyChar)) return; g.Put(e.KeyChar.ToString()); g.Typed = _t; e.Handled = true; }
    /// <summary>A click into the text puts the caret there.</summary>
    bool GetGrab(string id, Point at) { if (Gb.Open && PeekGrab(id, at)) return true; if (Field_(id) is not { } g) return false; if (Ed.Open) Ed.Focus(g); g.Focus = true; g.Move(Hd.FieldAt(PicX(at.X), g), (ModifierKeys & Keys.Shift) != 0); g.Typed = _t; _grab = id; return true; }
    bool GetWheel(string id, int delta) { if (!Gb.Open) return false; Gb.Scroll -= Math.Sign(delta) * 1; return true; }
}
