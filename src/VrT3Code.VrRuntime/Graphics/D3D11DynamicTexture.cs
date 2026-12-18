using Vortice.Direct3D11;
using Vortice.DXGI;
using VrT3Code.Domain.Ports;

namespace VrT3Code.VrRuntime.Graphics;

/// <summary>
/// Dynamic BGRA8888 D3D11 texture that receives SkiaSharp frame pixels via WriteDiscard map
/// and exposes its native ID3D11Texture2D pointer for OpenVR SetOverlayTexture.
/// </summary>
public sealed class D3D11DynamicTexture : IDisposable
{
    private readonly D3D11OverlayDevice _device;
    private readonly ID3D11Texture2D _texture;

    public D3D11DynamicTexture(D3D11OverlayDevice device, int width, int height)
    {
        _device = device;
        Width = width;
        Height = height;

        var desc = new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Dynamic,
            BindFlags = BindFlags.ShaderResource,
            CPUAccessFlags = CpuAccessFlags.Write,
            MiscFlags = ResourceOptionFlags.None,
        };

        _texture = _device.Device.CreateTexture2D(desc);
    }

    public int Width { get; }

    public int Height { get; }

    public IntPtr NativePointer => _texture.NativePointer;

    public unsafe void Upload(FrameBufferView frame)
    {
        if (frame.Pixels == IntPtr.Zero || frame.Width != Width || frame.Height != Height)
        {
            return;
        }

        MappedSubresource mapped = _device.ImmediateContext.Map(_texture, 0, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
        try
        {
            int copyBytesPerRow = Math.Min(frame.RowBytes, (int)mapped.RowPitch);
            byte* srcBase = (byte*)frame.Pixels;
            byte* dstBase = (byte*)mapped.DataPointer;

            for (int y = 0; y < Height; y++)
            {
                Buffer.MemoryCopy(
                    srcBase + (y * frame.RowBytes),
                    dstBase + (y * (int)mapped.RowPitch),
                    mapped.RowPitch,
                    copyBytesPerRow);
            }
        }
        finally
        {
            _device.ImmediateContext.Unmap(_texture, 0);
        }
    }

    public void Dispose()
    {
        _texture.Dispose();
    }
}
