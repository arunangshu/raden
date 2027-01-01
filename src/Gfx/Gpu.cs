using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
namespace Raden.Gfx;

public sealed class Tex : IDisposable {
    public ID3D11Texture2D T; public ID3D11ShaderResourceView S; public ID3D11RenderTargetView R; public ID3D11UnorderedAccessView U; public ID3D11DepthStencilView D; public ID3D11RenderTargetView[] RM; public ID3D11ShaderResourceView[] SM; public int W, H, Mips;
    public void Dispose() { S?.Dispose(); R?.Dispose(); U?.Dispose(); D?.Dispose(); if (RM != null) foreach (var x in RM) x.Dispose(); if (SM != null) foreach (var x in SM) x.Dispose(); T?.Dispose(); }
}
public sealed class Buf : IDisposable { public ID3D11Buffer B; public ID3D11ShaderResourceView S; public ID3D11UnorderedAccessView U; public int Count, Stride; public void Dispose() { S?.Dispose(); U?.Dispose(); B?.Dispose(); } }

public sealed class Gpu : IDisposable {
    public ID3D11Device Dev; public ID3D11DeviceContext Ctx; public IDXGIFactory6 Fac; public string Adapter = ""; public long Vram;
    public ID3D11SamplerState Lin, Wrap, Pt, Cmp, Aniso, Pan; public ID3D11BlendState Opaque, Alpha, Add, Pre, A2C; public ID3D11DepthStencilState ZW, ZR, ZOff; public ID3D11RasterizerState NoCull, Back, Front;
    readonly string _dir; readonly Dictionary<string, object> _sh = new(); readonly string _cache; public string ShaderDir => _dir;

    public Gpu(string shaderDir, bool debug = false) {
        _dir = shaderDir; _cache = Path.Combine(Log.Dir, "shadercache"); Directory.CreateDirectory(_cache); Fac = DXGI.CreateDXGIFactory2<IDXGIFactory6>(false);
        IDXGIAdapter1 ad = null; var av = Environment.GetCommandLineArgs(); int gi = Array.IndexOf(av, "--gpu"); // --gpu intel: use a particular card
        if (gi > 0 && gi + 1 < av.Length) for (uint i = 0; Fac.EnumAdapterByGpuPreference(i, GpuPreference.HighPerformance, out IDXGIAdapter1 c).Success; i++) { if (c.Description1.Description.Contains(av[gi + 1], StringComparison.OrdinalIgnoreCase)) { ad = c; break; } c.Dispose(); }
        // otherwise the fastest card that works, or the most frugal one if Windows was told to save power for Raden (Settings, Display, Graphics)
        var pref = GpuPreference.HighPerformance; try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"); if ((k?.GetValue(Environment.ProcessPath ?? "") as string)?.Contains("GpuPreference=1") == true) pref = GpuPreference.MinimumPower; } catch { }
        bool Make(IDXGIAdapter1 a) { if (D3D11.D3D11CreateDevice(a, DriverType.Unknown, DeviceCreationFlags.BgraSupport | (debug ? DeviceCreationFlags.Debug : 0), new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 }, out Dev, out Ctx).Failure) return false; Adapter = a.Description1.Description; Vram = (long)(ulong)(UIntPtr)a.Description1.DedicatedVideoMemory; return true; }
        if (ad != null) { Make(ad); ad.Dispose(); } for (uint i = 0; Dev == null && Fac.EnumAdapterByGpuPreference(i, pref, out IDXGIAdapter1 c).Success; i++) { if (!Make(c)) Log.Write("cannot use " + c.Description1.Description); c.Dispose(); }
        if (Dev == null) throw new Exception("Raden needs a graphics card that supports DirectX 11.");
        ID3D11SamplerState Smp(Filter f, TextureAddressMode m, ComparisonFunction c = ComparisonFunction.Never) => Dev.CreateSamplerState(new SamplerDescription { Filter = f, AddressU = m, AddressV = m, AddressW = m, MaxLOD = float.MaxValue, MaxAnisotropy = 8, ComparisonFunc = c, BorderColor = new Color4(1, 1, 1, 1) });
        Lin = Smp(Filter.MinMagMipLinear, TextureAddressMode.Clamp); Wrap = Smp(Filter.MinMagMipLinear, TextureAddressMode.Wrap); Pt = Smp(Filter.MinMagMipPoint, TextureAddressMode.Clamp); Aniso = Smp(Filter.Anisotropic, TextureAddressMode.Wrap); Pan = Dev.CreateSamplerState(new SamplerDescription { Filter = Filter.MinMagMipLinear, AddressU = TextureAddressMode.Wrap, AddressV = TextureAddressMode.Clamp, AddressW = TextureAddressMode.Clamp, MaxLOD = float.MaxValue, ComparisonFunc = ComparisonFunction.Never }); Cmp = Smp(Filter.ComparisonMinMagLinearMipPoint, TextureAddressMode.Border, ComparisonFunction.LessEqual);
        ID3D11BlendState Bl(Blend s, Blend d, bool on = true, bool a2c = false) { var x = new BlendDescription { AlphaToCoverageEnable = a2c }; x.RenderTarget[0] = new RenderTargetBlendDescription { BlendEnable = on, SourceBlend = s, DestinationBlend = d, BlendOperation = BlendOperation.Add, SourceBlendAlpha = Blend.One, DestinationBlendAlpha = Blend.InverseSourceAlpha, BlendOperationAlpha = BlendOperation.Add, RenderTargetWriteMask = ColorWriteEnable.All }; return Dev.CreateBlendState(x); }
        Opaque = Bl(Blend.One, Blend.Zero, false); Alpha = Bl(Blend.SourceAlpha, Blend.InverseSourceAlpha); Add = Bl(Blend.One, Blend.One); Pre = Bl(Blend.One, Blend.InverseSourceAlpha); A2C = Bl(Blend.One, Blend.Zero, false, true);
        ZW = Dev.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.All, ComparisonFunction.LessEqual)); ZR = Dev.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.LessEqual)); ZOff = Dev.CreateDepthStencilState(new DepthStencilDescription(false, DepthWriteMask.Zero, ComparisonFunction.Always));
        ID3D11RasterizerState Rs(CullMode c) => Dev.CreateRasterizerState(new RasterizerDescription { FillMode = FillMode.Solid, CullMode = c, FrontCounterClockwise = true, DepthClipEnable = true, MultisampleEnable = true }); NoCull = Rs(CullMode.None); Back = Rs(CullMode.Back); Front = Rs(CullMode.Front);
    }

    IDXGIAdapter3 _mem; bool _noMem;
    IDXGIAdapter3 Memory() { if (_mem == null && !_noMem) try { using var d = Dev.QueryInterface<IDXGIDevice>(); using var a = d.GetAdapter(); _mem = a.QueryInterface<IDXGIAdapter3>(); } catch { _noMem = true; } return _mem; }
    /// <summary>Megabytes of the card's own memory that Raden uses, and how many Windows lets it have at the moment.</summary>
    public (long used, long budget) Mem() { try { var i = Memory()?.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local); return i is { } q ? ((long)q.CurrentUsage >> 20, (long)q.Budget >> 20) : (0, 0); } catch { return (0, 0); } }
    /// <summary>Asks Windows to leave Raden's pictures where they are. Otherwise it moves those that are not in view out of the card when the split of a song fills it, and the next change of scene has to wait until they are back.</summary>
    public void Hold(bool on) { try { if (Memory() is not { } a) return; var q = a.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local); a.SetVideoMemoryReservation(0, MemorySegmentGroup.Local, on ? Math.Min((ulong)q.AvailableForReservation, (ulong)q.CurrentUsage + (192ul << 20)) : 0); } catch (Exception e) { Log.Write("memory: " + e.Message); } }

    // ---------- shaders: compiled from disk, cached by content hash
    sealed class Inc : SharpGen.Runtime.CallbackBase, Include { readonly string _d; public Inc(string d) => _d = d; public Stream Open(IncludeType t, string f, Stream p) => new MemoryStream(File.ReadAllBytes(Path.Combine(_d, f))); public void Close(Stream s) => s.Dispose(); }
    string _commonHash; byte[] Compile(string file, string entry, string prof, string defs) {
        _commonHash ??= string.Concat(Directory.GetFiles(_dir, "*.hlsli").OrderBy(x => x).Select(File.ReadAllText)); string src = File.ReadAllText(Path.Combine(_dir, file)); string key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(_commonHash + src + entry + prof + defs)))[..24], path = Path.Combine(_cache, key + ".cso"); if (File.Exists(path)) return File.ReadAllBytes(path);
        var macros = defs == "" ? Array.Empty<ShaderMacro>() : defs.Split(';').Select(d => { var kv = d.Split('='); return new ShaderMacro(kv[0], kv.Length > 1 ? kv[1] : "1"); }).ToArray(); var sw = System.Diagnostics.Stopwatch.StartNew(); using var inc = new Inc(_dir);
        Compiler.Compile(src, macros.Append(default).ToArray(), inc, entry, file, prof, ShaderFlags.OptimizationLevel3 | ShaderFlags.PackMatrixRowMajor, EffectFlags.None, out Blob blob, out Blob err); if (blob == null) { string m = $"{file}:{entry} [{defs}] {err?.AsString()}"; Log.Write("SHADER ERROR " + m); throw new Exception(m); }
        var by = blob.AsBytes(); File.WriteAllBytes(path, by); Log.Write($"compiled {file}:{entry} [{defs}] {by.Length}b in {sw.ElapsedMilliseconds}ms"); return by;
    }
    /// <summary>Compile many shaders on worker threads so first launch is quick.</summary>
    public void Warm(IEnumerable<(string f, string e, string p, string d)> l) { _commonHash = string.Concat(Directory.GetFiles(_dir, "*.hlsli").OrderBy(x => x).Select(File.ReadAllText)); Parallel.ForEach(l, new ParallelOptions { MaxDegreeOfParallelism = 8 }, x => { try { Compile(x.f, x.e, x.p, x.d); } catch { } Warmed?.Invoke(Interlocked.Increment(ref _warm) / (float)l.Count()); }); } int _warm; /// <summary>Told how much of the compiling is done.</summary>
    public Action<float> Warmed;
    public ID3D11VertexShader VS(string f, string e, string d = "") => Get(f + e + "vs" + d, () => Dev.CreateVertexShader(Compile(f, e, "vs_5_0", d)));
    public ID3D11PixelShader PS(string f, string e, string d = "") => Get(f + e + "ps" + d, () => Dev.CreatePixelShader(Compile(f, e, "ps_5_0", d)));
    public ID3D11ComputeShader CS(string f, string e, string d = "") => Get(f + e + "cs" + d, () => Dev.CreateComputeShader(Compile(f, e, "cs_5_0", d)));
    T Get<T>(string k, Func<T> f) { if (_sh.TryGetValue(k, out var o)) return (T)o; var x = f(); _sh[k] = x; return x; }

    // ---------- resources
    public Tex Target(int w, int h, Format f, bool uav = false, int mips = 1, int samples = 1) {
        w = Math.Max(1, w); h = Math.Max(1, h); var x = new Tex { W = w, H = h, Mips = mips }; x.T = Dev.CreateTexture2D(new Texture2DDescription { Width = (uint)w, Height = (uint)h, MipLevels = (uint)mips, ArraySize = 1, Format = f, SampleDescription = new SampleDescription((uint)samples, 0), BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource | (uav ? BindFlags.UnorderedAccess : 0), MiscFlags = mips > 1 && samples == 1 ? ResourceOptionFlags.GenerateMips : 0 });
        x.S = Dev.CreateShaderResourceView(x.T); x.R = Dev.CreateRenderTargetView(x.T, samples > 1 ? null : new RenderTargetViewDescription(RenderTargetViewDimension.Texture2D, f, 0)); if (uav) x.U = Dev.CreateUnorderedAccessView(x.T);
        if (mips > 1) { x.RM = new ID3D11RenderTargetView[mips]; x.SM = new ID3D11ShaderResourceView[mips]; for (int i = 0; i < mips; i++) { x.RM[i] = Dev.CreateRenderTargetView(x.T, new RenderTargetViewDescription(RenderTargetViewDimension.Texture2D, f, (uint)i)); x.SM[i] = Dev.CreateShaderResourceView(x.T, new ShaderResourceViewDescription(ShaderResourceViewDimension.Texture2D, f, (uint)i, 1)); } } return x;
    }
    public Tex Depth(int w, int h, int samples = 1) { var x = new Tex { W = w, H = h }; bool ms = samples > 1; x.T = Dev.CreateTexture2D(new Texture2DDescription { Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1, Format = Format.R32_Typeless, SampleDescription = new SampleDescription((uint)samples, 0), BindFlags = BindFlags.DepthStencil | BindFlags.ShaderResource }); x.D = Dev.CreateDepthStencilView(x.T, new DepthStencilViewDescription(ms ? DepthStencilViewDimension.Texture2DMultisampled : DepthStencilViewDimension.Texture2D, Format.D32_Float)); x.S = Dev.CreateShaderResourceView(x.T, new ShaderResourceViewDescription(ms ? ShaderResourceViewDimension.Texture2DMultisampled : ShaderResourceViewDimension.Texture2D, Format.R32_Float, 0, 1)); return x; }
    public unsafe Tex Image(byte[] rgba, int w, int h, bool srgb = true, bool mips = true) {
        var f = srgb ? Format.R8G8B8A8_UNorm_SRgb : Format.R8G8B8A8_UNorm; var x = new Tex { W = w, H = h }; x.T = Dev.CreateTexture2D(new Texture2DDescription { Width = (uint)w, Height = (uint)h, MipLevels = mips ? 0u : 1u, ArraySize = 1, Format = f, SampleDescription = new SampleDescription(1, 0), BindFlags = BindFlags.ShaderResource | BindFlags.RenderTarget, MiscFlags = mips ? ResourceOptionFlags.GenerateMips : 0 }); fixed (byte* p = rgba) Ctx.UpdateSubresource(x.T, 0, null, (nint)p, (uint)w * 4, 0); x.S = Dev.CreateShaderResourceView(x.T); if (mips) Ctx.GenerateMips(x.S); return x;
    }
    public Tex ImageFile(Stream file, bool srgb = true) { using var b = new Bitmap(file); return FromBitmap(b, srgb); }
    public Tex FromBitmap(Bitmap b, bool srgb = true) => Image(Pixels(b), b.Width, b.Height, srgb);
    public static byte[] Pixels(Bitmap b) { using var c = b.Clone(new Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb); var d = c.LockBits(new Rectangle(0, 0, c.Width, c.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb); var a = new byte[c.Width * c.Height * 4]; for (int y = 0; y < c.Height; y++) Marshal.Copy(d.Scan0 + y * d.Stride, a, y * c.Width * 4, c.Width * 4); c.UnlockBits(d); for (int i = 0; i < a.Length; i += 4) (a[i], a[i + 2]) = (a[i + 2], a[i]); return a; }
    public unsafe Buf Structured<T>(int n, T[] init = null, bool uav = false, bool dynamic = false) where T : unmanaged {
        var x = new Buf { Count = n, Stride = sizeof(T) }; var d = new BufferDescription((uint)(n * sizeof(T)), BindFlags.ShaderResource | (uav ? BindFlags.UnorderedAccess : 0), dynamic ? ResourceUsage.Dynamic : ResourceUsage.Default, dynamic ? CpuAccessFlags.Write : 0, ResourceOptionFlags.BufferStructured, (uint)sizeof(T)); if (init != null) fixed (T* p = init) x.B = Dev.CreateBuffer(d, (nint)p); else x.B = Dev.CreateBuffer(d);
        x.S = Dev.CreateShaderResourceView(x.B); if (uav) x.U = Dev.CreateUnorderedAccessView(x.B); return x;
    }
    public unsafe Buf Index(uint[] ix) { fixed (uint* p = ix) return new Buf { Count = ix.Length, Stride = 4, B = Dev.CreateBuffer(new BufferDescription((uint)ix.Length * 4, BindFlags.IndexBuffer), (nint)p) }; }
    public unsafe Buf Const<T>() where T : unmanaged => new() { Stride = sizeof(T), B = Dev.CreateBuffer(new BufferDescription((uint)((sizeof(T) + 15) / 16 * 16), BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write)) };
    public unsafe void Put<T>(Buf b, in T v) where T : unmanaged { var m = Ctx.Map(b.B, MapMode.WriteDiscard); *(T*)m.DataPointer = v; Ctx.Unmap(b.B); }
    public unsafe void Put<T>(Buf b, T[] v, int n) where T : unmanaged { var m = Ctx.Map(b.B, MapMode.WriteDiscard); new ReadOnlySpan<T>(v, 0, n).CopyTo(new Span<T>((void*)m.DataPointer, n)); Ctx.Unmap(b.B); }
    public void View(int w, int h) => Ctx.RSSetViewport(new Viewport(0, 0, w, h));
    static readonly ID3D11ShaderResourceView[] Null = new ID3D11ShaderResourceView[10]; static readonly ID3D11UnorderedAccessView[] NullU = new ID3D11UnorderedAccessView[4];
    public void Unbind() { Ctx.PSSetShaderResources(0, Null); Ctx.VSSetShaderResources(0, Null); Ctx.CSSetShaderResources(0, Null); Ctx.CSSetUnorderedAccessViews(0, NullU); }
    /// <summary>Fullscreen triangle.</summary>
    public void Full(ID3D11PixelShader ps, ID3D11RenderTargetView rt, int w, int h, params ID3D11ShaderResourceView[] s) { Ctx.PSSetShaderResources(0, Null); Ctx.OMSetRenderTargets(rt); View(w, h); Ctx.OMSetDepthStencilState(ZOff); Ctx.RSSetState(NoCull); Ctx.IASetInputLayout(null); Ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList); Ctx.VSSetShader(VS("post.hlsl", "FullVS")); Ctx.PSSetShader(ps); if (s.Length > 0) Ctx.PSSetShaderResources(0, s); Ctx.Draw(3, 0); }
    public void Dispose() { Ctx?.ClearState(); Ctx?.Flush(); Ctx?.Dispose(); Dev?.Dispose(); Fac?.Dispose(); }
}
