using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.Win32.SafeHandles;
using Vortice.DXGI;
namespace Raden.Audio;

/// <summary>Something that takes a song apart, a window at a time.</summary>
public interface ISplit : IDisposable { string[] Names { get; } int Seg { get; } int Step { get; } int Fade { get; } void Run(float[] l, float[] r, float[][] outL, float[][] outR); }

/// <summary>HTDemucs with six parts (Rouard, Massa, Défossez): the quick choice, also for computers without a strong graphics card. The spectra are made here, 4096 samples wide in steps of 1024.</summary>
public sealed class QuickNet : ISplit {
    const int S = 343980, N = 4096, H = 1024, F = 2048, T = 336, Lead = 512 - N / 2; public string[] Names { get; } = { "drums", "bass", "other", "vocals", "guitar", "piano" }; public int Seg => S; public int Step => S - Fade; public int Fade => S / 5; readonly InferenceSession _ort; readonly RunOptions _ro = new(); readonly float[] _in = new float[2 * S], _sp = new float[4 * F * T]; readonly OrtValue _x, _z; [ThreadStatic] static Fft _fft;
    static readonly float[] W = Enumerable.Range(0, N).Select(i => .5f - .5f * MathF.Cos(MathF.Tau * i / N)).ToArray();
    public QuickNet(string file, int device) { var o = new SessionOptions { LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR }; o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0"); if (device >= 0) { o.EnableMemoryPattern = false; o.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL; o.AddSessionConfigEntry("ep.dml.disable_graph_fusion", "1"); Lane.Use(o, device); } else o.IntraOpNumThreads = Math.Max(2, Environment.ProcessorCount / 2); using (o) _ort = new InferenceSession(file, o); _x = OrtValue.CreateTensorValueFromMemory(_in, new long[] { 1, 2, S }); _z = OrtValue.CreateTensorValueFromMemory(_sp, new long[] { 1, 4, F, T }); }
    public void Run(float[] l, float[] r, float[][] outL, float[][] outR) {
        l.CopyTo(_in, 0); r.CopyTo(_in, S); static float At(float[] x, int i) => x[i < 0 ? -i : i >= S ? 2 * (S - 1) - i : i];
        Parallel.For(0, T, t => { var f = _fft ??= new Fft(N); int a = t * H + Lead; for (int i = 0; i < N; i++) { float w = W[i] / 64; f.Re[i] = At(l, a + i) * w; f.Im[i] = At(r, a + i) * w; } f.Run(); for (int k = 0; k < F; k++) { int j = (N - k) & (N - 1); float p = f.Re[k], q = f.Im[k], c = f.Re[j], d = f.Im[j]; _sp[k * T + t] = .5f * (p + c); _sp[(F + k) * T + t] = .5f * (q - d); _sp[(2 * F + k) * T + t] = .5f * (q + d); _sp[(3 * F + k) * T + t] = .5f * (c - p); } });
        using var y = _ort.Run(_ro, new[] { "mix", "spec" }, new[] { _x, _z }, new[] { "specs", "waves" }); unsafe { fixed (float* s0 = y[0].GetTensorDataAsSpan<float>(), w0 = y[1].GetTensorDataAsSpan<float>()) { float* s = s0, v = w0;
            Parallel.For(0, 6, p => { var f = _fft ??= new Fft(N); var ol = new float[S + 2 * N]; var or = new float[ol.Length]; var ww = new float[ol.Length]; float* b = s + p * 4 * F * T; for (int t = -2; t < T + 2; t++) { int a = t * H + Lead + N; for (int i = 0; i < N; i++) if (a + i >= 0 && a + i < ww.Length) ww[a + i] += W[i] * W[i]; if (t < 0 || t >= T) continue;
                    f.Re[F] = f.Im[F] = 0; for (int k = 0; k < F; k++) { float lr = b[k * T + t], li = b[(F + k) * T + t], rr = b[(2 * F + k) * T + t], ri = b[(3 * F + k) * T + t]; if (k == 0) li = ri = 0; f.Re[k] = lr - ri; f.Im[k] = -(li + rr); if (k > 0) { f.Re[N - k] = lr + ri; f.Im[N - k] = -(rr - li); } } f.Run(); for (int i = 0; i < N; i++) { int q = a + i; if (q < 0 || q >= ol.Length) continue; ol[q] += f.Re[i] * W[i]; or[q] -= f.Im[i] * W[i]; } }
                float* wl = v + p * 2 * S, wr = wl + S; for (int i = 0; i < S; i++) { float g = 1 / (64f * Math.Max(1e-6f, ww[i + N])); outL[p][i] = ol[i + N] * g + wl[i]; outR[p][i] = or[i + N] * g + wr[i]; } }); } }
        Share(l, r, outL, outR);
    }
    /// <summary>What the network left out goes to the parts that are strongest at that pitch in that moment, so that together they are the song again.</summary>
    void Share(float[] l, float[] r, float[][] ol, float[][] or) {
        const int K = N / 2 + 1; int parts = ol.Length; static float Get(float[] x, int i) => (uint)i < S ? x[i] : 0; var pw = new float[parts][][]; for (int p = 0; p < parts; p++) pw[p] = new float[T + 3][];
        Parallel.For(0, parts * (T + 3), q => { int p = q / (T + 3), t = q % (T + 3), a = (t - 2) * H - H; var f = _fft ??= new Fft(N); for (int i = 0; i < N; i++) { f.Re[i] = Get(ol[p], a + i) * W[i]; f.Im[i] = Get(or[p], a + i) * W[i]; } f.Run(); var w = pw[p][t] = new float[K]; for (int k = 0; k < K; k++) { int j = (N - k) & (N - 1); w[k] = f.Re[k] * f.Re[k] + f.Im[k] * f.Im[k] + f.Re[j] * f.Re[j] + f.Im[j] * f.Im[j]; } });
        var dl = new float[S]; var dr = new float[S]; for (int i = 0; i < S; i++) { float a = l[i], b = r[i]; for (int p = 0; p < parts; p++) { a -= ol[p][i]; b -= or[p][i]; } dl[i] = a; dr[i] = b; }
        var rs = new (float[] re, float[] im)[T + 3]; Parallel.For(0, T + 3, t => { int a = (t - 2) * H - H; var f = _fft ??= new Fft(N); for (int i = 0; i < N; i++) { f.Re[i] = Get(dl, a + i) * W[i]; f.Im[i] = Get(dr, a + i) * W[i]; } f.Run(); rs[t] = (f.Re.ToArray(), f.Im.ToArray()); });
        Parallel.For(0, parts, p => { var f = _fft ??= new Fft(N); for (int t = 0; t < T + 3; t++) { int a = (t - 2) * H - H; for (int k = 0; k < N; k++) { int m = k <= N / 2 ? k : N - k; float s = 1e-12f; for (int o = 0; o < parts; o++) s += pw[o][t][m]; float g = pw[p][t][m] / s; f.Re[k] = rs[t].re[k] * g; f.Im[k] = -rs[t].im[k] * g; } f.Run(); const float G = 1 / (N * 1.5f); for (int i = 0; i < N; i++) { int q = a + i; if ((uint)q >= S) continue; ol[p][q] += f.Re[i] * W[i] * G; or[p][q] -= f.Im[i] * W[i] * G; } } });
    }
    public void Dispose() { _x.Dispose(); _z.Dispose(); _ort.Dispose(); _ro.Dispose(); }
}

/// <summary>The work in a process of its own: when it ends or is stopped, all its memory is free again, and the picture is never held up.
/// It tells what it has done in lines of text; the same lines are kept beside the parts, for the next time.</summary>
static class SplitWork {
    static int _raised; // on the card the split first takes only what the picture leaves; with a higher rank it holds the picture up now and then for half a second. Where almost nothing is left, it is raised
    [DllImport("gdi32.dll")] static extern int D3DKMTSetProcessSchedulingPriorityClass(nint process, int cls);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, nint inp, int inn, nint outp, int outn, out int got, nint ov);
    public static readonly CultureInfo Inv = CultureInfo.InvariantCulture; public const int Rate = 48000, LevStep = 1920, Block = 16384; public const string Info = "parts.txt", Version = "1"; /// <summary>Splits of earlier versions of Raden can be made better by this one: since this version the guitars are heard through their distortion, and how their tones glide.</summary>
    public const string Since = "1.1.3"; const float Gate = .006f; internal static KeyScribe Guitar(string models, int device) => new(KeyNet.Of(models, "guitar", device), 0, 28, 93, Gate) { Strokes = true, Sure = .4f, Hold = .3f }; internal static KeyScribe Bass(string models, int device) => new(KeyNet.Of(models, "bass", device), 0, 23, 72, Gate) { Hold = .3f, Near = .03f, Lone = .1f };
    /// <summary>What is written down again when only the notes are renewed.</summary>
    static bool Renewed(string kind) => kind is "guitar" or "ac_guitar" or "e_guitar" or "bass" or "sitar"; static bool Strung(string kind) => Renewed(kind);
    static string Num(double v) => v.ToString("0.000", Inv);
    /// <summary>Notes as lines: each with the way its tone takes, when it moves.</summary>
    static void Lines(string kind, Scribe pen, Glider gl, double end, Action<string> tell) {
        gl?.Know(pen.Fresh.OrderBy(n => n.On)); foreach (var n in pen.Fresh.OrderBy(n => n.On)) { double off = Math.Min(n.Off, end); tell($"note {kind} {Num(n.On)} {Num(off)} {n.Pitch} {n.Vel.ToString("0.00", Inv)}"); if (gl == null) continue; var w = gl.Follow(n); if (w != null || n.Tied) tell($"glide {kind} {Num(n.On)} {n.Pitch} {(n.Tied ? 1 : 0)} {(w == null ? "-" : Convert.ToBase64String(Array.ConvertAll(w, v => (byte)v)))}"); } pen.Fresh.Clear(); var r = gl?.Take(); if (r is { Length: > 0 } && kind is not ("ac_guitar" or "sitar")) tell($"grit {kind} 0 {Convert.ToBase64String(r)}");
    }
    /// <summary>Only the notes again, from the instruments as they are kept: the new lines go beside the old ones, and nothing is changed before all is done.</summary>
    public static int Again(string dir, string to, string models, int device) {
        using var self = Process.GetCurrentProcess(); try { self.PriorityClass = ProcessPriorityClass.BelowNormal; D3DKMTSetProcessSchedulingPriorityClass(self.Handle, 0); } catch { } var say = Console.Out; void Say(string s) { say.WriteLine(s); say.Flush(); }
        try {
            var sw = Stopwatch.StartNew(); var old = File.ReadAllLines(Path.Combine(dir, Info)); var kinds = old[0].Split(' ')[3].Split(',').Where(k => Renewed(k) && !PartSet.Silent(dir, k)).ToArray(); var part = kinds.Select(_ => new List<string>()).ToArray(); var far = new double[kinds.Length]; string[] last = null;
            // every network writes for itself; the two guitars share one
            Parallel.ForEach(Enumerable.Range(0, kinds.Length).GroupBy(i => kinds[i] is "bass" or "sitar" ? kinds[i] : "guitar"), g => { foreach (int k in g) { string kind = kinds[k]; var made = part[k];
                ISound snd = PartSet.Open(dir, kind); long total = snd.Frames; Scribe pen = kind switch { "bass" => Bass(models, device), "sitar" => new AnyScribe(Nets.Open(Path.Combine(models, "notes.onnx"), -1), Gate, false), _ => Guitar(models, device) }; var gl = new Glider(); var rs = new Resampler(147, 160); var o = new List<float>(); const int Big = 32 * Rate; /* so much at once that the network has several windows to do side by side */ var st = new float[2 * Big]; var mono = new float[Big]; void Put(string l) => made.Add(l);
                for (long f = 0; f < total; f += Big) { int n = (int)Math.Min(Big, total - f); snd.Read(f, st.AsSpan(0, 2 * n)); for (int i = 0; i < n; i++) mono[i] = (st[2 * i] + st[2 * i + 1]) * .5f; rs.Run(mono.AsSpan(0, n), o); if (f + n >= total) rs.End(o); var x = CollectionsMarshal.AsSpan(o); gl.Feed(x); pen.Feed(x); o.Clear(); Lines(kind, pen, gl, total / (double)Rate, Put); lock (far) { far[k] = (f + n) / (double)total; Say(string.Create(Inv, $"again {far.Sum() / kinds.Length:0.000}")); } }
                gl.End(); pen.End(); Lines(kind, pen, gl, total / (double)Rate, Put); (snd as IDisposable)?.Dispose(); Log.Write($"{kind}: {made.Count(l => l.StartsWith("note"))} notes, {made.Count(l => l.StartsWith("glide"))} of them move");
            } });
            last = old.Where(l => { var w = l.Split(' ', 3); return w[0] is not ("made" or "done") && !(w[0] is "note" or "glide" or "grit" && kinds.Contains(w[1])); }).ToArray(); var all = new List<string>(last) { }; all.Insert(1, $"made {Net.Updater.Mine}"); foreach (var l in part) all.AddRange(l); all.Add("done"); File.WriteAllText(to, string.Join('\n', all) + "\n"); Log.Write($"notes written again in {sw.Elapsed.TotalSeconds:0.0} s"); Say("done"); return 0;
        } catch (Exception e) { Log.Write("notes again: " + e); Say("fail " + e.Message.ReplaceLineEndings(" ")); return 1; }
    }

    /// <summary>The graphics card with the most memory of its own, as DirectML counts them; -1 when there is none.</summary>
    public static (int ix, string name, long mem) Card() { (int, string, long) best = (-1, "", 0); try { using var f = DXGI.CreateDXGIFactory1<IDXGIFactory1>(); for (uint i = 0; f.EnumAdapters1(i, out var a).Success; i++) using (a) { var d = a.Description1; if ((d.Flags & AdapterFlags.Software) != 0) continue; long m = (long)(ulong)d.DedicatedVideoMemory; if (best.Item1 < 0 || m > best.Item3) best = ((int)i, d.Description, m); } } catch (Exception e) { Log.Write("cards: " + e.Message); } return best; }

    sealed class Part {
        public string Name; public FileStream F; public Resampler L = new(160, 147), R = new(160, 147); public readonly List<float> Ol = new(), Or = new(); public long Out; public float[] Al, Ar; public readonly List<byte> Lev = new(); public long LevN; public double Sq; public int SqN; public Scribe Pen; public Glider Gl; public double Said; public readonly BlockingCollection<float[]> Paper = new(); public byte[] Buf = new byte[Block * 4];
    }

    public static int Run(string song, string dir, string models, bool fine, int device, double upto) {
        using var self = Process.GetCurrentProcess(); try { self.PriorityClass = ProcessPriorityClass.BelowNormal; D3DKMTSetProcessSchedulingPriorityClass(self.Handle, 0); } catch { }
        using var info = new StreamWriter(Path.Combine(dir, Info), false) { AutoFlush = true }; var say = Console.Out; void Tell(string s, bool keep = true) { lock (info) { if (keep) info.WriteLine(s); say.WriteLine(s); say.Flush(); } }
        try {
            using var pcm = new FileStream(song, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 18); long total = pcm.Length / 4; if (upto > 0) total = Math.Min(total, (long)(upto * Rate)); var sw = Stopwatch.StartNew(); string M(string n) => Path.Combine(models, n);
            // the fine network nearly fills a card with 12 GB: there the processor writes the notes, which is fast enough beside it
            int desk = fine && device >= 0 && Card().mem < 14L << 30 ? -1 : device; if (desk >= 0) foreach (var n in new[] { "bass", "piano", "guitar" }) new KeyScribe(KeyNet.Of(models, n, desk), 0, 21, 108, 0).Warm();
            ISplit net = fine ? new SplitNet(M("parts12.onnx"), device) : new QuickNet(M("parts6.onnx"), device); double tl = sw.Elapsed.TotalSeconds;
            var ps = net.Names.Select((n, i) => new Part { Name = n }).ToArray(); InferenceSession notes = null; object lk = new(); InferenceSession Any() { lock (lk) return notes ??= Nets.Open(M("notes.onnx"), -1); }
            Scribe Pen(string n) => n is "guitar" or "ac_guitar" or "e_guitar" ? Guitar(models, desk) : n switch { "drums" => new DrumScribe(Nets.Open(M("write_drums.onnx"), -1), Gate), "bass" => Bass(models, desk), "piano" => new KeyScribe(KeyNet.Of(models, "piano", desk), 0, 21, 108, Gate), "keys" => new KeyScribe(KeyNet.Of(models, "piano", desk), 0, 21, 108, Gate), "vocals" => new SingScribe(M("sing"), Gate * 1.5f), "sfx" => null, "wind" => new AnyScribe(Any(), Gate, true), _ => new AnyScribe(Any(), Gate, false) };
            foreach (var p in ps) { p.F = new FileStream(Path.Combine(dir, p.Name + ".pcm"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 1 << 16); DeviceIoControl(p.F.SafeFileHandle, 0x900C4 /* sparse: silence takes no room */, 0, 0, 0, 0, out _, 0); p.F.SetLength(total * 4); p.Al = new float[net.Seg]; p.Ar = new float[net.Seg]; p.Pen = Pen(p.Name); if (Strung(p.Name)) p.Gl = new Glider(); } Tell($"parts {Version} {(fine ? 12 : 6)} {string.Join(',', net.Names)}"); Tell($"made {Net.Updater.Mine}"); // the files are there: Raden may open them
            Log.Write($"splitting: {net.GetType().Name} on device {device}, loaded in {tl:0.0} s, with the note writers {sw.Elapsed.TotalSeconds:0.0} s");
            // the notes are written beside it: one thread for keys and strings on the graphics card, one for the rest on the processor. Where the processor does it all, the guitars have a thread of their own
            bool over = false; Exception bad = null; double pens = 0; int Desk(Part p) => p.Pen is not KeyScribe ? 0 : desk < 0 && p.Name is "guitar" or "ac_guitar" or "e_guitar" ? 2 : 1; var ready = new[] { new SemaphoreSlim(0), new SemaphoreSlim(0), new SemaphoreSlim(0) }; void Write(int d) { var sem = ready[d]; var mine = ps.Where(p => Desk(p) == d).ToArray();
                try { while (true) { sem.Wait(); bool any = false; foreach (var p in mine) if (p.Paper.TryTake(out var x)) { any = true; var w = Stopwatch.StartNew(); if (x.Length == 0) { p.Gl?.End(); p.Pen?.End(); } else { p.Gl?.Feed(x); p.Pen?.Feed(x); } lock (lk) pens += w.Elapsed.TotalSeconds; if (p.Pen == null) break; Lines(p.Name, p.Pen, p.Gl, total / (double)Rate, s => Tell(s)); double u = Math.Min(p.Pen.Until, total / (double)Rate); if (u > p.Said + .2 || x.Length == 0) { p.Said = u; Tell(string.Create(Inv, $"heard {p.Name} {u:0.00}")); } break; } if (!any && Volatile.Read(ref over)) return; } } catch (Exception e) { bad = e; }
            }
            var pens2 = new[] { 0, 1, 2 }.Select(k => new Thread(() => Write(k)) { IsBackground = true, Name = "notes" }).ToArray(); foreach (var t in pens2) t.Start();

            // the song comes in as 48 kHz, the networks want 44.1
            var rl = new Resampler(147, 160); var rr = new Resampler(147, 160); var l = new List<float>(); var r = new List<float>(); long read = 0; var raw = new byte[Rate * 4]; bool all = false; var fl = new float[Rate]; var fr = new float[Rate];
            void Fill(int want) { while (l.Count < want && !all) { int n = (int)Math.Min(raw.Length, (total - read) * 4), got = 0; while (got < n) { int q = pcm.Read(raw, got, n - got); if (q <= 0) break; got += q; } n = got / 4; if (n == 0) { rl.End(l); rr.End(r); all = true; break; } var s = MemoryMarshal.Cast<byte, short>(raw.AsSpan(0, n * 4)); for (int i = 0; i < n; i++) { fl[i] = s[2 * i] / 32768f; fr[i] = s[2 * i + 1] / 32768f; } rl.Run(fl.AsSpan(0, n), l); rr.Run(fr.AsSpan(0, n), r); read += n; } }
            int seg = net.Seg, step = net.Step, fade = net.Fade; var il = new float[seg]; var ir = new float[seg]; var ol = ps.Select(_ => new float[seg]).ToArray(); var or = ps.Select(_ => new float[seg]).ToArray(); sw.Restart(); double net_ = 0; int wins = 0;
            for (bool first = true; ; first = false) {
                Fill(seg); Array.Clear(il); Array.Clear(ir); int have = Math.Min(seg, l.Count); l.CopyTo(0, il, 0, have); r.CopyTo(0, ir, 0, have); bool last = all && l.Count <= seg; float pk = 0; for (int i = 0; i < have; i++) pk = Math.Max(pk, Math.Max(Math.Abs(il[i]), Math.Abs(ir[i]))); if (pk > 1e-4f) { double t0 = sw.Elapsed.TotalSeconds; using (new System.Threading.Timer(_ => { if (Interlocked.Exchange(ref _raised, 1) == 0) try { using var me = Process.GetCurrentProcess(); D3DKMTSetProcessSchedulingPriorityClass(me.Handle, 1); Log.Write("the card is busy, the split gets a better place"); } catch { } }, null, device >= 0 ? 15000 : -1, -1)) net.Run(il, ir, ol, or); net_ += sw.Elapsed.TotalSeconds - t0; } else foreach (var o in ol.Concat(or)) Array.Clear(o); wins++; if (bad != null) throw bad;
                int done = last ? have : step; Parallel.For(0, ps.Length, k => {
                    var p = ps[k]; for (int s = 0; s < 2; s++) { var o = s == 0 ? ol[k] : or[k]; var a = s == 0 ? p.Al : p.Ar; for (int i = 0; i < have; i++) { float w = 1; if (!first && i < fade) w = (i + .5f) / fade; if (!last && i >= step) w = Math.Min(w, 1 - (i - step + .5f) / fade); a[i] += o[i] * w; } }
                    p.L.Run(p.Al.AsSpan(0, done), p.Ol); p.R.Run(p.Ar.AsSpan(0, done), p.Or); if (last) { p.L.End(p.Ol); p.R.End(p.Or); } Save(p, last, total); var mono = new float[done]; for (int i = 0; i < done; i++) mono[i] = (p.Al[i] + p.Ar[i]) * .5f; if (done > 0) p.Paper.Add(mono); if (last) p.Paper.Add(Array.Empty<float>()); Array.Copy(p.Al, step, p.Al, 0, seg - step); Array.Clear(p.Al, seg - step, step); Array.Copy(p.Ar, step, p.Ar, 0, seg - step); Array.Clear(p.Ar, seg - step, step); });
                foreach (var p in ps) { var sem = ready[Desk(p)]; sem.Release(); if (last) sem.Release(); if (p.Lev.Count > 0) { Tell($"lev {p.Name} {p.LevN - p.Lev.Count} {Convert.ToBase64String(p.Lev.ToArray())}"); p.Lev.Clear(); } } l.RemoveRange(0, done); r.RemoveRange(0, done); Tell(string.Create(Inv, $"sound {ps.Min(p => p.Out)}")); if (last) break;
            }
            double ts = sw.Elapsed.TotalSeconds; foreach (var p in ps) { p.F.Dispose(); } Volatile.Write(ref over, true); foreach (var s in ready) s.Release(); foreach (var t in pens2) t.Join(); if (bad != null) throw bad; Log.Write($"split {total / (double)Rate:0} s in {ts:0.0} s ({wins} windows, network {net_:0.0} s), notes ready after {sw.Elapsed.TotalSeconds:0.0} s ({pens:0.0} s of work)"); Tell("done"); return 0;
        } catch (Exception e) { Log.Write("split: " + e); uint hr = (uint)e.HResult; bool mem = e is OutOfMemoryException || e.Message.Contains("8007000E", StringComparison.OrdinalIgnoreCase) || e.Message.Contains("887A00", StringComparison.OrdinalIgnoreCase) || e.Message.Contains("bad allocation"); Tell("fail " + (mem ? "memory" : hr == 0x80070070 ? "disk" : "other") + " " + e.Message.ReplaceLineEndings(" "), false); return 1; }
    }

    /// <summary>16 bits on disk; stretches that are as good as silent are left out. For every 40 ms the loudness is noted, for the eye.</summary>
    static void Save(Part p, bool last, long total) {
        int n = p.Ol.Count; long left = total - p.Out; if (last) { while (p.Ol.Count < left) { p.Ol.Add(0); p.Or.Add(0); } n = (int)left; } else n = n / Block * Block; for (int at = 0; at < n; at += Block) {
            int k = Math.Min(Block, n - at); var s = MemoryMarshal.Cast<byte, short>(p.Buf.AsSpan()); float pk = 0; for (int i = 0; i < k; i++) { float a = p.Ol[at + i], b = p.Or[at + i]; pk = Math.Max(pk, Math.Max(Math.Abs(a), Math.Abs(b))); s[2 * i] = (short)Math.Clamp(MathF.Round(a * 32768), -32768, 32767); s[2 * i + 1] = (short)Math.Clamp(MathF.Round(b * 32768), -32768, 32767); float m = (a * a + b * b) * .5f; p.Sq += m; if (++p.SqN == LevStep) { p.Lev.Add((byte)Math.Clamp((10 * Math.Log10(p.Sq / LevStep + 1e-9) + 70) * 3.6, 0, 255)); p.LevN++; p.Sq = 0; p.SqN = 0; } }
            if (pk > .001f) RandomAccess.Write(p.F.SafeFileHandle, p.Buf.AsSpan(0, k * 4), p.Out * 4); p.Out += k; }
        p.Ol.RemoveRange(0, Math.Min(n, p.Ol.Count)); p.Or.RemoveRange(0, Math.Min(n, p.Or.Count));
    }
}
