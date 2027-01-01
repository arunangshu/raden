using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Raden.Audio;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
namespace Raden;

public enum EditPage { Info, Cover, Crop, Sure }

/// <summary>A picture ready for the screen: its points with a clear edge of two points around them, its real size, and the file it came from.</summary>
public sealed class Shot {
    public const int Edge = 2, Most = 2400; public byte[] Px; public int W, H, RealW, RealH; public Pic Pic;
    /// <summary>Reads everything Windows can read, and turns photos of phones the right way up.</summary>
    public static async Task<Shot> Load(byte[] file) {
        if (file is not { Length: > 16 }) return null; using var ms = new InMemoryRandomAccessStream(); using (var w = new DataWriter(ms.GetOutputStreamAt(0))) { w.WriteBytes(file); await w.StoreAsync(); await w.FlushAsync(); } var d = await BitmapDecoder.CreateAsync(ms); double k = Math.Min(1, Most / (double)Math.Max(d.PixelWidth, d.PixelHeight)); bool turned = d.OrientedPixelWidth != d.PixelWidth;
        var t = new BitmapTransform { ScaledWidth = (uint)Math.Max(1, Math.Round(d.PixelWidth * k)), ScaledHeight = (uint)Math.Max(1, Math.Round(d.PixelHeight * k)), InterpolationMode = BitmapInterpolationMode.Fant }; var p = (await d.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, t, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb)).DetachPixelData();
        int w0 = (int)(turned ? t.ScaledHeight : t.ScaledWidth), h0 = (int)(turned ? t.ScaledWidth : t.ScaledHeight), tw = w0 + Edge * 2; var o = new byte[tw * (h0 + Edge * 2) * 4]; for (int y = 0; y < h0; y++) System.Buffer.BlockCopy(p, y * w0 * 4, o, ((y + Edge) * tw + Edge) * 4, w0 * 4); return new Shot { Px = o, W = w0, H = h0, RealW = (int)d.OrientedPixelWidth, RealH = (int)d.OrientedPixelHeight, Pic = Pic.Of(file) };
    }
    /// <summary>A square piece as a JPEG of at most 1000 points; clear places become white.</summary>
    public Pic Square(float cx, float cy, float side) {
        int n = (int)Math.Clamp(Math.Round(side * RealW / (float)W), 1, 1000); var h = GCHandle.Alloc(Px, GCHandleType.Pinned); try { using var all = new Bitmap(W + Edge * 2, H + Edge * 2, (W + Edge * 2) * 4, PixelFormat.Format32bppPArgb, h.AddrOfPinnedObject()); using var src = all.Clone(new Rectangle(Edge, Edge, W, H), PixelFormat.Format32bppPArgb); using var b = new Bitmap(n, n, PixelFormat.Format24bppRgb); using (var g = Graphics.FromImage(b)) { g.Clear(Color.White); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; using var at = new ImageAttributes(); at.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY); g.DrawImage(src, new Rectangle(0, 0, n, n), cx - side / 2, cy - side / 2, side, side, GraphicsUnit.Pixel, at); }
            var enc = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid); using var ep = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 93L) } }; var m = new MemoryStream(); b.Save(m, enc, ep); return new Pic(m.ToArray(), "image/jpeg"); } finally { h.Free(); }
    }
    /// <summary>A smaller copy for the player, when the picture is large.</summary>
    public static byte[] Small(byte[] art) { if (art == null || art.Length < 200_000) return art; try { using var im = Image.FromStream(new MemoryStream(art)); int s = Math.Max(im.Width, im.Height); if (s <= 640) return art; using var b = new Bitmap(im.Width * 640 / s, im.Height * 640 / s, PixelFormat.Format24bppRgb); using (var g = Graphics.FromImage(b)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(im, 0, 0, b.Width, b.Height); } var m = new MemoryStream(); b.Save(m, ImageFormat.Jpeg); return m.ToArray(); } catch (Exception e) when (e is ArgumentException or ExternalException or OutOfMemoryException) { return art; } }
}

/// <summary>One detail in the box: its name, what the file says and what is typed.</summary>
public sealed class EditRow {
    public const char Break = '⏎'; /* a new line, in a field that has only one */ public string Key, Label, Was; public bool Mine, Gone; public readonly GetBox Q = new() { Focus = false, Most = 20000, Nl = Break.ToString() }, Name = new() { Focus = false, Most = 60 }; /* a name only for those that were added by hand */
    public EditRow(string key, string value, bool mine = false) { Key = key; Mine = mine; Label = Retag.Said(key); Was = value.Replace('\n', Break); Q.Text = Was; Q.Caret = Q.Anchor = Was.Length; }
    public string Now => Gone ? "" : Q.Text.Trim().Trim(Break); public bool Changed => Mine ? !Gone && Name.Text.Trim() != "" && Now != "" : Now != Was.Trim(); public string To => Now.Replace(Break, '\n');
}

/// <summary>The box for the details and the cover of the song that plays.</summary>
public sealed class EditBox {
    public bool Open, FromInfo, Asks, Drag; public EditPage Page; public string File = "", Error = "", Step = "", Kept = ""; public float StepP = -1, Scroll, Length; public long Size; public string NoCoverSays => Info?.NoCover == "later" ? "" : Info?.NoCover ?? ""; public bool Reading, Busy; public SongInfo Info; public readonly List<EditRow> Rows = new(); public GetBox At, Reveal; public int Turn; /* which picture lies there now */
    public Shot Now, New; /// <summary>The picture is only a scene of the video, not a cover that lies in the file.</summary>
    public bool Scene; /// <summary>The square: its middle in points of the new picture, and how far it has been moved closer.</summary>
    public float X, Y, Zoom = 1; public const float ZoomMost = 6;
    public float Side => New == null ? 1 : Math.Min(New.W, New.H) / Zoom; public void Hold() { if (New == null) return; Zoom = Math.Clamp(Zoom, 1, ZoomMost); float s = Side / 2; X = Math.Clamp(X, s, New.W - s); Y = Math.Clamp(Y, s, New.H - s); }
    public bool Changed => Rows.Any(r => r.Changed); public bool Words => Info is { No: "" }; public bool Cover => Info is { NoCover: "" }; public void Focus(GetBox g, bool all = false) { if (At != null) At.Focus = false; At = g; if (g == null) return; g.Focus = true; Reveal = g; if (all) { g.Anchor = 0; g.Caret = g.Text.Length; } }
    /// <summary>All fields in the order of the Tab key.</summary>
    public List<GetBox> Fields => Rows.Where(r => !r.Gone).SelectMany(r => r.Mine ? new[] { r.Name, r.Q } : new[] { r.Q }).ToList();
}

/// <summary>The window's part for changing the details and the cover of a song.</summary>
public sealed partial class App {
    readonly EditBox Ed = new(); bool _noVideo; /* the file of the video is being exchanged */ float _pinX, _pinY; static readonly string _testPic = Arg_("--cover-pick"); static string Arg_(string n) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
    string EditWhy => Ed.Busy ? "The details of a song are still being saved." : null;

    void OpenEdit(EditPage page) {
        if (P == null || Ed.Open || Ed.Busy || _dlg) return; if (Gb.Open) CloseBox(); Kb.Open = Sa.Open = Ob.Open = M.Help = false; Ed.Open = true; Ed.Page = page; Ed.FromInfo = false; Ed.Asks = false; Ed.File = P.File; Ed.Error = Ed.Kept = ""; Ed.Info = null; Ed.Now = Ed.New = null; Ed.Scene = false; Ed.Rows.Clear(); Ed.Scroll = 0; Ed.Focus(null); M.Edit = Ed; Wake(); bool empty = page == EditPage.Cover && P.Art == null; ReadEdit(empty);
    }
    /// <summary>Asks the file what it tells, next to everything else.</summary>
    void ReadEdit(bool pick = false) {
        string file = Ed.File; var art = P?.Art; int turn = ++Ed.Turn; Ed.Reading = true; Ed.Length = (float)(P?.Seconds ?? 0); try { Ed.Size = new FileInfo(file).Length; } catch { Ed.Size = 0; } Ed.Step = "Reading"; Ed.StepP = -1; Task.Run(async () => {
            SongInfo o = null; Shot s = null; string no = ""; bool scene = false; try { o = await Retag.Read(file, true, (t, p) => _ui.Enqueue(() => { if (Ed.Turn == turn) { Ed.Step = t; Ed.StepP = p; } })); } catch (Exception e) { Log.Write("details: " + e.Message); no = e is RetagError or Net.NetError ? e.Message : "This file could not be read."; }
            try { if (o?.Cover != null) s = await Shot.Load(o.Cover.Data); } catch (Exception e) { Log.Write("cover: " + e.Message); } try { if (s == null && art != null) { s = await Shot.Load(art); scene = true; } } catch (Exception e) { Log.Write("cover: " + e.Message); }
            _ui.Enqueue(() => { if (Ed.Turn != turn) return; Ed.Reading = false; Ed.Step = ""; Ed.Info = o; Ed.Error = no; Ed.Now = s; Ed.Scene = scene; Fill(); if (pick && Ed.Open && Ed.Cover && s == null) ChoosePic(); });
        });
    }
    void Fill() {
        var was = Ed.Rows.Where(r => r.Changed || r.Mine).ToList(); Ed.Rows.Clear(); Ed.Focus(null); if (Ed.Info == null) return; foreach (var k in Retag.Main) Ed.Rows.Add(new EditRow(k, Ed.Info[k])); foreach (var e in Ed.Info.All) if (!Retag.Main.Contains(e.Key)) Ed.Rows.Add(new EditRow(e.Key, e.Value));
        foreach (var w in was) if (w.Mine) Ed.Rows.Add(w); else if (Ed.Rows.Find(r => r.Key == w.Key) is { } r) { r.Q.Text = w.Q.Text; r.Q.Caret = r.Q.Anchor = r.Q.Text.Length; r.Gone = w.Gone; } if (Ed.Page == EditPage.Info && Ed.Words) Ed.Focus(Ed.Rows[0].Q); // what has been typed survives a new cover
    }
    void EditTick() { M.Edit = Ed; if (!Ed.Open) return; if (Ed.Page == EditPage.Info && Ed.At is { } g && !Ed.Fields.Contains(g)) Ed.Focus(null); if (Ed.Asks && !Ed.Changed) Ed.Asks = false; }
    /// <summary>Closes the box, or asks first when something typed would be lost.</summary>
    void LeaveEdit() { if (Ed.Busy) return; if (Ed.Page == EditPage.Sure) { Ed.Page = EditPage.Crop; return; } if (Ed.Page == EditPage.Crop) { Ed.New = null; Ed.Page = EditPage.Cover; Ed.Error = ""; return; } if (Ed.FromInfo && Ed.Page == EditPage.Cover) { Ed.Page = EditPage.Info; Ed.FromInfo = false; Ed.Error = ""; return; } if (Ed.Changed && !Ed.Asks) { Ed.Asks = true; Ed.Page = EditPage.Info; return; } ShutEdit(); }
    void ShutEdit() { Ed.Open = false; Ed.Turn++; Ed.Focus(null); Ed.Asks = false; }

    // ---- pictures
    void ChoosePic() { if (_testPic != null) { TakePic(_testPic); return; } Dialog(o => { using var d = new OpenFileDialog { Title = "Choose a picture for the cover", Filter = "Pictures|*.jpg;*.jpeg;*.jfif;*.png;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.heic;*.heif;*.avif|All files|*.*", CheckFileExists = true }; if (d.ShowDialog(o) == DialogResult.OK) { var f = d.FileName; _ui.Enqueue(() => TakePic(f)); } }); }
    static bool IsPic(string f) => Path.GetExtension(f).TrimStart('.').ToLowerInvariant() is "jpg" or "jpeg" or "jfif" or "png" or "webp" or "bmp" or "gif" or "tif" or "tiff" or "heic" or "heif" or "avif";
    void TakePic(string file) { byte[] b = null; try { if (new FileInfo(file).Length < 120 << 20) b = File.ReadAllBytes(file); } catch (Exception e) { Log.Write("picture: " + e.Message); } TakePic(b); }
    void TakePic(byte[] b) {
        if (!Ed.Open || Ed.Busy) return; int turn = Ed.Turn; Ed.Error = ""; Ed.Kept = ""; Task.Run(async () => { Shot s = null; try { s = await Shot.Load(b); } catch (Exception e) { Log.Write("picture: " + e.Message); } _ui.Enqueue(() => { if (!Ed.Open || Ed.Turn != turn) return; if (s == null || Math.Min(s.W, s.H) < 16) { Ed.Error = "This picture could not be opened. JPG and PNG always work."; if (Ed.Page == EditPage.Info) Ed.Page = EditPage.Cover; return; } Ed.New = s; Ed.X = s.W / 2f; Ed.Y = s.H / 2f; Ed.Zoom = 1; Ed.Hold(); if (Ed.Page == EditPage.Info) Ed.FromInfo = true; Ed.Page = EditPage.Crop; }); });
    }
    void PastePic() { try { if (Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList() is { Count: > 0 } l && IsPic(l[0])) { TakePic(l[0]); return; } if (Clipboard.GetDataObject()?.GetData("PNG") is MemoryStream p) { TakePic(p.ToArray()); return; } if (Clipboard.ContainsImage()) { using var im = Clipboard.GetImage(); var m = new MemoryStream(); im.Save(m, ImageFormat.Png); TakePic(m.ToArray()); return; } Ed.Error = "There is no picture to paste. Copy one first."; } catch (Exception e) { Log.Write("paste: " + e.Message); } }
    /// <summary>Writes the cover of the file as it is into the folder for pictures.</summary>
    void KeepPic() {
        if (Ed.Now?.Pic is not { } p) return; if (Ed.Kept != "") { ShowFile(new Thing { File = Ed.Kept }); return; } try { string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Raden"); if (Arg_("--pictures") is { } q) d = q; Directory.CreateDirectory(d); string name = Folders.Clean(M.Title is { Length: > 0 } && P?.File == Ed.File ? P.Name : Path.GetFileNameWithoutExtension(Ed.File)); if (name == "") name = "Cover"; string f = Path.Combine(d, $"{name}.{p.Ext}"); for (int i = 2; File.Exists(f); i++) { if (new FileInfo(f).Length == p.Data.Length && File.ReadAllBytes(f).AsSpan().SequenceEqual(p.Data)) break; f = Path.Combine(d, $"{name} ({i}).{p.Ext}"); } if (!File.Exists(f)) File.WriteAllBytes(f, p.Data); Ed.Kept = f; Ed.Error = ""; Toast("Saved to Pictures\\Raden"); } catch (Exception e) { Log.Write("picture: " + e.Message); Ed.Error = "The picture could not be saved. Is there enough space?"; }
    }

    // ---- saving
    /// <summary>Writes the changes into the file. A video is let go for the moment in which the new file takes its place.</summary>
    void SaveEdit(Dictionary<string, string> text, Pic cover) {
        if (Ed.Busy || text.Count == 0 && cover == null) return; Ed.Busy = true; Ed.Asks = false; Ed.Error = ""; Ed.Step = "Saving"; Ed.StepP = -1; string file = Ed.File; var p = P?.File == file ? P : null; bool pinned = Ed.Page != EditPage.Info; Task.Run(async () => {
            string no = ""; try {
                for (int i = 0; p != null && !p.Decoded && p.Error == null && P == p; i++) { if (i == 10) _ui.Enqueue(() => Ed.Step = "Waiting until the whole song has been read"); await Task.Delay(100); }
                await Retag.Write(file, text, cover, async () => { var tc = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); _ui.Enqueue(() => { _noVideo = true; if (P?.File == file) DropVideo(); tc.SetResult(); }); await tc.Task; }, (t, k) => _ui.Enqueue(() => { Ed.Step = t; Ed.StepP = k; }));
            } catch (Exception e) { Log.Write("details: " + e); no = e is RetagError or Net.NetError ? e.Message : "That did not work. The file is as it was before."; }
            _ui.Enqueue(() => {
                _noVideo = false; Ed.Busy = false; Ed.Step = ""; if (_closing) { _forceClose = true; Close(); return; } if (no != "") { Ed.Error = no; if (Ed.Page == EditPage.Sure) Ed.Page = EditPage.Crop; Wake(); return; } Log.Write($"details saved: {string.Join(", ", text.Keys)}{(cover != null ? " cover" : "")}"); Shelf.Forget(file); Hd.DropJacket(file); Shelf.Look();
                if (P != null && P.File == file) { if (text.TryGetValue("TITLE", out var t)) P.Title = t != "" ? t : Path.GetFileNameWithoutExtension(file).Replace('_', ' '); if (text.TryGetValue("ARTIST", out var a)) P.Artist = a; if (cover != null) P.Art = Shot.Small(cover.Data); P.TagsVersion++; if (P.Key != null && (t ?? a) != null) { var (key, ti, ar) = (P.Key, P.Title, P.Artist); Task.Run(() => Library.Touch(key, ti, ar, file)); } }
                Toast(cover != null ? "The cover is in the file now" : "Saved in the file"); if (!Ed.Open) return; Ed.New = null; Ed.Kept = ""; foreach (var r in Ed.Rows.Where(r => text.ContainsKey(r.Mine ? r.Name.Text.Trim() : r.Key)).ToList()) Ed.Rows.Remove(r); if (pinned) { Ed.Page = EditPage.Cover; ReadEdit(); } else ShutEdit(); });
        });
    }
    void SaveWords() {
        if (!Ed.Words || Ed.Busy) return; var t = new Dictionary<string, string>(); foreach (var r in Ed.Rows) { if (r.Mine && !r.Gone && (r.Name.Text.Trim() == "") != (r.Now == "")) { Ed.Error = r.Now == "" ? $"\"{r.Name.Text.Trim()}\" is still empty." : $"\"{(r.Now.Length > 30 ? r.Now[..30] + "…" : r.Now)}\" needs a name, like Mood or Language."; Ed.Focus(r.Now == "" ? r.Q : r.Name); return; } if (!r.Changed) continue; string k = r.Mine ? r.Name.Text.Trim() : r.Key; if (r.Mine) { string q = k.Replace(" ", "").ToUpperInvariant(); if (q is "DATE") q = "YEAR"; if (Ed.Rows.FirstOrDefault(x => !x.Mine && (x.Key.Equals(k, StringComparison.OrdinalIgnoreCase) || x.Key == q || x.Label.Equals(k, StringComparison.OrdinalIgnoreCase))) is { } same) { Ed.Error = $"{same.Label} is already in the list."; Ed.Focus(same.Q, true); return; } } t[k] = r.To; }
        if (t.Count == 0) { ShutEdit(); return; } SaveEdit(t, null);
    }

    // ---- clicks, keys, wheel
    bool EditDo(string id) {
        if (id is "edinfo" or "edcover") { OpenEdit(id == "edinfo" ? EditPage.Info : EditPage.Cover); return true; } if (!Ed.Open) return false; if (id.Length > 2 && id.StartsWith("ed") && Ed.Busy) return true;
        switch (id) {
            case "edbox": if (Ed.Page == EditPage.Info) Ed.Focus(null); return true; case "edout" or "edclose": LeaveEdit(); return true; case "edback": Ed.Asks = false; if (Ed.Page != EditPage.Info) LeaveEdit(); return true; case "edlose": ShutEdit(); return true; case "edsave": SaveWords(); return true;
            case "edpic": if (Ed.Page == EditPage.Info) { Ed.Page = EditPage.Cover; Ed.FromInfo = true; Ed.Error = ""; Ed.Focus(null); if (Ed.Now == null && Ed.Cover) ChoosePic(); } else if (Ed.Page == EditPage.Cover && Ed.Now == null && Ed.Cover) ChoosePic(); return true;
            case "ednew": if (Ed.Cover) ChoosePic(); return true; case "edkeep": KeepPic(); return true; case "edgo": if (Ed.New == null) return true; if (Ed.Page == EditPage.Crop && Ed.Info?.Cover != null) { Ed.Page = EditPage.Sure; return true; } SaveEdit(new(), Ed.New.Square(Ed.X, Ed.Y, Ed.Side)); return true;
            case "edadd": { var r = new EditRow("", "", true); Ed.Rows.Add(r); Ed.Focus(r.Name); return true; }
        }
        if (id.StartsWith("edx") && int.TryParse(id[3..], out int x) && x < Ed.Rows.Count) { var r = Ed.Rows[x]; if (r.Mine) Ed.Rows.RemoveAt(x); else r.Gone = !r.Gone; return true; } if (id.StartsWith("edtype=")) { Ed.At?.Put(id[7..]); return true; } if (id.StartsWith("edkey=")) { EditKey(Enum.Parse<Keys>(id[6..])); return true; } if (id.StartsWith("edmove=")) { var q = id[7..].Split('x').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); Ed.X += q[0]; Ed.Y += q[1]; Ed.Zoom *= q[2]; Ed.Hold(); return true; } /* for tests */ return Field_(id) != null;
    }
    /// <summary>Keys while the box is open. False: a letter for the field.</summary>
    bool EditKey(Keys k) {
        var b = k & Keys.KeyCode; bool ct = (k & Keys.Control) != 0, sh = (k & Keys.Shift) != 0; if (k == Keys.F11) { SetFull(!_full); return true; } if (k == (Keys.Alt | Keys.F4)) return false; if (b == Keys.Escape) { if (Ed.Asks) Ed.Asks = false; else LeaveEdit(); return true; } if (Ed.Busy) return true;
        if (Ed.Page != EditPage.Info) { if (ct && b == Keys.V) { if (Ed.Cover) PastePic(); return true; } if (ct && b == Keys.S) { KeepPic(); return true; } if (Ed.Page == EditPage.Crop) { float s = Ed.Side * .02f; switch (b) { case Keys.Left: Ed.X -= s; break; case Keys.Right: Ed.X += s; break; case Keys.Up: Ed.Y -= s; break; case Keys.Down: Ed.Y += s; break; case Keys.Oemplus or Keys.Add: Ed.Zoom *= 1.08f; break; case Keys.OemMinus or Keys.Subtract: Ed.Zoom /= 1.08f; break; case Keys.Return: Do("edgo"); break; } Ed.Hold(); } return true; }
        if (b == Keys.Return || ct && b == Keys.S) { SaveWords(); return true; } if (b is Keys.Tab or Keys.Up or Keys.Down) { var f = Ed.Fields; if (f.Count == 0 || !Ed.Words) return true; int i = Ed.At == null ? -1 : f.IndexOf(Ed.At), d = b == Keys.Up || b == Keys.Tab && sh ? -1 : 1; Ed.Focus(f[(i < 0 ? 0 : i + d + f.Count) % f.Count], true); Ed.At.Typed = _t; return true; } if (Ed.At == null) return !(k is >= Keys.A and <= Keys.Z); Ed.At.Typed = _t; return Edit(Ed.At, k);
    }
    bool EditWheel(string id, int delta) { if (Ed.Page == EditPage.Info) Ed.Scroll -= Math.Sign(delta) * 62; else if (Ed.Page == EditPage.Crop && !Ed.Busy) { Ed.Zoom *= MathF.Pow(1.1f, delta / 120f); Ed.Hold(); } return true; }
    bool EditGrab(string id, Point at) { if (!Ed.Open || Ed.Busy || Ed.Page != EditPage.Crop || id is not ("edpic" or "edzoom")) return false; _grab = id; _pinX = PicX(at.X); _pinY = PicX(at.Y); Ed.Drag = true; if (id == "edzoom") EditMove(at); return true; }
    bool EditMove(Point at) { if (_grab is not ("edpic" or "edzoom")) return false; if (!Ed.Open || Ed.New == null) { _grab = null; return true; } if (_grab == "edzoom") { Ed.Zoom = MathF.Pow(EditBox.ZoomMost, Hd.ZoomAt(PicX(at.X))); Ed.Hold(); return true; } float k = Ed.Side / Math.Max(1, Hd.CropSide); Ed.X -= (PicX(at.X) - _pinX) * k; Ed.Y -= (PicX(at.Y) - _pinY) * k; _pinX = PicX(at.X); _pinY = PicX(at.Y); Ed.Hold(); return true; }
}
