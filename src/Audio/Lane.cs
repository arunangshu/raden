using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Vortice.DXGI;
namespace Raden.Audio;

/// <summary>
/// The way into the graphics card for the networks that split a song. ONNX Runtime by itself puts its work into the same queue as 3D pictures,
/// where a long step cannot be interrupted and holds up the picture. The card has a second queue only for computing, which runs beside the pictures.
/// </summary>
static unsafe class Lane {
    [DllImport("d3d12.dll")] static extern int D3D12CreateDevice(nint adapter, int level, in Guid iid, out nint dev);
    [DllImport("DirectML.dll")] static extern int DMLCreateDevice1(nint dev, int flags, int level, in Guid iid, out nint dml);
    [DllImport("onnxruntime.dll")] static extern nint OrtSessionOptionsAppendExecutionProviderEx_DML(nint options, nint dml, nint queue);
    [StructLayout(LayoutKind.Sequential)] struct QueueDesc { public int Type, Priority; public uint Flags, Node; }
    static readonly Guid IDevice = new("189819f1-1db6-4b57-be54-1821339b85f7"), IQueue = new("0ec870a6-5d7e-4c22-8cfc-5baae07616ed"), IDml = new("6dbd6437-96fd-423f-a98c-ae5e7c2a573f");
    static readonly object Lk = new(); static nint _dev, _dml; static int _of = -1; static bool _said; static bool _bad = Environment.GetEnvironmentVariable("RADEN_QUEUE") == "direct";

    /// <summary>Lets a network run on the card with this number, in the computing queue if there is one.</summary>
    public static void Use(SessionOptions o, int device) {
        nint q = 0; lock (Lk) if (!_bad) try {
            if (_of != device) { using var f = DXGI.CreateDXGIFactory1<IDXGIFactory1>(); f.EnumAdapters1((uint)device, out var a).CheckError(); using (a) { Ok(D3D12CreateDevice(a.NativePointer, 0xb000, IDevice, out _dev)); Ok(DMLCreateDevice1(_dev, 0, 0x5000, IDml, out _dml)); _of = device; } } // one device for all networks of this process; it lives as long as the process
            var d = new QueueDesc { Type = 2 /* compute */, Flags = 1 /* a long step is not an error */ }; var id = IQueue; nint n; Ok(((delegate* unmanaged[Stdcall]<nint, QueueDesc*, Guid*, nint*, int>)(*(void***)_dev)[8])(_dev, &d, &id, &n)); q = n;
            if (OrtSessionOptionsAppendExecutionProviderEx_DML(o.DangerousGetHandle(), _dml, q) != 0) throw new Exception("not accepted"); Marshal.Release(q); if (!_said) { _said = true; Log.Write("splitting in the computing queue"); } return;
        } catch (Exception e) { _bad = true; if (q != 0) Marshal.Release(q); Log.Write("no computing queue: " + e.Message); }
        o.AppendExecutionProvider_DML(device);
    }
    static void Ok(int hr) => Marshal.ThrowExceptionForHR(hr);
}
