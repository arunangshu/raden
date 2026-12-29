using System.Diagnostics;
using System.IO.Compression;
namespace Raden.Actor;

/// <summary>Finds the Miku model. The source repository does not contain it, because its terms forbid passing on the model data by itself.
/// Raden looks for a loose folder (assets/miku), then for a copy the user added, then for the single packed file that the installer carries.</summary>
public static class ModelFiles {
    public const string Page = "https://piapro.jp/t/t8-P", Need = "RIDEREX式 初音ミク Ver1.6";
    static string Loose => Path.Combine(Program.Base, "assets", "miku"); static string Own => Path.Combine(Log.Dir, "miku"); static string Packed => Path.Combine(Program.Base, "assets", "miku.dat");
    static string Folder => File.Exists(Path.Combine(Loose, "miku.pmx")) ? Loose : File.Exists(Path.Combine(Own, "miku.pmx")) ? Own : null;
    static Dictionary<string, byte[]> _pack; static readonly object L = new();
    public static bool Ready => Folder != null || File.Exists(Packed);

    /// <summary>Opens miku.pmx or one of its textures. Returns null when a texture does not exist.</summary>
    public static Stream Open(string name) {
        name = name.Replace('\\', '/'); if (Folder is string f) { var p = Path.Combine(f, name); return File.Exists(p) ? File.OpenRead(p) : null; }
        lock (L) { if (_pack == null) { if (!File.Exists(Packed)) throw new FileNotFoundException("The Miku model is missing. See the README for how to add it."); _pack = Unpack(File.ReadAllBytes(Packed)); } }
        return _pack.TryGetValue(name, out var b) ? new MemoryStream(b, false) : null;
    }

    // ---- the packed file: a zip under a simple mask, so that an installed copy does not hand out a ready-to-use model
    static byte[] Mask(byte[] b) { uint s = 0x5241444E; for (int i = 0; i < b.Length; i++) { s ^= s << 13; s ^= s >> 17; s ^= s << 5; b[i] ^= (byte)(s >> 11); } return b; }
    static Dictionary<string, byte[]> Unpack(byte[] b) { using var z = new ZipArchive(new MemoryStream(Mask(b)), ZipArchiveMode.Read); var d = new Dictionary<string, byte[]>(); foreach (var e in z.Entries) { using var s = e.Open(); var m = new MemoryStream(); s.CopyTo(m); d[e.FullName] = m.ToArray(); } return d; }
    public static int Pack(string outFile) {
        Log.Echo = true; if (Folder is not string f) { Log.Write("no model folder to pack"); return 1; } var ms = new MemoryStream(); int n = 0;
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true)) foreach (var p in Directory.GetFiles(f, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal)) { using var s = z.CreateEntry(Path.GetRelativePath(f, p).Replace('\\', '/'), CompressionLevel.SmallestSize).Open(); s.Write(File.ReadAllBytes(p)); n++; }
        File.WriteAllBytes(outFile, Mask(ms.ToArray())); Log.Write($"packed {n} files"); return 0;
    }

    // ---- adding the model by hand
    /// <summary>Copies the model out of the zip its author offers. Only file names are taken from the zip, never paths.</summary>
    public static void Import(string zip) {
        string tmp = Own + ".new"; if (Directory.Exists(tmp)) Directory.Delete(tmp, true); Directory.CreateDirectory(Path.Combine(tmp, "tex"));
        try {
            using (var z = ZipFile.OpenRead(zip)) {
                var pmx = z.Entries.FirstOrDefault(e => e.Name.EndsWith(".pmx", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("There is no .pmx model in this zip."); string root = pmx.FullName[..^pmx.Name.Length]; pmx.ExtractToFile(Path.Combine(tmp, "miku.pmx"));
                foreach (var e in z.Entries) { if (e.Name.Length == 0 || e.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || e.Length > 64 << 20) continue; if (e.FullName == root + "tex/" + e.Name) e.ExtractToFile(Path.Combine(tmp, "tex", e.Name)); else if (e.FullName == root + "Read_Me.txt") e.ExtractToFile(Path.Combine(tmp, "Read_Me.txt")); }
            }
            try { using var s = File.OpenRead(Path.Combine(tmp, "miku.pmx")); var x = new Pmx(s); Neko.Attach(x); _ = new Rig(x); _ = new Performer(x); } catch (Exception e) { Log.Write("model: " + e); throw new InvalidDataException("This is not the model Raden was made for. It needs " + Need + "."); }
            if (Directory.Exists(Own)) Directory.Delete(Own, true); Directory.Move(tmp, Own);
        } finally { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); }
    }
    /// <summary>Asks for the model until there is one, or until the user gives up.</summary>
    public static bool Ask() {
        while (!Ready) {
            var open = new TaskDialogCommandLinkButton("Open the download page", "piapro.jp, free, needs a login", allowCloseDialog: false); var pick = new TaskDialogCommandLinkButton("Choose the zip I downloaded"); open.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(Page) { UseShellExecute = true }); } catch { } };
            var page = new TaskDialogPage { Caption = "Raden", Heading = "Raden needs its Miku model", Text = $"This copy was built from source, and the model may not be shared with the code. Download \"{Need}\" by RIDEREX, then choose the zip here. You only do this once.", Icon = TaskDialogIcon.Information, AllowCancel = true, SizeToContent = true, Buttons = { open, pick, TaskDialogButton.Cancel } };
            if (TaskDialog.ShowDialog(page) != pick) return false; using var d = new OpenFileDialog { Title = "Choose the model zip", Filter = "Zip files|*.zip" }; if (d.ShowDialog() != DialogResult.OK) continue;
            try { Import(d.FileName); } catch (Exception e) { MessageBox.Show(e.Message, "Raden", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
        return true;
    }
}
