using System.Numerics;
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
    Vector3 PointerTipWorldPosition);

/// <summary>
/// Polls OpenVR tracking poses for the HMD, the anchor wrist controller, and the opposite hand interaction tip.
/// </summary>
public sealed class OpenVrPoseTracker
{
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

        return new TrackedVrFrame(
            hasHmd,
            hmdPose,
            hasAnchor,
            anchorIndex,
            anchorPose,
            hasPointer,
            pointerTip);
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
