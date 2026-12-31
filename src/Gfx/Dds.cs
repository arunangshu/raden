using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;
namespace Raden.Gfx;

/// <summary>Block-compressed textures with ready-made mips. Safe to call from a worker thread.</summary>
public static class Dds {
    public static unsafe Tex Load(Gpu g, string path) {
        var by = File.ReadAllBytes(path); int I(int o) => BitConverter.ToInt32(by, o); if (by.Length < 148 || I(0) != 0x20534444 || I(84) != 0x30315844) throw new InvalidDataException(Path.GetFileName(path) + " is not a DX10 texture"); int h = I(12), w = I(16), mips = Math.Max(1, I(28)); var f = (Format)I(128); bool bc = f is >= Format.BC1_Typeless and <= Format.BC5_SNorm or >= Format.BC6H_Typeless and <= Format.BC7_UNorm_SRgb; int unit = !bc ? 8 : f is Format.BC4_UNorm or Format.BC1_UNorm or Format.BC1_UNorm_SRgb ? 8 : 16;
        fixed (byte* p = by) { var d = new SubresourceData[mips]; long o = 148; for (int i = 0; i < mips; i++) { int mw = Math.Max(1, w >> i), mh = Math.Max(1, h >> i), row = bc ? (mw + 3) / 4 * unit : mw * unit, n = bc ? (mh + 3) / 4 : mh; if (o + (long)row * n > by.Length) throw new InvalidDataException(Path.GetFileName(path) + " is cut short"); d[i] = new SubresourceData((nint)(p + o), (uint)row, 0); o += (long)row * n; }
            var x = new Tex { W = w, H = h, Mips = mips }; x.T = g.Dev.CreateTexture2D(new Texture2DDescription { Width = (uint)w, Height = (uint)h, MipLevels = (uint)mips, ArraySize = 1, Format = f, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Immutable, BindFlags = BindFlags.ShaderResource }, d); x.S = g.Dev.CreateShaderResourceView(x.T); return x; }
    }
}

/// <summary>The photographed skies and baked landscapes. The first world shown is loaded at once, the others follow in the background.</summary>
public sealed class Scenery {
    static readonly string[] Names = { "kagami", "higan", null, "arashi", "hanabi", "giza", "osore" }; readonly Gpu G; readonly string _dir; readonly Task<Tex[]>[] _w = new Task<Tex[]>[7]; readonly Tex[] _common;
    public Scenery(Gpu g, string assets, int first) { G = g; _dir = Path.Combine(assets, "world"); _common = new[] { "moon", "waves", "caustic", "pebble", "pebble_n", "rock", "rock_n", "sand", "sand_n", "signs" }.AsParallel().AsOrdered().Select(n => Dds.Load(g, Path.Combine(_dir, n + ".dds"))).ToArray(); Get(first); _ = Task.Run(async () => { for (int i = 0; i < 7; i++) await Start(i); }); }
    Task<Tex[]> Start(int i) { lock (_w) return _w[i] ??= Task.Run(() => Names[i] == null ? null : new[] { "sky_" + Names[i], Names[i] + "_a", Names[i] + "_b" }.AsParallel().AsOrdered().Select(n => Dds.Load(G, Path.Combine(_dir, n + ".dds"))).ToArray()); }
    Tex[] Get(int i) => Start(i).GetAwaiter().GetResult();
    int _cur = -1; readonly ID3D11ShaderResourceView[] _s = new ID3D11ShaderResourceView[11];
    /// <summary>Views for registers t16 to t26.</summary>
    public ID3D11ShaderResourceView[] Views(int world) { if (world != _cur) { _cur = world; var t = Get(world); for (int i = 0; i < 3; i++) _s[i] = t?[i].S; for (int i = 0; i < 7; i++) _s[3 + i] = _common[world == 5 && (i == 3 || i == 4) ? i + 4 : i].S; _s[10] = _common[9].S; } return _s; }
}
