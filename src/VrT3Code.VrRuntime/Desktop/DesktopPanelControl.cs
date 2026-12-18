using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using VrT3Code.Domain.Ports;

namespace VrT3Code.VrRuntime.Desktop;

/// <summary>
/// Double-buffered WinForms surface that blits SkiaSharp BGRA frames directly
/// and forwards mouse interactions in exact logical panel pixel coordinates.
/// </summary>
public sealed class DesktopPanelControl : Control
{
    private readonly OverlayPanelSurface _surface;
    private readonly int _logicalWidth;
    private readonly int _logicalHeight;
    private readonly Action<PanelPointerInput> _onPointer;
    private readonly Bitmap _backingBitmap;

    private bool _isMouseDown;
    private bool _isDragging;
    private PointF _downPoint;
    private PointF _lastPoint;

    public DesktopPanelControl(
        OverlayPanelSurface surface,
        int logicalWidth,
        int logicalHeight,
        Action<PanelPointerInput> onPointer)
    {
        _surface = surface;
        _logicalWidth = logicalWidth;
        _logicalHeight = logicalHeight;
        _onPointer = onPointer;
        _backingBitmap = new Bitmap(logicalWidth, logicalHeight, PixelFormat.Format32bppPArgb);

        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = Color.FromArgb(9, 9, 13);
    }

    public unsafe void Present(FrameBufferView frame)
    {
        if (IsDisposed || frame.Pixels == IntPtr.Zero || frame.Width != _logicalWidth || frame.Height != _logicalHeight)
        {
            return;
        }

        var rect = new Rectangle(0, 0, _logicalWidth, _logicalHeight);
        BitmapData data = _backingBitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            int copyBytes = Math.Min(frame.RowBytes, Math.Abs(data.Stride));
            byte* src = (byte*)frame.Pixels;
            byte* dst = (byte*)data.Scan0;
            for (int y = 0; y < _logicalHeight; y++)
            {
                Buffer.MemoryCopy(
                    src + (y * frame.RowBytes),
                    dst + (y * data.Stride),
                    Math.Abs(data.Stride),
                    copyBytes);
            }
        }
        finally
        {
            _backingBitmap.UnlockBits(data);
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        e.Graphics.DrawImage(_backingBitmap, ClientRectangle);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        PointF pt = ToLogical(e.Location);
        float dx = pt.X - _lastPoint.X;
        float dy = pt.Y - _lastPoint.Y;
        _lastPoint = pt;

        if (_isMouseDown)
        {
            float ox = pt.X - _downPoint.X;
            float oy = pt.Y - _downPoint.Y;
            float dist = MathF.Sqrt((ox * ox) + (oy * oy));
            if (!_isDragging && dist > 10f)
            {
                _isDragging = true;
            }

            if (_isDragging)
            {
                _onPointer(new PanelPointerInput(_surface, PointerActionKind.Drag, pt.X, pt.Y, dx, dy));
                return;
            }
        }

        _onPointer(new PanelPointerInput(_surface, PointerActionKind.Move, pt.X, pt.Y, 0f, 0f));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        PointF pt = ToLogical(e.Location);
        _isMouseDown = true;
        _isDragging = false;
        _downPoint = pt;
        _lastPoint = pt;
        _onPointer(new PanelPointerInput(_surface, PointerActionKind.PressDown, pt.X, pt.Y, 0f, 0f));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !_isMouseDown)
        {
            return;
        }

        PointF pt = ToLogical(e.Location);
        PointerActionKind kind = _isDragging ? PointerActionKind.DragEnd : PointerActionKind.Click;
        _isMouseDown = false;
        _isDragging = false;
        _onPointer(new PanelPointerInput(_surface, kind, pt.X, pt.Y, 0f, 0f));
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        PointF pt = ToLogical(e.Location);
        float delta = -e.Delta * 0.65f;
        _onPointer(new PanelPointerInput(_surface, PointerActionKind.Wheel, pt.X, pt.Y, delta, delta));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _onPointer(new PanelPointerInput(_surface, PointerActionKind.Leave, -1f, -1f, 0f, 0f));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _backingBitmap.Dispose();
        }

        base.Dispose(disposing);
    }

    private PointF ToLogical(Point p)
    {
        float w = Math.Max(1, ClientSize.Width);
        float h = Math.Max(1, ClientSize.Height);
        return new PointF(p.X * (_logicalWidth / w), p.Y * (_logicalHeight / h));
    }
}
