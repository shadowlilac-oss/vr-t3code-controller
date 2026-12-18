using SkiaSharp;
using VrT3Code.Domain.Ports;

namespace VrT3Code.VrRuntime.Graphics;

/// <summary>
/// Owns a reusable BGRA8888 SkiaSharp bitmap and canvas, providing a zero-copy pixel view for D3D11 or Desktop upload.
/// </summary>
public sealed class SkiaFrameSurface : IDisposable
{
    private readonly SKBitmap _bitmap;
    private readonly SKCanvas _canvas;

    public SkiaFrameSurface(int width, int height)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        _bitmap = new SKBitmap(info);
        _canvas = new SKCanvas(_bitmap);
    }

    public int Width => _bitmap.Width;

    public int Height => _bitmap.Height;

    public SKCanvas Canvas => _canvas;

    public FrameBufferView GetView()
    {
        _canvas.Flush();
        return new FrameBufferView(_bitmap.Width, _bitmap.Height, _bitmap.GetPixels(), _bitmap.RowBytes);
    }

    public void Dispose()
    {
        _canvas.Dispose();
        _bitmap.Dispose();
    }
}
