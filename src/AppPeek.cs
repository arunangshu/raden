using Raden.Audio;
using Raden.Net;
namespace Raden;

/// <summary>Listening to a search result before it is downloaded.</summary>
public sealed partial class App {
    /// <summary>The questions about one video. Only the chosen result is asked about ahead of time; asking about all of them would annoy the site.</summary>
    sealed class Asking { public string Url; public Task<Peek> Work; public readonly CancellationTokenSource Stop = new(); public volatile string Step = ""; public volatile float P = -1; public bool Failed => Work.IsFaulted || Work.IsCanceled; }
    Asking _ask; string _askAt; float _askT; CancellationTokenSource _hear; bool _own; Player _ownP; Task<Others.Held> _others; bool _again; double _sayT;

    Asking Ask(Found h) {
        if (_ask != null && _ask.Url == h.Url && !_ask.Failed) return _ask; _ask?.Stop.Cancel(); var q = _ask = new Asking { Url = h.Url }; q.Work = Task.Run(async () => { var k = await Finder.Listen(h.Url, h.Info, q.Stop.Token, (s, p) => { q.Step = s; q.P = p; }); if (!k.Quick) h.Info = k.Info; if (k.Length <= 0) k.Length = h.Length; Gb.Peeks[h.Url] = k; return k; }); _ = q.Work.ContinueWith(t => { if (t.Exception?.InnerException is { } e and not OperationCanceledException) Log.Write("ahead of a preview: " + e.Message); }); return q;
    }
    /// <summary>Plays one of the results, or stops it when it is the one that plays.</summary>
    void Hear(int r) {
        if (Gb.Phase != GetBox.Phases.Choose || Gb.F == null || r < 0 || r >= Gb.F.Hits.Count) return; var h = Gb.F.Hits[r]; if (h.Of != null) return; if (Gb.Heard == r && Gb.PeekError == null) { Hush(); return; } if (Rec.State == RecState.Recording) { Toast("The recording would hear the preview. Pause it first"); M.ToastT = 3.5f; return; }
        Hush(false); _again = false; Gb.Pick = r; Gb.Focus = false; Hd.ShowRow(Gb); Listen(h, r);
    }
    void Listen(Found h, int r) {
        Gb.Heard = r; Gb.PeekError = null; Gb.PeekSays = "Asking for the sound"; Gb.PeekP = -1; var me = _hear = new CancellationTokenSource(); var q = Gb.Peeks.TryGetValue(h.Url, out var have) && DateTime.UtcNow - have.Asked < TimeSpan.FromHours(3) ? null : Ask(h); float vol = Math.Clamp(_set.Volume, 0, 1); if (vol < .05f) vol = .5f; if (Environment.GetCommandLineArgs().Contains("--mute")) vol = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
        _ = Task.Run(async () => { try {
            var ff = Tools.Ffmpeg((s, p) => { if (_hear == me) { Gb.PeekSays = s; Gb.PeekP = p; } }, me.Token); var k = q != null ? await q.Work.WaitAsync(me.Token) : have; string f = await ff; var v = new PeekSound(f, k, k.Start, vol); Log.Write($"preview '{h.Title}' from {k.Start:0} s of {k.Length:0} s, favourite part {k.Hot:0}, {k.Pages.Length} sheets, known after {sw.ElapsedMilliseconds} ms");
            _ui.Enqueue(() => { if (_hear != me || Gb.Heard != r) { v.Dispose(); return; } Gb.Voice = v; Gb.Now = k; Gb.Ff = f; _heardT = sw; });
        } catch (OperationCanceledException) when (me.IsCancellationRequested) { } catch (Exception e) { _ui.Enqueue(() => { if (_hear == me) Fail(e as NetError ?? new("other", "This one cannot be heard before it is downloaded.")); }); } });
    }
    System.Diagnostics.Stopwatch _heardT;
    void Fail(NetError e) { Gb.Voice?.Dispose(); Gb.Voice = null; Gb.Now = null; Gb.PeekError = e; _sayT = _t; LetOwn(); }
    /// <summary>Ends the listening. The song that was paused for it goes on, unless the next preview follows at once.</summary>
    void Hush(bool own = true) { _hear?.Cancel(); _hear = null; if (Gb.Voice is { } v) { if (Gb.Now is { } k) k.Left = v.Ended ? -1 : v.Position; v.Dispose(); } Gb.Voice = null; Gb.Now = null; Gb.Heard = -1; Gb.PeekError = null; Gb.PeekScrub = -1; if (_grab == "gline") _grab = null; if (own) LetOwn(); }
    /// <summary>Also forgets what was asked ahead of time.</summary>
    void HushAll() { Hush(); _ask?.Stop.Cancel(); _ask = null; _askAt = null; }
    /// <summary>Two songs at once help nobody: the own one waits.</summary>
    void HoldOwn() { if (_own) return; _own = true; if (P is { Playing: true }) { P.Toggle(); _ownP = P; } _others = Others.Pause(); }
    void LetOwn() { _own = false; var p = _ownP; _ownP = null; if (p != null && P == p && !P.Playing) P.Toggle(); var o = _others; _others = null; o?.ContinueWith(t => Others.Resume(t.Result)); }
    void PeekSeek(double t) { if (Gb.Voice is { } v && Gb.Now is { } k) v.Seek(Math.Clamp(t, 0, Math.Max(0, k.Length - 1))); }

    void PeekTick(float dt) {
        if (!Gb.Open) return; bool list = Gb.Phase == GetBox.Phases.Choose && Gb.F != null && Gb.Pick < Gb.F.Hits.Count; var h = list ? Gb.F.Hits[Gb.Pick] : null;
        // the chosen one is asked about as soon as the choice rests
        if (h != null && h.Of == null) { if (h.Url != _askAt) { _askAt = h.Url; _askT = .5f; } else if (_askT > 0 && (_askT -= dt) <= 0 && !Gb.Peeks.ContainsKey(h.Url)) Ask(h); }
        if (Gb.Heard < 0) return; if (Gb.PeekError != null) { if (_t - _sayT > 9) { Gb.Heard = -1; Gb.PeekError = null; } return; } var v = Gb.Voice; if (v == null) { if (_ask is { Step: not "" } q && !q.Work.IsCompleted) { Gb.PeekSays = q.Step; Gb.PeekP = q.P; } return; }
        if (_heardT != null && v.Begun) { Log.Write($"preview heard after {_heardT.ElapsedMilliseconds} ms"); _heardT = null; } if (v.Begun) HoldOwn(); if (v.Ended) { Hush(); return; }
        if (v.Error != null) { var x = Gb.F.Hits[Gb.Heard]; if (!_again) { _again = true; int r = Gb.Heard; double at = v.Position; v.Dispose(); Gb.Voice = null; Gb.Now = null; Gb.Peeks.TryRemove(x.Url, out _); x.Info = null; if (_ask?.Url == x.Url) { _ask.Stop.Cancel(); _ask = null; } _hear?.Cancel(); Log.Write("preview: asking once more"); Listen(x, r); } else Fail(new("other", v.Error)); }
    }
    bool PeekDo(string id) {
        if (id.StartsWith("at=")) { var z = id[3..].Split('x'); _last = new Point(int.Parse(z[0]), int.Parse(z[1])); return true; } /* for tests: where the mouse is */
        if (id.StartsWith("gp") && int.TryParse(id[2..], out int r)) { Hear(r); return true; } if (id.StartsWith("gline=")) { if (Gb.Now != null) PeekSeek(double.Parse(id[6..], System.Globalization.CultureInfo.InvariantCulture) * Gb.Now.Length); return true; } /* for tests */
        switch (id) { case "gheart": if (Gb.Now is { Hot: >= 0 } k) PeekSeek(Math.Max(0, k.Hot - 3)); return true; case "gpsign": { int row = Gb.Heard; if (Gb.PeekError is not { } e) return true; Hush(); ShowSign(e.Message, () => { Gb.Phase = GetBox.Phases.Choose; Hear(row); }); return true; } } return false;
    }
    bool PeekGrab(string id, Point at) { if (id != "gline" || Gb.Now == null) return false; _grab = id; PeekMove(at); return true; }
    bool PeekMove(Point at) { if (_grab != "gline") return false; if (Gb.Now is { } k) Gb.PeekScrub = Hd.PeekAt(PicX(at.X)) * k.Length; else _grab = null; return true; }
    void PeekDrop() { if (_grab == "gline" && Gb.PeekScrub >= 0) PeekSeek(Gb.PeekScrub); Gb.PeekScrub = -1; }
}
