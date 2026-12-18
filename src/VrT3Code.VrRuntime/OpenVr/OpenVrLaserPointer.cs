using System.Numerics;
using System.Runtime.InteropServices;
using VrT3Code.Domain.Ports;
using VrT3Code.Domain.Spatial;
using VrT3Code.VrRuntime.Graphics;

namespace VrT3Code.VrRuntime.OpenVr;

/// <summary>
/// Thin, glance-gated 3D OpenVR laser beam extending from the second controller toward the wrist panel.
/// Strictly hidden whenever the user is not glancing at the wrist overlay so gameplay is never disturbed.
/// </summary>
public sealed class OpenVrLaserPointer : IDisposable
{
    private const string LaserOverlayKey = "vr.t3code.controller.pointer";
    private const int TextureWidth = 256;
    private const int TextureHeight = 4;

    private readonly D3D11DynamicTexture _texture;
    private readonly OpenVrOverlayPanel _panel;

    private OpenVrLaserPointer(D3D11DynamicTexture texture, OpenVrOverlayPanel panel)
    {
        _texture = texture;
        _panel = panel;
    }

    public static OpenVrLaserPointer Create(D3D11OverlayDevice d3dDevice)
    {
        var texture = new D3D11DynamicTexture(d3dDevice, TextureWidth, TextureHeight);
        UploadLaserGradient(texture);

        var panel = OpenVrOverlayPanel.Create(LaserOverlayKey, "T3 Code Wrist Pointer", widthMeters: 0.20f, curvature: 0f, sortOrder: 3);
        panel.SubmitD3D11Texture(texture.NativePointer);
        panel.SetVisibilityAndAlpha(false, 0f);
        return new OpenVrLaserPointer(texture, panel);
    }

    public void Update(bool visible, Vector3 startWorld, Vector3 endWorld, Vector3 hmdWorldPos, float alpha)
    {
        if (!visible || alpha <= 0.01f)
        {
            Hide();
            return;
        }

        Vector3 span = endWorld - startWorld;
        float length = span.Length();
        if (length < 0.015f)
        {
            Hide();
            return;
        }

        Vector3 mid = (startWorld + endWorld) * 0.5f;
        Vector3 xAxis = span / length;
        Vector3 toHmd = hmdWorldPos - mid;
        if (toHmd.LengthSquared() < 1e-6f)
        {
            toHmd = Vector3.UnitZ;
        }
        else
        {
            toHmd = Vector3.Normalize(toHmd);
        }

        Vector3 yAxis = Vector3.Cross(toHmd, xAxis);
        if (yAxis.LengthSquared() < 1e-6f)
        {
            yAxis = Vector3.Cross(Vector3.UnitY, xAxis);
            if (yAxis.LengthSquared() < 1e-6f)
            {
                yAxis = Vector3.Cross(Vector3.UnitX, xAxis);
            }
        }

        yAxis = Vector3.Normalize(yAxis);
        Vector3 zAxis = Vector3.Normalize(Vector3.Cross(xAxis, yAxis));

        // System.Numerics row-vector basis rows: Row1=X, Row2=Y, Row3=Z
        var basis = new Matrix4x4(
            xAxis.X, xAxis.Y, xAxis.Z, 0f,
            yAxis.X, yAxis.Y, yAxis.Z, 0f,
            zAxis.X, zAxis.Y, zAxis.Z, 0f,
            0f, 0f, 0f, 1f);

        Quaternion rot = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(basis));
        _panel.SetWidthInMeters(length);
        _panel.SetAbsoluteTransform(new RigidPose(mid, rot));
        _panel.SetVisibilityAndAlpha(true, alpha);
    }

    public void Hide()
    {
        _panel.SetVisibilityAndAlpha(false, 0f);
    }

    public void Dispose()
    {
        _panel.Dispose();
        _texture.Dispose();
    }

    private static void UploadLaserGradient(D3D11DynamicTexture texture)
    {
        byte[] bgra = new byte[TextureWidth * TextureHeight * 4];
        for (int y = 0; y < TextureHeight; y++)
        {
            float verticalFalloff = y is 1 or 2 ? 1.0f : 0.30f;
            for (int x = 0; x < TextureWidth; x++)
            {
                float t = x / (float)(TextureWidth - 1);
                // Fade cleanly from controller tip toward full brightness at the panel hit point
                float alphaF = Math.Clamp((0.12f + (0.88f * MathF.Pow(t, 0.7f))) * verticalFalloff, 0f, 1f);
                byte a = (byte)(alphaF * 255f);
                byte r = (byte)(242f * alphaF);
                byte g = (byte)(245f * alphaF);
                byte b = (byte)(255f * alphaF);

                int idx = ((y * TextureWidth) + x) * 4;
                bgra[idx] = b;
                bgra[idx + 1] = g;
                bgra[idx + 2] = r;
                bgra[idx + 3] = a;
            }
        }

        GCHandle handle = GCHandle.Alloc(bgra, GCHandleType.Pinned);
        try
        {
            texture.Upload(new FrameBufferView(TextureWidth, TextureHeight, handle.AddrOfPinnedObject(), TextureWidth * 4));
        }
        finally
        {
            handle.Free();
        }
    }
}
