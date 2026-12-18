using System.Numerics;
using System.Runtime.InteropServices;
using Valve.VR;
using VrT3Code.Domain.Spatial;

namespace VrT3Code.VrRuntime.OpenVr;

public readonly record struct TrackedVrFrame(
    bool HasHmd,
    RigidPose HmdPose,
    bool HasAnchorWrist,
    uint AnchorDeviceIndex,
    RigidPose AnchorWristPose,
    bool HasPointerHand,
    Vector3 PointerTipWorldPosition,
    Vector3 PointerForwardWorldDirection,
    float PointerTriggerValue);

/// <summary>
/// Polls OpenVR tracking poses for the HMD, the anchor wrist controller,
/// and the opposite hand interaction tip, ray direction, and trigger axis.
/// </summary>
public sealed class OpenVrPoseTracker
{
    private static readonly Vector3 ControllerRayLocalDirection = Vector3.Normalize(new Vector3(0f, -0.20f, -0.98f));

    private readonly TrackedDevicePose_t[] _poses = new TrackedDevicePose_t[Valve.VR.OpenVR.k_unMaxTrackedDeviceCount];

    public TrackedVrFrame Poll(WristHand anchorHand)
    {
        CVRSystem? system = Valve.VR.OpenVR.System;
        if (system is null)
        {
            return default;
        }

        system.GetDeviceToAbsoluteTrackingPose(
            ETrackingUniverseOrigin.TrackingUniverseStanding,
            0f,
            _poses);

        bool hasHmd = TryGetValidPose(Valve.VR.OpenVR.k_unTrackedDeviceIndex_Hmd, out RigidPose hmdPose);

        ETrackedControllerRole anchorRole = anchorHand == WristHand.Left
            ? ETrackedControllerRole.LeftHand
            : ETrackedControllerRole.RightHand;
        ETrackedControllerRole pointerRole = anchorHand == WristHand.Left
            ? ETrackedControllerRole.RightHand
            : ETrackedControllerRole.LeftHand;

        uint anchorIndex = system.GetTrackedDeviceIndexForControllerRole(anchorRole);
        uint pointerIndex = system.GetTrackedDeviceIndexForControllerRole(pointerRole);

        bool hasAnchor = TryGetValidPose(anchorIndex, out RigidPose anchorPose);
        bool hasPointer = TryGetValidPose(pointerIndex, out RigidPose pointerPose);

        // Project pointer tip ~5.5cm forward along the controller's index-finger tip axis
        Vector3 pointerTip = hasPointer
            ? pointerPose.Position + Vector3.Transform(new Vector3(0f, -0.015f, -0.055f), pointerPose.Rotation)
            : Vector3.Zero;

        Vector3 pointerDir = hasPointer
            ? Vector3.Normalize(Vector3.Transform(ControllerRayLocalDirection, pointerPose.Rotation))
            : -Vector3.UnitZ;

        float triggerValue = hasPointer ? ReadTriggerAxis(system, pointerIndex) : 0f;

        return new TrackedVrFrame(
            hasHmd,
            hmdPose,
            hasAnchor,
            anchorIndex,
            anchorPose,
            hasPointer,
            pointerTip,
            pointerDir,
            triggerValue);
    }

    private static float ReadTriggerAxis(CVRSystem system, uint deviceIndex)
    {
        var state = new VRControllerState_t();
        uint size = (uint)Marshal.SizeOf<VRControllerState_t>();
        if (!system.GetControllerState(deviceIndex, ref state, size))
        {
            return 0f;
        }

        bool digitalPressed = (state.ulButtonPressed & (1UL << (int)EVRButtonId.k_EButton_SteamVR_Trigger)) != 0;
        return Math.Clamp(Math.Max(state.rAxis1.x, digitalPressed ? 1f : 0f), 0f, 1f);
    }

    private bool TryGetValidPose(uint index, out RigidPose pose)
    {
        if (index < _poses.Length && _poses[index].bDeviceIsConnected && _poses[index].bPoseIsValid)
        {
            pose = OpenVrMatrixAdapter.ToRigidPose(_poses[index].mDeviceToAbsoluteTracking);
            return true;
        }

        pose = RigidPose.Identity;
        return false;
    }
}
