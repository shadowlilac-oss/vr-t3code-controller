using Vortice.Direct3D;
using Vortice.Direct3D11;

namespace VrT3Code.VrRuntime.Graphics;

/// <summary>
/// Owns the Direct3D 11 hardware device and immediate context used to submit overlay textures to SteamVR.
/// </summary>
public sealed class D3D11OverlayDevice : IDisposable
{
    private D3D11OverlayDevice(ID3D11Device device, ID3D11DeviceContext context)
    {
        Device = device;
        ImmediateContext = context;
    }

    public ID3D11Device Device { get; }

    public ID3D11DeviceContext ImmediateContext { get; }

    public static D3D11OverlayDevice Create()
    {
        FeatureLevel[] featureLevels =
        {
            FeatureLevel.Level_11_1,
            FeatureLevel.Level_11_0,
            FeatureLevel.Level_10_1,
        };

        var result = D3D11.D3D11CreateDevice(
            IntPtr.Zero,
            DriverType.Hardware,
            DeviceCreationFlags.BgraSupport,
            featureLevels,
            out ID3D11Device? device,
            out ID3D11DeviceContext? context);

        result.CheckError();
        if (device is null || context is null)
        {
            throw new InvalidOperationException("Failed to initialize Direct3D 11 device for SteamVR overlay.");
        }

        return new D3D11OverlayDevice(device, context);
    }

    public void Dispose()
    {
        ImmediateContext.Dispose();
        Device.Dispose();
    }
}
