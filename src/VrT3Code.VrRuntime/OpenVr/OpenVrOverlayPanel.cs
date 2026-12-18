using Valve.VR;
using VrT3Code.Domain.Spatial;

namespace VrT3Code.VrRuntime.OpenVr;

/// <summary>
/// Wraps a single SteamVR IVROverlay panel handle with curved geometry, alpha fade, and tracked-device transform.
/// </summary>
public sealed class OpenVrOverlayPanel : IDisposable
{
    private ulong _handle;
    private bool _isVisible;

    private OpenVrOverlayPanel(ulong handle)
    {
        _handle = handle;
    }

    public ulong Handle => _handle;

    public static OpenVrOverlayPanel Create(string key, string friendlyName, float widthMeters, float curvature, uint sortOrder)
    {
        CVROverlay? overlay = Valve.VR.OpenVR.Overlay;
        if (overlay is null)
        {
            throw new InvalidOperationException("SteamVR IVROverlay interface is unavailable.");
        }

        ulong handle = 0;
        EVROverlayError err = overlay.CreateOverlay(key, friendlyName, ref handle);
        if (err != EVROverlayError.None)
        {
            throw new InvalidOperationException($"OpenVR CreateOverlay('{key}') failed: {err}");
        }

        overlay.SetOverlayWidthInMeters(handle, widthMeters);
        overlay.SetOverlayCurvature(handle, curvature);
        overlay.SetOverlaySortOrder(handle, sortOrder);
        overlay.SetOverlayAlpha(handle, 0f);
        return new OpenVrOverlayPanel(handle);
    }

    public void SetTrackedDeviceRelativeTransform(uint deviceIndex, RigidPose localPose)
    {
        CVROverlay? overlay = Valve.VR.OpenVR.Overlay;
        if (overlay is null || _handle == 0)
        {
            return;
        }

        HmdMatrix34_t mat = OpenVrMatrixAdapter.ToOpenVrMatrix(localPose);
        overlay.SetOverlayTransformTrackedDeviceRelative(_handle, deviceIndex, ref mat);
    }

    public void SetWidthInMeters(float widthMeters)
    {
        CVROverlay? overlay = Valve.VR.OpenVR.Overlay;
        if (overlay is null || _handle == 0)
        {
            return;
        }

        overlay.SetOverlayWidthInMeters(_handle, Math.Max(0.001f, widthMeters));
    }

    public void SetAbsoluteTransform(RigidPose worldPose)
    {
        CVROverlay? overlay = Valve.VR.OpenVR.Overlay;
        if (overlay is null || _handle == 0)
        {
            return;
        }

        HmdMatrix34_t mat = OpenVrMatrixAdapter.ToOpenVrMatrix(worldPose);
        overlay.SetOverlayTransformAbsolute(_handle, ETrackingUniverseOrigin.TrackingUniverseStanding, ref mat);
    }

    public void SubmitD3D11Texture(IntPtr d3d11TexturePtr)
    {
        CVROverlay? overlay = Valve.VR.OpenVR.Overlay;
        if (overlay is null || _handle == 0 || d3d11TexturePtr == IntPtr.Zero)
        {
            return;
        }

        var texture = new Texture_t
        {
            handle = d3d11TexturePtr,
            eType = ETextureType.DirectX,
            eColorSpace = EColorSpace.Auto,
        };

        overlay.SetOverlayTexture(_handle, ref texture);
    }

    public void SetVisibilityAndAlpha(bool visible, float alpha)
    {
        CVROverlay? overlay = Valve.VR.OpenVR.Overlay;
        if (overlay is null || _handle == 0)
        {
            return;
        }

        float clamped = Math.Clamp(alpha, 0f, 1f);
        overlay.SetOverlayAlpha(_handle, clamped);

        bool shouldShow = visible && clamped > 0.01f;
        if (shouldShow && !_isVisible)
        {
            overlay.ShowOverlay(_handle);
            _isVisible = true;
        }
        else if (!shouldShow && _isVisible)
        {
            overlay.HideOverlay(_handle);
            _isVisible = false;
        }
    }

    public void Dispose()
    {
        if (_handle == 0)
        {
            return;
        }

        CVROverlay? overlay = Valve.VR.OpenVR.Overlay;
        if (overlay is not null)
        {
            overlay.HideOverlay(_handle);
            overlay.DestroyOverlay(_handle);
        }

        _handle = 0;
        _isVisible = false;
    }
}
