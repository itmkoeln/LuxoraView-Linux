using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SharpGen.Runtime;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace LuxoraView.Rendering;

/// <summary>
/// Direct3D-11-Renderer mit scRGB-Fließkomma-Swapchain (R16G16B16A16_Float, Farbraum G10/P709).
/// Auf einem Monitor mit eingeschaltetem Windows-HDR zeigt er Helligkeiten über SDR-Weiß; auf SDR-Monitoren
/// wird mit einer weichen Schulter in den normalen Bereich abgebildet. Eingabe: lineare sRGB-Primärfarben.
/// </summary>
internal sealed class HdrRenderer : IDisposable
{
    private readonly object _gate = new();
    private ID3D11Device? _dev;
    private ID3D11DeviceContext? _ctx;
    private IDXGISwapChain1? _sc;
    private ID3D11RenderTargetView? _rtv;
    private ID3D11VertexShader? _vs;
    private ID3D11PixelShader? _ps;
    private ID3D11SamplerState? _smp;
    private ID3D11Buffer? _cb;
    private ID3D11Texture2D? _tex;
    private ID3D11ShaderResourceView? _srv;
    private IDXGIAdapter? _adapter;
    private IntPtr _hwnd;
    private int _vw = 1, _vh = 1;

    public int ImageWidth { get; private set; }
    public int ImageHeight { get; private set; }
    public bool HasImage => _srv != null;

    // Ansicht
    public double Zoom { get; private set; } = 1;
    public double PanX { get; private set; }
    public double PanY { get; private set; }
    public bool Fit { get; private set; } = true;

    // Darstellung
    public double ExposureEv { get; set; }
    public double RawGain { get; set; } = 1;          // Zusatzverstärkung für lineare RAW-Daten (1 = SDR-Weiß entspricht 1,0)
    public double SdrWhiteNits { get; set; } = 203;

    // Anzeige-Eigenschaften (vom Monitor des Fensters)
    public bool HdrActive { get; private set; }
    public double PeakNits { get; private set; } = 80;

    public static string? LastError { get; private set; }

    public bool Init(IntPtr hwnd, int width, int height)
    {
        try
        {
            _hwnd = hwnd;
            _vw = Math.Max(1, width); _vh = Math.Max(1, height);
            D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.None,
                new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 }, out _dev, out _, out _ctx).CheckError();
            using var dxgiDev = _dev!.QueryInterface<IDXGIDevice>();
            _adapter = dxgiDev.GetAdapter();
            using var factory = _adapter.GetParent<IDXGIFactory2>();

            var desc = new SwapChainDescription1
            {
                Width = (uint)_vw, Height = (uint)_vh,
                Format = Format.R16G16B16A16_Float,
                Stereo = false,
                SampleDescription = new SampleDescription(1, 0),
                BufferUsage = Vortice.DXGI.Usage.RenderTargetOutput,
                BufferCount = 2,
                Scaling = Scaling.Stretch,
                SwapEffect = SwapEffect.FlipDiscard,
                AlphaMode = AlphaMode.Ignore,
                Flags = SwapChainFlags.None,
            };
            _sc = factory.CreateSwapChainForHwnd(_dev, hwnd, desc);
            try
            {
                using var sc3 = _sc.QueryInterface<IDXGISwapChain3>();
                sc3.SetColorSpace1(ColorSpaceType.RgbFullG10NoneP709);
            }
            catch { /* ohne scRGB-Unterstützung bleibt der Standard-Farbraum */ }

            CreateTarget();
            CreatePipeline();
            RefreshDisplayInfo();
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }
    }

    private void CreateTarget()
    {
        _rtv?.Dispose();
        using var bb = _sc!.GetBuffer<ID3D11Texture2D>(0);
        _rtv = _dev!.CreateRenderTargetView(bb);
    }

    private const string Hlsl = @"
cbuffer P : register(b0) {
  float4 a;   // Viewport (xy), Bild (zw) in Pixeln
  float4 b;   // Verschiebung (xy), Zoom, Belichtungsfaktor
  float4 c;   // SDR-Skalierung, Spitze (beide in 80-Nit-Einheiten)
};
Texture2D tex : register(t0);
SamplerState smp : register(s0);
struct VSO { float4 pos : SV_Position; float2 px : TEXCOORD0; };
VSO VS(uint id : SV_VertexID) {
  float2 uv = float2((id << 1) & 2, id & 2);
  VSO o;
  o.pos = float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
  o.px = uv * a.xy;
  return o;
}
float shoulder(float x, float pk) {
  float k = 0.7 * pk;
  if (x <= k) return x;
  float r = max(pk - k, 1e-4);
  return k + r * (1.0 - exp(-(x - k) / r));
}
float4 PS(VSO i) : SV_Target {
  float zoom = b.z;
  float2 img = a.zw;
  float2 p = (i.px - a.xy * 0.5 - b.xy) / zoom + img * 0.5;
  if (p.x < 0 || p.y < 0 || p.x > img.x || p.y > img.y) return float4(0.01, 0.01, 0.01, 1) * c.x;
  // Beim Verkleinern über die Fläche eines Bildschirmpixels mitteln
  int n = (int)clamp(ceil(1.0 / zoom), 1.0, 8.0);
  float3 sum = 0;
  for (int y = 0; y < n; y++)
    for (int x = 0; x < n; x++) {
      float2 off = ((float2(x, y) + 0.5) / n - 0.5) / zoom;
      sum += tex.SampleLevel(smp, (p + off) / img, 0).rgb;
    }
  float3 col = sum / (n * n) * b.w * c.x;
  float m = max(col.r, max(col.g, col.b));
  if (m > 0) col *= shoulder(m, c.y) / m;
  return float4(col, 1);
}";

    [DllImport("d3dcompiler_47.dll")]
    private static extern int D3DCompile(byte[] src, UIntPtr size, string? name, IntPtr defines, IntPtr include,
        string entry, string target, uint flags1, uint flags2, out IntPtr code, out IntPtr errors);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr BlobPtrFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate UIntPtr BlobSizeFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate uint ReleaseFn(IntPtr self);

    private static byte[] Compile(string entry, string target)
    {
        var src = System.Text.Encoding.ASCII.GetBytes(Hlsl);
        int hr = D3DCompile(src, (UIntPtr)src.Length, "luxora", IntPtr.Zero, IntPtr.Zero, entry, target, 0, 0, out var code, out var err);
        try
        {
            if (hr < 0 || code == IntPtr.Zero)
            {
                string msg = err != IntPtr.Zero ? Marshal.PtrToStringAnsi(BlobPointer(err)) ?? "" : "";
                throw new InvalidOperationException("HLSL: " + msg);
            }
            var p = BlobPointer(code); var n = (int)BlobSize(code);
            var bytes = new byte[n];
            Marshal.Copy(p, bytes, 0, n);
            return bytes;
        }
        finally { ReleaseBlob(code); ReleaseBlob(err); }
    }

    private static IntPtr Vt(IntPtr obj, int index) => Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), index * IntPtr.Size);
    private static IntPtr BlobPointer(IntPtr blob) => Marshal.GetDelegateForFunctionPointer<BlobPtrFn>(Vt(blob, 3))(blob);
    private static UIntPtr BlobSize(IntPtr blob) => Marshal.GetDelegateForFunctionPointer<BlobSizeFn>(Vt(blob, 4))(blob);
    private static void ReleaseBlob(IntPtr blob) { if (blob != IntPtr.Zero) Marshal.GetDelegateForFunctionPointer<ReleaseFn>(Vt(blob, 2))(blob); }

    private void CreatePipeline()
    {
        _vs = _dev!.CreateVertexShader(Compile("VS", "vs_5_0"));
        _ps = _dev.CreatePixelShader(Compile("PS", "ps_5_0"));
        _smp = _dev.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp));
        _cb = _dev.CreateBuffer(new BufferDescription
        {
            ByteWidth = 48,
            Usage = ResourceUsage.Dynamic,
            BindFlags = BindFlags.ConstantBuffer,
            CPUAccessFlags = CpuAccessFlags.Write,
        });
    }

    // ------------------------------------------------------------ Anzeige-Eigenschaften
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    /// <summary>Fragt ab, ob der Monitor des Fensters gerade HDR zeigt, und wie hell er höchstens wird.</summary>
    public void RefreshDisplayInfo()
    {
        bool hdr = false; double peak = 80;
        try
        {
            var mon = MonitorFromWindow(_hwnd, 2);
            for (int i = 0; i < 8; i++)
            {
                IDXGIOutput? o = OutputAt(i);
                if (o == null) break;
                using (o)
                {
                    if (o.Description.Monitor != mon) continue;
                    using var o6 = o.QueryInterface<IDXGIOutput6>();
                    var d = o6.Description1;
                    hdr = d.ColorSpace == ColorSpaceType.RgbFullG2084NoneP2020;
                    if (hdr) peak = Math.Max(200, d.MaxLuminance);
                    break;
                }
            }
        }
        catch { }
        lock (_gate) { HdrActive = hdr; PeakNits = peak; }
    }

    private IDXGIOutput? OutputAt(int i)
    {
        IDXGIOutput? o;
        Result r = i switch
        {
            0 => _adapter!.EnumOutputs(0, out o),
            1 => _adapter!.EnumOutputs(1, out o),
            2 => _adapter!.EnumOutputs(2, out o),
            3 => _adapter!.EnumOutputs(3, out o),
            4 => _adapter!.EnumOutputs(4, out o),
            5 => _adapter!.EnumOutputs(5, out o),
            6 => _adapter!.EnumOutputs(6, out o),
            _ => _adapter!.EnumOutputs(7, out o),
        };
        return r.Success ? o : null;
    }

    // ------------------------------------------------------------ Bild hochladen
    private static ushort[] BuildLut(bool linearInput)
    {
        var lut = new ushort[65536];
        for (int v = 0; v < 65536; v++)
        {
            double x = v / 65535.0;
            double l = linearInput ? x : (x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4));
            lut[v] = BitConverter.HalfToUInt16Bits((Half)l);
        }
        return lut;
    }

    /// <summary>Lädt das Bild als Fließkomma-Textur (linear). <paramref name="linearInput"/>: Daten sind schon linear (RAW), sonst sRGB-kodiert.</summary>
    public void SetImage(BitmapSource src, bool linearInput, double rawGain)
    {
        int w = src.PixelWidth, h = src.PixelHeight;
        if (w > 16384 || h > 16384) throw new NotSupportedException("Bild größer als 16384 Pixel je Kante.");
        BitmapSource conv = src.Format == PixelFormats.Rgba64 ? src : new FormatConvertedBitmap(src, PixelFormats.Rgba64, null, 0);
        var lut = BuildLut(linearInput);

        ID3D11Texture2D tex;
        lock (_gate)
        {
            tex = _dev!.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1,
                Format = Format.R16G16B16A16_Float,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Dynamic,
                BindFlags = BindFlags.ShaderResource,
                CPUAccessFlags = CpuAccessFlags.Write,
            });
        }
        var rowIn = new ushort[w * 4];
        var rowOut = new short[w * 4];
        int stride = w * 8;
        lock (_gate)
        {
            var map = _ctx!.Map(tex, 0, MapMode.WriteDiscard);
            try
            {
                for (int y = 0; y < h; y++)
                {
                    conv.CopyPixels(new Int32Rect(0, y, w, 1), rowIn, stride, 0);
                    for (int x = 0; x < w; x++)
                    {
                        int i = x * 4;
                        rowOut[i] = (short)lut[rowIn[i]];
                        rowOut[i + 1] = (short)lut[rowIn[i + 1]];
                        rowOut[i + 2] = (short)lut[rowIn[i + 2]];
                        rowOut[i + 3] = 0x3C00;                                // 1,0 als Half
                    }
                    Marshal.Copy(rowOut, 0, IntPtr.Add(map.DataPointer, y * (int)map.RowPitch), rowOut.Length);
                }
            }
            finally { _ctx.Unmap(tex, 0); }
            _srv?.Dispose(); _tex?.Dispose();
            _tex = tex;
            _srv = _dev!.CreateShaderResourceView(tex);
            ImageWidth = w; ImageHeight = h;
            RawGain = rawGain;
            Fit = true;
            FitInternal();
        }
    }

    // ------------------------------------------------------------ Ansicht
    private void FitInternal()
    {
        if (ImageWidth == 0) return;
        Zoom = Math.Min(_vw / (double)ImageWidth, _vh / (double)ImageHeight);
        PanX = PanY = 0;
    }

    public void FitToWindow() { lock (_gate) { Fit = true; FitInternal(); } }
    public void ActualSize() { lock (_gate) { Fit = false; Zoom = 1; PanX = PanY = 0; } }

    public void ZoomAt(double factor, double cx, double cy)
    {
        lock (_gate)
        {
            if (ImageWidth == 0) return;
            double z2 = Math.Clamp(Zoom * factor, 0.02, 32);
            double ix = (cx - _vw / 2.0 - PanX) / Zoom;      // Bildpunkt (relativ zur Bildmitte) unter dem Zeiger
            double iy = (cy - _vh / 2.0 - PanY) / Zoom;
            Zoom = z2;
            PanX = cx - _vw / 2.0 - ix * z2;
            PanY = cy - _vh / 2.0 - iy * z2;
            Fit = false;
        }
    }

    public void PanBy(double dx, double dy) { lock (_gate) { PanX += dx; PanY += dy; Fit = false; } }

    public void Resize(int w, int h)
    {
        w = Math.Max(1, w); h = Math.Max(1, h);
        lock (_gate)
        {
            if (_sc == null || (w == _vw && h == _vh)) return;
            _vw = w; _vh = h;
            _rtv?.Dispose(); _rtv = null;
            _sc.ResizeBuffers(0, (uint)w, (uint)h, Format.Unknown, SwapChainFlags.None).CheckError();
            CreateTarget();
            if (Fit) FitInternal();
        }
    }

    // ------------------------------------------------------------ Zeichnen
    public void Render()
    {
        lock (_gate)
        {
            if (_ctx == null || _rtv == null || _sc == null) return;
            double sdrScale = HdrActive ? SdrWhiteNits / 80.0 : 1.0;
            double peak = HdrActive ? PeakNits / 80.0 : 1.0;
            double expo = Math.Pow(2, ExposureEv) * RawGain;

            var map = _ctx.Map(_cb!, 0, MapMode.WriteDiscard);
            var data = new float[]
            {
                _vw, _vh, ImageWidth, ImageHeight,
                (float)PanX, (float)PanY, (float)Zoom, (float)expo,
                (float)sdrScale, (float)peak, 0, 0,
            };
            Marshal.Copy(data, 0, map.DataPointer, data.Length);
            _ctx.Unmap(_cb!, 0);

            _ctx.OMSetRenderTargets(_rtv);
            _ctx.RSSetViewport(0, 0, _vw, _vh);
            _ctx.ClearRenderTargetView(_rtv, new Color4(0.01f, 0.01f, 0.01f, 1f));
            if (_srv != null)
            {
                _ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
                _ctx.VSSetShader(_vs);
                _ctx.PSSetShader(_ps);
                _ctx.PSSetConstantBuffer(0, _cb);
                _ctx.PSSetShaderResource(0, _srv);
                _ctx.PSSetSampler(0, _smp);
                _ctx.Draw(3, 0);
            }
            _sc.Present(1, PresentFlags.None);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _srv?.Dispose(); _tex?.Dispose(); _cb?.Dispose(); _smp?.Dispose(); _ps?.Dispose(); _vs?.Dispose();
            _rtv?.Dispose(); _sc?.Dispose(); _adapter?.Dispose(); _ctx?.Dispose(); _dev?.Dispose();
            _srv = null; _tex = null; _cb = null; _smp = null; _ps = null; _vs = null; _rtv = null; _sc = null; _adapter = null; _ctx = null; _dev = null;
        }
    }
}
